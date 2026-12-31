using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace ModHibajavito
{
    /// <summary>Lecseréli ezt a programot a GitHubon lévő legújabb változatra, és újraindítja. Induláskor egyszer fut le, minden más előtt.</summary>
    public static class Updater
    {
        public const string Page = "https://github.com/GraceLutz/ArcaneMPModsfixer";
        const string Download = "https://raw.githubusercontent.com/GraceLutz/ArcaneMPModsfixer/main/HogwartsLegacy-ModHibajavito.exe";
        public const string UpdatedSwitch = "--updated";

        static readonly AssemblyName Self = Assembly.GetExecutingAssembly().GetName();

        public static string Current { get { return Self.Version.ToString(3); } }

        public static byte[] Fetch()
        {
            using (var web = new WebClient()) return web.DownloadData(Download);
        }

        /// <summary>A letöltött változat száma, ha ez a program az, és újabb a futónál, különben null.</summary>
        public static string NewerVersion(byte[] program)
        {
            string temp = Path.Combine(Path.GetTempPath(), "ModFixer_" + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                File.WriteAllBytes(temp, program);
                AssemblyName found = AssemblyName.GetAssemblyName(temp);
                return found.Name == Self.Name && found.Version > Self.Version ? found.Version.ToString(3) : null;
            }
            finally { File.Delete(temp); }
        }

        /// <summary>A futó programot átnevezni lehet, felülírni nem. Ha az új nem indul el, visszakerül a régi.</summary>
        public static void ReplaceAndStart(byte[] program)
        {
            string exe = Application.ExecutablePath, fresh = exe + ".new", old = exe + ".old";
            try
            {
                File.WriteAllBytes(fresh, program);
                File.Delete(old);
                File.Move(exe, old);
                try
                {
                    File.Move(fresh, exe);
                    Process.Start(new ProcessStartInfo(exe, UpdatedSwitch) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(exe) });
                }
                catch
                {
                    File.Delete(exe);
                    File.Move(old, exe);
                    throw;
                }
            }
            finally { File.Delete(fresh); }
        }

        /// <summary>Törli az előző változatot, miután kilépett.</summary>
        public static void DeleteOld()
        {
            string old = Application.ExecutablePath + ".old";
            for (int i = 0; i < 20 && File.Exists(old); i++)
            {
                try { File.Delete(old); }
                catch (Exception e) when (GameLocator.IsFileError(e)) { Thread.Sleep(500); }
            }
        }
    }
}
