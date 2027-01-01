using System;
using System.IO;
using System.Security.Principal;
using System.Windows.Forms;

namespace ModHibajavito
{
    static class Program
    {
        public const string ElevatedSwitch = "--rendszergazda-javitas", ElevatedModsSwitch = "--rendszergazda-modok", ElevatedAllowSwitch = "--rendszergazda-engedely", ElevatedForeignSwitch = "--rendszergazda-idegen", ElevatedAccessSwitch = "--rendszergazda-jog";

        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length == 3 && (args[0] == ElevatedSwitch || args[0] == ElevatedModsSwitch || args[0] == ElevatedForeignSwitch || args[0] == ElevatedAccessSwitch)) return RunElevated(args[0], args[1], args[2]);
            if (args.Length == 3 && args[0] == ElevatedAllowSwitch) return AllowPrograms(args[1], args[2]);

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm(args.Length == 1 && args[0] == Updater.UpdatedSwitch));
            return 0;
        }

        /// <summary>A 2. és 4. lépés rendszergazdaként. Csak a játék mappájához nyúl, a felhasználó mappáihoz nem.</summary>
        static int RunElevated(string action, string root, string sid)
        {
            try
            {
                if (!GameLocator.IsGameRoot(root)) return 2;
                var game = new GameInstall { Root = root };
                if (action == ElevatedAccessSwitch)
                {
                    string[] part = sid.Split('|');
                    FileOps.GiveAccess(part[1], part[2], new SecurityIdentifier(part[0]));
                    return 0;
                }
                if (action == ElevatedForeignSwitch) { GameLocator.SetAsideForeign(game); return 0; }
                FileOps.EnsureModsFolder(game);
                FileOps.GrantModify(game.Mods, new SecurityIdentifier(sid));
                if (action == ElevatedModsSwitch)
                {
                    // Ezután a felhasználó rendszergazdai jog nélkül is áthelyezheti a modokat.
                    Directory.CreateDirectory(ModSwitch.OffDir(game));
                    FileOps.GrantModify(ModSwitch.OffDir(game), new SecurityIdentifier(sid));
                    return 0;
                }
                return FileOps.ClearReadOnly(root).Denied == 0 ? 0 : 3;
            }
            catch (Exception e) when (GameLocator.IsFileError(e))
            {
                if (action != ElevatedAccessSwitch) MessageBox.Show(e.Message, "Hogwarts Legacy mod hibajavító", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }

        /// <summary>Engedélyezi az ArcaneMP-t, a játékot és ezt a programot a zsarolóprogram-védelemben. Mást nem módosít.</summary>
        static int AllowPrograms(string root, string arcaneDir)
        {
            if (!GameLocator.IsGameRoot(root)) return 2;
            try { return FolderProtection.Allow(FolderProtection.Programs(new GameInstall { Root = root }, ArcaneLocator.IsClientDir(arcaneDir) ? arcaneDir : null)) ? 0 : 3; }
            catch (Exception e) when (GameLocator.IsFileError(e) || e is System.ComponentModel.Win32Exception) { return 1; }
        }
    }
}
