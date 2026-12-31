using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ModHibajavito
{
    /// <summary>A Windows „Mappákhoz való hozzáférés szabályozása” (zsarolóprogram-védelem). Amíg tiltja az ArcaneMP-t, a letöltött modok nem kerülhetnek a Dokumentumok mappába, és a modkönyvtár nem töltődik be.</summary>
    public static class FolderProtection
    {
        const string Settings = @"Microsoft\Windows Defender\Windows Defender Exploit Guard\Controlled Folder Access";
        static readonly string[] Keys = { @"SOFTWARE\Policies\" + Settings, @"SOFTWARE\" + Settings }; // a policy overrides the local setting

        public static bool On()
        {
            object value = Keys.Select(k => Read(k, "EnableControlledFolderAccess")).FirstOrDefault(v => v != null);
            return value is int && (int)value == 1; // 1 = be van kapcsolva; a többi érték csak naplóz, vagy a lemezszektorokat védi
        }

        /// <summary>A Dokumentumok mappába író programok: az ArcaneMP, a játék és ez a program.</summary>
        public static List<string> Programs(GameInstall game, string arcaneDir)
        {
            var exes = new List<string>();
            if (arcaneDir != null) exes.Add(Path.Combine(arcaneDir, "ArcaneMPLauncher.exe"));
            if (game != null) exes.AddRange(new[] { Path.Combine(game.Root, "HogwartsLegacy.exe"), Path.Combine(game.Phoenix, "Binaries", "Win64", "HogwartsLegacy.exe") });
            exes.Add(Application.ExecutablePath);
            return exes.Select(Path.GetFullPath).Where(File.Exists).ToList();
        }

        public static List<string> Blocked(GameInstall game, string arcaneDir)
        {
            if (!On()) return new List<string>();
            var allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string k in Keys)
            {
                try
                {
                    using (RegistryKey key = Registry.LocalMachine.OpenSubKey(k + @"\AllowedApplications"))
                        if (key != null) allowed.UnionWith(key.GetValueNames().Select(Environment.ExpandEnvironmentVariables));
                }
                catch (Exception e) when (GameLocator.IsFileError(e)) { allowed.UnionWith(Remembered()); } // az újabb Windows csak rendszergazdának mutatja meg a listát
            }
            return Programs(game, arcaneDir).Where(p => !allowed.Contains(p)).ToList();
        }

        /// <summary>Felveszi a programokat az engedélyezettek közé. Rendszergazdai jog kell hozzá; maga a védelem bekapcsolva marad.</summary>
        public static bool Allow(IEnumerable<string> programs)
        {
            var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
                "-NoProfile -NonInteractive -Command \"Add-MpPreference -ControlledFolderAccessAllowedApplications ($env:MODFIX_ALLOW -split '\\|') -ErrorAction Stop\"") { UseShellExecute = false, CreateNoWindow = true };
            info.EnvironmentVariables["MODFIX_ALLOW"] = string.Join("|", programs); // az útvonalak változóban mennek át, így a bennük lévő különleges karakterek nem módosíthatják a parancsot
            using (Process p = Process.Start(info)) return p.WaitForExit(60000) && p.ExitCode == 0;
        }

        const string Memory = @"Software\HogwartsLegacyModFixer", MemoryValue = "AllowedPrograms";

        static string[] Remembered()
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(Memory)) return (key == null ? null : key.GetValue(MemoryValue) as string[]) ?? new string[0];
        }

        public static void Remember(IEnumerable<string> programs)
        {
            try { using (RegistryKey key = Registry.CurrentUser.CreateSubKey(Memory)) key.SetValue(MemoryValue, Remembered().Union(programs, StringComparer.OrdinalIgnoreCase).ToArray(), RegistryValueKind.MultiString); }
            catch (Exception e) when (GameLocator.IsFileError(e)) { }
        }

        static object Read(string path, string value)
        {
            try { using (RegistryKey key = Registry.LocalMachine.OpenSubKey(path)) return key == null ? null : key.GetValue(value); }
            catch (Exception e) when (GameLocator.IsFileError(e)) { return null; }
        }

        public static bool OnOneDrive(UserFolders user)
        {
            string root = Environment.GetEnvironmentVariable("OneDrive");
            return !string.IsNullOrEmpty(root) && user.Documents.StartsWith(root.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
        }

        public static bool OneDriveRunning() { return Process.GetProcessesByName("OneDrive").Length > 0; }

        public static string OneDriveExe(UserFolders user)
        {
            return new[] { user.LocalAppData, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles) }
                .SelectMany(d => new[] { Path.Combine(d, "Microsoft", "OneDrive", "OneDrive.exe"), Path.Combine(d, "Microsoft OneDrive", "OneDrive.exe") }).FirstOrDefault(File.Exists);
        }
    }
}
