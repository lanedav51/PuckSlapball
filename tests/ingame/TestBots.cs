using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Slapball.Server
{
    /// <summary>
    /// Only in the test build: a bot or two a side, playing with the one thing a player has, their stick aim, so the
    /// game's own stick physics is what bats and pitches. Everything that happens is logged with [TEST].
    /// </summary>
    internal sealed class TestBots : MonoBehaviour
    {
        internal static readonly global::Logger Out = new global::Logger("TEST");
        /// <summary>SLAPBALL_SOLO=1: one bot, against the computer's team.</summary>
        private static readonly bool Solo = System.Environment.GetEnvironmentVariable("SLAPBALL_SOLO") == "1";
        private bool left, filming;
        private float nextShot;
        private float next;
        private readonly Dictionary<Call, int> calls = new Dictionary<Call, int>();
        private Stage last;

        private void Update()
        {
            if (Match.Stage != last)
            {
                last = Match.Stage;
                if (last == Stage.Ready)
                {
                    var b = Match.Batter; var p = Match.Pitcher;
                    Out.Info($"ready: inning {Match.Book.Inning}{(Match.Book.Bottom ? "b" : "t")} {Match.Book.Balls}-{Match.Book.Strikes}, {Match.Book.Outs} out, bases {Match.Book.Bases}, Red {Match.Book.Red} Blue {Match.Book.Blue}, batter {b?.Position}, pitcher {p?.Position}, practice {Match.Book.Practice}");
                }
            }
            Time.timeScale = 3f;
            // SLAPBALL_KIND=Derby and so on: what they pick on the menu.
            if (Match.Stage == Stage.Menu && Match.Skaters.Count >= (Solo ? 1 : 2))
            {
                System.Enum.TryParse(System.Environment.GetEnvironmentVariable("SLAPBALL_KIND"), out GameKind kind);
                Out.Info($"MENU: {Match.Skaters.Count} waiting, picking {kind}");
                Match.Asked(Match.Skaters[0].Id, Ask.Play, new Setup { Kind = kind, Innings = 2, Hitting = (byte)Random.Range(1, 3), BlueFirst = Random.value < 0.5f });
                Out.Info($"  now {Match.Stage}, {Match.Setup.Kind}, Blue first {Match.Setup.BlueFirst}");
            }
            foreach (var s in Match.Skaters)
                if (s.Ready && s.Role == Role.Batter && Match.Stage == Stage.Ready && Mathf.Sign(s.Position.x) != -s.Side) Out.Warning($"odd: bats {s.Player.Handedness} from {s.Position}");
            if (Client.Film.Rolling != filming)
            {
                filming = !filming;
                T F<T>(string n) => (T)AccessTools.Field(typeof(Client.Film), n).GetValue(null);
                Out.Info($"FILM {(filming ? "on" : "off")} at {Client.Film.T:0.0} s: {F<System.Collections.ICollection>("frames").Count} frames of {F<System.Collections.ICollection>("parts").Count} pieces, out after {F<float>("flightTime"):0.00} s, server says {Match.Stage}");
            }
            if (filming && Time.unscaledTime > nextShot)
            {
                nextShot = Time.unscaledTime + 0.7f;
                Client.Film.Shot(out var at, out var look, out float wide);
                Out.Info($"  shot from {at} at {look}, {wide:0} wide; ball {Client.Film.Ball}, runner {Match.Batter?.Position}");
            }
            // SLAPBALL_LEAVE=1: Blue goes home after two minutes, and Red's left with the computer.
            if (!left && Time.time > 400f && System.Environment.GetEnvironmentVariable("SLAPBALL_LEAVE") == "1")
            {
                left = true;
                foreach (var p in PlayerRegistry.GetPlayers().Where(p => p.IsBot && p.Team == PlayerTeam.Blue).ToList()) BotManager.Server_DespawnBot(p);
                Out.Info($"BLUE LEFT at Red {Match.Book.Red} Blue {Match.Book.Blue}");
            }
            if (Time.time < next) return;
            next = Time.time + 3f;
            if (!Match.On) { Out.Info("not on yet"); return; }
            foreach (var team in new[] { PlayerTeam.Red, PlayerTeam.Blue })
            {
                if ((Solo || left) && team == PlayerTeam.Blue || PlayerRegistry.CountPlayersByTeam(team) >= (Solo ? 1 : 2)) continue;
                Out.Info($"spawned {BotManager.Server_SpawnBots(1, team)} for {team}");
            }
            foreach (var p in PlayerRegistry.GetPlayers())
                if (p.IsBot && p.TryGetComponent<BotInputDriver>(out var d)) if (!brains.Contains(p)) { brains.Add(p); d.SetBrain(new Brain(p)); }
            foreach (var s in Match.Skaters)
                if (s.Ready && (s.Position.y < -0.5f || s.Position.y > 3f || !s.Body.IsUpright || Park.Walls.Any(w => Vector3.Dot(s.Position - w.A, w.Inward) < -0.5f && Vector3.Dot(s.Position - w.A, w.B - w.A) > 0f && Vector3.Dot(s.Position - w.B, w.A - w.B) > 0f)))
                    Out.Warning($"{s.Role} is somewhere odd: {s.Position}, upright {s.Body.IsUpright}");
        }

        private readonly HashSet<Player> brains = new HashSet<Player>();

        internal sealed class Brain : BotBrain
        {
            private static readonly FieldInfo BallField = AccessTools.Field(typeof(Match), "ball");
            private readonly Player me;
            private Vector2 aim;
            private float swingAt = -1f, best, lead = 0.12f, miss;
            private Stage was;

            public Brain(Player p) { me = p; }

            public override void Tick(in BotContext context, BotInputDriver driver)
            {
                var input = me.PlayerInput;
                input.MoveInput.ServerValue = Vector2.zero;
                input.SprintInput.ServerValue = input.SlideInput.ServerValue = false;
                var s = Match.Skaters.FirstOrDefault(x => x.Player == me);
                if (s == null || !s.Ready) return;
                if (Match.Stage != was) { was = Match.Stage; if (was == Stage.Ready) { swingAt = -1f; best = 0f; lead = Random.Range(0.08f, 0.16f); miss = Random.Range(-0.15f, 0.15f); Match.Choose(me.OwnerClientId, Random.Range(0, 5), Random.Range(0, 3), Random.value < 0.25f); } }
                if (s.Role == Role.Batter) Bat(s);
                else if (s.Role == Role.Pitcher) { Escape(s, driver); Pitch(s); }
                else if (s.Role == Role.Runner) Run(s, input);
                else if (s.Role == Role.Fielder) Crowd(s, input);
                input.StickRaycastOriginAngleInput.ServerValue = aim;
            }

            private void Bat(Skater s)
            {
                float side = s.Side;
                Shuffle(s);
                var ball = BallField.GetValue(null) as Flight;
                var back = new Vector2(8f, 75f * side);
                if (Match.Stage != Stage.Pitch || ball == null) { if (swingAt < 0f || Match.Stage == Stage.Ready) aim = Vector2.MoveTowards(aim, back, 400f * Time.fixedDeltaTime); return; }
                best = Mathf.Max(best, s.EndVelocity(Time.fixedDeltaTime).magnitude);
                float left = (ball.Position.z - Park.HomeZ) / Mathf.Max(1f, -ball.Velocity.z);
                if (swingAt < 0f && left < lead) { swingAt = Time.fixedTime; }
                Vector3 origin = Field.ToPark(me.StickPositioner.RaycastOriginPosition);
                float drop = origin.y - Mathf.Clamp(ball.Position.y - 0.62f + miss, -0.2f, 1.6f), pitchDown = Mathf.Atan2(drop, 2.2f) * Mathf.Rad2Deg;
                aim = swingAt < 0f ? new Vector2(pitchDown, 75f * side) : Vector2.MoveTowards(aim, new Vector2(pitchDown, -60f * side), 900f * Time.fixedDeltaTime);
                if (ball.Position.z < Park.HomeZ - 1.6f && best > 0f) { Out.Info($"  past the bat: end reached {best:0.0} m/s, bat {s.Now.Knob} to {s.Now.End}"); best = 0f; }
            }

            private Vector2 keys, stood;
            private float moveTill, checkAt = -1f;
            /// <summary>Now and then holds a movement key for a moment, and looks a while later whether it's still where it stopped.</summary>
            private void Shuffle(Skater s)
            {
                if (Match.Stage != Stage.Ready && Match.Stage != Stage.Pitch) { moveTill = 0f; checkAt = -1f; return; }
                Vector2 off = new Vector2(s.Position.x - s.Stance.x, s.Position.z - s.Stance.z);
                if (Match.Stage == Stage.Ready && checkAt < 0f)
                {
                    if (s.Spot != stood) Out.Warning($"odd: stood at {stood}, now {s.Spot}");
                    keys = new Vector2(Random.Range(-1, 2), Random.Range(-1, 2));
                    moveTill = Time.fixedTime + Random.Range(0.1f, 0.5f);
                    checkAt = moveTill + 0.8f;
                    Out.Info($"  box: starts at {s.Spot:0.00}, {off.magnitude:0.00} m from it, keys {keys}");
                }
                if (Time.fixedTime < moveTill) me.PlayerInput.MoveInput.ServerValue = keys;
                stood = s.Spot;
                if (checkAt > 0f && Time.fixedTime > checkAt)
                {
                    checkAt = float.MaxValue;
                    if (off.magnitude > 0.08f) Out.Warning($"odd: {off.magnitude:0.00} m from where it stopped");
                    else Out.Info($"  box: stayed at {s.Spot:0.00}, {off.magnitude:0.00} m from it");
                }
            }

            private int greed;
            private float ran;
            private int touched;
            /// <summary>Skates with the keys, as a player would: turn towards the next base, and go; stop at the one it fancies.</summary>
            private void Run(Skater s, PlayerInput input)
            {
                var r = (Running)AccessTools.Field(typeof(Match), "running").GetValue(null);
                if (was == Stage.InPlay && r.Reached == 0 && touched != 0) touched = 0;
                if (s.SetOffAt != ran) { ran = s.SetOffAt; touched = 0; greed = Random.Range(1, 5); }
                if (r.Reached != touched) { touched = r.Reached; Out.Info($"  touched {touched} after {Time.fixedTime - ran:0.00} s at {s.Body.Rigidbody.linearVelocity.magnitude:0.0} m/s"); }
                bool go = r.Reached < 4 && (r.Reached < greed || Match.Stage == Stage.Result);
                Vector3 to = Running.Base(go ? r.Reached + 1 : r.Reached) - s.Position;
                float off = Vector3.SignedAngle(Vector3.ProjectOnPlane(s.Body.Rigidbody.rotation * Vector3.forward, Vector3.up), Vector3.ProjectOnPlane(to, Vector3.up), Vector3.up);
                input.StopInput.ServerValue = !go && new Vector2(to.x, to.z).magnitude < 1.5f;
                input.MoveInput.ServerValue = new Vector2(Mathf.Clamp(off / 15f, -1f, 1f), Time.fixedTime - ran < 0.25f ? 0f : Mathf.Abs(off) > 100f ? 0f : 1f);
            }

            /// <summary>A fielder makes a nuisance of itself: straight at the pitcher, and then stands in them.</summary>
            private void Crowd(Skater s, PlayerInput input)
            {
                if (Match.Pitcher == null || !Match.Pitcher.Ready) return;
                Vector3 to = Match.Pitcher.Position - s.Position;
                to.y = 0f;
                if (to.magnitude < 0.3f && !close) Out.Info("  crowd: stood inside the pitcher");
                close = to.magnitude < 0.3f;
                float off = Vector3.SignedAngle(Vector3.ProjectOnPlane(s.Body.Rigidbody.rotation * Vector3.forward, Vector3.up), to, Vector3.up);
                input.MoveInput.ServerValue = to.magnitude < 0.2f ? Vector2.zero : new Vector2(Mathf.Clamp(off / 15f, -1f, 1f), Mathf.Abs(off) > 60f ? 0f : 1f);
            }

            private bool close;
            private float worst, antic;

            /// <summary>And the pitcher does all it can to get off the mound: the keys, jumping, a shove, and the game putting it somewhere else.</summary>
            private void Escape(Skater s, BotInputDriver driver)
            {
                var rb = s.Body.Rigidbody;
                Vector3 off = s.Position - s.Station;
                worst = Mathf.Max(worst, new Vector2(off.x, off.z).magnitude);
                if (off.y > 0.6f + s.Body.Hover.TargetDistance) Out.Warning($"odd: the pitcher's in the air, {off.y:0.00} m up");
                me.PlayerInput.MoveInput.ServerValue = new Vector2(Mathf.Sin(Time.fixedTime * 2f), Mathf.Cos(Time.fixedTime * 1.3f));
                if (Time.fixedTime < antic) return;
                antic = Time.fixedTime + 4f;
                foreach (var c in s.Body.GetComponentsInChildren<SoftCollider>(true)) Out.Info($"  masks: soft {((LayerMask)AccessTools.Field(typeof(SoftCollider), "layerMask").GetValue(c)).value:x}");
                Out.Info($"  masks: aim {((LayerMask)AccessTools.Field(typeof(StickPositioner), "raycastLayerMask").GetValue(me.StickPositioner)).value:x}, player {LayerMask.GetMask("Player"):x} mesh {LayerMask.GetMask("Player Mesh"):x} stick {LayerMask.GetMask("Stick"):x} boards {LayerMask.GetMask("Boards"):x} ice {LayerMask.GetMask("Ice"):x}, height {off.y:0.00}");
                Out.Info($"  mound: furthest off it {worst:0.00} m");
                if (worst > 1f) Out.Warning($"odd: the pitcher got {worst:0.00} m from the mound");
                worst = 0f;
                int what = Random.Range(0, 3);
                if (what == 0) driver.Jump();
                else if (what == 1) rb.AddForce(new Vector3(Random.Range(-8f, 8f), 0f, Random.Range(-8f, 8f)), ForceMode.VelocityChange);
                else rb.position += new Vector3(6f, 0f, 9f);
            }

            private void Pitch(Skater s)
            {
                if (Match.Stage != Stage.Ready) { aim = Vector2.MoveTowards(aim, new Vector2(-20f, 0f), 120f * Time.fixedDeltaTime); swingAt = -1f; Match.Hold(me.OwnerClientId, Grip.Released); return; }
                if (swingAt < 0f) { swingAt = Time.fixedTime + Random.Range(1.6f, 2.2f); best = Random.Range(-15f, 15f); }
                if (Time.fixedTime < swingAt) aim = Vector2.MoveTowards(aim, new Vector2(-20f, best), 60f * Time.fixedDeltaTime);
                else aim = Vector2.MoveTowards(aim, new Vector2(45f, best * 0.4f), Random.Range(350f, 800f) * Time.fixedDeltaTime);
                // Holds it from the start of the windup and lets go near the bottom of the swing; if the button never worked, nothing would be thrown.
                Match.Hold(me.OwnerClientId, aim.x > 30f ? Grip.Released : Grip.Held);
            }
        }
    }

    /// <summary>Everything the server sends also goes through the client's own reader and into its scene, here in the same process.</summary>
    [HarmonyPatch(typeof(Net), "Send")]
    internal static class Loopback
    {
        internal static int Messages;
        private static void Prefix(FastBufferWriter w)
        {
            using var r = new FastBufferReader(w, Allocator.Temp);
            Client.Net.OnMessage(0, r);
            Messages++;
        }
    }

    /// <summary>State's only written when someone's listening, which nobody is here.</summary>
    [HarmonyPatch(typeof(Net), nameof(Net.SendState))]
    internal static class SomeoneListening
    {
        private static void Prefix() => ((HashSet<ulong>)AccessTools.Field(typeof(Net), "listeners").GetValue(null)).Add(987654321UL);
    }

    /// <summary>Nobody should ever touch anybody.</summary>
    [HarmonyPatch(typeof(PlayerBody), "OnCollisionEnter")]
    internal static class LogBumps
    {
        private static void Prefix(PlayerBody __instance, Collision collision)
        {
            var other = collision.rigidbody;
            if (other != null && (other.GetComponent<PlayerBody>() || other.GetComponent<Stick>())) TestBots.Out.Warning($"odd: {__instance.name} bumped {other.name}");
        }
    }

    [HarmonyPatch(typeof(Contact), nameof(Contact.Hit))]
    internal static class LogContact
    {
        private static float SweetOut => Mathf.Abs(Match.Batter.Now.At(Contact.Sweet).x - Match.Batter.Position.x);

        private static void Postfix(Vector3 bat, in Meeting m, Vector3 off) =>
            TestBots.Out.Info($"  contact along {m.Along:0.00} normal {m.Normal} bat {bat} ball at {m.Ball} off up {Mathf.Atan2(off.y, new Vector2(off.x, off.z).magnitude) * Mathf.Rad2Deg:0} bearing {Mathf.Atan2(off.x, off.z) * Mathf.Rad2Deg:0} under {m.Under:0.00} {(Match.Batter != null ? $"PLAYER size {Match.Batter.Bat} sweet out {SweetOut:0.00} said {Contact.SweetReach(Match.Batter.Bat):0.00}" : "COMPUTER")}");
    }

    [HarmonyPatch(typeof(Net), nameof(Net.SendBall))]
    internal static class LogBalls
    {
        private static void Prefix(in BallNote note) => TestBots.Out.Info($"  {note.What} {note.Words} at {note.At} v {note.Velocity}{(note.What == BallEvent.Run ? $" on {note.Reached}, for {note.Strength}" : note.What == BallEvent.Caught ? $" snowman {note.Strength}" : "")}{(note.What == BallEvent.Thrown ? $" by {note.Relay.Thrower} to {note.Relay.Receiver} base {note.Relay.Base} takes {note.Relay.Takes:0.00}" : "")}");
    }

    [HarmonyPatch(typeof(Net), nameof(Net.SendCall))]
    internal static class LogCalls
    {
        private static void Prefix(in CallNote note)
        {
            var gear = (System.Collections.ICollection)AccessTools.Field(typeof(Client.Scene), "gear").GetValue(null);
            var ball = AccessTools.Field(typeof(Match), "ball").GetValue(null) as Flight;
            // Is what's drawn where the server says it is?
            var men = (Defence)AccessTools.Field(typeof(Match), "field").GetValue(null);
            var drawn = (Vector3[])AccessTools.Field(typeof(Client.Scene), "snowmenAt").GetValue(null);
            var run = (Running)AccessTools.Field(typeof(Match), "running").GetValue(null);
            if (note.Call >= Call.FlyOut)
            {
                float off = Enumerable.Range(0, drawn.Length).Max(i => (drawn[i] - men.At[i]).magnitude), ran = -1f;
                foreach (var r in (System.Collections.IEnumerable)AccessTools.Field(typeof(Client.Runners), "runners").GetValue(null))
                    if (AccessTools.Field(r.GetType(), "Self").GetValue(r) is AutoRunner self) ran = (self.At - run.At).magnitude;
                TestBots.Out.Info($"  DRAWN snowmen within {off:0.00} m, the Drifts' runner {ran:0.00} m, at {run.At} reached {run.Reached}");
            }
            TestBots.Out.Info($"  CALL {note.Call} {note.Words} {note.Metres:0} m, runs {note.Runs}{(note.SideChanged ? ", sides change" : "")} | client: {Loopback.Messages} messages, {gear.Count} held things, its ball {(ball != null ? (Client.BallView.Position - ball.Position).magnitude : -1f):0.00} m from the server's");
        }
    }
}
