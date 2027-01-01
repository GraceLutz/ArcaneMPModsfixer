using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace ModHibajavito
{
    public sealed class LogResult
    {
        public string File;
        public string ErrorCode;                                  // pl. Error_ModStageFailed (3)
        public List<string> Problems = new List<string>();        // hibás / figyelmeztető modsorok
        public List<string> Info = new List<string>();            // egyéb modsorok
        public List<string> ModIds = new List<string>();          // CurseForge projektazonosítók a naplóból
        public List<MissingMod> Missing = new List<MissingMod>(); // letöltött, de a Phoenix/Mods mappából hiányzó modok
        public List<string> Blocked = new List<string>();         // modmappák, amelyeket az ArcaneMP nem tudott lecserélni
        public List<string> CacheRoots = new List<string>();      // a gyorsítótár útvonala, ha a napló kiírja
        public bool DiskFull;                                     // igaz, ha a legutóbbi próbálkozásnál elfogyott a hely
        public string LibraryError;                               // ki van töltve, ha a legutóbbi próbálkozásnál nem töltődött be a modkönyvtár, pl. CF Error 3 (FailedToInitialize)
        public string NetworkError;                               // ki van töltve, ha a legutóbbi próbálkozásnál nem volt elérhető a CurseForge
        public string AccessError;                                // ki van töltve, ha a legutóbbi próbálkozásnál a CurseForge nem tudta használni a letöltések mappáját
        public List<SpaceNeed> NoSpace = new List<SpaceNeed>();   // letöltések, amelyek nem fértek el
    }

    public sealed class SpaceNeed { public string Name, Dir, Id; public long Bytes; public decimal FileId; }

    /// <summary>Kiolvassa a modhibát az ArcaneMP naplójából és felsorolja a telepített modokat. Semmit nem módosít.</summary>
    public static class ModReader
    {
        static readonly Regex ModLine = new Regex(@"ModSync|ModLiveMount|ApplyModConfig|Error_Mod|CurseForge|required mod|blessed mod|staging|disk space|Phoenix[\\/]+Mods", RegexOptions.IgnoreCase);
        static readonly Regex ProblemLine = new Regex(@"\[(error|critical|warning|warn)\]|fail|couldn't|could not|cannot|can't|Error_|denied|timed out", RegexOptions.IgnoreCase);
        static readonly Regex Code = new Regex(@"returned\s+(Error_\w+(?:\s*\(\d+\))?)|(Error_Mod\w+(?:\s*\(\d+\))?)");
        // 5-8 jegyű szám, ami nem útvonal, tizedes, méret vagy időtartam része.
        static readonly Regex ModId = new Regex(@"(?<![\w.\\/:-])(\d{5,8})(?![\w\\/:-]|\.\d|\s*(?:bytes?|[KMG]i?B|B|ms|s|sec)\b)", RegexOptions.IgnoreCase);

        // Casual Professor Attire (1341446): Phoenix/Mods/CasualProfessorAttire is missing for installed file 6986408: ...
        static readonly Regex MissingLine = new Regex(@"(?<name>\S.*?)\s*\((?<id>\d+)\):\s*Phoenix[\\/]Mods[\\/](?<folder>[^\\/:;]+?) is (?:(?!installed file).)*installed file (?<file>\d+)", RegexOptions.IgnoreCase);
        // Couldn't copy Casual Professor Attire into C:\...\Phoenix\Mods\CasualProfessorAttire: ... is open in ArcaneMP Launcher.
        static readonly Regex BlockedCopy = new Regex(@"couldn't copy [^;]*?[\\/]Phoenix[\\/]+Mods[\\/]+(?<folder>[^\\/:;]+):", RegexOptions.IgnoreCase);
        // Not enough disk space for Female Face 1 Edit: needs 305 MB, 237 MB free in C:/Users/.../Mods/87986
        static readonly Regex NoRoom = new Regex(@"not enough disk space for (?<name>.+?): needs (?<size>\d+(?:[.,]\d+)?) (?<unit>[KMGT])i?B.*? free in (?<dir>[A-Za-z]:[\\/][^;""<>|*?]*)", RegexOptions.IgnoreCase);
        // Female Face 1 Edit (1229345): failed, latest file 6352540, installed none, not enough disk space, ...
        static readonly Regex NoRoomId = new Regex(@"\((?<id>\d+)\): failed, latest file (?<file>\d+),[^;]*?not enough disk space", RegexOptions.IgnoreCase);
        static readonly Regex Prefix = new Regex(@"^(\s*\[[^\]]*\])+\s*");
        static readonly Regex CacheRoot = new Regex(@"[A-Za-z]:[\\/][^'""<>|*?\r\n]*?[\\/]87986(?=[\\/'""\s]|$)");

        public static LogResult ReadLogs(string arcaneDir)
        {
            if (arcaneDir == null) return null;
            string main = ArcaneLocator.LogPath(arcaneDir);
            LogResult first = null;
            // Az aktuális napló 10 MB-nál új fájlba fordul, ilyenkor a hiba az előzőben lehet.
            foreach (string f in new[] { main, Path.Combine(Path.GetDirectoryName(main), "ArcaneMP.1.log") })
            {
                if (!File.Exists(f)) continue;
                LogResult r = Parse(ReadShared(f));
                r.File = f;
                if (r.Problems.Count > 0) return r;
                first = first ?? r;
            }
            return first;
        }

        public static LogResult Parse(IEnumerable<string> lines)
        {
            var r = new LogResult();
            // Egy napló akár 10 MB is lehet, ezért a drága kifejezések csak a szóba jöhető sorokon futnak.
            var problems = new LatestLines(); var info = new LatestLines(); var ids = new LatestLines();
            var missingById = new Dictionary<string, MissingMod>();
            foreach (string raw in lines)
            {
                string line = raw.Trim();
                if (line.Contains(ModStager.CurseForgeGameId))
                {
                    Match cache = CacheRoot.Match(line);
                    if (cache.Success && !r.CacheRoots.Contains(cache.Value)) r.CacheRoots.Add(cache.Value);
                }
                if (!ModLine.IsMatch(line)) continue;

                if (line.IndexOf("copy", StringComparison.OrdinalIgnoreCase) >= 0)
                    foreach (Match m in BlockedCopy.Matches(line))
                        if (!r.Blocked.Contains(m.Groups["folder"].Value)) r.Blocked.Add(m.Groups["folder"].Value);

                List<Match> missing = line.IndexOf("installed file", StringComparison.OrdinalIgnoreCase) < 0 ? new List<Match>() : MissingLine.Matches(Prefix.Replace(line, "")).Cast<Match>().ToList();
                foreach (Match m in missing)
                {
                    missingById[m.Groups["id"].Value] = new MissingMod { Name = Regex.Replace(m.Groups["name"].Value, @"^.*(?:;|mod\(s\):?)\s*", ""), Id = m.Groups["id"].Value, Folder = m.Groups["folder"].Value, FileId = m.Groups["file"].Value };
                }
                if (missing.Count > 0 && !Code.IsMatch(line)) continue; // ezeket külön, összesítve írjuk ki
                bool problem = ProblemLine.IsMatch(line) || line.IndexOf("not enough disk space", StringComparison.OrdinalIgnoreCase) >= 0;
                (problem ? problems : info).Add(ModNumbers.Replace(Stamp.Replace(line, ""), "#"), line);

                Match code = Code.Match(line);
                if (code.Success) r.ErrorCode = code.Groups[1].Success ? code.Groups[1].Value : code.Groups[2].Value;
                ReadAttempt(line, r);
                foreach (Match id in ModId.Matches(line)) ids.Add(id.Groups[1].Value, id.Groups[1].Value);
            }
            r.Problems = problems.Last(MaxLines);
            r.Info = info.Last(5);
            r.ModIds = ids.Last(200);
            r.Missing = missingById.Values.ToList();
            return r;
        }

        static void ReadAttempt(string line, LogResult r)
        {
            bool full = Regex.IsMatch(line, @"disk space|not enough space|no space", RegexOptions.IgnoreCase);
            if (!full && Regex.IsMatch(line, @"mod-sync begin|ApplyModConfig returned", RegexOptions.IgnoreCase)) { r.DiskFull = false; r.NoSpace.Clear(); r.LibraryError = null; r.NetworkError = null; r.AccessError = null; } // új próbálkozás kezdődik, vagy ez már túljutott a letöltésen
            if (Regex.IsMatch(line, @"FailedToInitialize|mod library|GetInstalledMods", RegexOptions.IgnoreCase))
            {
                Match code = Regex.Match(line, @"CF Error \d+ \(\w+\)");
                r.LibraryError = code.Success ? code.Value : r.LibraryError ?? "GetInstalledMods";
            }
            if (Regex.IsMatch(line, @"server ?unreachable|did not answer|no download progress", RegexOptions.IgnoreCase))
            {
                Match code = Regex.Match(line, @"CF Error \d+ \(\w+\)");
                r.NetworkError = code.Success ? code.Value + ", serverUnreachable" : r.NetworkError ?? "serverUnreachable";
            }
            if (Regex.IsMatch(line, @"free-space check failed|\(FileSystemError\)", RegexOptions.IgnoreCase)) r.AccessError = "CF Error 2 (FileSystemError)";
            if (!full) return;
            r.DiskFull = true;
            foreach (Match m in NoRoom.Matches(line))
            {
                string name = m.Groups["name"].Value;
                double size = double.Parse(m.Groups["size"].Value.Replace(',', '.'), CultureInfo.InvariantCulture);
                r.NoSpace.RemoveAll(n => n.Name == name);
                r.NoSpace.Add(new SpaceNeed { Name = name, Dir = m.Groups["dir"].Value.Trim(), Bytes = (long)(size * Math.Pow(1024, "KMGT".IndexOf(char.ToUpperInvariant(m.Groups["unit"].Value[0])) + 1)) });
            }
            foreach (Match m in NoRoomId.Matches(line))
            {
                SpaceNeed need = r.NoSpace.LastOrDefault(n => n.Id == null && line.Substring(0, m.Index).TrimEnd().EndsWith(n.Name, StringComparison.Ordinal));
                if (need != null) { need.Id = m.Groups["id"].Value; need.FileId = decimal.Parse(m.Groups["file"].Value); }
            }
        }

        static readonly Regex ModNumbers = new Regex(@"(?:(?:Mod )?#\d+[,\s]*)+"); // a száz modra megismételt sor egynek számít
        static readonly Regex Stamp = new Regex(@"^(\[[\d:., \-T]+\]\s*)+");

        /// <summary>Ismétlődő sorból csak a legutolsót tartja meg (az időbélyeg nem számít), az előfordulás sorrendjében.</summary>
        sealed class LatestLines
        {
            readonly Dictionary<string, KeyValuePair<int, string>> items = new Dictionary<string, KeyValuePair<int, string>>();
            int count;

            public void Add(string key, string line) { items[key] = new KeyValuePair<int, string>(count++, line); }

            public List<string> Last(int max) { return items.Values.OrderByDescending(v => v.Key).Take(max).OrderBy(v => v.Key).Select(v => v.Value).ToList(); }
        }

        internal static IEnumerable<string> ReadShared(string file)
        {
            using (var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var sr = new StreamReader(fs, Encoding.UTF8))
                for (string l; (l = sr.ReadLine()) != null;) yield return l;
        }

        /// <summary>A Mods mappában lévő modok neve, verziója és mérete.</summary>
        public static List<string> ListMods(string modsDir)
        {
            var result = new List<string>();
            if (!Directory.Exists(modsDir)) return result;
            foreach (string dir in Directory.GetDirectories(modsDir).OrderBy(d => d))
            {
                string name = Path.GetFileName(dir);
                try
                {
                    if (name == ModStager.CurseForgeGameId)
                    {
                        result.Add(name + "  –  a letöltött modok gyorsítótára: " + Directory.GetDirectories(dir).Length + " mod  (" + FileOps.HumanSize(FileOps.Measure(dir).Bytes) + ")");
                        continue;
                    }
                    string plugin = Directory.GetFiles(dir, "*.uplugin", SearchOption.AllDirectories).FirstOrDefault();
                    string size = FileOps.HumanSize(FileOps.Measure(dir).Bytes);
                    if (plugin == null) { result.Add(name + "  (" + size + ", nincs benne .uplugin fájl, lehet, hogy hiányos)"); continue; }
                    string json = File.ReadAllText(plugin);
                    string friendly = Field(json, "FriendlyName") ?? Path.GetFileNameWithoutExtension(plugin);
                    string version = Field(json, "VersionName");
                    result.Add(name + "  –  " + friendly + (string.IsNullOrEmpty(version) ? "" : " " + version) + "  (" + size + ")");
                }
                catch (Exception e) when (GameLocator.IsFileError(e)) { result.Add(name + "  (nem olvasható: " + e.Message + ")"); }
            }
            return result;
        }

        static string Field(string json, string key)
        {
            Match m = Regex.Match(json, "\"" + key + "\"\\s*:\\s*\"([^\"]*)\"");
            return m.Success && m.Groups[1].Value.Length > 0 ? m.Groups[1].Value : null;
        }

        /// <summary>A teljes, beküldhető jelentés. A felhasználónév nem kerül bele.</summary>
        public static string BuildReport(UserFolders user, GameInstall game, string arcaneDir)
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== MODHIBA KIOLVASÁSA (" + DateTime.Now.ToString("yyyy.MM.dd. HH:mm") + ") ===");
            sb.AppendLine("Programváltozat: " + Updater.Current);

            List<string> blocked = FolderProtection.Blocked(game, arcaneDir);
            LogResult log = null;
            string logError = null;
            try { log = ReadLogs(arcaneDir); }
            catch (Exception e) when (GameLocator.IsFileError(e)) { logError = e.Message; }

            if (ArcaneLocator.GarbledPath(arcaneDir, Encoding.Default)) sb.AppendLine("FIGYELEM: az ArcaneMP nem indul el ebből a mappából, mert az útvonalában olyan betű van (például ő vagy ű), amit nem tud kezelni: " + arcaneDir + ". Az automatikus javítás átteszi ide: C:\\ArcaneMP.");
            List<string> denied = user.MustBeWritable.Select(FileOps.Unwritable).Where(x => x != null).Distinct().ToList();
            if (denied.Count > 0) sb.AppendLine("FIGYELEM: a Windows vagy egy vírusirtó nem engedi, hogy ez a program ide írjon: " + string.Join(", ", denied) + ". Az automatikus javítás megpróbálja rendbe tenni.");
            List<string> broken = new List<string>();
            try { broken = ArcaneLocator.BrokenConfigs(arcaneDir); }
            catch (Exception e) when (GameLocator.IsFileError(e)) { }
            if (broken.Count > 0) sb.AppendLine("FIGYELEM: megsérült az ArcaneMP beállításfájlja, ezért nem indul el: " + string.Join(", ", broken.Select(Path.GetFileName)) + ". Az automatikus javítás rendbe teszi.");

            if (logError != null) sb.AppendLine("A napló nem olvasható: " + logError);
            else if (arcaneDir == null) sb.AppendLine("Az ArcaneMP mappája nincs meg, ezért a napló nem olvasható. Add meg fent a Tallózás gombbal azt a mappát, ahol az ArcaneMPLauncher.exe van.");
            else if (log == null) sb.AppendLine("Nincs naplófájl itt: " + ArcaneLocator.LogPath(arcaneDir));
            else
            {
                sb.AppendLine("Napló: " + log.File);
                sb.AppendLine("Utolsó hibakód: " + (log.DiskFull ? "nincs elég szabad hely" : log.LibraryError ?? log.AccessError ?? log.NetworkError ?? log.ErrorCode ?? "nincs a naplóban"));
                string hint = Explain(log, blocked.Count > 0);
                if (hint != null) sb.AppendLine("Jelentése: " + hint);
                sb.AppendLine();
                if (log.Missing.Count > 0) AppendMissing(sb, log, user, game);
                else sb.AppendLine("Modazonosítók a naplóban (CurseForge): " + (log.ModIds.Count == 0 ? "nem található" : string.Join(", ", log.ModIds.Take(MaxLines)) + (log.ModIds.Count > MaxLines ? " és még " + (log.ModIds.Count - MaxLines) + " db" : "")));
                Section(sb, "Hibás modsorok a naplóból", log.Problems, "nincs modhiba a naplóban");
                if (log.Info.Count > 0) Section(sb, "További modsorok", log.Info, "");
            }

            if (game != null)
            {
                Section(sb, "Modok itt: " + game.Mods, ListMods(game.Mods), Directory.Exists(game.Mods) ? "a mappa üres" : "a mappa nem létezik");
                int off = ModSwitch.Off(game).Count;
                if (off > 0) sb.AppendLine("Kikapcsolt modok: " + off + " (" + ModSwitch.OffDir(game) + ")");
                List<string> foreign = GameLocator.ForeignFiles(game);
                if (foreign.Count > 0) sb.AppendLine("Más programok fájljai a játék exe-je mellett (emiatt lehet, hogy nem indul az ArcaneMP): " + string.Join(", ", foreign.Select(Path.GetFileName)));
                string parked = Path.Combine(game.Phoenix, "ArcaneMP-ParkedMods");
                if (Directory.Exists(parked)) sb.AppendLine("Az ArcaneMP által félretett modok: " + Directory.GetDirectories(parked).Length + " (" + parked + ")");
                foreach (string stray in GameLocator.StrayModsFolders(game))
                    Section(sb, "ROSSZ HELYEN lévő modok (a javítás átteszi a játék mellé): " + stray, ListMods(stray), "");
                sb.AppendLine();
                AppendSpace(sb, "játék", game.Root);
                List<string> old = OldMods.Find(log, user, game);
                if (old.Count > 0) sb.AppendLine("Régi modpéldányok, amelyeket az automatikus javítás törölhet: " + old.Count + " (" + FileOps.HumanSize(old.Sum(o => FileOps.Measure(o).Bytes)) + ")");
            }
            string docMods = Path.Combine(user.DocumentsGame, "Mods");
            if (Directory.Exists(docMods)) Section(sb, "Modok itt: " + docMods, ListMods(docMods), "a mappa üres");
            AppendSpace(sb, "Dokumentumok", user.Documents);

            if (FolderProtection.OnOneDrive(user)) sb.AppendLine("A Dokumentumok mappa a OneDrive-ban van. Fut a OneDrive: " + (FolderProtection.OneDriveRunning() ? "igen" : "NEM"));

            if (blocked.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("FIGYELEM: a Windows „Mappákhoz való hozzáférés szabályozása” (zsarolóprogram-védelem) BE van kapcsolva.");
                sb.AppendLine("Az automatikus javítás felveheti ezeket az engedélyezett programok közé: " + string.Join(", ", blocked.Select(Path.GetFileName).Distinct()));
            }
            else if (FolderProtection.On()) sb.AppendLine("A Windows zsarolóprogram-védelme be van kapcsolva, az ArcaneMP engedélyezve van benne.");
            return Anonymize(sb.ToString(), user);
        }

        static void AppendMissing(StringBuilder sb, LogResult log, UserFolders user, GameInstall game)
        {
            const int shown = 8;
            sb.AppendLine("A napló szerint hiányzó vagy hiányos modok: " + log.Missing.Count);
            foreach (MissingMod m in log.Missing.Take(shown)) sb.AppendLine("  " + m.Name + " (" + m.Id + ")  ->  Phoenix\\Mods\\" + m.Folder);
            if (log.Missing.Count > shown) sb.AppendLine("  ... és még " + (log.Missing.Count - shown));
            if (game == null) return;

            StagePlan plan = ModStager.Plan(log, user, game);
            sb.AppendLine("Ebből letöltve, csak be kell másolni: " + plan.ToCopy.Count + " (" + FileOps.HumanSize(plan.Bytes) + ")");
            sb.AppendLine("Már a helyén van: " + plan.AlreadyInPlace + ", nincs letöltve: " + plan.NotDownloaded.Count);
        }

        public static string Explain(LogResult log, bool blocked)
        {
            string all = string.Join("\n", log.Problems);
            Func<string, bool> has = p => Regex.IsMatch(all, p, RegexOptions.IgnoreCase);
            if (log.DiskFull) return "betelt a meghajtó, ezért egy modot nem lehetett letölteni. Az automatikus javítás törli a modok régi példányait, hogy legyen hely.";
            if (log.LibraryError != null) return blocked ? "nem töltődött be a modkönyvtár, valószínűleg azért, mert a Windows zsarolóprogram-védelme nem engedi, hogy az ArcaneMP a Dokumentumok mappába írjon. Az automatikus javítás felveszi az ArcaneMP-t az engedélyezett programok közé." : "nem töltődött be a modkönyvtár, ezért az ArcaneMP egyetlen modot sem tudott ellenőrizni. Az automatikus javítás újraindítja az ArcaneMP-t. Ha a hiba visszajön, a teljes javítás alaphelyzetbe állítja a modkezelőt.";
            if (log.AccessError != null) return "az ArcaneMP nem fér hozzá ahhoz a mappához, ahová a modokat letölti (Dokumentumok\\Hogwarts Legacy\\Mods). Ez jogosultsági hiba, nem helyhiány. Az automatikus javítás létrehozza a mappát, és rendbe teszi a jogosultságot.";
            if (log.NetworkError != null) return "nem válaszolt a CurseForge, ezért megszakadt a letöltés. Az eddig letöltött modok megmaradnak: csatlakozz újra, és csak a hiányzók töltődnek le.";
            if (has(@"unstage queue|mods to remove on the next start")) return "az ArcaneMP nem tudta kiírni az eltávolítandó modok listáját.";
            if (log.Blocked.Count > 0 && has(@"is open in")) return "az ArcaneMP még nyitva tartotta a modok fájljait, ezért félbemaradt a cseréjük. Az automatikus javítás bezárja az ArcaneMP-t, és pótolja ezeket a modokat.";
            if (log.ErrorCode != null && log.ErrorCode.StartsWith("Error_ModStageFailed")) return "a letöltött modok nem kerültek be a játék Phoenix\\Mods mappájába. Az automatikus javítás ezt pótolja.";
            if (has(@"timed out")) return "nem válaszolt a CurseForge, ezért megszakadt a letöltés. Az eddig letöltött modok megmaradnak: csatlakozz újra, és csak a hiányzók töltődnek le.";
            return null;
        }

        const int MaxLines = 10; // hogy a jelentés beférjen egy csevegőüzenetbe

        static void Section(StringBuilder sb, string title, List<string> lines, string empty)
        {
            sb.AppendLine();
            sb.AppendLine(title + ":");
            if (lines.Count == 0) sb.AppendLine("  " + empty);
            foreach (string l in lines.Take(MaxLines)) sb.AppendLine("  " + (l.Length > 400 ? l.Substring(0, 400) + "..." : l));
            if (lines.Count > MaxLines) sb.AppendLine("  ... és még " + (lines.Count - MaxLines));
        }

        static void AppendSpace(StringBuilder sb, string what, string path)
        {
            try { sb.AppendLine("Szabad hely (" + what + "): " + FileOps.HumanSize(new DriveInfo(Path.GetPathRoot(path)).AvailableFreeSpace)); }
            catch (Exception e) when (GameLocator.IsFileError(e)) { }
        }

        public static string Anonymize(string text, UserFolders user)
        {
            foreach (string sep in new[] { @"\", @"\\", "/" })
                text = Regex.Replace(text, Regex.Escape(user.Profile.Replace(@"\", sep)), "%USERPROFILE%", RegexOptions.IgnoreCase);
            return text;
        }
    }
}
