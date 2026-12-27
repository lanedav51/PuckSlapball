using System;
using System.Collections.Generic;
using HarmonyLib;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Slapball.Server
{
    /// <summary>Tells the players who have the client mod what's going on. A client says hello first, so nobody else is sent anything.</summary>
    internal static class Net
    {
        private static CustomMessagingManager manager;
        private static readonly HashSet<ulong> listeners = new HashSet<ulong>();
        private static readonly List<ulong> gone = new List<ulong>();
        private static float nextState;

        public static void Tick()
        {
            var nm = NetworkManager.Singleton;
            var current = nm != null && nm.IsListening && nm.IsServer ? nm.CustomMessagingManager : null;
            if (current != manager)
            {
                manager = current;
                listeners.Clear();
                manager?.RegisterNamedMessageHandler(Protocol.Hello, OnHello);
                manager?.RegisterNamedMessageHandler(Protocol.Hands, OnHands);
                manager?.RegisterNamedMessageHandler(Protocol.Menu, OnAsk);
            }
            if (manager != null && Match.On && Time.unscaledTime >= nextState) SendState();
        }

        public static void Dispose()
        {
            manager?.UnregisterNamedMessageHandler(Protocol.Hello);
            manager?.UnregisterNamedMessageHandler(Protocol.Hands);
            manager?.UnregisterNamedMessageHandler(Protocol.Menu);
            manager = null;
            listeners.Clear();
        }

        private static void OnHello(ulong sender, FastBufferReader reader)
        {
            listeners.Add(sender);
            SendState();
            if (Match.Stage == Stage.Ready && Match.Pitcher != null) SendBall(new BallNote { What = BallEvent.Held, By = Match.Pitcher.Id });
        }

        /// <summary>The throw button, the pitch and the bat they've chosen, and whether they want to bat from the other side.</summary>
        private static void OnHands(ulong sender, FastBufferReader reader)
        {
            reader.ReadValueSafe(out byte grip); reader.ReadValueSafe(out byte sort); reader.ReadValueSafe(out byte bat); reader.ReadValueSafe(out bool swap);
            Match.Choose(sender, sort, bat, swap);
            if (grip <= (byte)Grip.Dropped) Match.Hold(sender, (Grip)grip);
        }

        private static void OnAsk(ulong sender, FastBufferReader r)
        {
            r.ReadValueSafe(out byte what); r.ReadValueSafe(out byte kind); r.ReadValueSafe(out byte innings); r.ReadValueSafe(out bool blueFirst); r.ReadValueSafe(out byte hitting);
            if (what > (byte)Ask.Skip || kind > (byte)GameKind.Strikeouts) return;
            Match.Asked(sender, (Ask)what, new Setup { Kind = (GameKind)kind, Innings = innings, BlueFirst = blueFirst, Hitting = hitting });
        }

        /// <summary>They have the client mod.</summary>
        public static bool Hears(ulong id) => listeners.Contains(id);

        public static void SendState()
        {
            nextState = Time.unscaledTime + 0.5f;
            if (manager == null || listeners.Count == 0) return;
            var b = Match.Book;
            // The sides stay as they were until the last out of a half has been seen.
            bool held = Match.Stage == Stage.Result && b.SideChanged && !b.Over;
            var roles = new Dictionary<ulong, Role>();
            var bats = new Dictionary<ulong, byte>();
            foreach (var s in Match.Skaters) if (s.Placed) { roles[s.Id] = s.Role; bats[s.Id] = (byte)s.Bat; }
            byte B(int n) => (byte)Mathf.Clamp(n, 0, 255);
            using var w = Protocol.Write(new Snapshot
            {
                Stage = Match.Stage, Ground = Field.Ground, Inning = B(held && !b.Bottom ? b.Inning - 1 : b.Inning), Innings = B(b.Innings),
                Balls = B(b.Balls), Strikes = B(b.Strikes), Outs = B(held ? 3 : b.Outs), Bases = B(b.Bases), Red = B(b.Red), Blue = B(b.Blue),
                BlueBats = held ? !b.BlueBats : b.BlueBats, BlueFirst = b.BlueFirst, Practice = b.Practice,
                Kind = Match.Setup.Kind, Hitting = Match.Setup.Hitting, Chooser = Match.Chooser, Entries = new List<Entry>(Match.Entries).ToArray(),
                Batter = Match.Batter != null ? Match.Batter.Id : Protocol.Nobody,
                Pitcher = Match.Pitcher != null ? Match.Pitcher.Id : Protocol.Nobody,
                Roles = roles, Bats = bats, Computer = Match.ComputerSide, Level = (ushort)Mathf.Clamp(Match.ComputerRating, 0, 9999), Tired = B(Mathf.RoundToInt(Match.Tired * 100f)),
                Line = b.Line.ConvertAll(n => B(n)).ToArray(),
            });
            Send(w);
        }

        public static void SendBall(in BallNote note)
        {
            using var w = Protocol.Write(note);
            Send(w);
        }

        public static void SendCall(in CallNote note)
        {
            using var w = Protocol.Write(note);
            Send(w);
        }

        private static void Send(FastBufferWriter w)
        {
            var nm = NetworkManager.Singleton;
            if (manager == null || nm == null) return;
            gone.Clear();
            foreach (ulong id in listeners)
            {
                if (nm.ConnectedClients.ContainsKey(id)) manager.SendNamedMessage(Protocol.Down, id, w);
                else gone.Add(id);
            }
            foreach (ulong id in gone) listeners.Remove(id);
        }
    }

    /// <summary>/ball, taken before the game mode answers "Unknown command".</summary>
    [HarmonyPatch(typeof(ChatCommandRouter), nameof(ChatCommandRouter.Route))]
    internal static class Commands
    {
        private static bool Prefix(Player player, string name, string[] args)
        {
            if (player == null || (name != "/ball" && name != "/slapball")) return true;
            try { Run(player, args ?? Array.Empty<string>()); }
            catch (Exception e) { Log.Exception(e); Tell(player, "That didn't work: " + e.Message); }
            return false;
        }

        private static void Run(Player player, string[] args)
        {
            string what = args.Length > 0 ? args[0].ToLowerInvariant() : "help", more = args.Length > 1 ? args[1].ToLowerInvariant() : null;
            switch (what)
            {
                case "help":
                    Tell(player, "/ball pitch (take the mound), field (leave it), hand (switch sides), rating, best (your challenge records). Admins: menu, on, off, practice (or practice pitch), derby, strikeouts, innings (number), level (1 to 1300, or 0 to match the players), set (name, value)");
                    return;
                case "pitch":
                    Tell(player, Match.On ? Match.TakeMound(player) : "There's no game on.");
                    return;
                case "rating":
                    Tell(player, $"You're rated {Ratings.Of(player)}: {Rating.Title(Ratings.Of(player))}.");
                    return;
                case "field":
                    Match.LeaveMound(player);
                    return;
                case "hand":
                    Match.Swap(player.OwnerClientId);
                    return;
                case "best":
                    Tell(player, $"Your best: {Records.Of(player, GameKind.Derby)} home runs in the derby, {Records.Of(player, GameKind.Strikeouts)} strikeouts of {Challenge.Goes}.");
                    return;
            }
            var nm = NetworkManager.Singleton;
            if (!player.IsServerAdmin && !(nm.IsHost && player.OwnerClientId == nm.LocalClientId))
            {
                Tell(player, "Only the host or an admin can do that. Try /ball help.");
                return;
            }
            switch (what)
            {
                case "on":
                case "menu":
                case "restart":
                    Match.Start();
                    if (!Match.On) Tell(player, "The rink hasn't loaded yet. Try again in a moment.");
                    break;
                case "practice": Match.Start(new Setup { Hitting = Match.HowHard, Kind = more == "pitch" ? GameKind.Pitching : GameKind.Hitting }); break;
                case "derby": Match.Start(new Setup { Hitting = Match.HowHard, Kind = GameKind.Derby }); break;
                case "strikeouts": Match.Start(new Setup { Hitting = Match.HowHard, Kind = GameKind.Strikeouts }); break;
                case "off": Match.TurnOff(); break;
                case "innings":
                    Tell(player, Rules.Set(nameof(RulesConfig.Innings), more) + (more != null ? ". It's what the menu starts on." : ""));
                    break;
                case "level":
                    Tell(player, Rules.Set(nameof(RulesConfig.ComputerLevel), more) + (more != null ? ", from the next game." : ""));
                    break;
                case "set": Tell(player, more == null ? "/ball set, then a name from Slapball/server.json, then a value" : Rules.Set(more, args.Length > 2 ? args[2] : null)); break;
                default: Tell(player, $"I don't know /ball {what}. Try /ball help."); break;
            }
        }

        private static void Tell(Player player, string message)
        {
            var chat = Managers.Chat;
            if (chat != null) chat.Server_SendChatMessage("<b>[Slapball]</b> " + message, "#9fd8ff", player.OwnerClientId);
        }
    }
}
