using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;

namespace ModHibajavito
{
    public struct FolderSize { public long Bytes; public int Files; }

    public sealed class AttributeResult { public int Changed; public int Denied; }

    public static class FileOps
    {
        public static FolderSize Measure(string dir)
        {
            var s = new FolderSize();
            foreach (var f in new DirectoryInfo(dir).GetFiles("*", SearchOption.AllDirectories)) { s.Bytes += f.Length; s.Files++; }
            return s;
        }

        public static string HumanSize(long bytes)
        {
            if (bytes >= 1L << 30) return (bytes / (double)(1L << 30)).ToString("0.0") + " GB";
            if (bytes >= 1L << 20) return (bytes / (double)(1L << 20)).ToString("0.0") + " MB";
            return Math.Max(bytes > 0 ? 1 : 0, bytes / 1024) + " KB";
        }

        /// <summary>
        /// Áthelyez egy mappát (biztonsági mentésbe vagy a jó helyére). Azonos meghajtón ez egyetlen átnevezés;
        /// eltérő meghajtónál csak a teljes, ellenőrzött másolat után töröl.
        /// </summary>
        public static void MoveFolder(string source, string target)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            bool sameVolume = string.Equals(Path.GetPathRoot(Path.GetFullPath(source)), Path.GetPathRoot(Path.GetFullPath(target)), StringComparison.OrdinalIgnoreCase);
            if (sameVolume) { Directory.Move(source, target); return; }

            FolderSize a = Measure(source);
            var drive = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(target)));
            if (drive.AvailableFreeSpace < a.Bytes + (100L << 20))
                throw new IOException("Nincs elég hely itt: " + drive.Name + " (kell: " + HumanSize(a.Bytes) + "). Az eredeti mappához nem nyúltam: " + source);
            CopyTree(source, target, null);
            FolderSize b = Measure(target);
            if (a.Bytes != b.Bytes || a.Files != b.Files)
                throw new IOException("A másolat nem egyezik az eredetivel, ezért az eredeti mappát nem töröltem: " + source);
            ClearReadOnly(source);
            Directory.Delete(source, true);
        }

        /// <summary>Másolás, meglévő fájlok felülírásával. A skip szerinti fájlneveket kihagyja.</summary>
        public static int CopyTree(string source, string target, ICollection<string> skip)
        {
            int count = 0;
            Directory.CreateDirectory(target);
            foreach (string f in Directory.GetFiles(source))
            {
                string name = Path.GetFileName(f);
                if (skip != null && skip.Contains(name)) continue;
                File.Copy(f, Path.Combine(target, name), true);
                count++;
            }
            foreach (string d in Directory.GetDirectories(source)) count += CopyTree(d, Path.Combine(target, Path.GetFileName(d)), skip);
            return count;
        }

        /// <summary>Létrehozza a Phoenix\Mods mappát pontosan ezzel az írásmóddal. Meglévő tartalomhoz nem nyúl.</summary>
        public static string EnsureModsFolder(GameInstall game)
        {
            string existing = Directory.GetDirectories(game.Phoenix).FirstOrDefault(d => string.Equals(Path.GetFileName(d), "Mods", StringComparison.OrdinalIgnoreCase));
            if (existing == null) { Directory.CreateDirectory(game.Mods); return "létrehozva"; }
            if (Path.GetFileName(existing) == "Mods") return "már létezett, a tartalma megmaradt";

            string temp = Path.Combine(game.Phoenix, "Mods_" + Guid.NewGuid().ToString("N"));
            Directory.Move(existing, temp);
            Directory.Move(temp, game.Mods);
            return "átnevezve erről: " + Path.GetFileName(existing);
        }

        /// <summary>
        /// A rossz helyen lévő Mods mappa tartalmát a játék valódi Mods mappájába viszi. Ami ott már megvan,
        /// azt nem írja felül, hanem a biztonsági mentésbe teszi. Visszaadja az áthelyezett elemek számát.
        /// </summary>
        public static int MoveStrayMods(string strayMods, string realMods, string conflictDir)
        {
            int moved = 0;
            foreach (string item in Directory.GetFileSystemEntries(strayMods))
            {
                string name = Path.GetFileName(item), target = Path.Combine(realMods, name);
                bool conflict = Directory.Exists(target) || File.Exists(target);
                if (conflict) target = Path.Combine(conflictDir, name);
                if (Directory.Exists(item)) MoveFolder(item, target);
                else { Directory.CreateDirectory(Path.GetDirectoryName(target)); File.Move(item, target); }
                if (!conflict) moved++;
            }
            if (!Directory.EnumerateFileSystemEntries(strayMods).Any()) Directory.Delete(strayMods);
            return moved;
        }

        /// <summary>Kipróbálja az írást. Ha sikerül, null, különben a legközelebbi létező mappa, amelyik nem engedte.</summary>
        public static string Unwritable(string dir)
        {
            string at = dir;
            while (!Directory.Exists(at) && Path.GetDirectoryName(at) != null) at = Path.GetDirectoryName(at);
            string probe = Path.Combine(at, "irasproba_" + Guid.NewGuid().ToString("N"));
            try { Directory.CreateDirectory(probe); ProbeWrite(probe); Directory.Delete(probe, true); return null; }
            catch (Exception e) when (GameLocator.IsFileError(e))
            {
                try { if (Directory.Exists(probe)) Directory.Delete(probe, true); } catch (Exception x) when (GameLocator.IsFileError(x)) { }
                return at;
            }
        }

        /// <summary>Rendszergazdaként létrehozza a letöltések és a mentések mappáját, és írási jogot ad rájuk a felhasználónak.</summary>
        public static void GiveAccess(string modCache, string backupRoot, SecurityIdentifier user)
        {
            if (!modCache.EndsWith(@"\" + UserFolders.GameFolderName + @"\Mods\" + ModStager.CurseForgeGameId, StringComparison.OrdinalIgnoreCase) || Path.GetFileName(backupRoot) != "HogwartsLegacy_Mentes") throw new UnauthorizedAccessException(modCache);
            string documentsGame = Path.GetDirectoryName(Path.GetDirectoryName(modCache));
            foreach (string dir in new[] { documentsGame, backupRoot })
            {
                Directory.CreateDirectory(dir);
                if ((File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0) throw new UnauthorizedAccessException(dir);
                GrantModify(dir, user);
            }
            Directory.CreateDirectory(modCache);
        }

        public static void ProbeWrite(string dir)
        {
            string f = Path.Combine(dir, "irasteszt_" + Guid.NewGuid().ToString("N") + ".tmp");
            File.WriteAllText(f, "teszt");
            File.Delete(f);
        }

        /// <summary>Leveszi az írásvédettséget a mappáról és mindenről benne. Csatolt mappákat (junction) nem követ.</summary>
        public static AttributeResult ClearReadOnly(string root)
        {
            var r = new AttributeResult();
            var stack = new Stack<DirectoryInfo>();
            stack.Push(new DirectoryInfo(root));
            while (stack.Count > 0)
            {
                DirectoryInfo dir = stack.Pop();
                ClearOne(dir, r);
                FileSystemInfo[] children;
                try { children = dir.GetFileSystemInfos(); }
                catch (UnauthorizedAccessException) { r.Denied++; continue; }
                foreach (FileSystemInfo c in children)
                {
                    var sub = c as DirectoryInfo;
                    if (sub == null) ClearOne(c, r);
                    else if ((sub.Attributes & FileAttributes.ReparsePoint) == 0) stack.Push(sub);
                }
            }
            return r;
        }

        static void ClearOne(FileSystemInfo item, AttributeResult r)
        {
            if ((item.Attributes & FileAttributes.ReadOnly) == 0) return;
            try { item.Attributes &= ~FileAttributes.ReadOnly; r.Changed++; }
            catch (UnauthorizedAccessException) { r.Denied++; }
        }

        /// <summary>Módosítási jogot ad a felhasználónak a Mods mappára (csak rendszergazdaként futtatva kell).</summary>
        public static void GrantModify(string dir, SecurityIdentifier user)
        {
            DirectorySecurity acl = Directory.GetAccessControl(dir);
            acl.AddAccessRule(new FileSystemAccessRule(user, FileSystemRights.Modify, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
            Directory.SetAccessControl(dir, acl);
        }
    }

    public sealed class BackupSet
    {
        public string Dir;
        public string AppData { get { return Path.Combine(Dir, "AppData"); } }
        public string Documents { get { return Path.Combine(Dir, "Dokumentumok"); } }

        // Ezek a fájlok a modkezelő állapotát tárolják, visszaállítva a hibát is visszahoznák.
        static readonly HashSet<string> ModState = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "ModOperations.sav", "ModTutorial.sav" };

        public static BackupSet New(UserFolders user)
        {
            return new BackupSet { Dir = Path.Combine(user.BackupRoot, DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss")) };
        }

        /// <summary>Ebbe a mentésbe teszi a modkezelő nyilvántartását, hogy a játék ne higgye telepítettnek a törölt modokat.</summary>
        public int TakeModState(UserFolders user)
        {
            var records = new[] { new { Dir = Path.Combine(user.AppDataGame, "Mods", "UserData"), Name = "library.json" }, new { Dir = Path.Combine(user.AppDataGame, "Saved"), Name = "ModOperations.sav" } };
            List<string> files = records.Where(r => Directory.Exists(r.Dir)).SelectMany(r => Directory.GetFiles(r.Dir, r.Name, SearchOption.AllDirectories)).ToList();
            foreach (string file in files)
            {
                string target = Path.Combine(AppData, file.Substring(user.AppDataGame.Length + 1));
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                File.Move(file, target);
            }
            return files.Count;
        }

        /// <summary>Azok a mentések, amelyekben van visszaállítható játékállás; a legújabb az első.</summary>
        public static List<BackupSet> WithSaves(UserFolders user)
        {
            if (!Directory.Exists(user.BackupRoot)) return new List<BackupSet>();
            return Directory.GetDirectories(user.BackupRoot).OrderByDescending(d => Path.GetFileName(d))
                .Select(d => new BackupSet { Dir = d }).Where(b => b.SaveFiles().Count > 0).ToList();
        }

        public List<FileInfo> SaveFiles()
        {
            return SaveDirs().SelectMany(d => new DirectoryInfo(d).GetFiles("*.sav", SearchOption.AllDirectories)).Where(f => !ModState.Contains(f.Name)).ToList();
        }

        List<string> SaveDirs()
        {
            return new[] { AppData, Documents }.Where(Directory.Exists).SelectMany(p => Directory.GetDirectories(p, "SaveGames", SearchOption.AllDirectories)).ToList();
        }

        /// <summary>Visszamásolja a játékállásokat. A jelenlegieket előbb külön elteszi, a mentés megmarad.</summary>
        public int RestoreSaves(UserFolders user)
        {
            int count = 0;
            string safety = Path.Combine(user.BackupRoot, DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss") + "_visszaallitas_elott");
            foreach (string dir in SaveDirs())
            {
                bool fromAppData = dir.StartsWith(AppData + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
                string rel = dir.Substring((fromAppData ? AppData : Documents).Length + 1);
                string target = Path.Combine(fromAppData ? user.AppDataGame : user.DocumentsGame, rel);
                if (Directory.Exists(target)) FileOps.CopyTree(target, Path.Combine(safety, fromAppData ? "AppData" : "Dokumentumok", rel), null);
                count += FileOps.CopyTree(dir, target, ModState);
            }
            return count;
        }
    }
}
