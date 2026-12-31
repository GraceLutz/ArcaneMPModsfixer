using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ModHibajavito
{
    /// <summary>Modokat töröl: a régi példányokat ott, ahol megvan ugyanaz vagy egy újabb, teljes példány, vagy kérésre az összes modot. A játékállásokhoz nem nyúl.</summary>
    public static class OldMods
    {
        public sealed class Result { public int Deleted, Failed; public long Bytes; }

        /// <summary>A törölhető mappák: régebbi letöltések, korábbi mentésekben maradt modok, valamint a lecserélt vagy hibás modok, amelyek azóta újra megvannak.</summary>
        public static List<string> Find(LogResult log, UserFolders user, GameInstall game)
        {
            string backups = user.BackupRoot + Path.DirectorySeparatorChar;
            List<string> roots = ModStager.CacheRoots(user, game, log == null ? new List<string>() : log.CacheRoots);
            List<string> live = roots.Where(r => !r.StartsWith(backups, StringComparison.OrdinalIgnoreCase)).ToList();
            var old = new List<string>();

            // Az ArcaneMP mindig a mod legújabb fájlját telepíti, ezért a régebbi letöltés fölösleges.
            foreach (string root in live) old.AddRange(Outdated(root, ModStager.Cached(new[] { root }), false));
            Dictionary<string, CachedMod> cached = ModStager.Cached(live);
            foreach (string root in roots.Except(live)) old.AddRange(Outdated(root, cached, true));

            var complete = new HashSet<string>(cached.Values.Select(c => c.Folder), StringComparer.OrdinalIgnoreCase);
            if (Directory.Exists(game.Mods))
                complete.UnionWith(Directory.GetDirectories(game.Mods).Where(d => ModStager.PluginDir(d) != null).Select(Path.GetFileName));
            IEnumerable<string> replaced = Subfolders(user.BackupRoot).Select(b => Path.Combine(b, "Mods_lecserelt")).Concat(Subfolders(ModSwitch.OldDir(game)));
            old.AddRange(replaced.SelectMany(Subfolders).Where(d => complete.Contains(Path.GetFileName(d))));
            return old;
        }

        /// <summary>Minden mod: a játékban lévők, a kikapcsoltak, a letöltöttek és a korábbi mentésekben maradtak.</summary>
        public static List<string> All(LogResult log, UserFolders user, GameInstall game, IEnumerable<string> strays)
        {
            IEnumerable<string> full = new[] { game.Mods }.Concat(strays).Concat(ModStager.CacheRoots(user, game, log == null ? new List<string>() : log.CacheRoots));
            IEnumerable<string> whole = Subfolders(user.BackupRoot).SelectMany(b => new[] { Path.Combine(b, "Mods_lecserelt"), Path.Combine(b, "Mods_utkozes") }).Concat(new[] { ModSwitch.OffDir(game) });
            return full.Where(Directory.Exists).SelectMany(Directory.GetFileSystemEntries).Concat(whole.Where(Directory.Exists)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        public static long Size(IEnumerable<string> paths)
        {
            return paths.Sum(p =>
            {
                try { return File.Exists(p) ? new FileInfo(p).Length : IsLink(p) ? 0 : FileOps.Measure(p).Bytes; }
                catch (Exception e) when (GameLocator.IsFileError(e)) { return 0; } // egyetlen olvashatatlan fájl miatt nem állhat le a javítás
            });
        }

        static bool IsLink(string path) { return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0; }

        static IEnumerable<string> Outdated(string root, Dictionary<string, CachedMod> newest, bool sameToo)
        {
            foreach (string dir in Subfolders(root))
            {
                string id; decimal file; CachedMod best;
                if (ModStager.SplitCacheName(dir, out id, out file) && newest.TryGetValue(id, out best) && (best.FileId > file || sameToo && best.FileId == file)) yield return dir;
            }
        }

        static string[] Subfolders(string dir) { return Directory.Exists(dir) ? Directory.GetDirectories(dir) : new string[0]; }

        public static Result Delete(IEnumerable<string> paths)
        {
            var r = new Result();
            foreach (string path in paths.Where(p => Directory.Exists(p) || File.Exists(p)))
            {
                try
                {
                    long bytes = Size(new[] { path });
                    if (File.Exists(path)) { File.SetAttributes(path, FileAttributes.Normal); File.Delete(path); }
                    else if (IsLink(path)) Directory.Delete(path, false); // másik mappára mutató hivatkozás: csak a hivatkozás törlődik
                    else { FileOps.ClearReadOnly(path); Directory.Delete(path, true); }
                    r.Bytes += bytes;
                    r.Deleted++;
                }
                catch (Exception e) when (GameLocator.IsFileError(e)) { r.Failed++; }
            }
            return r;
        }

        /// <summary>Mennyi hely kell a be nem fért letöltésekhez, vagy null, ha már elférnek.</summary>
        public static string Shortage(LogResult log, UserFolders user, GameInstall game)
        {
            if (log == null || log.NoSpace.Count == 0) return null;
            Dictionary<string, CachedMod> cached = ModStager.Cached(ModStager.CacheRoots(user, game, log.CacheRoots));
            foreach (var drive in log.NoSpace.GroupBy(n => Path.GetPathRoot(n.Dir), StringComparer.OrdinalIgnoreCase))
            {
                CachedMod have;
                long need = drive.Where(n => n.Id == null || !cached.TryGetValue(n.Id, out have) || have.FileId < n.FileId).Sum(n => n.Bytes); // a hiba óta már letöltődött
                long free;
                try { free = new DriveInfo(drive.Key).AvailableFreeSpace; }
                catch (Exception e) when (GameLocator.IsFileError(e)) { continue; }
                if (need > free) return "Meghajtó: " + drive.Key.TrimEnd('\\', '/') + ", kell: " + FileOps.HumanSize(need) + ", szabad: " + FileOps.HumanSize(free);
            }
            return null;
        }
    }
}
