using System;
using System.IO;
using System.Security.Principal;
using System.Windows.Forms;

namespace ModHibajavito
{
    static class Program
    {
        public const string ElevatedSwitch = "--rendszergazda-javitas";

        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length == 3 && args[0] == ElevatedSwitch) return RunElevated(args[1], args[2]);

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
            return 0;
        }

        /// <summary>A 2. és 4. lépés rendszergazdaként. Csak a játék mappájához nyúl, a felhasználó mappáihoz nem.</summary>
        static int RunElevated(string root, string sid)
        {
            try
            {
                if (!GameLocator.IsGameRoot(root)) return 2;
                var game = new GameInstall { Root = root };
                FileOps.EnsureModsFolder(game);
                FileOps.GrantModify(game.Mods, new SecurityIdentifier(sid));
                return FileOps.ClearReadOnly(root).Denied == 0 ? 0 : 3;
            }
            catch (Exception e) when (GameLocator.IsFileError(e))
            {
                MessageBox.Show(e.Message, "Hogwarts Legacy mod hibajavító", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }
    }
}
