using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace ModHibajavito
{
    /// <summary>A felhasználó mappái, amelyekkel a program dolgozik.</summary>
    public sealed class UserFolders
    {
        public const string GameFolderName = "Hogwarts Legacy";

        public string LocalAppData, Documents, Profile;

        public string AppDataGame { get { return Path.Combine(LocalAppData, GameFolderName); } }
        public string DocumentsGame { get { return Path.Combine(Documents, GameFolderName); } }
        public string BackupRoot { get { return Path.Combine(Profile, "HogwartsLegacy_Mentes"); } }

        public static UserFolders Current()
        {
            return new UserFolders
            {
                LocalAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                Documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                Profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
            };
        }
    }

    public sealed class GameInstall
    {
        public string Root;       // a Phoenix mappát tartalmazó főmappa
        public string Source;     // Steam / Epic / Xbox / Kézi
        public string LaunchUri;  // null: kézzel kell indítani

        public string Phoenix { get { return Path.Combine(Root, "Phoenix"); } }
        public string Mods { get { return Path.Combine(Phoenix, "Mods"); } }
    }

    public static class GameLocator
    {
        const string SteamAppId = "990080";

        /// <summary>Csak valódi Hogwarts Legacy főmappát fogad el, mert ezen belül rekurzívan módosítunk attribútumokat.</summary>
        public static bool IsGameRoot(string dir)
        {
            if (string.IsNullOrEmpty(dir)) return false;
            string phoenix = Path.Combine(dir, "Phoenix");
            return Directory.Exists(Path.Combine(phoenix, "Content"))
                && Directory.Exists(Path.Combine(phoenix, "Binaries"));
        }

        /// <summary>Kézi tallózásnál a főmappa, a Phoenix, vagy ezek szülője is elfogadható.</summary>
        public static GameInstall FromUserChoice(string dir, IEnumerable<GameInstall> known)
        {
            var candidates = new List<string> { dir, Path.Combine(dir, "Content"), Path.Combine(dir, UserFolders.GameFolderName) };
            for (var p = Directory.GetParent(dir); p != null; p = p.Parent) candidates.Add(p.FullName);

            string root = candidates.FirstOrDefault(IsGameRoot);
            if (root == null) return null;
            return known.FirstOrDefault(k => SamePath(k.Root, root)) ?? new GameInstall { Root = root, Source = "Kézi" };
        }

        public static List<GameInstall> FindAll()
        {
            var found = new List<GameInstall>();
            foreach (var g in Steam().Concat(Epic()).Concat(Xbox()))
                if (IsGameRoot(g.Root) && !found.Any(f => SamePath(f.Root, g.Root))) found.Add(g);
            return found;
        }

        /// <summary>
        /// Rossz helyre került Phoenix\Mods mappák: olyan szokásos telepítési útvonalon vannak (pl. a C: meghajtón),
        /// ahol nincs játék, mert az egy másik meghajtóra van telepítve. Másik érvényes telepítés mappáját nem adja vissza.
        /// </summary>
        public static List<string> StrayModsFolders(GameInstall game)
        {
            var roots = Steam().Concat(Epic()).Select(g => g.Root).ToList();
            foreach (string drive in FixedDrives())
                foreach (string rel in UsualPlaces) roots.Add(Path.Combine(drive, rel));

            return roots.Where(r => !SamePath(r, game.Root) && !IsGameRoot(r)).Select(r => Path.Combine(r, "Phoenix", "Mods"))
                .Distinct(StringComparer.OrdinalIgnoreCase).Where(m => Directory.Exists(m) && Directory.EnumerateFileSystemEntries(m).Any()).ToList();
        }

        static readonly string[] UsualPlaces =
        {
            @"Program Files (x86)\Steam\steamapps\common\Hogwarts Legacy", @"Program Files\Steam\steamapps\common\Hogwarts Legacy",
            @"Steam\steamapps\common\Hogwarts Legacy", @"SteamLibrary\steamapps\common\Hogwarts Legacy",
            @"Program Files\Epic Games\HogwartsLegacy", @"Epic Games\HogwartsLegacy", @"XboxGames\Hogwarts Legacy\Content"
        };

        static bool SamePath(string a, string b)
        {
            return string.Equals(Path.GetFullPath(a).TrimEnd('\\', '/'), Path.GetFullPath(b).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);
        }

        static IEnumerable<GameInstall> Steam()
        {
            var steamDirs = new List<string>
            {
                Reg(Registry.CurrentUser, @"Software\Valve\Steam", "SteamPath"),
                Reg(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath"),
                Reg(Registry.LocalMachine, @"SOFTWARE\Valve\Steam", "InstallPath"),
                @"C:\Program Files (x86)\Steam"
            };
            foreach (string steam in steamDirs.Where(s => !string.IsNullOrEmpty(s)).Select(s => s.Replace('/', '\\')).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var libraries = new List<string> { steam };
                libraries.AddRange(ParseLibraryFolders(ReadOrEmpty(Path.Combine(steam, "steamapps", "libraryfolders.vdf"))));
                foreach (string lib in libraries.Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    string acf = ReadOrEmpty(Path.Combine(lib, "steamapps", "appmanifest_" + SteamAppId + ".acf"));
                    Match m = Regex.Match(acf, "\"installdir\"\\s+\"([^\"]+)\"");
                    yield return new GameInstall
                    {
                        Root = Path.Combine(lib, "steamapps", "common", m.Success ? m.Groups[1].Value : UserFolders.GameFolderName),
                        Source = "Steam",
                        LaunchUri = "steam://rungameid/" + SteamAppId
                    };
                }
            }
        }

        public static List<string> ParseLibraryFolders(string vdf)
        {
            // Új formátum: "path" "D:\\SteamLibrary"; régi formátum: "1" "D:\\SteamLibrary".
            return Regex.Matches(vdf, "\"(?:path|\\d+)\"\\s+\"([^\"]+)\"").Cast<Match>()
                .Select(m => m.Groups[1].Value.Replace(@"\\", @"\"))
                .Where(p => p.Length > 2 && p[1] == ':').ToList();
        }

        static IEnumerable<GameInstall> Epic()
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Epic\EpicGamesLauncher\Data\Manifests");
            string[] items;
            try { items = Directory.Exists(dir) ? Directory.GetFiles(dir, "*.item") : new string[0]; }
            catch (Exception e) when (IsFileError(e)) { yield break; }

            foreach (string item in items)
            {
                string json = ReadOrEmpty(item);
                if (json.IndexOf(UserFolders.GameFolderName, StringComparison.OrdinalIgnoreCase) < 0) continue;
                string root = JsonString(json, "InstallLocation");
                string ns = JsonString(json, "CatalogNamespace"), id = JsonString(json, "CatalogItemId"), app = JsonString(json, "AppName");
                if (root == null) continue;
                yield return new GameInstall
                {
                    Root = root.Replace('/', '\\'),
                    Source = "Epic",
                    LaunchUri = app == null ? null : "com.epicgames.launcher://apps/" + (ns != null && id != null ? ns + "%3A" + id + "%3A" : "") + app + "?action=launch&silent=true"
                };
            }
        }

        static IEnumerable<GameInstall> Xbox()
        {
            foreach (string drive in FixedDrives())
                yield return new GameInstall { Root = Path.Combine(drive, @"XboxGames\Hogwarts Legacy\Content"), Source = "Xbox" };
        }

        static string JsonString(string json, string key)
        {
            Match m = Regex.Match(json, "\"" + key + "\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
            return m.Success ? Regex.Unescape(m.Groups[1].Value) : null;
        }

        internal static List<string> FixedDrives()
        {
            return DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady).Select(d => d.RootDirectory.FullName).ToList();
        }

        static string Reg(RegistryKey hive, string path, string name)
        {
            try { using (var k = hive.OpenSubKey(path)) return k == null ? null : k.GetValue(name) as string; }
            catch (Exception e) when (IsFileError(e)) { return null; }
        }

        static string ReadOrEmpty(string file)
        {
            try { return File.Exists(file) ? File.ReadAllText(file) : ""; }
            catch (Exception e) when (IsFileError(e)) { return ""; }
        }

        internal static bool IsFileError(Exception e)
        {
            return e is IOException || e is UnauthorizedAccessException || e is System.Security.SecurityException || e is ArgumentException || e is NotSupportedException;
        }
    }

    /// <summary>Az ArcaneMP kliens bárhova kicsomagolható, ezért meg kell keresni.</summary>
    public static class ArcaneLocator
    {
        const string Launcher = "ArcaneMPLauncher.exe";
        static readonly string[] SkipNames = { "Windows", "$Recycle.Bin", "System Volume Information", "WindowsApps", "node_modules", ".git", "AppData", "steamapps", "ProgramData", "WinSxS" };

        public static bool IsClientDir(string dir)
        {
            return !string.IsNullOrEmpty(dir) && (File.Exists(Path.Combine(dir, Launcher)) || File.Exists(LogPath(dir)));
        }

        public static string LogPath(string dir) { return Path.Combine(dir, "logs", "ArcaneMP.log"); }

        /// <summary>Ha több példány van, a legfrissebb naplójút adja vissza.</summary>
        public static string Find(UserFolders user, TimeSpan limit)
        {
            var hits = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string dir in FromMuiCache()) if (IsClientDir(dir)) hits.Add(dir);

            if (hits.Count == 0)
            {
                var clock = Stopwatch.StartNew();
                Search(user.Profile, 5, clock, limit, hits);
                Search(Path.Combine(user.LocalAppData, "Programs"), 3, clock, limit, hits);
                Search(Path.Combine(user.LocalAppData, "ArcaneMP"), 3, clock, limit, hits);
                Search(user.Documents, 4, clock, limit, hits);
                foreach (string drive in GameLocator.FixedDrives()) Search(drive, 4, clock, limit, hits);
            }
            return hits.OrderByDescending(h => File.Exists(LogPath(h)) ? File.GetLastWriteTimeUtc(LogPath(h)) : DateTime.MinValue).FirstOrDefault();
        }

        static IEnumerable<string> FromMuiCache()
        {
            // A Windows itt tartja számon a korábban elindított programok útvonalát.
            var dirs = new List<string>();
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Classes\Local Settings\Software\Microsoft\Windows\Shell\MuiCache"))
                    if (k != null)
                        foreach (string name in k.GetValueNames())
                        {
                            int i = name.IndexOf("\\" + Launcher, StringComparison.OrdinalIgnoreCase);
                            if (i > 0) dirs.Add(name.Substring(0, i));
                        }
            }
            catch (Exception e) when (GameLocator.IsFileError(e)) { }
            return dirs;
        }

        static void Search(string root, int depth, Stopwatch clock, TimeSpan limit, HashSet<string> hits)
        {
            var queue = new Queue<KeyValuePair<string, int>>();
            queue.Enqueue(new KeyValuePair<string, int>(root, 0));
            while (queue.Count > 0 && clock.Elapsed < limit)
            {
                var cur = queue.Dequeue();
                try
                {
                    if (File.Exists(Path.Combine(cur.Key, Launcher))) { hits.Add(cur.Key); continue; }
                    if (cur.Value >= depth) continue;
                    foreach (var d in new DirectoryInfo(cur.Key).GetDirectories())
                        if ((d.Attributes & FileAttributes.ReparsePoint) == 0 && !SkipNames.Contains(d.Name, StringComparer.OrdinalIgnoreCase))
                            queue.Enqueue(new KeyValuePair<string, int>(d.FullName, cur.Value + 1));
                }
                catch (Exception e) when (GameLocator.IsFileError(e)) { }
            }
        }
    }
}
