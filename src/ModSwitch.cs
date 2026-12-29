using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ModHibajavito
{
    /// <summary>Ki- és bekapcsolja a telepített modokat: áthelyezi őket a Phoenix\Mods és egy mellette lévő mappa között. Semmit nem töröl.</summary>
    public static class ModSwitch
    {
        const string OldCopies = "_old";

        public static string OffDir(GameInstall game) { return Path.Combine(game.Phoenix, "ModFixer-DisabledMods"); } // a program magyar és angol változatában ugyanez a név

        internal static string OldDir(GameInstall game) { return Path.Combine(OffDir(game), OldCopies); }

        public static List<string> On(GameInstall game) { return Names(game.Mods); }

        /// <summary>Azok a kikapcsolt modok, amelyek most nincsenek a Phoenix\Mods mappában.</summary>
        public static List<string> Off(GameInstall game) { return Names(OffDir(game)).Except(On(game), StringComparer.OrdinalIgnoreCase).ToList(); }

        public static int TurnOff(GameInstall game)
        {
            string off = OffDir(game);
            Prepare(game);
            List<string> names = On(game);
            string old = Path.Combine(off, OldCopies, DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss"));
            foreach (string name in names)
            {
                string target = Path.Combine(off, name);
                if (Exists(target)) Move(target, Path.Combine(old, name)); // a legújabb példány marad használatban, a régebbit félreteszi
                Move(Path.Combine(game.Mods, name), target);
            }
            return names.Count;
        }

        public static int TurnOn(GameInstall game)
        {
            string off = OffDir(game);
            FileOps.EnsureModsFolder(game);
            Prepare(game);
            List<string> names = Off(game);
            foreach (string name in names) Move(Path.Combine(off, name), Path.Combine(game.Mods, name));
            if (!Directory.EnumerateFileSystemEntries(off).Any()) Directory.Delete(off);
            return names.Count;
        }

        /// <summary>Végleg félreteszi a modokat, hogy az ArcaneMP elölről telepíthesse őket.</summary>
        public static int SetAside(GameInstall game, IEnumerable<string> names)
        {
            List<string> present = names.Where(n => Exists(Path.Combine(game.Mods, n))).ToList();
            string old = Path.Combine(OffDir(game), OldCopies, DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss"));
            foreach (string name in present) Move(Path.Combine(game.Mods, name), Path.Combine(old, name));
            return present.Count;
        }

        /// <summary>Azok a kikapcsolt példányok, amelyek azért maradtak itt, mert a játékban már megvolt a mod.</summary>
        public static int LeftOver(GameInstall game) { return Names(OffDir(game)).Count; }

        public static void Prepare(GameInstall game)
        {
            Directory.CreateDirectory(OffDir(game));
            FileOps.ProbeWrite(OffDir(game)); // a hiányzó írási jognak itt kell kiderülnie, mielőtt bármi átkerülne
            FileOps.ProbeWrite(game.Mods);
        }

        static List<string> Names(string dir)
        {
            if (!Directory.Exists(dir)) return new List<string>();
            return Directory.GetFileSystemEntries(dir).Select(Path.GetFileName).Where(n => n != OldCopies).ToList();
        }

        static bool Exists(string path) { return Directory.Exists(path) || File.Exists(path); }

        static void Move(string from, string to)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(to));
            if (Directory.Exists(from)) Directory.Move(from, to); else File.Move(from, to);
        }
    }
}
