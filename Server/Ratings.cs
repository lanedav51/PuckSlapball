using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;

namespace Slapball.Server
{
    /// <summary>Everyone's rating by Steam id, in Slapball/ratings.json.</summary>
    internal static class Ratings
    {
        private static Dictionary<string, int> known;
        private static string FilePath => Path.Combine(Path.GetFullPath("."), "Slapball", "ratings.json");

        public static int Of(Player p)
        {
            Load();
            string id = p.SteamId;
            return !string.IsNullOrEmpty(id) && known.TryGetValue(id, out int r) ? r : 0;
        }

        public static void Set(Player p, int rating)
        {
            if (p.IsBot || string.IsNullOrEmpty(p.SteamId)) return;
            Load();
            known[p.SteamId] = rating;
        }

        private static void Load()
        {
            if (known != null) return;
            known = new Dictionary<string, int>();
            try { if (File.Exists(FilePath)) known = JsonConvert.DeserializeObject<Dictionary<string, int>>(File.ReadAllText(FilePath)) ?? known; }
            catch (Exception e)
            {
                Log.Warn($"Couldn't read {FilePath}: {e.Message}. Starting afresh, with the old one kept beside it.");
                try { File.Copy(FilePath, FilePath + ".bad", true); } catch (Exception) { }
            }
        }

        public static void Save()
        {
            if (known == null || known.Count == 0) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                File.WriteAllText(FilePath, JsonConvert.SerializeObject(known, Formatting.Indented));
            }
            catch (Exception e) { Log.Warn($"Couldn't save {FilePath}: {e.Message}"); }
        }
    }

    /// <summary>Everyone's best at the challenges, in Slapball/records.json.</summary>
    internal static class Records
    {
        private static Dictionary<string, int> known;
        private static string FilePath => Path.Combine(Path.GetFullPath("."), "Slapball", "records.json");
        private static string Key(Player p, GameKind kind) => p.SteamId.ToString() + " " + kind;

        public static int Of(Player p, GameKind kind)
        {
            if (known == null)
            {
                known = new Dictionary<string, int>();
                try { if (File.Exists(FilePath)) known = JsonConvert.DeserializeObject<Dictionary<string, int>>(File.ReadAllText(FilePath)) ?? known; }
                catch (Exception e) { Log.Warn($"Couldn't read {FilePath}: {e.Message}"); }
            }
            return known.TryGetValue(Key(p, kind), out int n) ? n : 0;
        }

        public static bool Beat(Player p, GameKind kind, int score, out int was)
        {
            was = Of(p, kind);
            if (p.IsBot || string.IsNullOrEmpty(p.SteamId) || score <= was) return false;
            known[Key(p, kind)] = score;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                File.WriteAllText(FilePath, JsonConvert.SerializeObject(known, Formatting.Indented));
            }
            catch (Exception e) { Log.Warn($"Couldn't save {FilePath}: {e.Message}"); }
            return true;
        }
    }
}
