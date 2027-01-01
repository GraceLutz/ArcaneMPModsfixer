using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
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

        /// <summary>Ide tölti le az ArcaneMP a modokat. Ha nem hozható létre, a CurseForge FileSystemError hibát ad.</summary>
        public string ModCache { get { return Path.Combine(DocumentsGame, "Mods", ModStager.CurseForgeGameId); } }

        public string[] MustBeWritable { get { return new[] { ModCache, BackupRoot }; } }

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
                && (Directory.Exists(Path.Combine(phoenix, "Binaries")) || File.Exists(Path.Combine(dir, GameExe)));
        }

        const string GameExe = "HogwartsLegacy.exe";

        /// <summary>A megadott fájlból vagy mappából felfelé haladva megkeresi a játék főmappáját.</summary>
        static string RootAbove(string path)
        {
            try
            {
                for (var d = new DirectoryInfo(path); d != null; d = d.Parent) if (IsGameRoot(d.FullName)) return d.FullName;
            }
            catch (Exception e) when (IsFileError(e)) { }
            return null;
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

        /// <summary>
        /// Minden ismert telepítés. Az első az, amelyiket az ArcaneMP a naplója vagy a beállításai szerint használ,
        /// utána a Steam, az Epic és az Xbox telepítései, végül a Windows által nyilvántartott útvonalak.
        /// </summary>
        public static List<GameInstall> FindAll(string arcaneDir)
        {
            List<GameInstall> stores = Steam().Concat(Epic()).Concat(Xbox()).Where(g => IsGameRoot(g.Root)).ToList();
            var found = new List<GameInstall>();
            Action<string> add = root =>
            {
                if (root != null && !found.Any(f => SamePath(f.Root, root)))
                    found.Add(stores.FirstOrDefault(g => SamePath(g.Root, root)) ?? new GameInstall { Root = root, Source = GuessSource(root), LaunchUri = LaunchUriFor(root) });
            };
            foreach (string path in ArcaneLocator.GamePathsMentioned(arcaneDir)) add(RootAbove(path));
            foreach (GameInstall g in stores) add(g.Root);
            foreach (string path in UninstallLocations().Concat(WindowsTraces.ExePaths(GameExe))) add(RootAbove(path));
            return found;
        }

        /// <summary>Melyik áruházból való a játék, vagy null, ha a mappából nem derül ki.</summary>
        public static string Store(GameInstall game)
        {
            string root = game.Root + "\\";
            if (root.IndexOf(@"\steamapps\", StringComparison.OrdinalIgnoreCase) >= 0) return "Steam";
            if (root.IndexOf(@"\XboxGames\", StringComparison.OrdinalIgnoreCase) >= 0) return "Xbox";
            return game.Source == "Epic" || root.IndexOf(@"\Epic Games\", StringComparison.OrdinalIgnoreCase) >= 0 || Directory.Exists(Path.Combine(game.Root, ".egstore")) ? "Epic" : null;
        }

        static readonly string[] Injectors = { "dxgi.dll", "d3d11.dll", "d3d12.dll", "dinput8.dll", "dsound.dll", "dwmapi.dll", "version.dll", "winhttp.dll", "winmm.dll", "xinput1_3.dll", "xinput1_4.dll", "xinput9_1_0.dll", "UE4SS.dll", @"ue4ss\UE4SS.dll" };

        /// <summary>Más programok fájljai a játék exe-je mellett. Az áruház fájlellenőrzése ezeket nem távolítja el.</summary>
        public static List<string> ForeignFiles(GameInstall game)
        {
            string dir = ExeDir(game);
            return Injectors.Select(f => Path.Combine(dir, f.Replace('\\', Path.DirectorySeparatorChar))).Where(File.Exists).ToList();
        }

        static string ExeDir(GameInstall game) { return Path.Combine(game.Phoenix, "Binaries", "Win64"); }

        public static string ForeignDir(GameInstall game) { return Path.Combine(game.Phoenix, "ModFixer-SetAside"); }

        /// <summary>Áthelyezi ezeket a fájlokat az exe mappájából. Semmit nem töröl. Azt a mappát adja vissza, ahová kerültek.</summary>
        public static string SetAsideForeign(GameInstall game)
        {
            string dir = Path.Combine(ForeignDir(game), DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss"));
            foreach (string file in ForeignFiles(game))
            {
                string target = Path.Combine(dir, file.Substring(ExeDir(game).Length + 1));
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                File.Move(file, target);
            }
            return dir;
        }

        static string GuessSource(string root)
        {
            if (root.IndexOf(@"\steamapps\", StringComparison.OrdinalIgnoreCase) >= 0) return "Steam";
            return Directory.Exists(Path.Combine(root, ".egstore")) ? "Epic" : "talált mappa";
        }

        /// <summary>Végignézi az összes meghajtót, amíg meg nem találja a játékot vagy le nem telik az idő.</summary>
        public static GameInstall ScanDrives(TimeSpan limit)
        {
            string hit = null;
            var clock = Stopwatch.StartNew();
            System.Threading.Tasks.Parallel.ForEach(Drives(DriveType.Fixed, DriveType.Removable), drive =>
            {
                var queue = new Queue<KeyValuePair<string, int>>();
                queue.Enqueue(new KeyValuePair<string, int>(drive, 0));
                while (queue.Count > 0 && hit == null && clock.Elapsed < limit)
                {
                    var cur = queue.Dequeue();
                    try
                    {
                        if (IsGameRoot(cur.Key)) { hit = cur.Key; return; }
                        if (cur.Value >= 7) continue;
                        foreach (var d in new DirectoryInfo(cur.Key).GetDirectories())
                            if ((d.Attributes & FileAttributes.ReparsePoint) == 0 && !SkipNames.Contains(d.Name, StringComparer.OrdinalIgnoreCase))
                                queue.Enqueue(new KeyValuePair<string, int>(d.FullName, cur.Value + 1));
                    }
                    catch (Exception e) when (IsFileError(e)) { }
                }
            });
            return hit == null ? null : new GameInstall { Root = hit, Source = GuessSource(hit), LaunchUri = LaunchUriFor(hit) };
        }

        static string LaunchUriFor(string root) { return GuessSource(root) == "Steam" ? SteamUri : null; }

        static readonly string[] SkipNames = { "Windows", "$Recycle.Bin", "System Volume Information", "WindowsApps", "node_modules", ".git", "ProgramData", "AppData", "Recovery", "HogwartsLegacy_Mentes" };

        const string SteamUri = "steam://rungameid/" + SteamAppId;
        public const string SteamVerifyUri = "steam://validate/" + SteamAppId, EpicLibraryUri = "com.epicgames.launcher://store/library";

        /// <summary>A Windows „Telepített alkalmazások” listájában szereplő útvonal.</summary>
        static IEnumerable<string> UninstallLocations()
        {
            var result = new List<string>();
            foreach (RegistryHive hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
                foreach (RegistryView view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                    try
                    {
                        using (var root = RegistryKey.OpenBaseKey(hive, view))
                        using (var list = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"))
                            if (list != null)
                                foreach (string name in list.GetSubKeyNames())
                                    using (var app = list.OpenSubKey(name))
                                    {
                                        string title = app == null ? null : app.GetValue("DisplayName") as string;
                                        string dir = app == null ? null : app.GetValue("InstallLocation") as string;
                                        if (!string.IsNullOrEmpty(dir) && title != null && title.IndexOf("Hogwarts", StringComparison.OrdinalIgnoreCase) >= 0) result.Add(dir.Trim('"'));
                                    }
                    }
                    catch (Exception e) when (IsFileError(e)) { }
            return result;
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
                ParentDir(Reg(Registry.CurrentUser, @"Software\Valve\Steam", "SteamExe")),
                @"C:\Program Files (x86)\Steam"
            };
            foreach (string steam in steamDirs.Where(s => !string.IsNullOrEmpty(s)).Select(s => s.Replace('/', '\\')).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var libraries = new List<string> { steam };
                foreach (string sub in new[] { "steamapps", "config" })
                    libraries.AddRange(ParseLibraryFolders(ReadOrEmpty(Path.Combine(steam, sub, "libraryfolders.vdf"))));
                foreach (string lib in libraries.Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    string acf = ReadOrEmpty(Path.Combine(lib, "steamapps", "appmanifest_" + SteamAppId + ".acf"));
                    Match m = Regex.Match(acf, "\"installdir\"\\s+\"([^\"]+)\"");
                    yield return new GameInstall
                    {
                        Root = Path.Combine(lib, "steamapps", "common", m.Success ? m.Groups[1].Value : UserFolders.GameFolderName),
                        Source = "Steam",
                        LaunchUri = SteamUri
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

        /// <summary>
        /// Az Epic minden telepített játékát felsorolja két helyen: a Manifests mappa .item fájljaiban és a LauncherInstalled.dat fájlban.
        /// A nevet nem nézzük, mert a hívó úgyis ellenőrzi, hogy a mappa tényleg a Hogwarts Legacy-e.
        /// </summary>
        static IEnumerable<GameInstall> Epic()
        {
            string common = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
            var manifestDirs = new List<string>
            {
                Path.Combine(common, @"Epic\EpicGamesLauncher\Data\Manifests"),
                Reg(Registry.CurrentUser, @"Software\Epic Games\EOS", "ModSdkMetadataDir")
            };
            foreach (string view in new[] { @"SOFTWARE\WOW6432Node\Epic Games\EpicGamesLauncher", @"SOFTWARE\Epic Games\EpicGamesLauncher" })
            {
                string data = Reg(Registry.LocalMachine, view, "AppDataPath");
                if (!string.IsNullOrEmpty(data)) manifestDirs.Add(Path.Combine(data, "Manifests"));
            }

            var blocks = new List<string>();
            foreach (string dir in manifestDirs.Where(d => !string.IsNullOrEmpty(d)).Select(d => d.Replace('/', '\\').TrimEnd('\\')).Distinct(StringComparer.OrdinalIgnoreCase))
                try { if (Directory.Exists(dir)) blocks.AddRange(Directory.GetFiles(dir, "*.item").Select(ReadOrEmpty)); }
                catch (Exception e) when (IsFileError(e)) { }
            string installed = ReadOrEmpty(Path.Combine(common, @"Epic\UnrealEngineLauncher\LauncherInstalled.dat"));
            blocks.AddRange(Regex.Matches(installed, @"\{[^{}]*\}").Cast<Match>().Select(m => m.Value));

            foreach (string json in blocks)
            {
                string root = JsonString(json, "InstallLocation");
                if (string.IsNullOrEmpty(root)) continue;
                string ns = JsonString(json, "CatalogNamespace") ?? JsonString(json, "NamespaceId");
                string id = JsonString(json, "CatalogItemId") ?? JsonString(json, "ItemId");
                string app = JsonString(json, "AppName");
                yield return new GameInstall
                {
                    Root = root.Replace('/', '\\').TrimEnd('\\'),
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

        internal static List<string> FixedDrives() { return Drives(DriveType.Fixed); }

        static List<string> Drives(params DriveType[] types)
        {
            return DriveInfo.GetDrives().Where(d => types.Contains(d.DriveType) && d.IsReady).Select(d => d.RootDirectory.FullName).ToList();
        }

        static string Reg(RegistryKey hive, string path, string name)
        {
            try { using (var k = hive.OpenSubKey(path)) return k == null ? null : k.GetValue(name) as string; }
            catch (Exception e) when (IsFileError(e)) { return null; }
        }

        static string ParentDir(string file) { return string.IsNullOrEmpty(file) ? null : Path.GetDirectoryName(file.Replace('/', '\\')); }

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

        /// <summary>Az indító azon beállításfájljai, amelyek nem érvényes JSON-ok. Ilyenkor az ArcaneMP nem indul el, de ha nincs ilyen fájl, újat készít.</summary>
        public static List<string> BrokenConfigs(string dir)
        {
            if (dir == null || !Directory.Exists(dir)) return new List<string>();
            return Directory.GetFiles(dir, "*launcher.json").Where(f => f.EndsWith("launcher.json", StringComparison.OrdinalIgnoreCase) && !IsJsonObject(f)).ToList();
        }

        /// <summary>Átnevezi a sérült beállításfájlokat. A nevüket adja vissza.</summary>
        public static List<string> SetAsideBrokenConfigs(string dir)
        {
            List<string> broken = BrokenConfigs(dir);
            foreach (string file in broken) File.Move(file, file + ".hibas-" + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss"));
            return broken.Select(Path.GetFileName).ToList();
        }

        /// <summary>Igaz, ha az indító elrontja ezt az útvonalat: minden betűt egy bájtra vág, így az „ő”-ből „Q” lesz. Ilyenkor nem tudja létrehozni a naplóját, és „Failed to load JSON launcher config” hibával leáll.</summary>
        public static bool GarbledPath(string dir, System.Text.Encoding ansi)
        {
            return dir != null && ansi.GetString(dir.Select(c => (byte)c).ToArray()) != dir;
        }

        public static string NewHome(IEnumerable<string> parents)
        {
            return parents.SelectMany(p => new[] { "ArcaneMP", "ArcaneMP-2", "ArcaneMP-3" }.Select(n => Path.Combine(p, n))).FirstOrDefault(d => !Directory.Exists(d) && !File.Exists(d));
        }

        /// <summary>Áthelyezi a kliens mappáját egy rövid, ékezet nélküli helyre. Az új mappát adja vissza.</summary>
        public static string MoveClient(string dir, string target)
        {
            FileOps.MoveFolder(dir, target);
            return target;
        }

        public static void DesktopIcon(string dir)
        {
            var link = (IShellLink)new ShellLink();
            link.SetPath(Path.Combine(dir, Launcher));
            link.SetWorkingDirectory(dir);
            ((IPersistFile)link).Save(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "ArcaneMP.lnk"), true);
        }

        static bool IsJsonObject(string file)
        {
            string text;
            try { text = new System.Text.UTF8Encoding(false, true).GetString(File.ReadAllBytes(file)).TrimStart('\uFEFF'); }
            catch (ArgumentException) { return false; }
            if (Regex.IsMatch(text, @"[\x00-\x08\x0B\x0C\x0E-\x1F]")) return false;

            // A szövegekből 1, a többi értékből 2, az objektumokból 3 lesz; a tömbök és objektumok belülről kifelé olvadnak össze.
            text = Regex.Replace(text, @"""(?:[^""\\\x00-\x1F]|\\(?:[""\\/bfnrt]|u[0-9a-fA-F]{4}))*""", "\u0001");
            text = Regex.Replace(text, @"(?<![\w.+-])(?:-?(?:0|[1-9][0-9]*)(?:\.[0-9]+)?(?:[eE][+-]?[0-9]+)?|true|false|null)(?![\w.+-])", "\u0002");
            text = Regex.Replace(text, @"\s+", "");
            for (string before = null; before != text;)
            {
                before = text;
                text = Regex.Replace(text, "\\{(?:\u0001:[\u0001-\u0003](?:,\u0001:[\u0001-\u0003])*)?\\}|\\[(?:[\u0001-\u0003](?:,[\u0001-\u0003])*)?\\]", m => m.Value[0] == '{' ? "\u0003" : "\u0002");
            }
            return text == "\u0003";
        }

        /// <summary>Ha több példány van, a legfrissebb naplójút adja vissza.</summary>
        public static string Find(UserFolders user, TimeSpan limit)
        {
            var hits = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string exe in WindowsTraces.ExePaths(Launcher))
            {
                string dir = Path.GetDirectoryName(exe);
                if (IsClientDir(dir)) hits.Add(dir);
            }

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

        static readonly Regex GamePath = new Regex(@"[A-Za-z]:[\\/][^""'<>|*?\r\n]*?(?:[\\/]Phoenix(?=[\\/""'\s]|$)|HogwartsLegacy\.exe|[\\/]Hogwarts ?Legacy(?=[\\/""']|$))", RegexOptions.IgnoreCase);

        /// <summary>
        /// Az ArcaneMP naplójában és beállításaiban szereplő játékútvonalak, a legutóbb említett elöl.
        /// Ez mutatja meg, hogy több telepítés közül melyiket használja.
        /// </summary>
        public static List<string> GamePathsMentioned(string clientDir)
        {
            var paths = new List<string>();
            if (clientDir == null) return paths;
            string[] types = { ".json", ".ini", ".cfg", ".toml", ".xml", ".txt", ".log" };
            var files = new List<FileInfo>();
            foreach (string dir in new[] { clientDir, Path.Combine(clientDir, "config"), Path.Combine(clientDir, "data"), Path.Combine(clientDir, "logs") })
                try { if (Directory.Exists(dir)) files.AddRange(new DirectoryInfo(dir).GetFiles().Where(f => types.Contains(f.Extension.ToLowerInvariant()) && f.Length < 20 << 20)); }
                catch (Exception e) when (GameLocator.IsFileError(e)) { }

            foreach (FileInfo file in files.OrderBy(f => f.LastWriteTimeUtc))
                try
                {
                    foreach (string line in ModReader.ReadShared(file.FullName))
                    {
                        if (line.IndexOf("Phoenix", StringComparison.OrdinalIgnoreCase) < 0 && line.IndexOf("Hogwarts", StringComparison.OrdinalIgnoreCase) < 0) continue;
                        foreach (Match m in GamePath.Matches(line.Replace(@"\\", @"\")))
                        {
                            string path = m.Value.Replace('/', '\\');
                            paths.Remove(path);
                            paths.Add(path);
                        }
                    }
                }
                catch (Exception e) when (GameLocator.IsFileError(e)) { }
            paths.Reverse();
            return paths;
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

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
    class ShellLink { }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
    interface IShellLink
    {
        void GetPath(IntPtr file, int max, IntPtr data, uint flags);
        void GetIDList(out IntPtr list);
        void SetIDList(IntPtr list);
        void GetDescription(IntPtr name, int max);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);
        void GetWorkingDirectory(IntPtr dir, int max);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dir);
        void GetArguments(IntPtr args, int max);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
        void GetHotkey(out short key);
        void SetHotkey(short key);
        void GetShowCmd(out int show);
        void SetShowCmd(int show);
        void GetIconLocation(IntPtr path, int max, out int icon);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int icon);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, uint reserved);
        void Resolve(IntPtr window, uint flags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
    }

    /// <summary>A Windows több helyen megjegyzi a korábban elindított programok útvonalát; ezekből keres vissza egy exe-t.</summary>
    static class WindowsTraces
    {
        public static List<string> ExePaths(string exe)
        {
            var found = new List<string>();
            ValueNames(@"Software\Classes\Local Settings\Software\Microsoft\Windows\Shell\MuiCache", exe, found);
            ValueNames(@"Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Compatibility Assistant\Store", exe, found);
            try
            {
                using (var games = Registry.CurrentUser.OpenSubKey(@"System\GameConfigStore\Children"))
                    if (games != null)
                        foreach (string name in games.GetSubKeyNames())
                            using (var game = games.OpenSubKey(name))
                                if (game != null) Add(game.GetValue("MatchedExeFullPath") as string, exe, found);
            }
            catch (Exception e) when (GameLocator.IsFileError(e)) { }
            return found;
        }

        static void ValueNames(string key, string exe, List<string> found)
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(key))
                    if (k != null) foreach (string name in k.GetValueNames()) Add(name, exe, found);
            }
            catch (Exception e) when (GameLocator.IsFileError(e)) { }
        }

        static void Add(string text, string exe, List<string> found)
        {
            int i = text == null ? -1 : text.IndexOf("\\" + exe, StringComparison.OrdinalIgnoreCase);
            if (i > 0) found.Add(text.Substring(0, i + 1 + exe.Length));
        }
    }
}
