using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace ModHibajavito
{
    /// <summary>Egy mod, amelyet az ArcaneMP a naplóban hiányzónak jelzett a Phoenix\Mods mappából.</summary>
    public sealed class MissingMod
    {
        public string Name, Id, Folder, FileId;
    }

    public sealed class CachedMod { public decimal FileId; public string Source, Folder; }

    public sealed class StageItem { public string Name, Folder, Source; public long Bytes; }

    public sealed class StagePlan
    {
        public List<StageItem> ToCopy = new List<StageItem>();
        public List<string> NotDownloaded = new List<string>();
        public int AlreadyInPlace;
        public long Bytes { get { return ToCopy.Sum(i => i.Bytes); } }
        public int Total { get { return ToCopy.Count + NotDownloaded.Count + AlreadyInPlace; } }
    }

    /// <summary>
    /// Az Error_ModStageFailed közvetlen javítása: a már letöltött modokat a CurseForge-gyorsítótárból
    /// (…\Mods\87986\modazonosító_fájlazonosító) bemásolja a játék Phoenix\Mods\modnév mappájába.
    /// </summary>
    public static class ModStager
    {
        public const string CurseForgeGameId = "87986";
        static readonly Regex CacheDirName = new Regex(@"^(\d+)_(\d+)$");
        static readonly Regex SafeFolder = new Regex(@"^\w[\w \-+&'().]*$");

        /// <summary>A gyorsítótár lehetséges helyei; a korábbi teljes javítás mentése az utolsó.</summary>
        public static List<string> CacheRoots(UserFolders user, GameInstall game, IEnumerable<string> fromLog)
        {
            var bases = new List<string>
            {
                user.DocumentsGame,
                Path.Combine(user.Profile, "Documents", UserFolders.GameFolderName),
                Path.Combine(user.Profile, "OneDrive", "Documents", UserFolders.GameFolderName),
                Path.Combine(user.Profile, "OneDrive", "Dokumentumok", UserFolders.GameFolderName),
                user.AppDataGame,
                Path.Combine(user.AppDataGame, "Saved"),
                game.Root,
                game.Phoenix
            };
            if (Directory.Exists(user.BackupRoot))
                bases.AddRange(Directory.GetDirectories(user.BackupRoot).OrderByDescending(d => d).Select(d => new BackupSet { Dir = d }.Documents));

            return fromLog.Select(Path.GetFullPath).Concat(bases.Select(b => Path.Combine(b, "Mods", CurseForgeGameId)))
                .Distinct(StringComparer.OrdinalIgnoreCase).Where(Directory.Exists).ToList();
        }

        public static StagePlan Plan(LogResult log, UserFolders user, GameInstall game)
        {
            var plan = new StagePlan();
            if (log == null) return plan;

            Dictionary<string, CachedMod> cached = Cached(CacheRoots(user, game, log.CacheRoots));
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (log.ErrorCode != null && log.ErrorCode.StartsWith("Error_ModStageFailed"))
            {
                // Ha a napló nem sorolja fel a modokat, a gyorsítótár összes letöltött modja számít.
                IEnumerable<MissingMod> mods = log.Missing.Count > 0 ? log.Missing : cached.Select(c => new MissingMod { Id = c.Key, Name = c.Value.Folder, FileId = "0" });
                foreach (MissingMod mod in mods)
                {
                    CachedMod copy;
                    // A hiba óta frissülhetett a mod, ezért a legújabb letöltött példány számít.
                    string source = cached.TryGetValue(mod.Id, out copy) && copy.FileId >= decimal.Parse(mod.FileId) ? copy.Source : null;
                    string folder = mod.Folder ?? (source == null ? null : copy.Folder);
                    if (folder != null && !SafeFolder.IsMatch(folder)) folder = null; // a név a naplóból jön, útvonal nem lehet benne
                    if (folder != null) seen.Add(folder);

                    string target = folder == null ? null : Path.Combine(game.Mods, folder);
                    if (target != null && Directory.Exists(target) && (source == null ? PluginDir(target) != null : SameContent(source, target))) plan.AlreadyInPlace++;
                    else if (source == null || folder == null) plan.NotDownloaded.Add(mod.Name + " (" + mod.Id + ")");
                    else plan.ToCopy.Add(Item(mod.Name, folder, source));
                }
            }

            // Félbemaradt másolatok, és azok a mappák, amelyeket az ArcaneMP azért nem tudott lecserélni, mert ő maga tartotta nyitva.
            foreach (string folder in Suspects(log, game).Where(f => !seen.Contains(f)))
            {
                CachedMod copy = cached.Values.FirstOrDefault(c => string.Equals(c.Folder, folder, StringComparison.OrdinalIgnoreCase));
                string target = Path.Combine(game.Mods, folder);
                if (copy == null) continue;
                if (Directory.Exists(target) && SameContent(copy.Source, target)) plan.AlreadyInPlace++;
                else plan.ToCopy.Add(Item(folder, folder, copy.Source));
            }
            return plan;
        }

        /// <summary>A Phoenix\Mods hiányos mappái, és azok, amelyeket az ArcaneMP nem tudott lecserélni.</summary>
        public static List<string> Suspects(LogResult log, GameInstall game)
        {
            IEnumerable<string> incomplete = Directory.Exists(game.Mods) ? Directory.GetDirectories(game.Mods).Where(d => PluginDir(d) == null).Select(Path.GetFileName) : new string[0];
            return (log == null ? incomplete : log.Blocked.Concat(incomplete)).Where(f => SafeFolder.IsMatch(f)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        static StageItem Item(string name, string folder, string source) { return new StageItem { Name = name, Folder = folder, Source = source, Bytes = FileOps.Measure(source).Bytes }; }

        /// <summary>
        /// Előbb egy ideiglenes mappába másol, és csak a teljes, ellenőrzött példányt teszi a Mods mappába.
        /// A már ott lévő, eltérő vagy hiányos példányt a mentésbe helyezi.
        /// </summary>
        public static void Copy(StagePlan plan, GameInstall game, string replacedDir, Action<int> progress)
        {
            var drive = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(game.Root)));
            if (drive.AvailableFreeSpace < plan.Bytes + (200L << 20))
                throw new IOException("Nincs elég hely a modoknak a(z) " + drive.Name + " meghajtón. Kell: " + FileOps.HumanSize(plan.Bytes) + ", szabad: " + FileOps.HumanSize(drive.AvailableFreeSpace) + ". Valószínűleg ez okozza a hibát, szabadíts fel helyet.");

            string temp = Path.Combine(game.Phoenix, "ModHibajavito_ideiglenes");
            if (Directory.Exists(temp)) Directory.Delete(temp, true);
            try
            {
                for (int i = 0; i < plan.ToCopy.Count; i++)
                {
                    StageItem item = plan.ToCopy[i];
                    string part = Path.Combine(temp, item.Folder), target = Path.Combine(game.Mods, item.Folder);
                    FileOps.CopyTree(item.Source, part, null);
                    if (!SameContent(item.Source, part)) throw new IOException("Hibás másolat: " + item.Name);
                    FileOps.ClearReadOnly(part);
                    if (Directory.Exists(target)) FileOps.MoveFolder(target, Path.Combine(replacedDir, item.Folder));
                    Directory.Move(part, target);
                    progress(i + 1);
                }
            }
            finally { if (Directory.Exists(temp)) Directory.Delete(temp, true); }
        }

        internal static bool SplitCacheName(string dir, out string id, out decimal file)
        {
            Match m = CacheDirName.Match(Path.GetFileName(dir));
            id = m.Groups[1].Value;
            file = 0;
            return m.Success && decimal.TryParse(m.Groups[2].Value, out file);
        }

        internal static Dictionary<string, CachedMod> Cached(IEnumerable<string> roots)
        {
            var newest = new Dictionary<string, CachedMod>();
            foreach (string dir in roots.SelectMany(Directory.GetDirectories))
            {
                string id; decimal file; CachedMod known;
                if (!SplitCacheName(dir, out id, out file) || newest.TryGetValue(id, out known) && known.FileId >= file) continue;
                string source = PluginDir(dir);
                if (source != null) newest[id] = new CachedMod { FileId = file, Source = source, Folder = PluginName(source) };
            }
            return newest;
        }

        /// <summary>Az a mappa, amelyben a .uplugin van: maga a mappa vagy egy közvetlen almappája.</summary>
        internal static string PluginDir(string dir)
        {
            if (!Directory.Exists(dir)) return null;
            return new[] { dir }.Concat(Directory.GetDirectories(dir)).FirstOrDefault(d => Directory.GetFiles(d, "*.uplugin").Length > 0);
        }

        static string PluginName(string dir) { return Path.GetFileNameWithoutExtension(Directory.GetFiles(dir, "*.uplugin")[0]); }

        static bool SameContent(string a, string b) { return Listing(a).SetEquals(Listing(b)); }

        static HashSet<string> Listing(string dir)
        {
            int skip = new DirectoryInfo(dir).FullName.Length;
            return new HashSet<string>(new DirectoryInfo(dir).GetFiles("*", SearchOption.AllDirectories).Select(f => f.FullName.Substring(skip) + "|" + f.Length), StringComparer.OrdinalIgnoreCase);
        }
    }
}
