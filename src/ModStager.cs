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

        public string CacheName { get { return Id + "_" + FileId; } }
    }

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

            return fromLog.Concat(bases.Select(b => Path.Combine(b, "Mods", CurseForgeGameId)))
                .Distinct(StringComparer.OrdinalIgnoreCase).Where(Directory.Exists).ToList();
        }

        public static StagePlan Plan(LogResult log, UserFolders user, GameInstall game)
        {
            var plan = new StagePlan();
            if (log == null || log.ErrorCode == null || !log.ErrorCode.StartsWith("Error_ModStageFailed")) return plan;

            List<string> roots = CacheRoots(user, game, log.CacheRoots);
            // Ha a napló nem sorolja fel a modokat, a gyorsítótár összes letöltött modja számít.
            IEnumerable<MissingMod> mods = log.Missing.Count > 0 ? log.Missing : AllCached(roots);
            foreach (MissingMod mod in mods)
            {
                string source = roots.Select(r => PluginDir(Path.Combine(r, mod.CacheName))).FirstOrDefault(d => d != null);
                string folder = mod.Folder ?? (source == null ? null : PluginName(source));
                if (folder != null && !SafeFolder.IsMatch(folder)) folder = null; // a név a naplóból jön, útvonal nem lehet benne

                string target = folder == null ? null : Path.Combine(game.Mods, folder);
                if (target != null && Directory.Exists(target) && (source == null ? PluginDir(target) != null : SameContent(source, target))) plan.AlreadyInPlace++;
                else if (source == null || folder == null) plan.NotDownloaded.Add(mod.Name + " (" + mod.Id + ")");
                else plan.ToCopy.Add(new StageItem { Name = mod.Name, Folder = folder, Source = source, Bytes = FileOps.Measure(source).Bytes });
            }
            return plan;
        }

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

        static List<MissingMod> AllCached(IEnumerable<string> roots)
        {
            return roots.SelectMany(Directory.GetDirectories).Select(d => CacheDirName.Match(Path.GetFileName(d))).Where(m => m.Success)
                .GroupBy(m => m.Groups[1].Value)
                .Select(g => new MissingMod { Id = g.Key, Name = "mod", FileId = g.OrderByDescending(m => decimal.Parse(m.Groups[2].Value)).First().Groups[2].Value }).ToList();
        }

        /// <summary>Az a mappa, amelyben a .uplugin van: maga a mappa vagy egy közvetlen almappája.</summary>
        static string PluginDir(string dir)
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
