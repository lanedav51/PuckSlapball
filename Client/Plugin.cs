using System;
using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using Newtonsoft.Json;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Slapball.Client
{
#if !TESTBOTS
    /// <summary>
    /// Entry point of the client mod: the park, the bats and the ball, the batter's camera, the score and the sounds. It
    /// decides nothing, and does nothing at all until a server with the server mod says there's a game on.
    /// </summary>
    public class SlapballClientPlugin : IPuckPlugin
    {
        private GameObject host;

        public bool OnEnable()
        {
            try
            {
                if (ApplicationManager.IsDedicatedGameServer) return true;   // nobody there to see it
                Settings.Load();
                host = new GameObject("SlapballClient");
                UnityEngine.Object.DontDestroyOnLoad(host);
                host.AddComponent<ClientHost>();
                Log.Info("Client mod on. Join a Slapball server to play.");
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
                if (host != null) UnityEngine.Object.DestroyImmediate(host);
                host = null;
                return true;
            }
            catch (Exception e)
            {
                Log.Exception(e);
                return false;
            }
        }
    }

#endif

    [DefaultExecutionOrder(5000)]   // after the game has moved its camera
    internal sealed class ClientHost : MonoBehaviour
    {
        private readonly Hud hud = new Hud();
        private float nextError;

        private void Update() => Guard(Net.Tick);
        private void LateUpdate() => Guard(Scene.Tick);

        private void OnGUI()
        {
            if (!View.On || Event.current.type != EventType.Repaint) return;
            var keep = GUI.matrix;
            Guard(hud.Draw);
            GUI.matrix = keep;
            GUI.color = Color.white;
        }

        private void OnDestroy()
        {
            Guard(Net.Dispose);
            Guard(Scene.Clear);
        }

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

    internal static class Log
    {
        private static readonly global::Logger Logger = new global::Logger("SlapballClient");
        public static void Info(string message) => Logger.Info(message);
        public static void Warn(string message) => Logger.Warning(message);
        public static void Exception(Exception e) => Logger.Exception(e.Message, e);
    }

    /// <summary>Slapball/client.json.</summary>
    public class ClientConfig
    {
        public float Volume = 0.8f;
        public float CrowdVolume = 0.7f;    // the applause, on top of that
        public bool Snowfall = true;
        public bool BatterCamera = true;    // turns your head to the pitcher; off is the game's own camera
        public bool FirstPerson = true;     // at bat, through your own eyes; off is from behind the plate
        public bool ChaseCamera = true;     // follow a hit ball across the park
        public float CameraBack = 3.6f, CameraUp = 2.1f;
        public float ViewDelay = 0.04f;     // s the ball's held back to match how far behind everyone's sticks are drawn
    }

    internal static class Settings
    {
        public static ClientConfig Now { get; private set; } = new ClientConfig();

        public static void Load()
        {
            string path = Path.Combine(Path.GetFullPath("."), "Slapball", "client.json");
            try
            {
                if (File.Exists(path)) { Now = JsonConvert.DeserializeObject<ClientConfig>(File.ReadAllText(path)) ?? new ClientConfig(); return; }
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, JsonConvert.SerializeObject(Now, Formatting.Indented));
            }
            catch (Exception e) { Log.Warn($"Couldn't read {path}, using the defaults: {e.Message}"); }
        }
    }

    /// <summary>The game as this player's screen knows it, filled in by the server's messages.</summary>
    internal static class View
    {
        public static bool Heard;
        public static Snapshot Now = new Snapshot { Line = System.Array.Empty<byte>(), Entries = System.Array.Empty<Entry>(), Roles = new Dictionary<ulong, Role>(), Bats = new Dictionary<ulong, byte>() };
        public static CallNote LastCall;
        public static float CalledAt = -100f;
        public static string PitchWords = "", HitWords = "";
        public static float PitchedAt = -100f, HitAt = -100f;
        public static readonly Queue<(double Due, BallNote Note)> Balls = new Queue<(double, BallNote)>();

        /// <summary>When the last home run by a player went out, which is when its film begins.</summary>
        public static float FilmBegan = -100f;
        public static ulong LastHitter = Protocol.Nobody;
        public static bool SweetHit;

        public static bool On => Heard && Now.Stage != Stage.Off;
        public static ulong Me => PlayerRegistry.LocalPlayer != null ? PlayerRegistry.LocalPlayer.OwnerClientId : Protocol.Nobody;
        public static Role? MyRole => Now.Roles.TryGetValue(Me, out var r) ? r : (Role?)null;
        public static Vector3 ToWorld(Vector3 park) => new Vector3(park.x, park.y + Now.Ground, park.z);

        public static Vector3 ToPark(Vector3 world) => new Vector3(world.x, world.y - Now.Ground, world.z);

        public static void Reset()
        {
            Heard = false;
            Now = new Snapshot { Line = System.Array.Empty<byte>(), Entries = System.Array.Empty<Entry>(), Roles = new Dictionary<ulong, Role>(), Bats = new Dictionary<ulong, byte>() };
            Balls.Clear();
            FilmBegan = -100f;
            CalledAt = PitchedAt = HitAt = -100f;
        }
    }

    internal static class Net
    {
        private static CustomMessagingManager manager;
        private static float nextHello;
        private static int hellos;

        private static Grip grip;
        /// <summary>The ball's in this player's hand and the button's down.</summary>
        public static bool Winding => grip == Grip.Held;

        /// <summary>What this player's chosen: a pitch, and a bat.</summary>
        public static int Sort { get; private set; }
        public static int Bat { get; private set; } = BatSize.Regular;
        private static bool told;
        private static float scrolledAt;
        /// <summary>When they last asked to change sides, for the note on screen.</summary>
        public static float SwappedAt { get; private set; } = -100f;
        private static float menuAt = -100f;
        /// <summary>M's been pressed once in the middle of something.</summary>
        public static bool Sure => Time.unscaledTime - menuAt < 3f;

        public static bool ChoosingPitch => View.MyRole == Role.Pitcher && View.Now.Stage == Stage.Ready;
        public static bool ChoosingBat => (View.MyRole == Role.Batter || View.MyRole == Role.Bench) && (View.Now.Stage == Stage.Ready || View.Now.Stage == Stage.Result);

        /// <summary>
        /// Hold left click to wind up, let go to throw. Opening a menu or leaving the window puts the ball down instead.
        /// The wheel goes through the pitches or the bats, and X changes which side you bat from.
        /// </summary>
        private static void Hands()
        {
            var mouse = UnityEngine.InputSystem.Mouse.current;
            var keys = UnityEngine.InputSystem.Keyboard.current;
            var ui = GlobalStateManager.UIState;
            bool blocked = mouse == null || !Application.isFocused || ui.IsGameMouseInputBlocked;
            var now = grip;
            if (grip == Grip.Held) now = !ChoosingPitch || blocked ? Grip.Dropped : mouse.leftButton.isPressed ? Grip.Held : Grip.Released;
            else if (ChoosingPitch && !blocked && mouse.leftButton.wasPressedThisFrame) now = Grip.Held;

            int sort = Sort, bat = Bat;
            float wheel = blocked ? 0f : mouse.scroll.ReadValue().y;
            if (wheel != 0f && Time.unscaledTime - scrolledAt > 0.09f)
            {
                scrolledAt = Time.unscaledTime;
                int step = wheel > 0f ? -1 : 1;
                if (ChoosingPitch) sort = (sort + step + Pitching.Sorts.Length) % Pitching.Sorts.Length;
                else if (ChoosingBat) bat = Mathf.Clamp(bat + step, 0, BatSize.All.Length - 1);
            }
            bool typing = keys == null || !Application.isFocused || ui.IsGameInputBlocked;
            // Any time you're up or waiting to be: if there's a pitch on its way, it's done straight after.
            bool swap = !typing && View.MyRole.HasValue && View.MyRole != Role.Pitcher && keys.xKey.wasPressedThisFrame;
            if (swap) SwappedAt = Time.unscaledTime;
            if (Film.Rolling && !blocked && mouse.leftButton.wasPressedThisFrame) Send(Ask.Skip, default);
            if (!typing && keys.mKey.wasPressedThisFrame && View.Now.Stage != Stage.Menu && (View.Now.Chooser == View.Me || View.Now.Chooser == Protocol.Nobody))
            {
                if (Sure || View.Now.Stage == Stage.GameOver) { menuAt = -100f; Send(Ask.Menu, default); }
                else menuAt = Time.unscaledTime;
            }
            Menu.Tick(typing, blocked, mouse, keys);
            if (told && now == grip && sort == Sort && bat == Bat && !swap) return;
            told = true;
            grip = now;
            Sort = sort;
            Bat = bat;
            using var w = new FastBufferWriter(8, Allocator.Temp);
            w.WriteValueSafe((byte)grip); w.WriteValueSafe((byte)Sort); w.WriteValueSafe((byte)Bat); w.WriteValueSafe(swap);
            manager.SendNamedMessage(Protocol.Hands, NetworkManager.ServerClientId, w);
        }

        public static void Send(Ask what, Setup setup)
        {
            if (manager == null) return;
            using var w = new FastBufferWriter(8, Allocator.Temp);
            w.WriteValueSafe((byte)what); w.WriteValueSafe((byte)setup.Kind); w.WriteValueSafe(setup.Innings); w.WriteValueSafe(setup.BlueFirst); w.WriteValueSafe(setup.Hitting);
            manager.SendNamedMessage(Protocol.Menu, NetworkManager.ServerClientId, w);
        }

        public static void Tick()
        {
#if TESTBOTS
            return;   // the test build hands messages over itself
#endif
#pragma warning disable CS0162
            var nm = NetworkManager.Singleton;
            var current = nm != null && nm.IsListening && nm.IsClient ? nm.CustomMessagingManager : null;
            if (current != manager)   // a new connection (or none): start from scratch
            {
                manager = current;
                hellos = 0;
                grip = Grip.Released;
                told = false;
                nextHello = Time.unscaledTime + 1f;
                View.Reset();
                manager?.RegisterNamedMessageHandler(Protocol.Down, OnMessage);
            }
            if (manager != null && nm.IsConnectedClient && View.Heard) Hands();
            // A few tries, in case the server's side wasn't ready. A server without the mod ignores them.
            if (manager == null || !nm.IsConnectedClient || View.Heard || hellos >= 8 || Time.unscaledTime < nextHello) return;
            nextHello = Time.unscaledTime + 2f * ++hellos;
            using var w = new FastBufferWriter(4, Allocator.Temp);
            w.WriteValueSafe((byte)1);
            manager.SendNamedMessage(Protocol.Hello, NetworkManager.ServerClientId, w);
        }

        public static void Dispose()
        {
            manager?.UnregisterNamedMessageHandler(Protocol.Down);
            manager = null;
            View.Reset();
        }

        internal static void OnMessage(ulong sender, FastBufferReader r)
        {
            r.ReadValueSafe(out byte kind);
            switch ((Protocol.Kind)kind)
            {
                case Protocol.Kind.State:
                    View.Now = Protocol.ReadState(ref r);
                    View.Heard = true;
                    break;
                case Protocol.Kind.Ball:
                    bool host = NetworkManager.Singleton.IsServer;
                    View.Balls.Enqueue((Time.timeAsDouble + (host ? 0f : Settings.Now.ViewDelay), Protocol.ReadBall(ref r)));
                    break;
                case Protocol.Kind.Call:
                    View.LastCall = Protocol.ReadCall(ref r);
                    View.CalledAt = Time.unscaledTime;
                    if (View.LastCall.Call == Call.HomeRun && View.LastCall.Metres > 0f && View.Now.Kind != GameKind.Derby && View.LastHitter != Protocol.Nobody) View.FilmBegan = Time.time;
                    Scene.Called(View.LastCall);
                    Fx.Called(View.LastCall);
                    break;
            }
        }
    }
}
