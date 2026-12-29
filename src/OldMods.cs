using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ModHibajavito
{
    /// <summary>Törli a modok régi példányait, de csak ott, ahol megvan ugyanaz vagy egy újabb, teljes példány. A mentésekhez és a Phoenix\Mods modjaihoz nem nyúl.</summary>
    public static class OldMods
    {
        public sealed class Result { public int Deleted, Failed; public long Bytes; }

        /// <summary>A törölhető mappák: régebbi letöltések, korábbi mentésekben maradt modok, valamint a lecserélt vagy hibás modok, amelyek azóta újra megvannak.</summary>
        public static List<string> Find(LogResult log, UserFolders user, GameInstall game)
        {
            string backups = user.BackupRoot + Path.DirectorySeparatorChar;
            List<string> roots = ModStager.CacheRoots(user, game, log == null ? new List<string>() : log.CacheRoots);
            List<string> live = roots.Where(r => !r.StartsWith(backups, StringComparison.OrdinalIgnoreCase)).ToList();
            var old = new List<string>();

            // Az ArcaneMP mindig a mod legújabb fájlját telepíti, ezért a régebbi letöltés fölösleges.
            foreach (string root in live) old.AddRange(Outdated(root, ModStager.Cached(new[] { root }), false));
            Dictionary<string, CachedMod> cached = ModStager.Cached(live);
            foreach (string root in roots.Except(live)) old.AddRange(Outdated(root, cached, true));

            var complete = new HashSet<string>(cached.Values.Select(c => c.Folder), StringComparer.OrdinalIgnoreCase);
            if (Directory.Exists(game.Mods))
                complete.UnionWith(Directory.GetDirectories(game.Mods).Where(d => ModStager.PluginDir(d) != null).Select(Path.GetFileName));
            IEnumerable<string> replaced = Subfolders(user.BackupRoot).Select(b => Path.Combine(b, "Mods_lecserelt")).Concat(Subfolders(ModSwitch.OldDir(game)));
            old.AddRange(replaced.SelectMany(Subfolders).Where(d => complete.Contains(Path.GetFileName(d))));
            return old;
        }

        static IEnumerable<string> Outdated(string root, Dictionary<string, CachedMod> newest, bool sameToo)
        {
            foreach (string dir in Subfolders(root))
            {
                string id; decimal file; CachedMod best;
                if (ModStager.SplitCacheName(dir, out id, out file) && newest.TryGetValue(id, out best) && (best.FileId > file || sameToo && best.FileId == file)) yield return dir;
            }
        }

        static string[] Subfolders(string dir) { return Directory.Exists(dir) ? Directory.GetDirectories(dir) : new string[0]; }

        public static Result Delete(IEnumerable<string> dirs)
        {
            var r = new Result();
            foreach (string dir in dirs.Where(Directory.Exists))
            {
                try
                {
                    long bytes = FileOps.Measure(dir).Bytes;
                    FileOps.ClearReadOnly(dir);
                    Directory.Delete(dir, true);
                    r.Bytes += bytes;
                    r.Deleted++;
                }
                catch (Exception e) when (GameLocator.IsFileError(e)) { r.Failed++; }
            }
            return r;
        }

        /// <summary>Mennyi hely kell a be nem fért letöltésekhez, vagy null, ha már elférnek.</summary>
        public static string Shortage(LogResult log, UserFolders user, GameInstall game)
        {
            if (log == null || log.NoSpace.Count == 0) return null;
            Dictionary<string, CachedMod> cached = ModStager.Cached(ModStager.CacheRoots(user, game, log.CacheRoots));
            foreach (var drive in log.NoSpace.GroupBy(n => Path.GetPathRoot(n.Dir), StringComparer.OrdinalIgnoreCase))
            {
                CachedMod have;
                long need = drive.Where(n => n.Id == null || !cached.TryGetValue(n.Id, out have) || have.FileId < n.FileId).Sum(n => n.Bytes); // a hiba óta már letöltődött
                long free;
                try { free = new DriveInfo(drive.Key).AvailableFreeSpace; }
                catch (Exception e) when (GameLocator.IsFileError(e)) { continue; }
                if (need > free) return "Meghajtó: " + drive.Key.TrimEnd('\\', '/') + ", kell: " + FileOps.HumanSize(need) + ", szabad: " + FileOps.HumanSize(free);
            }
            return null;
        }

        /// <summary>Igaz, ha a letöltött modok mentése mellett nem férne el az új letöltés.</summary>
        public static bool TooTightToKeep(string cache, LogResult log, UserFolders user, GameInstall game)
        {
            if (!Directory.Exists(cache)) return false;
            long needed = FileOps.Measure(cache).Bytes + (1L << 30);
            List<string> old = Find(log, user, game);
            return new[] { cache, user.BackupRoot }.Select(Path.GetPathRoot).Any(drive =>
                new DriveInfo(drive).AvailableFreeSpace + old.Where(o => string.Equals(Path.GetPathRoot(o), drive, StringComparison.OrdinalIgnoreCase)).Sum(o => FileOps.Measure(o).Bytes) < needed);
        }
    }
}
