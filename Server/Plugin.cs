using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using HarmonyLib;
using Newtonsoft.Json;
using UnityEngine;

namespace Slapball.Server
{
    /// <summary>
    /// Entry point of the server mod. It runs the whole game: the park's colliders, the ball, the bat, pitching, fielding
    /// and the score. It does nothing on a client that has joined someone else's server.
    /// </summary>
    public class SlapballServerPlugin : IPuckPlugin
    {
        private const string HarmonyId = "com.jyfrl.slapball.server";
        private Harmony harmony;
        private GameObject host;

        public bool OnEnable()
        {
            try
            {
                Rules.Load();
                harmony = new Harmony(HarmonyId);
                foreach (var type in AccessTools.GetTypesFromAssembly(typeof(SlapballServerPlugin).Assembly))
                {
                    if (!type.IsDefined(typeof(HarmonyPatch), false)) continue;
                    try { harmony.CreateClassProcessor(type).Patch(); }
                    catch (Exception e) { Log.Warn($"Couldn't apply {type.Name} (a game update?): {e.GetBaseException().Message}"); }
                }
                host = new GameObject("SlapballServer");
                UnityEngine.Object.DontDestroyOnLoad(host);
                host.AddComponent<ServerHost>();
#if TESTBOTS
                host.AddComponent<TestBots>();
                host.AddComponent<Client.ClientHost>();
#endif
                Log.Info("Server mod on. /ball help lists the commands.");
                return true;
            }
            catch (Exception e)
            {
                Log.Exception(e);
                OnDisable();
                return false;
            }
        }

        public bool OnDisable()
        {
            try
            {
                if (host != null) UnityEngine.Object.DestroyImmediate(host);   // while the patches it relies on are still in
                host = null;
                harmony?.UnpatchSelf();
                harmony = null;
                return true;
            }
            catch (Exception e)
            {
                Log.Exception(e);
                return false;
            }
        }
    }

    internal sealed class ServerHost : MonoBehaviour
    {
        private float nextError;

        private void FixedUpdate() => Guard(Match.FixedTick);

        private void Update()
        {
            Guard(Net.Tick);
            Guard(Match.Tick);
        }

        private void OnDestroy()
        {
            Guard(() => Match.Stop(null));
            Guard(Net.Dispose);
        }

        /// <summary>One bad frame is logged (at most every few seconds) and the server carries on.</summary>
        private void Guard(Action what)
        {
            try { what(); }
            catch (Exception e)
            {
                if (Time.unscaledTime < nextError) return;
                nextError = Time.unscaledTime + 5f;
                Log.Exception(e);
            }
        }
    }

    /// <summary>The game keeps each manager in a private static on its base class, with no public way to it.</summary>
    internal static class Managers
    {
        private static readonly AccessTools.FieldRef<GameManager> GameField =
            AccessTools.StaticFieldRefAccess<GameManager>(AccessTools.Field(typeof(NetworkBehaviourSingleton<GameManager>), "instance"));
        private static readonly AccessTools.FieldRef<ChatManager> ChatField =
            AccessTools.StaticFieldRefAccess<ChatManager>(AccessTools.Field(typeof(NetworkBehaviourSingleton<ChatManager>), "instance"));

        public static GameManager Game => GameField();
        public static ChatManager Chat => ChatField();
    }

    internal static class Log
    {
        private static readonly global::Logger Logger = new global::Logger("SlapballServer");
        public static void Info(string message) => Logger.Info(message);
        public static void Warn(string message) => Logger.Warning(message);
        public static void Exception(Exception e) => Logger.Exception(e.Message, e);
    }

    /// <summary>What a server owner can change: Slapball/server.json, or "/ball set name value" live.</summary>
    public class RulesConfig
    {
        public bool AutoStart = true;        // turn into a ballpark by itself (dedicated servers only)
        public int Innings = 3;
        public float MenuClock = 20f;        // s to pick what to play when there's more than one of you; 0 waits for ever
        public int Hitting = 1;              // what the menu starts on: 0 easy, 1 normal, 2 hard
        public int Mercy = 5;                // runs ahead after a full inning that ends it; 0 plays on
        public bool ExtraInnings = false;    // otherwise level at the end is a tie
        public bool Computer = true;         // the computer plays an empty side; false is batting practice
        public int ComputerLevel = 0;        // 0 keeps pace with the players' ratings; or 1 to 1300, where 1000 is an All-Star
        public float BatPower = 1.12f;       // the bat hits as if it were going this much faster
        public float AimAssist = 0.6f;       // 0: the ball leaves exactly as it touched the bat. 1: it goes where you swung
        public float Loft = 22f;             // degrees a level swing lifts the ball
        public float BatForgiveness = 0.05f; // m added to the bat's thickness
        public float HeightHelp = 0.45f;     // how much of a miss above or below the ball is forgiven, 0 to 1
        public float HitHelp = 0.3f;         // for players, not the computer: a bigger bat, and early, late, high and low cost less. 0 to 1
        public float Errors = 1f;            // how often snowmen drop it; 0 is never
        public float SnowmanSkill = 1f;      // how far the snowmen get; 0 sends them home
        public float MachineSpeed = 15.5f;   // m/s in batting practice
        public float PitchClock = 20f;       // s before the machine throws for a pitcher who isn't there
        public float SwingSpeed = 8f;        // m/s at the end of the bat that counts as having swung
        public float RunSpeed = 8.5f;
        public float SkateSpeed = 7.2f;      // m/s round the bases
        public float CatchReach = 1.3f;      // m from a fielder's stick or body
    }

    internal static class Rules
    {
        public static RulesConfig Now { get; private set; } = new RulesConfig();
        private static string FilePath => Path.Combine(Path.GetFullPath("."), "Slapball", "server.json");

        public static void Load()
        {
            try
            {
                if (File.Exists(FilePath)) Now = JsonConvert.DeserializeObject<RulesConfig>(File.ReadAllText(FilePath)) ?? new RulesConfig();
                else Save();
            }
            catch (Exception e) { Log.Warn($"Couldn't read {FilePath}, using the defaults: {e.Message}"); }
        }

        private static void Save()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            File.WriteAllText(FilePath, JsonConvert.SerializeObject(Now, Formatting.Indented));
        }

        public static string Set(string name, string value)
        {
            var field = typeof(RulesConfig).GetField(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
            if (field == null) return $"There's no rule called {name}.";
            if (value == null) return $"{field.Name} is {field.GetValue(Now)}";
            object parsed;
            if (field.FieldType == typeof(bool) && bool.TryParse(value, out bool b)) parsed = b;
            else if (field.FieldType == typeof(int) && int.TryParse(value, out int i) && i >= 0 && i <= 1300) parsed = i;
            else if (field.FieldType == typeof(float) && float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float f) && f >= 0f && f < 1000f) parsed = f;
            else return $"{value} won't do for {field.Name}.";
            field.SetValue(Now, parsed);
            try { Save(); }
            catch (Exception e) { return $"{field.Name} is {parsed} until the server restarts: it couldn't be saved ({e.Message})."; }
            return $"{field.Name} is now {parsed}";
        }
    }
}
