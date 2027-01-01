using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Principal;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ModHibajavito
{
    public sealed class MainForm : Form
    {
        const string Title = "Hogwarts Legacy mod hibajavító", FixText = "Automatikus javítás",
            ModsOffText = "Modok kikapcsolása", ModsOnText = "Modok visszakapcsolása",
            NoGameText = "Előbb add meg a játék mappáját a Tallózás gombbal.";
        static readonly Color Bg = Color.FromArgb(23, 21, 32), Panel = Color.FromArgb(34, 31, 47), Gold = Color.FromArgb(222, 184, 92),
            Light = Color.FromArgb(236, 232, 222), Dim = Color.FromArgb(160, 154, 172), Good = Color.FromArgb(120, 205, 130), Bad = Color.FromArgb(240, 120, 110);
        static readonly string[] BlockingProcesses = { "HogwartsLegacy", "ArcaneMPLauncher" };

        enum State { Waiting, Running, Done, Failed }

        readonly UserFolders user = UserFolders.Current();
        List<GameInstall> installs = new List<GameInstall>();
        GameInstall game;
        string arcaneDir;
        bool busy, stopWaiting;

        readonly TextBox gameBox, arcaneBox;
        readonly RichTextBox output;
        readonly Button gameBrowse, arcaneBrowse, readButton, fixButton, fullButton, modsButton, deleteButton, restoreButton, copyButton, backupButton, moreButton;
        readonly Label[] steps;
        readonly string[] stepNames =
        {
            "Modhiba kiolvasása a naplóból",
            "1. AppData mappa eltávolítása (mentéssel)",
            "2. Phoenix\\Mods mappa létrehozása",
            "3. Dokumentumok mappa eltávolítása (mentéssel)",
            "4. Írásvédettség levétele",
            "5. Első indítás, shaderek betöltése",
            "Letöltött modok bemásolása a játékba"
        };
        const int StageStep = 6;
        static readonly int[] StepOrder = { 0, StageStep, 1, 2, 3, 4, 5 };

        public MainForm(bool justUpdated)
        {
            this.justUpdated = justUpdated;
            Text = Title + " " + Updater.Current;
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            Font = new Font("Segoe UI", 9.75f);
            BackColor = Bg;
            ForeColor = Light;
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96, 96);
            ClientSize = new Size(1040, 660);
            MinimumSize = new Size(1040, 600);
            StartPosition = FormStartPosition.CenterScreen;

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, Padding = new Padding(18, 14, 18, 14) };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            Controls.Add(layout);

            var head = new Label { Text = Title, AutoSize = true, Font = new Font("Segoe UI Semibold", 17f), ForeColor = Gold, Margin = new Padding(0) };
            var sub = new Label { Text = "ArcaneMP szerverhez, az Error_ModStageFailed és hasonló modtelepítési hibákra", AutoSize = true, ForeColor = Dim, Margin = new Padding(2, 0, 0, 12) };
            layout.Controls.Add(head, 0, 0); layout.SetColumnSpan(head, 3);
            layout.Controls.Add(sub, 0, 1); layout.SetColumnSpan(sub, 3);

            gameBox = PathRow(layout, 2, "Játék mappája", out gameBrowse);
            arcaneBox = PathRow(layout, 3, "ArcaneMP mappája", out arcaneBrowse);

            var list = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, BackColor = Panel, Padding = new Padding(10, 8, 10, 8), Margin = new Padding(0, 10, 0, 10), ColumnCount = 2 };
            list.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            list.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            steps = new Label[stepNames.Length];
            for (int i = 0; i < steps.Length; i++)
            {
                steps[i] = new Label { AutoSize = true, Margin = new Padding(3, 4, 3, 4) };
                int place = Array.IndexOf(StepOrder, i);
                list.Controls.Add(steps[i], place / 4, place % 4);
                SetStep(i, State.Waiting);
            }
            layout.Controls.Add(list, 0, 4); layout.SetColumnSpan(list, 3);

            output = new RichTextBox { Dock = DockStyle.Fill, ReadOnly = true, BackColor = Panel, ForeColor = Light, BorderStyle = BorderStyle.None, Font = new Font("Consolas", 9.5f), Margin = new Padding(0), DetectUrls = false, HideSelection = false };
            layout.Controls.Add(output, 0, 5); layout.SetColumnSpan(output, 3);

            var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 12, 0, 0) };
            fixButton = MakeButton(FixText, true);
            fixButton.Font = new Font("Segoe UI Semibold", 11f);
            modsButton = MakeButton(ModsOffText, false);
            deleteButton = MakeButton("Minden mod törlése", false);
            fullButton = MakeButton("Teljes javítás (5 lépés)", false);
            readButton = MakeButton("Modhiba kiolvasása", false);
            copyButton = MakeButton("Jelentés másolása", false);
            restoreButton = MakeButton("Játékállások visszaállítása", false);
            backupButton = MakeButton("Mentések mappája", false);
            moreButton = MakeButton("További lehetőségek", false);
            buttons.Controls.AddRange(new Control[] { fixButton, copyButton, moreButton, fullButton, readButton, modsButton, deleteButton, restoreButton, backupButton });
            buttons.SetFlowBreak(moreButton, true);
            Button[] extra = { fullButton, readButton, modsButton, deleteButton, restoreButton, backupButton };
            foreach (Button b in extra) b.Visible = false;
            moreButton.Click += (s, e) =>
            {
                bool show = !fullButton.Visible;
                foreach (Button b in extra) b.Visible = show;
                moreButton.Text = show ? "Kevesebb lehetőség" : "További lehetőségek";
            };
            layout.Controls.Add(buttons, 0, 6); layout.SetColumnSpan(buttons, 3);

            for (int i = 0; i < 7; i++) layout.RowStyles.Add(i == 5 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.AutoSize));

            gameBrowse.Click += (s, e) => BrowseGame();
            arcaneBrowse.Click += (s, e) => BrowseArcane();
            readButton.Click += async (s, e) => await Guard(() => { output.Clear(); return ReadReport(); });
            fixButton.Click += async (s, e) => { if (busy) stopWaiting = true; else await Guard(AutoFix); };
            fullButton.Click += async (s, e) => await Guard(() => FullFix(""));
            modsButton.Click += async (s, e) => await Guard(ToggleMods);
            deleteButton.Click += async (s, e) => await Guard(DeleteMods);
            restoreButton.Click += async (s, e) => await Guard(Restore);
            copyButton.Click += (s, e) => CopyReport();
            backupButton.Click += (s, e) => { Directory.CreateDirectory(user.BackupRoot); Process.Start("explorer.exe", "\"" + user.BackupRoot + "\""); };
            Shown += async (s, e) => await Guard(Detect);
            FormClosing += (s, e) =>
            {
                // Fájlművelet közben ne lehessen bezárni; a játékra várás közben igen.
                if (busy && !waitingForGame) { e.Cancel = true; Say("Folyamatban van egy művelet, várd meg a végét.", Bad); }
                else if (playingBaseGame && !PutModsBackBeforeClosing(e.CloseReason)) e.Cancel = true;
            };
        }

        bool waitingForGame;

        // ---- Felderítés és kiolvasás ----

        readonly bool justUpdated;
        string updateNote;

        /// <summary>Igaz, ha az új változat elindult, és ennek ki kell lépnie.</summary>
        async Task<bool> UpdateSelf()
        {
            Task cleanup = Task.Run(() => Updater.DeleteOld());
            if (justUpdated) { updateNote = "✔ A program frissült erre a változatra: " + Updater.Current; return false; }

            Say("Van-e újabb változat a programból...", Dim);
            string newer = null;
            try
            {
                Task<byte[]> download = Task.Run(() => Updater.Fetch());
                if (await Task.WhenAny(download, Task.Delay(8000)) != download) return false; // nincs internet, vagy lassú a GitHub: a program frissítés nélkül is működik
                byte[] program = await download;
                newer = await Task.Run(() => Updater.NewerVersion(program));
                if (newer == null) return false;
                Say("Frissítés erre a változatra: " + newer + "...", Gold);
                await cleanup;
                await Task.Run(() => Updater.ReplaceAndStart(program));
                return true;
            }
            catch (Exception e) when (GameLocator.IsFileError(e) || e is WebException || e is BadImageFormatException || e is Win32Exception)
            {
                if (newer != null) updateNote = "Van újabb változat a programból (" + newer + "), de nem sikerült telepíteni. Itt töltheted le: " + Updater.Page;
                return false;
            }
        }

        async Task Detect()
        {
            if (await UpdateSelf()) Environment.Exit(0);
            Say("Az ArcaneMP és a játék keresése (Steam, Epic, Xbox)...", Dim);
            SetArcane(await Task.Run(() => ArcaneLocator.Find(user, TimeSpan.FromSeconds(20))));
            installs = await Task.Run(() => GameLocator.FindAll(arcaneDir));
            if (installs.Count == 0)
            {
                Say("A szokásos helyeken nincs meg. Átnézem az összes meghajtót, ez legfeljebb 1 perc...", Gold);
                GameInstall scanned = await Task.Run(() => GameLocator.ScanDrives(TimeSpan.FromSeconds(60)));
                if (scanned != null) installs.Add(scanned);
            }
            SetGame(installs.FirstOrDefault());
            output.Clear();
            await ReadReport();
        }

        async Task ReadReport()
        {
            SetStep(0, State.Running);
            Say("A napló és a modok olvasása...", Dim);
            string report = await Task.Run(() => ModReader.BuildReport(user, game, arcaneDir));
            output.Clear();
            if (updateNote != null) { Say(updateNote, justUpdated ? Good : Gold); Say("", Light); updateNote = null; }
            foreach (string line in report.TrimEnd().Split('\n'))
            {
                string l = line.TrimEnd('\r');
                Say(l, l.StartsWith("===") ? Gold : l.StartsWith("Utolsó hibakód") || l.StartsWith("FIGYELEM") ? Bad : Light);
            }
            Say("", Light);
            if (installs.Count > 1) Say("Több telepítést is találtam: " + string.Join("; ", installs.Select(i => i.Root + " (" + i.Source + ")")) + ". Ha nem a felül látható a jó, válaszd ki a Tallózással.", Gold);
            if (game == null) Say("A Hogwarts Legacy mappáját nem találtam meg. Add meg fent a Tallózás gombbal.", Bad);
            SetStep(0, arcaneDir == null ? State.Failed : State.Done);
            lastReport = report;
            output.SelectionStart = 0; // a hibakód legyen látható, ne a lista vége
            output.ScrollToCaret();
        }

        string lastReport = "";

        /// <summary>A kiolvasott hibát akkor is másolja, ha a javítás kimenete már felváltotta a képernyőn.</summary>
        void CopyReport()
        {
            string shown = output.Text.Replace("\r\n", "\n");
            string text = shown.Contains("=== MODHIBA") ? shown : lastReport.Replace("\r\n", "\n") + "\n" + shown;
            if (text.Trim().Length > 0) Clipboard.SetText(text.Replace("\n", "\r\n"));
        }

        // ---- Javítás ----

        /// <summary>
        /// Az egyetlen fő gomb. Csak azt kérdezi meg, hol jött a hiba, a többit magától elvégzi: kijavítja vagy félreteszi a modokat,
        /// elindítja a megfelelő programot, és visszateszi a modokat, amikor megint kellenek. Csak a modok régi, fölösleges példányait törli.
        /// </summary>
        async Task AutoFix()
        {
            if (game == null) { Info(NoGameText, MessageBoxIcon.Warning); return; }
            DialogResult where = AskWhere();
            if (where == DialogResult.Cancel || !await CloseRunning()) return;
            if (where == DialogResult.Yes) await FixForServer(); else if (where == DialogResult.Retry) await CheckGameFiles(); else await PlayBaseGame();
        }

        bool serverFixed;

        async Task FixForServer()
        {
            LogResult log = await Task.Run(() => ModReader.ReadLogs(arcaneDir));
            bool network = log != null && log.NetworkError != null; // a teljes javítás csak újra letöltetné az összes modot
            if (serverFixed && !network && OldMods.Shortage(log, user, game) == null && (protectionAsked || FolderProtection.Blocked(game, arcaneDir).Count == 0)) { serverFixed = false; await FullFix("Az automatikus javítás már lefutott. Ha azóta is hibát kapsz, a teljes javítás következik.\n\n"); return; }

            for (int i = 1; i < steps.Length; i++) SetStep(i, State.Waiting);
            output.Clear();
            Say("=== AUTOMATIKUS JAVÍTÁS: SZERVER ===", Gold);
            if (ModSwitch.Off(game).Count > 0 && !await SwitchMods(true)) return;

            await AllowInProtection();
            StartOneDrive();
            await EnsureAccess("");
            await DeleteOldMods(log);
            StagePlan plan = await Task.Run(() => ModStager.Plan(log, user, game));
            List<string> strays = await Task.Run(() => GameLocator.StrayModsFolders(game));
            var backup = BackupSet.New(user);
            if (!await Step(2, () => PrepareMods(strays, Path.Combine(backup.Dir, "Mods_utkozes")))) return;
            if (!await Step(4, () => ClearAttributes())) return;
            if (!await Step(StageStep, () => plan.ToCopy.Count > 0 ? StageMods(plan, Path.Combine(backup.Dir, "Mods_lecserelt"))
                : ModSwitch.On(game).Count > 0 ? "a letöltött modok már a helyükön vannak" : "nincs bemásolható letöltött mod, az ArcaneMP tölti le őket")) return;

            if (plan.NotDownloaded.Count > 0) Say(plan.NotDownloaded.Count + " mod nincs letöltve, ezeket az ArcaneMP csatlakozáskor tölti le.", Gold);
            if (OldMods.Shortage(log, user, game) != null) await DeleteOldMods(log);
            string shortage = OldMods.Shortage(log, user, game);
            if (shortage != null)
            {
                Say("Nincs elég szabad hely: " + shortage, Bad);
                Info("Még mindig nincs elég szabad hely a modoknak.\n\n" + shortage + "\n\nTörölj vagy helyezz át valamit erről a meghajtóról (a Windows Gépház > Rendszer > Tárhely megmutatja, mi foglalja a helyet), majd nyomd meg újra az „Automatikus javítás” gombot.", MessageBoxIcon.Warning);
                return;
            }
            if (network && !await CurseForgeAnswers()) return;
            serverFixed = true;
            StartArcane();
            if (network) Say("Az eddig letöltött modok megmaradnak, csak a hiányzók töltődnek le. Ha a CurseForge megint nem válaszol, nyomd meg az ArcaneMP-ben a „Try again” gombot.", Light);
            else Say("Ha újra hibát kapsz, nyomd meg még egyszer az „Automatikus javítás” gombot.", Light);
        }

        bool protectionAsked;

        /// <summary>Ha be van kapcsolva a zsarolóprogram-védelem, engedélyezteti, hogy az ArcaneMP a Dokumentumok mappába írjon. Előbb rákérdez.</summary>
        async Task<bool> EnsureAccess(string nothingChanged)
        {
            Func<List<string>> check = () => user.MustBeWritable.Select(FileOps.Unwritable).Where(d => d != null).Distinct().ToList();
            List<string> denied = await Task.Run(check);
            if (denied.Count > 0)
            {
                Say("Ide nem lehet írni, javítom a jogosultságot: " + ModReader.Anonymize(string.Join(", ", denied), user), Gold);
                try { await Task.Run(() => RunElevated(Program.ElevatedAccessSwitch, WindowsIdentity.GetCurrent().User.Value + "|" + user.ModCache + "|" + user.BackupRoot)); }
                catch (Exception e) when (GameLocator.IsFileError(e) || e is Win32Exception) { }
                denied = await Task.Run(check);
            }
            if (denied.Count == 0)
                try { Directory.CreateDirectory(user.ModCache); Say("✔ A letöltések mappája megvan, és írható.", Good); return true; }
                catch (Exception e) when (GameLocator.IsFileError(e)) { denied.Add(user.ModCache); }
            Say("✖ Ide továbbra sem lehet írni: " + ModReader.Anonymize(string.Join(", ", denied), user), Bad);
            Info(nothingChanged + "Valami továbbra is tiltja, hogy ide írjak:\n   " + string.Join("\n   ", denied) + "\n\n1. Zárd be ezt a programot, indítsd el újra, és ismételd meg a javítást. Az új engedély csak az utána elindított programokra érvényes.\n2. Ha megint ezt az üzenetet kapod, nyisd meg: Windows biztonság > Védelmi előzmények. Ott látszik, melyik programot tiltotta le, és ott engedélyezni is tudod.\n3. Ha más vírusirtód van, keresd meg benne a zsarolóprogram- vagy mappavédelmet, és engedélyezd az ArcaneMP-t és ezt a programot.", MessageBoxIcon.Warning);
            return false;
        }

        async Task AllowInProtection()
        {
            List<string> blocked = FolderProtection.Blocked(game, arcaneDir);
            if (blocked.Count == 0) return;
            protectionAsked = true;
            bool done = false;
            if (MessageBox.Show(this, "Be van kapcsolva a Windows zsarolóprogram-védelme. Emiatt az ArcaneMP lehet, hogy nem tud írni a Dokumentumok mappába, ahová a modokat letölti.\n\nFelvegyem ezeket az engedélyezett programok közé?\n   " + string.Join("\n   ", blocked.Select(Path.GetFileName).Distinct()) + "\n\nA védelem bekapcsolva marad. A Windows rendszergazdai engedélyt fog kérni.", Title, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            {
                try { await Task.Run(() => RunElevated(Program.ElevatedAllowSwitch, (arcaneDir ?? "").TrimEnd('\\'))); done = true; }
                catch (Exception e) when (GameLocator.IsFileError(e) || e is Win32Exception) { }
            }
            if (done) { FolderProtection.Remember(blocked); Say("✔ Az ArcaneMP engedélyezve van a Windows zsarolóprogram-védelmében.", Good); return; }
            Say("Az ArcaneMP nem lett engedélyezve a zsarolóprogram-védelemben. Ha továbbra is hibát kapsz, engedélyezd kézzel: Windows biztonság > Vírus- és veszélyforrások elleni védelem > Zsarolóprogramok elleni védelem kezelése > Alkalmazás átengedése a mappákhoz való hozzáférés szabályozásán. Ezeket add hozzá:", Gold);
            foreach (string exe in blocked) Say("   " + ModReader.Anonymize(exe, user), Gold);
        }

        /// <summary>Ha a Dokumentumok a OneDrive-ban van, a modok mappája csak futó OneDrive mellett működik.</summary>
        void StartOneDrive()
        {
            if (!FolderProtection.OnOneDrive(user) || FolderProtection.OneDriveRunning()) return;
            string exe = FolderProtection.OneDriveExe(user);
            if (exe == null) return;
            try { Process.Start(new ProcessStartInfo(exe, "/background") { UseShellExecute = true }); Say("✔ Elindítottam a OneDrive-ot, mert a Dokumentumok mappához kell.", Good); }
            catch (Exception e) when (GameLocator.IsFileError(e) || e is Win32Exception) { }
        }

        async Task<bool> CurseForgeAnswers()
        {
            Say("A CurseForge elérésének ellenőrzése...", Dim);
            List<string> silent = await Task.Run(() => CurseForge.NotAnswering());
            if (silent.Count == 0) { Say("✔ A CurseForge válaszol ennek a gépnek.", Good); return true; }
            Say("A CurseForge nem válaszol ennek a gépnek: " + string.Join(", ", silent), Bad);
            Info("A modok a CurseForge-ról töltődnek le, és az most nem válaszol ennek a gépnek:\n   " + string.Join("\n   ", silent) + "\n\nNézd meg az internetkapcsolatot, kapcsold ki a VPN-t, ha használsz, és indítsd újra a routert. A vírusirtó vagy a tűzfal is letilthatja. Ha minden más működik, lehet, hogy a CurseForge áll: várj pár percet.\n\nUtána nyomd meg újra az „Automatikus javítás” gombot. Az eddig letöltött modok megmaradnak.", MessageBoxIcon.Warning);
            return false;
        }

        async Task CheckGameFiles()
        {
            output.Clear();
            for (int i = 1; i < steps.Length; i++) SetStep(i, State.Waiting);
            if (ArcaneLocator.GarbledPath(arcaneDir, System.Text.Encoding.Default) || await Task.Run(() => ArcaneLocator.BrokenConfigs(arcaneDir).Count) > 0) { StartArcane(); return; } // a hibát a beállításfájl okozza, a játékot nem kell ellenőrizni
            Say("=== A JÁTÉK FÁJLJAINAK ELLENŐRZÉSE ===", Gold);
            Say("Az ArcaneMP nem ismerte fel a játék HogwartsLegacy.exe fájlját. Ez nem modhiba.", Light);
            List<string> foreign = await Task.Run(() => GameLocator.ForeignFiles(game));
            if (foreign.Count > 0 && MessageBox.Show(this, "Ezeket egy másik program (például ReShade, UE4SS vagy akadásjavító) tette a játék exe-je mellé. Emiatt lehet, hogy nem indul az ArcaneMP:\n   " + string.Join("\n   ", foreign) + "\n\nFélretegyem őket? Nem törlöm, ide kerülnek:\n   " + GameLocator.ForeignDir(game) + "\n\nAz a program, amelyikhez tartoznak, addig nem működik a játékban, amíg vissza nem teszed őket.", Title, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            {
                try
                {
                    string dir = await Task.Run(() =>
                    {
                        try { return GameLocator.SetAsideForeign(game); }
                        catch (UnauthorizedAccessException) { RunElevated(Program.ElevatedForeignSwitch); return GameLocator.ForeignDir(game); }
                    });
                    Say("✔ Félretéve: " + string.Join(", ", foreign.Select(Path.GetFileName)), Good);
                    StartArcane();
                    Say("Ha most elindul az ArcaneMP, ezek a fájlok okozták a hibát. Ha ugyanaz a hiba jön, válaszd újra ezt a lehetőséget: akkor a játék fájljainak ellenőrzése következik. Visszatenni innen tudod őket a Phoenix\\Binaries\\Win64 mappába: " + dir, Light);
                }
                catch (Exception e) when (GameLocator.IsFileError(e) || e is Win32Exception) { Say("✖ A fájlokat nem sikerült félretenni: " + ModReader.Anonymize(e.Message, user), Bad); }
                return;
            }

            string store = GameLocator.Store(game), what = store == "Steam" ? "A Steam most ellenőrzi és kijavítja a játék fájljait." : store == "Epic" ? "Most megnyílik az Epic Games Launcher. A Könyvtárban ezt csináld:\n\n1. Kattints a Hogwarts Legacynél a három pontra (...).\n2. Kezelés\n3. Ellenőrzés" : store == "Xbox" ? "Az Xbox alkalmazásban ezt csináld:\n\n1. Jobb kattintás a Hogwarts Legacyre, majd Kezelés.\n2. Fájlok\n3. Ellenőrzés és javítás" : "Ellenőriztesd a játék fájljait abban az indítóban, ahonnan a játék van (Steam: Tulajdonságok > Telepített fájlok > Ellenőrzés; Epic: ... > Kezelés > Ellenőrzés).";
            if (store == "Steam" || store == "Epic") Process.Start("explorer.exe", "\"" + (store == "Steam" ? GameLocator.SteamVerifyUri : GameLocator.EpicLibraryUri) + "\"");
            if (MessageBox.Show(this, what + "\n\nHa a szerveren másoknál is most jelent meg ez a hiba, az ArcaneMP-nek kell frissülnie: nyomd meg a Mégse gombot, és próbáld később.\n\nA játékállásaid és a modjaid megmaradnak. Várd meg, amíg végez, utána nyomd meg az OK gombot. Ekkor a program elindítja az ArcaneMP-t, amely frissíti magát.", Title, MessageBoxButtons.OKCancel, MessageBoxIcon.Information) != DialogResult.OK) return;
            StartArcane();
            Say("Várd meg, amíg az ArcaneMP frissíti magát. Ha ugyanez a hiba jön, az ArcaneMP-nek kell frissülnie a te játékverziódhoz: próbáld később, és kérdezd meg a szerveren, hogy másnál is ez van-e, akinek ugyanonnan van a játéka.", Light);
        }

        async Task DeleteMods()
        {
            if (game == null) { Info(NoGameText, MessageBoxIcon.Warning); return; }
            if (!await CloseRunning()) return;
            if (!protectionAsked) await AllowInProtection();
            LogResult log = await Task.Run(() => ModReader.ReadLogs(arcaneDir));
            List<string> mods = await Task.Run(() => OldMods.All(log, user, game, GameLocator.StrayModsFolders(game)));
            if (mods.Count == 0) { Info("Nincs törölhető mod.", MessageBoxIcon.Information); return; }

            string size = FileOps.HumanSize(await Task.Run(() => OldMods.Size(mods))), warning = await OfflineWarning();
            string places = string.Join("\n   ", mods.Select(m => m == ModSwitch.OffDir(game) ? m : Path.GetDirectoryName(m)).Where(m => !m.StartsWith(user.BackupRoot, StringComparison.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase));
            if (places == "") places = user.BackupRoot;
            if (MessageBox.Show(this, "Ez TÖRLI az összes modot (" + size + ") innen:\n   " + places + "\n\nA kézzel bemásolt, a kikapcsolt és a program mentéseiben maradt modok is törlődnek. Ezt nem lehet visszavonni. A játékállásaid megmaradnak.\n\nA szerverre csatlakozáskor az ArcaneMP újra letölti a szükséges modokat.\n\n" + warning + "Törölhetem?", Title, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;

            output.Clear();
            Say("=== MINDEN MOD TÖRLÉSE ===", Gold);
            await Task.Run(() => BackupSet.New(user).TakeModState(user));
            OldMods.Result r = await DeleteAllMods(mods);
            if (r == null || r.Failed > 0) return;
            serverFixed = false;
            StartArcane();
            Say("Csatlakozz a szerverre. A szükséges modok újra letöltődnek, ez eltarthat egy ideig.", Light);
        }

        async Task<string> OfflineWarning()
        {
            Say("A CurseForge elérésének ellenőrzése...", Dim);
            return await Task.Run(() => CurseForge.NotAnswering().Count) == 0 ? "" : "FIGYELEM: a CurseForge most nem válaszol ennek a gépnek, ezért lehet, hogy a modokat most nem lehet újra letölteni. Érdemes ezt később megcsinálni.\n\n";
        }

        async Task<OldMods.Result> DeleteAllMods(List<string> mods)
        {
            Say("Minden mod törlése...", Dim);
            try
            {
                OldMods.Result r = await Task.Run(() =>
                {
                    try { foreach (string dir in new[] { game.Mods, ModSwitch.OffDir(game) }.Where(Directory.Exists)) FileOps.ProbeWrite(dir); }
                    catch (UnauthorizedAccessException) { RunElevated(Program.ElevatedModsSwitch); }
                    return OldMods.Delete(mods);
                });
                if (r.Failed == 0) Say("✔ Minden mod törölve (" + FileOps.HumanSize(r.Bytes) + " szabadult fel).", Good);
                else Say(r.Failed + " elemet nem sikerült törölni, mert egy program használja. Zárj be minden programot, ami használhatja a mappát (OneDrive, vírusirtó), majd nyomd meg újra a „Minden mod törlése” gombot.", Bad);
                return r;
            }
            catch (Exception e) when (GameLocator.IsFileError(e) || e is Win32Exception) { Say("✖ A modokat nem sikerült törölni: " + ModReader.Anonymize(e.Message, user), Bad); return null; }
        }

        async Task DeleteOldMods(LogResult log)
        {
            Say("Régi modpéldányok törlése...", Dim);
            OldMods.Result r;
            try { r = await Task.Run(() => OldMods.Delete(OldMods.Find(log, user, game))); }
            catch (Exception e) when (GameLocator.IsFileError(e)) { Say("A régi modpéldányokat nem sikerült átnézni: " + ModReader.Anonymize(e.Message, user), Gold); return; }
            if (r.Deleted > 0) Say("✔ Régi modpéldányok törölve: " + r.Deleted + " (" + FileOps.HumanSize(r.Bytes) + " szabadult fel)", Good);
            if (r.Failed > 0) Say(r.Failed + " régi modpéldányt nem sikerült törölni, mert egy program használja.", Gold);
        }

        bool playingBaseGame;

        async Task PlayBaseGame()
        {
            serverFixed = false;
            output.Clear();
            Say("=== AUTOMATIKUS JAVÍTÁS: ALAPJÁTÉK ===", Gold);
            if (ModSwitch.On(game).Count > 0 && !await SwitchMods(false)) return;
            playingBaseGame = true;
            try
            {
                StartGame();
                Say("Töltsd be a karakteredet, és játssz. Ezt a programot hagyd nyitva: ha kilépsz a játékból, visszateszi a modokat.", Light);
                await WaitForGame("Mégse", false, "A játék fut. Kilépés után visszakerülnek a modok.");
            }
            finally { playingBaseGame = false; }
            if (ModSwitch.Off(game).Count > 0 && !await SwitchMods(true)) return;
            Say("Ha a szerveren játszanál, nyomd meg az „Automatikus javítás” gombot, és válaszd a szervert.", Light);
        }

        DialogResult AskWhere()
        {
            using (var f = new Form { Text = Title, Font = Font, BackColor = Bg, ForeColor = Light, AutoScaleMode = AutoScaleMode.Dpi, AutoScaleDimensions = new SizeF(96, 96), ClientSize = new Size(520, 312), StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog, MinimizeBox = false, MaximizeBox = false, ShowIcon = false })
            {
                Button server = BigChoice("Az ArcaneMP szerveren\nKijavítja a modokat, és elindítja az ArcaneMP-t.", DialogResult.Yes, 62), story = BigChoice("Az alapjátékban (sztori)\nFélreteszi a modokat, elindítja a játékot, és kilépés után visszateszi őket.", DialogResult.No, 142), noStart = BigChoice("El sem indul az ArcaneMP\n„can't run on this copy” vagy „Failed to load JSON launcher config” hiba.", DialogResult.Retry, 222);
                f.Controls.Add(new Label { Text = "Hol jött a hiba?", AutoSize = true, Font = new Font("Segoe UI Semibold", 14f), ForeColor = Gold, Location = new Point(18, 16) });
                f.Controls.Add(server); f.Controls.Add(story); f.Controls.Add(noStart);
                f.AcceptButton = server;
                return f.ShowDialog(this);
            }
        }

        static Button BigChoice(string text, DialogResult result, int top)
        {
            Button b = MakeButton(text, false);
            b.AutoSize = false;
            b.Bounds = new Rectangle(20, top, 480, 68);
            b.TextAlign = ContentAlignment.MiddleLeft;
            b.DialogResult = result;
            return b;
        }

        void RepairConfig()
        {
            try
            {
                List<string> broken = ArcaneLocator.SetAsideBrokenConfigs(arcaneDir);
                if (broken.Count > 0) Say("✔ Megsérült az ArcaneMP beállításfájlja, ezért félretettem: " + string.Join(", ", broken) + ". Az ArcaneMP újat készít. Ha a játék mappáját kéri, ezt add meg: " + game.Root, Good);
            }
            catch (Exception e) when (GameLocator.IsFileError(e)) { Say("✖ Az ArcaneMP sérült beállításfájlját nem sikerült félretenni, töröld kézzel: " + Path.Combine(arcaneDir, "ArcaneMP_launcher.json"), Bad); }
        }

        void LeaveGarbledPath()
        {
            if (!ArcaneLocator.GarbledPath(arcaneDir, System.Text.Encoding.Default)) return;
            string target = ArcaneLocator.NewHome(new[] { Path.GetPathRoot(Environment.SystemDirectory) });
            if (target == null || MessageBox.Show(this, "Az ArcaneMP nem tud elindulni ebből a mappából, mert az útvonalában olyan betű van (például ő vagy ű), amit nem tud kezelni:\n   " + arcaneDir + "\n\nÁttegyem egy egyszerű nevű mappába?\n   " + target + "\n\nSemmi nem törlődik. Az asztalra kerül egy ArcaneMP ikon, ezután azzal indítsd.", Title, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            try { SetArcane(ArcaneLocator.MoveClient(arcaneDir, target)); }
            catch (Exception e) when (GameLocator.IsFileError(e))
            {
                Say("✖ Az ArcaneMP-t nem sikerült áthelyezni: " + ModReader.Anonymize(e.Message, user), Bad);
                Say("Zárd be az ArcaneMP-t, tedd át kézzel ezt a mappát ide: C:\\ArcaneMP, és ott indítsd el az ArcaneMPLauncher.exe-t: " + arcaneDir, Bad);
                return;
            }
            try { ArcaneLocator.DesktopIcon(target); Say("✔ Az ArcaneMP új helye: " + target + ". Ezután az asztalon lévő ArcaneMP ikonnal indítsd.", Good); }
            catch (Exception) { Say("✔ Az ArcaneMP új helye: " + Path.Combine(target, "ArcaneMPLauncher.exe"), Good); }
        }

        void StartArcane()
        {
            RepairConfig();
            LeaveGarbledPath();
            try
            {
                if (arcaneDir == null) { Say("Most indítsd el az ArcaneMP-t, és csatlakozz a szerverre.", Good); return; }
                Process.Start(new ProcessStartInfo(Path.Combine(arcaneDir, "ArcaneMPLauncher.exe")) { UseShellExecute = true, WorkingDirectory = arcaneDir });
                Say("✔ Az ArcaneMP elindítva. Csatlakozz a szerverre.", Good);
            }
            catch (Exception e) when (GameLocator.IsFileError(e) || e is Win32Exception) { Say("Most indítsd el az ArcaneMP-t, és csatlakozz a szerverre.", Good); }
        }

        void StartGame()
        {
            string exe = Path.Combine(game.Root, "HogwartsLegacy.exe"), target = game.LaunchUri ?? (File.Exists(exe) ? exe : null);
            if (target == null) { Say("Indítsd el most kézzel az alapjátékot (NE az ArcaneMP-t).", Gold); return; }
            Say("Elindítom az alapjátékot...", Light);
            // Az Intézőn keresztül a játék akkor is normál joggal indul, ha ez a program rendszergazdaként fut.
            Process.Start("explorer.exe", "\"" + target + "\"");
        }

        /// <returns>null: Kihagyás / Mégse</returns>
        async Task<TimeSpan?> WaitForGame(string stopText, bool canStopWhileRunning, string runningText)
        {
            waitingForGame = true;
            stopWaiting = false;
            fixButton.Text = stopText;
            fixButton.Enabled = true;
            try
            {
                var waited = Stopwatch.StartNew();
                bool warned = false;
                while (!IsRunning("HogwartsLegacy"))
                {
                    if (stopWaiting || (playingBaseGame && IsRunning("ArcaneMPLauncher"))) return null;
                    if (!warned && waited.Elapsed > TimeSpan.FromMinutes(1.5)) { warned = true; Say("A játék még nem indult el. Indítsd el kézzel a Steamből / Epicből.", Gold); }
                    await Task.Delay(1500);
                }
                Say(runningText, Light);
                fixButton.Enabled = canStopWhileRunning;
                var ran = Stopwatch.StartNew();
                int gone = 0; // az indító és a tényleges játékfolyamat között lehet rövid szünet
                while (gone < 8)
                {
                    if (stopWaiting) return null;
                    await Task.Delay(1500);
                    gone = IsRunning("HogwartsLegacy") ? 0 : gone + 1;
                }
                return ran.Elapsed;
            }
            finally { waitingForGame = false; fixButton.Text = FixText; fixButton.Enabled = false; }
        }

        /// <summary>Az alapjáték miatt félretett modok bezárás előtt visszakerülnek, kivéve, ha a játék még fut.</summary>
        bool PutModsBackBeforeClosing(CloseReason reason)
        {
            if (IsRunning("HogwartsLegacy"))
                return reason != CloseReason.UserClosing || MessageBox.Show(this, "A játék még fut. Ha most bezárod a programot, a modok kikapcsolva maradnak, amíg újra meg nem nyomod az „Automatikus javítás” gombot.\n\nÍgy is bezárod?", Title, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes;
            try { ModSwitch.TurnOn(game); }
            catch (Exception e) when (GameLocator.IsFileError(e)) { }
            return true;
        }

        string StageMods(StagePlan plan, string replacedDir)
        {
            int count = plan.ToCopy.Count;
            ModStager.Copy(plan, game, replacedDir, n =>
            {
                if (n % 10 == 0 && n < count) BeginInvoke((Action)(() => Say("   " + n + " / " + count + " mod bemásolva...", Dim)));
            });
            return count + " mod bemásolva ide: " + game.Mods + " (" + FileOps.HumanSize(plan.Bytes) + ")";
        }

        async Task FullFix(string intro)
        {
            if (game == null) { Info(NoGameText, MessageBoxIcon.Warning); return; }
            if (!await CloseRunning()) return;
            if (!protectionAsked) await AllowInProtection();
            if (!await EnsureAccess("Semmit nem módosítottam.\n\n")) return;

            var backup = BackupSet.New(user);
            List<string> strays = await Task.Run(() => GameLocator.StrayModsFolders(game));
            LogResult log = await Task.Run(() => ModReader.ReadLogs(arcaneDir));
            List<string> mods = await Task.Run(() => OldMods.All(log, user, game, strays));
            string size = FileOps.HumanSize(await Task.Run(() => OldMods.Size(mods))), warning = await OfflineWarning();
            string question = intro + "A teljes javítás ezeket fogja csinálni:\n\n"
                + "• Áthelyezi a biztonsági mentésbe:\n   " + user.AppDataGame + "\n   " + user.DocumentsGame + "\n"
                + "• Létrehozza, ha nincs: " + game.Mods + "\n"
                + (mods.Count == 0 ? "" : "• TÖRLI az összes modot, a kézzel bemásoltakat is (" + size + "). A szerverhez szükségeseket az ArcaneMP újra letölti.\n")
                + "• Leveszi az írásvédettséget itt: " + game.Root + "\n"
                + "• Elindítja az alapjátékot.\n\n"
                + "A sztori módú játékállásaid és a beállításaid is ezekben a mappákban vannak. Nem törlődnek, ide kerülnek:\n   " + backup.Dir + "\n\n"
                + (mods.Count == 0 ? "" : warning)
                + "A játékállásaidat a végén a program magától visszateszi.\n\nMehet?";
            if (MessageBox.Show(this, question, Title, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;

            output.Clear();
            for (int i = 1; i < steps.Length; i++) SetStep(i, State.Waiting);
            await ReadReport(); // a kiolvasás az AppData eltávolítása előtt kell, utána már nem lenne meg minden
            string report = lastReport;
            output.Clear(); // a kiolvasott hiba a mentésbe kerül, és a „Jelentés másolása” is tartalmazza
            Say("=== TELJES JAVÍTÁS ===", Gold);

            if (mods.Count > 0 && await DeleteAllMods(mods) == null) return;
            if (!await Step(1, () => MoveAway(user.AppDataGame, backup.AppData))) return;
            if (!await Step(2, () => PrepareMods(new List<string>(), null))) return;
            if (!await Step(3, () => MoveAway(user.DocumentsGame, backup.Documents))) return;
            await EnsureAccess("");
            if (!await Step(4, () => ClearAttributes())) return;
            if (Directory.Exists(backup.Dir)) File.WriteAllText(Path.Combine(backup.Dir, "modhiba-jelentes.txt"), report, new System.Text.UTF8Encoding(true));
            await FirstLaunch(backup);
        }

        async Task<bool> Step(int i, Func<string> work)
        {
            SetStep(i, State.Running);
            try
            {
                string result = await Task.Run(work);
                SetStep(i, State.Done);
                Say("✔ " + StepLabel(i) + ": " + result, Good);
                return true;
            }
            catch (Exception e) when (GameLocator.IsFileError(e) || e is Win32Exception || e is OperationCanceledException)
            {
                SetStep(i, State.Failed);
                Say("✖ " + StepLabel(i) + " nem sikerült: " + ModReader.Anonymize(e.Message, user), Bad);
                Say("A javítás itt megállt. Zárj be minden programot, ami a mappát használhatja (játék, ArcaneMP, OneDrive, vírusirtó), majd indítsd újra a javítást.", Bad);
                return false;
            }
        }

        static string StepLabel(int i) { return i == StageStep ? "Modok bemásolása" : i + ". lépés"; }

        string MoveAway(string source, string target)
        {
            string shown = ModReader.Anonymize(source, user);
            if (!Directory.Exists(source)) return "nincs ilyen mappa, nem volt teendő (" + shown + ")";
            string size;
            try { size = FileOps.HumanSize(FileOps.Measure(source).Bytes); }
            catch (Exception e) when (GameLocator.IsFileError(e)) { size = "ismeretlen méret"; }
            FileOps.MoveFolder(source, target);
            if (Directory.Exists(source)) throw new IOException("A mappa az áthelyezés után is megvan: " + source);
            return shown + " eltávolítva, mentve ide: " + ModReader.Anonymize(target, user) + " (" + size + ")";
        }

        bool elevatedDone;

        string PrepareMods(List<string> strays, string conflictDir)
        {
            elevatedDone = false;
            string how;
            try
            {
                how = FileOps.EnsureModsFolder(game);
                FileOps.ProbeWrite(game.Mods);
            }
            catch (UnauthorizedAccessException)
            {
                RunElevated(Program.ElevatedSwitch);
                how = "rendszergazdai joggal beállítva";
                FileOps.ProbeWrite(game.Mods);
            }
            int moved = strays.Sum(s => FileOps.MoveStrayMods(s, game.Mods, conflictDir));
            return "Mods mappa " + how + ", írható (" + game.Mods + ")" + (strays.Count > 0 ? ". Áthelyezve a rossz helyről: " + moved + " mod" : "");
        }

        string ClearAttributes()
        {
            AttributeResult r = FileOps.ClearReadOnly(game.Root);
            if (r.Denied > 0 && !elevatedDone)
            {
                RunElevated(Program.ElevatedSwitch);
                AttributeResult again = FileOps.ClearReadOnly(game.Root);
                return "írásvédettség levéve rendszergazdai joggal" + (again.Denied > 0 ? ", " + again.Denied + " elemnél nem sikerült" : "");
            }
            if (r.Denied > 0) throw new UnauthorizedAccessException(r.Denied + " elemről nem lehetett levenni az írásvédettséget.");
            return r.Changed == 0 && !elevatedDone ? "egyetlen fájl vagy mappa sem volt írásvédett" : "írásvédettség levéve (" + r.Changed + " elem)";
        }

        void RunElevated(string action) { RunElevated(action, WindowsIdentity.GetCurrent().User.Value); elevatedDone = true; }

        void RunElevated(string action, string last)
        {
            BeginInvoke((Action)(() => Say("Ehhez rendszergazdai jog kell, a Windows most rákérdez.", Gold)));
            var info = new ProcessStartInfo(Application.ExecutablePath, action + " \"" + game.Root.TrimEnd('\\') + "\" \"" + last + "\"") { Verb = "runas", UseShellExecute = true };
            using (Process p = Process.Start(info))
            {
                p.WaitForExit();
                if (p.ExitCode != 0) throw new UnauthorizedAccessException("A rendszergazdai lépés nem sikerült (kód: " + p.ExitCode + ").");
            }
        }

        async Task FirstLaunch(BackupSet backup)
        {
            SetStep(5, State.Running);
            Say("", Light);
            Say("MÉG NE csatlakozz a szerverre!", Gold);
            StartGame();
            Say("Várd meg a főmenüt és a shaderek betöltését, majd lépj ki a játékból. Karaktert még ne tölts be. A program figyeli, mikor végzel.", Light);
            TimeSpan? ran = await WaitForGame("Kihagyás", true, "A játék fut. Shaderbetöltés után lépj ki belőle.");
            if (ran == null) { SetStep(5, State.Waiting); Say("A várakozást kihagytad. Csatlakozás előtt egyszer indítsd el az alapjátékot, és várd meg a shadereket.", Gold); }
            else
            {
                SetStep(5, State.Done);
                Say("✔ 5. lépés: a játék lefutott (" + Math.Max(1, (int)ran.Value.TotalMinutes) + " perc).", Good);
                if (ran.Value < TimeSpan.FromMinutes(1)) Say("Ez nagyon rövid volt. Ha nem jutottál el a főmenüig, indítsd el még egyszer az alapjátékot.", Gold);
            }
            if (!await PutSavesBack(backup)) return;
            if (ran != null) StartArcane();
            Say("Ha a hiba megmarad, nyomd meg a „Jelentés másolása” gombot, és küldd be a hibajelentő csatornába.", Light);
        }

        async Task<bool> PutSavesBack(BackupSet backup)
        {
            if (IsRunning("HogwartsLegacy")) { Say("A játék még fut, ezért a játékállásokat még nem tettem vissza. Lépj ki belőle, majd a „További lehetőségek” alatt nyomd meg a „Játékállások visszaállítása” gombot.", Gold); return false; }
            try
            {
                if (backup.SaveFiles().Count > 0) Say("✔ Játékállások visszatéve: " + await Task.Run(() => backup.RestoreSaves(user)) + " fájl.", Good);
                return true;
            }
            catch (Exception e) when (GameLocator.IsFileError(e)) { Say("✖ A játékállások visszatétele nem sikerült: " + ModReader.Anonymize(e.Message, user), Bad); return false; }
        }

        // ---- Modok kikapcsolása / Modok visszakapcsolása ----

        async Task ToggleMods()
        {
            if (game == null) { Info(NoGameText, MessageBoxIcon.Warning); return; }
            if (!await CloseRunning()) return;
            int on = ModSwitch.On(game).Count, off = ModSwitch.Off(game).Count;
            if (on == 0 && off == 0) { Info("Ebben a mappában nincsenek modok, ezért nincs mit kikapcsolni:\n" + game.Mods, MessageBoxIcon.Information); return; }

            string question = on > 0
                ? on + " mod van a játék mappájában. A kikapcsolás ide teszi át őket:\n   " + ModSwitch.OffDir(game) + "\n\nAkkor kell, ha a játék azt írja, hogy „Your mods were unable to be deactivated”, vagy ha mod nélküli karaktert szeretnél betölteni. Semmi nem törlődik.\n\nMielőtt újra csatlakozol az ArcaneMP szerverre, nyomd meg a „Modok visszakapcsolása” gombot.\n\nMehet?"
                : "Ez visszateszi a(z) " + off + " kikapcsolt modot a játék mappájába:\n   " + game.Mods + "\n\nMehet?";
            if (MessageBox.Show(this, question, Title, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            output.Clear();
            if (!await SwitchMods(on == 0)) return;
            Say(on == 0 ? "Most indítsd el az ArcaneMP-t, és csatlakozz a szerverre." : "Most indítsd el az alapjátékot, és töltsd be a karakteredet.", Light);
            if (on > 0) Say("Mielőtt újra csatlakozol az ArcaneMP szerverre, zárd be a játékot, és nyomd meg a „Modok visszakapcsolása” gombot.", Gold);
        }

        async Task<bool> SwitchMods(bool turnOn)
        {
            Func<int> work = () => turnOn ? ModSwitch.TurnOn(game) : ModSwitch.TurnOff(game);
            try
            {
                int n = await Task.Run(() =>
                {
                    try { return work(); }
                    catch (UnauthorizedAccessException) { RunElevated(Program.ElevatedModsSwitch); return work(); }
                });
                Say("✔ " + n + (turnOn ? " mod visszakapcsolva." : " mod kikapcsolva."), Good);
                int left = turnOn ? ModSwitch.LeftOver(game) : 0;
                if (left > 0) Say(left + " mod már a játékban volt, ezek másik példánya itt maradt: " + ModSwitch.OffDir(game), Gold);
                return true;
            }
            catch (Exception e) when (GameLocator.IsFileError(e) || e is Win32Exception)
            {
                Say("✖ A modok áthelyezése nem sikerült: " + ModReader.Anonymize(e.Message, user), Bad);
                Say("Zárj be minden programot, ami a mappát használhatja (játék, ArcaneMP, vírusirtó), majd nyomd meg újra a gombot. A már áthelyezett modok nem vesznek el.", Bad);
                return false;
            }
        }

        void UpdateModsButton()
        {
            try { modsButton.Text = game != null && ModSwitch.On(game).Count == 0 && ModSwitch.Off(game).Count > 0 ? ModsOnText : ModsOffText; }
            catch (Exception e) when (GameLocator.IsFileError(e)) { modsButton.Text = ModsOffText; }
        }

        // ---- Játékállások ----

        async Task Restore()
        {
            List<BackupSet> sets = await Task.Run(() => BackupSet.WithSaves(user));
            if (sets.Count == 0) { Info("Nincs visszaállítható játékállás a mentésekben.", MessageBoxIcon.Information); return; }
            if (!await CloseRunning()) return;
            BackupSet chosen = ChooseBackup(sets);
            if (chosen == null) return;
            try
            {
                int n = await Task.Run(() => chosen.RestoreSaves(user));
                Say("✔ Játékállások visszaállítva: " + n + " fájl. A mentés is megmaradt.", Good);
                Say("Ha a Steam felhőütközést jelez, válaszd a helyi fájlokat.", Light);
            }
            catch (Exception e) when (GameLocator.IsFileError(e)) { Say("✖ A visszaállítás nem sikerült: " + ModReader.Anonymize(e.Message, user), Bad); }
        }

        BackupSet ChooseBackup(List<BackupSet> sets)
        {
            using (var f = new Form { Text = "Melyik mentést állítsam vissza?", Font = Font, AutoScaleMode = AutoScaleMode.Dpi, AutoScaleDimensions = new SizeF(96, 96), ClientSize = new Size(520, 280), StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog, MinimizeBox = false, MaximizeBox = false, ShowIcon = false })
            {
                var box = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false };
                foreach (BackupSet s in sets)
                {
                    List<FileInfo> files = s.SaveFiles();
                    box.Items.Add(Path.GetFileName(s.Dir) + "   " + files.Count + " játékállás, utolsó: " + files.Max(x => x.LastWriteTime).ToString("yyyy.MM.dd. HH:mm"));
                }
                box.SelectedIndex = 0;
                var row = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(6) };
                var cancel = new Button { Text = "Mégse", DialogResult = DialogResult.Cancel, AutoSize = true };
                var ok = new Button { Text = "Visszaállítás", DialogResult = DialogResult.OK, AutoSize = true };
                row.Controls.Add(cancel); row.Controls.Add(ok);
                f.Controls.Add(box); f.Controls.Add(row);
                f.AcceptButton = ok; f.CancelButton = cancel;
                return f.ShowDialog(this) == DialogResult.OK && box.SelectedIndex >= 0 ? sets[box.SelectedIndex] : null;
            }
        }

        // ---- Segédek ----

        /// <summary>Rákérdezés után bezárja a játékot és az ArcaneMP-t: előbb szabályosan, és ha nem reagál, kényszerítve.</summary>
        async Task<bool> CloseRunning()
        {
            string[] running = BlockingProcesses.Where(IsRunning).ToArray();
            if (running.Length == 0) return true;
            if (MessageBox.Show(this, "Ez még fut: " + string.Join(", ", running) + "\n\nNyitva tartja a modok fájljait, ezért be kell zárni. Ami a játékban nincs elmentve, elvész.\n\nBezárjam most?", Title, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return false;

            Say("A játék és az ArcaneMP bezárása...", Light);
            await Task.Run(() => { foreach (string name in running) Close(name); });
            while (true)
            {
                running = BlockingProcesses.Where(IsRunning).ToArray();
                if (running.Length == 0) return true;
                if (MessageBox.Show(this, "Nem sikerült bezárni: " + string.Join(", ", running) + "\n\nZárd be kézzel (ha kell, a Feladatkezelőben), majd nyomd meg az Ismét gombot.", Title, MessageBoxButtons.RetryCancel, MessageBoxIcon.Warning) != DialogResult.Retry) return false;
            }
        }

        static void Close(string name)
        {
            foreach (Process p in Process.GetProcessesByName(name))
                using (p)
                    try
                    {
                        if (p.CloseMainWindow() && p.WaitForExit(8000)) continue;
                        p.Kill();
                        p.WaitForExit(5000);
                    }
                    catch (Exception e) when (e is Win32Exception || e is InvalidOperationException) { }
        }

        static bool IsRunning(string name)
        {
            Process[] ps = Process.GetProcessesByName(name);
            foreach (Process p in ps) p.Dispose();
            return ps.Length > 0;
        }

        async Task Guard(Func<Task> action)
        {
            if (busy) return;
            busy = true;
            Button[] all = { gameBrowse, arcaneBrowse, readButton, fixButton, fullButton, modsButton, deleteButton, restoreButton };
            foreach (Button b in all) b.Enabled = false;
            try { await action(); }
            catch (Exception e) when (GameLocator.IsFileError(e) || e is Win32Exception) { Say("✖ Hiba: " + ModReader.Anonymize(e.Message, user), Bad); }
            finally { busy = false; foreach (Button b in all) b.Enabled = true; UpdateModsButton(); }
        }

        void BrowseGame()
        {
            string dir = PickFolder("Válaszd ki a Hogwarts Legacy mappát (amiben a Phoenix mappa van)", game == null ? null : game.Root);
            if (dir == null) return;
            GameInstall g = GameLocator.FromUserChoice(dir, installs);
            if (g == null) Info("Ebben a mappában nem találom a játékot. Azt a mappát válaszd, amiben a Phoenix mappa van.", MessageBoxIcon.Warning);
            else SetGame(g);
        }

        async void BrowseArcane()
        {
            string dir = PickFolder("Válaszd ki azt a mappát, amiben az ArcaneMPLauncher.exe van", arcaneDir);
            if (dir == null) return;
            string hit = new[] { dir, Path.Combine(dir, "client"), Path.GetDirectoryName(dir) }.FirstOrDefault(ArcaneLocator.IsClientDir);
            if (hit == null) { Info("Ebben a mappában nincs ArcaneMPLauncher.exe.", MessageBoxIcon.Warning); return; }
            SetArcane(hit);
            await Guard(() => { output.Clear(); return ReadReport(); });
        }

        string PickFolder(string text, string start)
        {
            using (var d = new FolderBrowserDialog { Description = text, ShowNewFolderButton = false, SelectedPath = start ?? "" })
                return d.ShowDialog(this) == DialogResult.OK ? d.SelectedPath : null;
        }

        void SetGame(GameInstall g) { game = g; gameBox.Text = g == null ? "nem találtam meg, add meg kézzel" : g.Root + "   (" + g.Source + ")"; UpdateModsButton(); }
        void SetArcane(string dir) { arcaneDir = dir; arcaneBox.Text = dir ?? "nem találtam meg, add meg kézzel"; }

        void SetStep(int i, State s)
        {
            steps[i].Text = (s == State.Done ? "✔ " : s == State.Failed ? "✖ " : s == State.Running ? "► " : "○ ") + stepNames[i];
            steps[i].ForeColor = s == State.Done ? Good : s == State.Failed ? Bad : s == State.Running ? Gold : Dim;
        }

        void Say(string text, Color color)
        {
            output.SelectionStart = output.TextLength;
            output.SelectionColor = color;
            output.AppendText(text + "\n");
            output.ScrollToCaret();
        }

        void Info(string text, MessageBoxIcon icon) { MessageBox.Show(this, text, Title, MessageBoxButtons.OK, icon); }

        TextBox PathRow(TableLayoutPanel t, int row, string label, out Button browse)
        {
            t.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 0, 10, 0) }, 0, row);
            var box = new TextBox { ReadOnly = true, BackColor = Panel, ForeColor = Light, BorderStyle = BorderStyle.FixedSingle, Anchor = AnchorStyles.Left | AnchorStyles.Right, Text = "keresés...", TabStop = false };
            t.Controls.Add(box, 1, row);
            browse = MakeButton("Tallózás...", false);
            browse.Margin = new Padding(8, 3, 0, 3);
            t.Controls.Add(browse, 2, row);
            return box;
        }

        static Button MakeButton(string text, bool primary)
        {
            var b = new Button { Text = text, AutoSize = true, FlatStyle = FlatStyle.Flat, Padding = new Padding(8, 3, 8, 3), Margin = new Padding(0, 0, 8, 8), BackColor = primary ? Gold : Panel, ForeColor = primary ? Color.Black : Light, UseVisualStyleBackColor = false };
            b.FlatAppearance.BorderColor = primary ? Gold : Color.FromArgb(84, 78, 104);
            return b;
        }
    }
}
