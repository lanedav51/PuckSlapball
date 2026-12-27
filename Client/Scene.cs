using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Slapball.Client
{
    /// <summary>Everything drawn while a game's on. The rink's only hidden, so clearing this puts it back as it was.</summary>
    internal static class Scene
    {
        private static readonly List<Object> owned = new List<Object>();
        private static readonly List<Gear> gear = new List<Gear>();
        private static GameObject park;
        private static readonly GameObject[] redSnowmen = new GameObject[Park.Snowmen.Length], blueSnowmen = new GameObject[Park.Snowmen.Length];
        private static readonly Vector3[] snowmenAt = new Vector3[Park.Snowmen.Length];
        private static float nextScan, droppedAt = -100f;
        private static GameObject oops;
        private static int dropper;

        public static void Dropped(int snowman) { dropper = Mathf.Clamp(snowman, 0, snowmenAt.Length - 1); droppedAt = Time.time; }

        public static void Tick()
        {
            if (!View.On)
            {
                if (park != null) Clear();
                return;
            }
            if (park == null) Build();
            park.transform.position = Vector3.up * View.Now.Ground;
            Rink.Tick(park.transform);

            for (int i = gear.Count - 1; i >= 0; i--)
            {
                if (gear[i].Stands) continue;
                gear[i].Remove();
                gear.RemoveAt(i);
            }
            if (Time.unscaledTime >= nextScan)
            {
                nextScan = Time.unscaledTime + 0.1f;
                foreach (var stick in PlayerRegistry.GetSticks())
                    if (stick != null && stick.StickMesh != null && stick.Player != null && View.Now.Roles.ContainsKey(stick.OwnerClientId) && !gear.Exists(g => g.Stick == stick)) gear.Add(new Gear(stick));
            }
            foreach (var g in gear) g.Tick();
            Film.Tick(park.transform);
            BallView.Tick(park.transform);
            Snowmen();
            Drifts.Tick(park.transform);
            Runners.Tick(park.transform);
            Zone.Tick(park.transform);
            NextBase.Tick(park.transform);
            Scoreboard.Tick(park.transform);
            BatterCamera.Tick();
        }

        public static void Struck() { if (park != null) Runners.Hit(park.transform); }
        public static void Called(in CallNote c) { if (park != null) Runners.Called(park.transform, c); }

        /// <summary>Straight back to where they stand, for the start of the film.</summary>
        public static void Places() { for (int i = 0; i < snowmenAt.Length; i++) snowmenAt[i] = Park.Snowmen[i].At; }

        public static Gear GearOf(ulong id) => gear.Find(g => g.Owner == id);

        private static void Build()
        {
            park = ParkModel.Build(owned);
            Object.DontDestroyOnLoad(park);
            for (int i = 0; i < Park.Snowmen.Length; i++)
            {
                snowmenAt[i] = Park.Snowmen[i].At;
                redSnowmen[i] = i == Park.Catcher ? ParkModel.Catcher(park.transform, owned, false) : ParkModel.Snowman(park.transform, owned, false);
                blueSnowmen[i] = i == Park.Catcher ? ParkModel.Catcher(park.transform, owned, true) : ParkModel.Snowman(park.transform, owned, true);
            }
            oops = ParkModel.Oops(park.transform, owned);
            oops.SetActive(false);
            Rink.Hide();
            if (Settings.Now.Snowfall) Fx.Snow(park.transform, owned);
        }

        /// <summary>Where a snowman holds the ball.</summary>
        public static Vector3 HandOf(int i) => snowmenAt[i] + (Park.Mound - snowmenAt[i]).normalized * 0.4f + Vector3.up * (i == Park.Catcher ? 0.7f : Defence.Hand);

        /// <summary>From the crack of the bat to the call they're where the server has them. Otherwise it's only for looks.</summary>
        private static void Snowmen()
        {
            float since = Time.time - droppedAt;
            bool shame = since < 1.4f;
            if (oops.activeSelf != shame) oops.SetActive(shame);
            if (shame) oops.transform.localPosition = snowmenAt[dropper] + Vector3.up * (2.5f + 0.4f * Mathf.Exp(-since * 6f) * Mathf.Abs(Mathf.Cos(since * 14f)));
            Vector3 ball = BallView.Position;
            for (int i = 0; i < snowmenAt.Length; i++)
            {
                Vector3 before = snowmenAt[i], toward = BallView.Showing && BallView.Following ? ball : Park.Home;
                bool letGo = false;
                if (BallView.Following) snowmenAt[i] = Vector3.MoveTowards(before, BallView.Field.At[i], 14f * Time.deltaTime);
                else
                {
                    Vector3 want = Park.Snowmen[i].At;
                    float pace = 8f;
                    // The catcher gets in front of the pitch.
                    if (i == Park.Catcher && BallView.Pitched && BallView.Showing) { want += Vector3.right * Mathf.Clamp(ball.x, -0.9f, 0.9f); pace = 4f; toward = Park.Mound; }
                    snowmenAt[i] = Vector3.MoveTowards(before, want, pace * Time.deltaTime);
                }
                if (BallView.Throwing && i == BallView.Relay.Thrower)
                {
                    var r = BallView.Relay;
                    toward = r.To;
                    letGo = !r.Carried && BallView.ThrownFor > r.Hold && BallView.ThrownFor < r.Hold + 0.35f;
                }
                bool sliding = (snowmenAt[i] - before).magnitude > 0.5f * Time.deltaTime;
                Vector3 look = toward - snowmenAt[i];
                look.y = 0f;
                for (int side = 0; side < 2; side++)
                {
                    var man = side == 0 ? redSnowmen[i] : blueSnowmen[i];
                    bool fielding = (side == 0) == View.Now.BlueBats;   // Blue bats in the bottom half
                    if (man.activeSelf != fielding) man.SetActive(fielding);
                    if (!fielding) continue;
                    float lean = letGo ? 30f : i != Park.Catcher && sliding ? 14f : 0f;
                    man.transform.localPosition = snowmenAt[i] + Vector3.up * (0.03f * Mathf.Abs(Mathf.Sin(Time.time * 2f + i)));
                    if (look.sqrMagnitude > 0.01f) man.transform.localRotation = Quaternion.Slerp(man.transform.localRotation, Quaternion.LookRotation(look) * Quaternion.Euler(lean, 0f, 0f), 1f - Mathf.Exp(-8f * Time.deltaTime));
                }
            }
        }

        public static void Clear()
        {
            BatterCamera.Restore();
            foreach (var g in gear) g.Remove();
            gear.Clear();
            Drifts.Clear();
            Runners.Clear();
            BallView.Clear();
            Zone.Clear();
            NextBase.Clear();
            Scoreboard.Clear();
            Fx.Clear();
            Film.Clear();
            if (park != null) Object.Destroy(park);
            park = null;
            foreach (var o in owned) if (o != null) Object.Destroy(o);
            owned.Clear();
            Rink.Show();
        }
    }

    /// <summary>The arena, out of sight, and the park's own light and sky instead of its lamps.</summary>
    internal static class Rink
    {
        private static readonly List<Renderer> hidden = new List<Renderer>();
        private static readonly List<Light> dark = new List<Light>();
        private static GameObject sun;
        private static bool on, fog;
        private static AmbientMode mode;
        private static Color sky, equator, ground, flat;
        private static float nextLook;

        public static void Hide()
        {
            on = true;
            fog = RenderSettings.fog;
            mode = RenderSettings.ambientMode;
            sky = RenderSettings.ambientSkyColor;
            equator = RenderSettings.ambientEquatorColor;
            ground = RenderSettings.ambientGroundColor;
            flat = RenderSettings.ambientLight;
            sun = new GameObject("SlapballSun");
            Object.DontDestroyOnLoad(sun);
            SunSetup.Apply(sun.AddComponent<Light>());
            nextLook = 0f;
        }

        /// <summary>Now and then, for whatever turned up since: the crowd, props, another mod's scenery.</summary>
        public static void Tick(Transform park)
        {
            if (!on || Time.unscaledTime < nextLook) return;
            nextLook = Time.unscaledTime + 3f;
            foreach (var r in Object.FindObjectsByType<Renderer>())
            {
                if (r.forceRenderingOff || r.transform.IsChildOf(park) || Someones(r)) continue;
                r.forceRenderingOff = true;
                hidden.Add(r);
            }
            foreach (var l in Object.FindObjectsByType<Light>())
            {
                if (!l.enabled || l.gameObject == sun || l.transform.IsChildOf(park)) continue;
                l.enabled = false;
                dark.Add(l);
            }
        }

        private static bool Someones(Renderer r) =>
            r.GetComponentInParent<PlayerBody>() != null || r.GetComponentInParent<Stick>() != null || r.GetComponentInParent<Player>() != null
            || r.GetComponentInParent<Camera>() != null || r.name.StartsWith("Slapball");

        public static void Show()
        {
            if (!on) return;
            on = false;
            foreach (var r in hidden) if (r != null) r.forceRenderingOff = false;
            foreach (var l in dark) if (l != null) l.enabled = true;
            hidden.Clear();
            dark.Clear();
            if (sun != null) Object.Destroy(sun);
            RenderSettings.fog = fog;
            RenderSettings.ambientMode = mode;
            RenderSettings.ambientLight = flat;
            RenderSettings.ambientSkyColor = sky;
            RenderSettings.ambientEquatorColor = equator;
            RenderSettings.ambientGroundColor = ground;
        }
    }

    /// <summary>What someone's holding instead of a hockey stick, along the very line the server plays with.</summary>
    internal sealed class Gear
    {
        public readonly Stick Stick;
        public readonly ulong Owner;
        private readonly Role role;
        private readonly List<Renderer> hidden = new List<Renderer>();
        private readonly List<Object> owned = new List<Object>();
        private readonly GameObject model;
        private readonly Vector3 knob, end;     // in the stick's space
        private readonly TrailRenderer streak;
        private Vector3 last;

        public Gear(Stick stick)
        {
            Stick = stick;
            Owner = stick.OwnerClientId;
            role = View.Now.Roles[Owner];
            if (role == Role.Runner) role = Role.Batter;
            foreach (var r in stick.StickMesh.GetComponentsInChildren<Renderer>(true))
            {
                if (r.forceRenderingOff) continue;
                r.forceRenderingOff = true;
                hidden.Add(r);
            }
            end = stick.BladeHandleLocalPosition;
            knob = Vector3.Lerp(stick.ShaftHandleLocalPosition, end, Contact.KnobAt);
            float length = Vector3.Distance(knob, end);
            var team = PlayerUtils.GetTeamColor(stick.Player.Team);
            model = role == Role.Pitcher ? ParkModel.Sling(stick.transform, owned, length)
                : role == Role.Fielder ? ParkModel.Glove(stick.transform, owned, length, team)
                : ParkModel.Bat(stick.transform, owned, length, team);
            model.transform.localPosition = knob;
            model.transform.localRotation = Quaternion.LookRotation(end - knob);
            last = Tip;
            if (role != Role.Batter) return;
            var tail = new GameObject("SlapballStreak");
            tail.transform.SetParent(model.transform, false);
            tail.transform.localPosition = Vector3.forward * (length * 0.9f);
            streak = tail.AddComponent<TrailRenderer>();
            streak.time = 0.12f;
            streak.widthCurve = new AnimationCurve(new Keyframe(0f, 0.22f), new Keyframe(1f, 0f));
            streak.startColor = new Color(1f, 1f, 1f, 0.4f);
            streak.endColor = new Color(1f, 1f, 1f, 0f);
            streak.sharedMaterial = Materials.Flat();
            streak.shadowCastingMode = ShadowCastingMode.Off;
            owned.Add(streak.sharedMaterial);
        }

        public Vector3 Tip => Stick.transform.TransformPoint(end);
        public Vector3 Knob => Stick.transform.TransformPoint(knob);

        /// <summary>False once the stick's gone or its owner has another job.</summary>
        public bool Stands => Stick != null && View.Now.Roles.TryGetValue(Owner, out var r) && (r == role || r == Role.Runner && role == Role.Batter);

        public void Tick()
        {
            if (role == Role.Batter)
            {
                // Swung right through, and then it's dropped.
                bool dropped = Film.Rolling && Owner == Film.Hitter || View.Now.Roles.TryGetValue(Owner, out var now) && now == Role.Runner && BallView.HitAgo > 0.45f;
                if (model.activeSelf == dropped) model.SetActive(!dropped);
            }
            if (role == Role.Batter || role == Role.Bench)
            {
                var size = BatSize.Of(View.Now.Bats.TryGetValue(Owner, out byte b) ? b : BatSize.Regular);
                var bat = Contact.Bat(Stick.transform.TransformPoint(knob), Tip, size.Length);
                model.transform.localScale = new Vector3(size.Thick, size.Thick, size.Length);
                model.transform.SetPositionAndRotation(bat.Knob, Quaternion.LookRotation(bat.End - bat.Knob));
            }
            float speed = (Tip - last).magnitude / Mathf.Max(Time.deltaTime, 1e-4f);
            last = Tip;
            if (streak == null) return;
            streak.emitting = speed > 6f && speed < 80f;
            if (streak.emitting && speed > 13f && Owner == View.Now.Batter) Fx.Whoosh(last, speed);
        }

        public void Remove()
        {
            foreach (var r in hidden) if (r != null) r.forceRenderingOff = false;
            if (model != null) Object.Destroy(model);
            foreach (var o in owned) if (o != null) Object.Destroy(o);
        }
    }

    /// <summary>The ball: in somebody's hand, or flying exactly as the server's is.</summary>
    internal static class BallView
    {
        private static readonly List<Object> owned = new List<Object>();
        private static GameObject ball, shadow;
        private static TrailRenderer trail;
        private static Flight flight;
        private static double began;
        private static Vector3 was;
        private static ulong holder = Protocol.Nobody;
        private static float caughtAt;

        public static bool InPlay { get; private set; }
        /// <summary>On its way from one snowman to another, or about to be.</summary>
        public static bool Throwing { get; private set; }
        public static Relay Relay { get; private set; }
        public static float ThrownFor => (float)(Time.timeAsDouble - began);
        private static bool received;
        private static int glove = -1;
        /// <summary>The snowmen, worked out here just as the server does.</summary>
        public static readonly Defence Field = new Defence();
        public static bool Pitched { get; private set; }
        public static bool Caught { get; private set; }
        /// <summary>From the crack of the bat until the next pitch is set.</summary>
        public static bool Following { get; private set; }
        public static float HitAgo => Time.time - hitAt;
        public static BatPlan Plan { get; private set; } = BatPlan.None;
        public static float SincePitch => Film.Rolling ? Film.PitchAge : (float)(Time.timeAsDouble - pitchedAt);
        private static double pitchedAt;
        private static float hitAt = -100f;
        public static bool Showing => ball != null && ball.activeSelf;
        /// <summary>In park space.</summary>
        public static Vector3 Position { get; private set; }

        public static void Tick(Transform park)
        {
            if (ball == null) Make(park);
            while (View.Balls.Count > 0 && Time.timeAsDouble >= View.Balls.Peek().Due)
            {
                var (due, note) = View.Balls.Dequeue();
                Take(note, due);
            }
            if (Film.Rolling)
            {
                Show(true);
                trail.emitting = true;
                Put(Film.Ball);
            }
            else if (flight != null) Fly();
            else if (Throwing) Pass();
            else if (glove >= 0) { Field.Move(Time.deltaTime); Put(Scene.HandOf(glove)); }
            else if (holder != Protocol.Nobody)
            {
                var g = Scene.GearOf(holder);
                Show(g != null);
                if (g != null) Put(g.Tip - park.position);
            }
            else if (Caught && glove < 0 && Time.time - caughtAt > 1f) Show(false);
            float high = Mathf.Max(0f, Position.y - Flight.Radius);
            bool flying = Showing && (Film.Rolling ? !Film.Out : Throwing || flight != null && !flight.Outside);
            if (shadow.activeSelf != flying) shadow.SetActive(flying);
            shadow.transform.localPosition = new Vector3(Position.x, 0.065f, Position.z);
            shadow.transform.localScale = new Vector3(1f, 0.01f, 1f) * Mathf.Lerp(0.26f, 0.5f, high / 12f);
        }

        private static void Take(in BallNote n, double due)
        {
            if (n.What == BallEvent.Run) { Runners.Heading(n); return; }
            if (n.What != BallEvent.Windup) { Throwing = false; glove = -1; }
            switch (n.What)
            {
                case BallEvent.Windup: Drifts.Windup(); break;
                case BallEvent.Held:
                case BallEvent.Gone:
                    Film.Cut();
                    Following = false;
                    Plan = BatPlan.None;
                    flight = null;
                    InPlay = Pitched = Caught = false;
                    holder = n.What == BallEvent.Held ? n.By : Protocol.Nobody;
                    Show(false);
                    Zone.Mark = null;
                    break;
                case BallEvent.Pitched:
                case BallEvent.Hit:
                    bool hit = n.What == BallEvent.Hit;
                    flight = new Flight(n.At, n.Velocity, n.Break);
                    began = due;
                    was = n.At;
                    holder = Protocol.Nobody;
                    InPlay = hit;
                    Pitched = !hit;
                    Caught = false;
                    Put(n.At);
                    Show(true);
                    // The harder, the hotter.
                    float heat = hit ? n.Strength : Mathf.InverseLerp(15f, 23f, n.Velocity.magnitude);
                    trail.startColor = Color.Lerp(new Color(1f, 1f, 1f, 0.35f), new Color(1f, 0.55f, 0.12f, 0.95f), heat);
                    trail.time = Mathf.Lerp(0.2f, 0.55f, heat);
                    trail.widthMultiplier = Mathf.Lerp(0.8f, 1.7f, heat);
                    if (hit)
                    {
                        View.LastHitter = n.By;
                        View.SweetHit = n.Reached == 1;
                        if (View.SweetHit) Fx.Sweet(View.ToWorld(n.At));
                        Film.Struck(n, due);
                        View.HitWords = n.Words; View.HitAt = Time.unscaledTime;
                        Fx.Crack(View.ToWorld(n.At), n.Strength);
                        Following = true;
                        Field.Struck(flight, n.Skill);
                        hitAt = Time.time;
                        Scene.Struck();
                    }
                    else { Film.Threw(n, due); pitchedAt = due; Plan = n.Bat; Drifts.Threw(); trail.Clear(); View.PitchWords = n.Words; View.PitchedAt = Time.unscaledTime; Fx.Whoosh(View.ToWorld(n.At), 16f); }
                    break;
                case BallEvent.Dropped:
                    flight = new Flight(n.At, n.Velocity);
                    Field.Dropped(flight, (int)n.Strength);
                    began = due;
                    was = n.At;
                    Put(n.At);
                    Scene.Dropped((int)n.Strength);
                    Fx.Bounce(View.ToWorld(n.At), 1f);
                    break;
                case BallEvent.Caught:
                    flight = null;
                    InPlay = false;
                    Caught = true;
                    caughtAt = Time.time;
                    glove = (int)n.Strength;
                    Field.Has(glove);
                    Put(n.At);
                    Fx.Catch(View.ToWorld(n.At));
                    break;
                case BallEvent.Thrown:
                    InPlay = false;
                    Caught = true;
                    Toss(n.Relay, due);
                    Field.Throw(n.Relay);
                    break;
            }
        }

        private static void Toss(in Relay r, double when)
        {
            flight = null;
            Throwing = true;
            Relay = r;
            began = when;
            received = false;
            trail.time = 0.2f;
            trail.widthMultiplier = 0.8f;
            Show(true);
        }

        /// <summary>In the glove, then across in a shallow arc, and into the other glove just as the server makes the call.</summary>
        private static void Pass()
        {
            var r = Relay;
            float t = ThrownFor - r.Hold;
            if (Following) Field.Move(Time.deltaTime);
            if (r.Thrower >= 0 && (t < 0f || r.Carried)) Put(Scene.HandOf(r.Thrower));
            else
            {
                float part = Mathf.Clamp01(t / Mathf.Max(0.05f, r.Fly));
                var from = r.Thrower >= 0 ? Scene.HandOf(r.Thrower) : r.From;
                Put(Vector3.Lerp(from, r.To, part) + Vector3.up * (0.3f * Flight.Gravity * r.Fly * r.Fly * part * (1f - part)));
            }
            if (!received && t >= r.Fly) { received = true; Fx.Catch(View.ToWorld(Position)); }
            if (t > r.Fly && r.Receiver >= 0 && Following) { Throwing = false; glove = r.Receiver; Field.Has(glove); }
            else if (t > r.Fly + 0.7f) { Throwing = false; Show(false); }
        }

        private static void Fly()
        {
            double age = Time.timeAsDouble - began;
            // A long hitch is caught up over a few frames, not all at once.
            for (int i = 0; i < 120 && flight.Age + Flight.Step <= age; i++)
            {
                was = flight.Position;
                float into = flight.Velocity.magnitude;
                var bump = flight.Tick();
                if (InPlay) Field.Step(flight);
                if (bump == Bump.Wall || bump == Bump.Ground && into > 4f) Fx.Bounce(View.ToWorld(flight.Position), bump == Bump.Wall ? 1f : Mathf.InverseLerp(4f, 25f, into) * 0.6f);
                if (Pitched && was.z > Park.HomeZ && flight.Position.z <= Park.HomeZ) Zone.Mark = Vector3.Lerp(was, flight.Position, Mathf.InverseLerp(was.z, flight.Position.z, Park.HomeZ));
                if (Pitched && flight.Position.z < Park.HomeZ - 1.6f)
                {
                    // Into the catcher's mitt, and he tosses it back.
                    Vector3 mitt = flight.Position;
                    Fx.Catch(View.ToWorld(mitt));
                    Toss(new Relay { Thrower = Park.Catcher, Receiver = -1, From = mitt, To = Park.Mound + Vector3.up * 1.4f, Hold = 0.45f, Fly = 0.75f }, Time.timeAsDouble);
                    return;
                }
            }
            float part = Mathf.Clamp01((float)((age - flight.Age) / Flight.Step));
            Put(Vector3.Lerp(was, flight.Position, 1f) + flight.Velocity * (part * Flight.Step));
            Vector3 v = flight.Velocity;
            Vector3 axis = Vector3.Cross(Vector3.up, v);
            if (axis.sqrMagnitude > 0.01f) ball.transform.Rotate(axis.normalized, Mathf.Min(v.magnitude, 25f) * 60f * Time.deltaTime * (flight.Bounced ? 1f : -1f), Space.World);
            if (flight.Age > 14f) { flight = null; Show(false); }
        }

        private static void Put(Vector3 at)
        {
            Position = at;
            ball.transform.localPosition = at;
        }

        /// <summary>The film jumps about, and its tail shouldn't.</summary>
        public static void Snip() { if (trail != null) trail.Clear(); }

        private static void Show(bool on)
        {
            if (ball.activeSelf != on) ball.SetActive(on);
            trail.emitting = on && (flight != null || Throwing);
            if (!on) trail.Clear();
        }

        private static void Make(Transform park)
        {
            ball = ParkModel.Baseball(park, owned);
            trail = ball.AddComponent<TrailRenderer>();
            trail.time = 0.35f;
            trail.widthCurve = new AnimationCurve(new Keyframe(0f, 0.18f), new Keyframe(1f, 0f));
            trail.startColor = new Color(1f, 0.8f, 0.35f, 0.6f);
            trail.endColor = new Color(1f, 0.6f, 0.3f, 0f);
            trail.sharedMaterial = Materials.Flat();
            trail.shadowCastingMode = ShadowCastingMode.Off;
            owned.Add(trail.sharedMaterial);
            var s = new Shapes();
            s.Lathe(new Color(0.12f, 0.14f, 0.18f), Vector3.zero, 16, new Vector2(1f, 0f), new Vector2(0f, 0.2f));
            shadow = s.Build("BallShadow", park, owned);
            foreach (var r in shadow.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.Off;
            ball.SetActive(false);
            shadow.SetActive(false);
        }

        public static void Clear()
        {
            if (ball != null) Object.Destroy(ball);
            if (shadow != null) Object.Destroy(shadow);
            ball = shadow = null;
            foreach (var o in owned) if (o != null) Object.Destroy(o);
            owned.Clear();
            flight = null;
            holder = Protocol.Nobody;
            glove = -1;
            InPlay = Pitched = Caught = Following = Throwing = false;
            Plan = BatPlan.None;
        }
    }

    /// <summary>The strike zone, for the two people it matters to, and where the last pitch crossed it.</summary>
    internal static class Zone
    {
        private static readonly List<Object> owned = new List<Object>();
        private static GameObject frame, mark, sweet;
        public static Vector3? Mark;

        public static void Tick(Transform park)
        {
            if (frame == null) Make(park);
            var stage = View.Now.Stage;
            var role = View.MyRole;
            bool on = (role == Role.Batter || role == Role.Pitcher) && !BallView.InPlay && (stage == Stage.Ready || stage == Stage.Pitch || stage == Stage.Result);
            if (frame.activeSelf != on) frame.SetActive(on);
            // Where the sweet spot will come through, from where you're standing: line it up with the ball.
            var me = PlayerRegistry.LocalPlayer;
            bool filmed = on && Film.Going;
            bool batting = on && !filmed && role == Role.Batter && stage != Stage.Result && me != null && me.PlayerBody != null;
            if (sweet.activeSelf != batting) sweet.SetActive(batting);
            if (batting)
            {
                float x = View.ToPark(me.PlayerBody.transform.position).x, side = -Mathf.Sign(x);
                var size = BatSize.Of(Net.Bat);
                sweet.transform.localPosition = new Vector3(x + side * Contact.SweetReach(Net.Bat), 0f, 0f);
                sweet.transform.localScale = new Vector3(Contact.SweetHalf * size.Sweet * 1.23f * size.Length, 1f, 1f);
            }
            bool marked = on && Mark.HasValue;
            if (mark.activeSelf != marked) mark.SetActive(marked);
            if (marked) mark.transform.localPosition = Mark.Value;
        }

        private static void Make(Transform park)
        {
            var white = new Color(1f, 1f, 1f);
            float w = Park.ZoneHalf, low = Park.ZoneLow, high = Park.ZoneHigh, z = Park.HomeZ;
            var s = new Shapes();
            void Line(float x0, float y0, float x1, float y1) => s.Box(white, new Vector3((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, z), new Vector3(Mathf.Abs(x1 - x0) + 0.012f, Mathf.Abs(y1 - y0) + 0.012f, 0.012f));
            Line(-w, low, w, low); Line(-w, high, w, high); Line(-w, low, -w, high); Line(w, low, w, high);
            frame = s.Build("StrikeZone", park, owned, 0f, 0f, 0.8f);
            // A metre either side of nothing, to be scaled to the bat.
            var b = new Shapes();
            foreach (float y in new[] { low - 0.05f, high + 0.05f }) b.Box(ParkModel.SweetColour, new Vector3(0f, y, z), new Vector3(2f, 0.05f, 0.02f));
            b.Quad(ParkModel.SweetColour, new Vector3(-1f, 0.07f, z - 0.45f), new Vector3(-1f, 0.07f, z + 0.45f), new Vector3(1f, 0.07f, z + 0.45f), new Vector3(1f, 0.07f, z - 0.45f));
            sweet = b.Build("SweetZone", park, owned, 0f, 0f, 0.8f);
            foreach (var r in sweet.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.Off;
            var m = new Shapes();
            m.Ball(new Color(1f, 0.72f, 0.2f), Vector3.zero, Flight.Radius * 0.8f, 10);
            mark = m.Build("PitchMark", park, owned, 0f, 0f, 1f);
            foreach (var r in frame.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.Off;
            foreach (var r in mark.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.Off;
        }

        public static void Clear()
        {
            if (frame != null) Object.Destroy(frame);
            if (mark != null) Object.Destroy(mark);
            if (sweet != null) Object.Destroy(sweet);
            frame = mark = sweet = null;
            Mark = null;
            foreach (var o in owned) if (o != null) Object.Destroy(o);
            owned.Clear();
        }
    }

    /// <summary>Which base you're skating for: a ring round it and an arrow over it, red once the ball's on its way there.</summary>
    internal static class NextBase
    {
        private static readonly List<Object> owned = new List<Object>();
        private static readonly GameObject[] signs = new GameObject[2];

        /// <summary>The last base you've touched, while you're running.</summary>
        public static int Reached;
        public static bool Running => View.MyRole == Role.Runner && View.Now.Stage == Stage.InPlay;
        public static bool Danger => BallView.Throwing && BallView.Relay.Base == Reached + 1;

        public static void Tick(Transform park)
        {
            if (signs[0] == null) for (int i = 0; i < 2; i++) signs[i] = Make(park, i == 0 ? new Color(1f, 0.8f, 0.3f) : new Color(1f, 0.25f, 0.2f));
            bool on = Running && Reached < 4;
            for (int i = 0; i < 2; i++)
            {
                bool show = on && Danger == (i == 1);
                if (signs[i].activeSelf != show) signs[i].SetActive(show);
                if (!show) continue;
                signs[i].transform.localPosition = Slapball.Running.Base(Reached + 1);
                signs[i].transform.GetChild(0).localPosition = Vector3.up * (0.25f * Mathf.Sin(Time.time * 5f));
            }
        }

        private static GameObject Make(Transform park, Color colour)
        {
            var root = new GameObject("NextBase");
            root.transform.SetParent(park, false);
            var arrow = new Shapes();
            arrow.Lathe(colour, Vector3.up * 3.2f, 4, new Vector2(0f, 0f), new Vector2(0.55f, 0.8f), new Vector2(0.2f, 0.8f), new Vector2(0.2f, 1.5f), new Vector2(0f, 1.5f));
            arrow.Build("Arrow", root.transform, owned, 0f, 0f, 1f);
            var ring = new Shapes();
            ring.Sector(colour, Vector3.zero, Slapball.Running.Touch - 0.12f, Slapball.Running.Touch, 0f, 360f, 0.09f, 40);
            ring.Build("Ring", root.transform, owned, 0f, 0f, 1f);
            foreach (var r in root.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.Off;
            root.SetActive(false);
            return root;
        }

        public static void Clear()
        {
            for (int i = 0; i < 2; i++) { if (signs[i] != null) Object.Destroy(signs[i]); signs[i] = null; }
            foreach (var o in owned) if (o != null) Object.Destroy(o);
            owned.Clear();
            Reached = 0;
        }
    }

    /// <summary>The score, out on the board in centre field.</summary>
    internal static class Scoreboard
    {
        private static TextMesh text;
        private static bool failed;

        public static void Tick(Transform park)
        {
            if (failed) return;
            if (text == null)
            {
                var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                if (font == null) { failed = true; return; }   // it's on the HUD too
                var go = new GameObject("SlapballScore");
                go.transform.SetParent(park, false);
                go.transform.localPosition = ParkModel.Board + Vector3.back * 0.35f;
                text = go.AddComponent<TextMesh>();
                text.font = font;
                text.fontSize = 90;
                text.characterSize = 0.16f;
                text.anchor = TextAnchor.MiddleCenter;
                text.alignment = TextAlignment.Center;
                text.color = new Color(1f, 0.86f, 0.5f);
                go.GetComponent<MeshRenderer>().sharedMaterial = font.material;
            }
            var s = View.Now;
            string words = s.Practice ? $"FROSTLINE PARK\n{Challenge.Name(s.Kind).ToUpperInvariant()}\n{(View.HitWords.Length > 0 ? View.HitWords : " ")}"
                : $"{Hud.Name(false).ToUpperInvariant()} {s.Red}    {Hud.Name(true).ToUpperInvariant()} {s.Blue}\n{(s.BlueBats != s.BlueFirst ? "BOTTOM" : "TOP")} {s.Inning}\nB {s.Balls}   S {s.Strikes}   O {s.Outs}";
            if (text.text != words) text.text = words;
        }

        public static void Clear()
        {
            if (text != null) Object.Destroy(text.gameObject);
            text = null;
            failed = false;
        }
    }

    /// <summary>
    /// At bat you see it through your own eyes, with your head turned to the pitcher (or from behind the plate, if you'd
    /// rather). Hit it and you look where you're skating, or at the ball for as long as you hold the game's own Track
    /// button. The pitcher and the bench watch the ball chased across the
    /// park; fielders keep their own eyes, looking level instead of down at a puck.
    /// </summary>
    internal static class BatterCamera
    {
        private static PlayerCamera moved;
        private static Vector3 home;
        private static PlayerInput level;
        private static Quaternion turned;
        private static Camera reaching;
        private static float reach, near, running;
        private static Vector3 seat;
        private static bool shown;
        private static float eye, fov;           // how far round to the ball you're looking, 0 to 1
        private static bool zoomed;
        private const float ChaseAfter = 0.3f, LookRound = 0.45f;

        public static void Tick()
        {
            var me = PlayerRegistry.LocalPlayer;
            var cam = me != null ? me.PlayerCamera : null;
            if (me != null && me.PlayerInput != null)
            {
                level = me.PlayerInput;
                level.InitialLookAngle = 3f;
            }
            if (cam != null && cam.UnityCamera != null && reaching != cam.UnityCamera)
            {
                reaching = cam.UnityCamera;
                reach = reaching.farClipPlane;
                near = reaching.nearClipPlane;
                reaching.farClipPlane = Mathf.Max(reach, 520f);   // the hills
                reaching.nearClipPlane = Mathf.Min(near, 0.1f);   // your own bat
            }
            bool on = cam != null && cam.IsEnabled && View.MyRole.HasValue, eyes = Settings.Now.FirstPerson;
            if (cam != null && cam.UnityCamera != null && zoomed && !Film.Rolling) { cam.UnityCamera.fieldOfView = fov; zoomed = false; }
            running = View.MyRole == Role.Runner ? running + Time.deltaTime : 0f;
            bool filmed = on && Film.Going;
            bool batting = on && !filmed && Settings.Now.BatterCamera && View.MyRole == Role.Batter;
            bool chasing = on && Settings.Now.ChaseCamera && BallView.Following && BallView.HitAgo > ChaseAfter && View.MyRole != Role.Fielder && View.MyRole != Role.Runner || filmed;
            bool turning = on && !filmed && moved != null && View.MyRole == Role.Runner && running < LookRound;
            bool menu = on && View.Now.Stage == Stage.Menu;
            bool mine = batting || chasing || turning || menu;
            if (!mine || moved != null && moved != cam) StepIn();
            if (!mine) { Watch(me, cam, on); return; }
            eye = 0f;

            if (moved == null)
            {
                moved = cam;
                home = cam.transform.localPosition;
                shown = false;
                seat = Vector3.zero;
            }
            if (menu)
            {
                // Slowly round the park while somebody chooses.
                float a = Time.unscaledTime * 0.07f;
                Vector3 from = View.ToWorld(new Vector3(Mathf.Sin(a) * 15f, 9f + 2f * Mathf.Sin(a * 0.7f), -40f + 5f * Mathf.Cos(a)));
                Show(true);
                cam.transform.SetPositionAndRotation(from, Quaternion.LookRotation(View.ToWorld(new Vector3(0f, 2.5f, -6f)) - from));
                return;
            }
            if (Film.Rolling)
            {
                if (!zoomed) { fov = cam.UnityCamera.fieldOfView; zoomed = true; }
                Film.Shot(out var stand, out var look, out float wide);
                Show(Film.Hitter != View.Me);
                cam.UnityCamera.fieldOfView = wide;
                cam.transform.SetPositionAndRotation(View.ToWorld(stand), Quaternion.LookRotation(look - stand));
                return;
            }
            var parent = cam.transform.parent;
            Vector3 own = parent != null ? parent.TransformPoint(home) : home;
            if (turning)
            {
                // From the plate round to where the skates are pointing. The game has already turned the camera there.
                float part = Mathf.SmoothStep(0f, 1f, running / LookRound);
                Show(false);
                cam.transform.SetPositionAndRotation(Vector3.Lerp(seat, own, part), Quaternion.Slerp(turned, cam.transform.rotation, part));
                return;
            }

            Vector3 at = View.ToWorld(Park.Home + new Vector3(0f, Settings.Now.CameraUp, -Settings.Now.CameraBack));
            var ahead = Quaternion.LookRotation(View.ToWorld(Park.Home + new Vector3(0f, 1.1f, 9f)) - at);
            if (eyes && batting)
            {
                // Leaning in over the plate a little and a step behind it, so the pitcher and the plate are both in view.
                var body = View.ToPark(own);
                float side = Mathf.Sign(body.x - Park.Home.x);
                at = View.ToWorld(new Vector3(body.x - side * 0.8f, Mathf.Clamp(body.y, 1.5f, 2f), body.z - 0.9f));
                ahead = Quaternion.LookRotation(View.ToWorld(Park.Home + new Vector3(side * 0.1f, 0.95f, 1.6f)) - at);
            }
            Show(chasing || !eyes);
            if (seat == Vector3.zero) { turned = batting ? ahead : cam.transform.rotation; seat = batting ? at : own; }
            var want = ahead;
            if (chasing)
            {
                Vector3 b = BallView.Position, way = b - Park.Home;
                way.y = 0f;
                // Behind the ball and above it, but never through the fence, nor back over the backstop for a foul.
                if (way.z > 1f && Mathf.Abs(Park.Bearing(b)) < 60f)
                {
                    float far = Mathf.Clamp(way.magnitude - 11f, -Settings.Now.CameraBack, Park.FenceAt(Mathf.Min(45f, Mathf.Abs(Park.Bearing(b)))) - 9f);
                    at = View.ToWorld(Park.Home + way.normalized * far + Vector3.up * (4f + Mathf.Min(b.y, 14f) * 0.45f));
                    want = Quaternion.LookRotation(View.ToWorld(b) - Vector3.up * 0.4f - seat);
                }
                seat = Vector3.Lerp(seat, at, 1f - Mathf.Exp(-3.2f * Time.deltaTime));
            }
            else if (!BallView.Following) seat = at;
            if (!chasing && BallView.InPlay && BallView.Showing)
            {
                Vector3 to = View.ToWorld(BallView.Position) - at;
                if (to.z > 1f) want = Quaternion.LookRotation(to);   // not back over its own shoulder for a foul
            }
            turned = Quaternion.Slerp(turned, want, 1f - Mathf.Exp(-7f * Time.deltaTime));
            if (!BallView.Following && Quaternion.Angle(turned, ahead) > 25f) turned = ahead;   // cut back, don't swing round
            cam.transform.SetPositionAndRotation(seat, turned);
        }

        /// <summary>
        /// The game's puck camera, on the ball: hold Track and your eyes stay on it, all the way round if they have to,
        /// while the keys go on steering your skates.
        /// </summary>
        private static void Watch(Player me, PlayerCamera cam, bool on)
        {
            var input = on ? me.PlayerInput : null;
            bool may = input != null && cam.PlayerBody != null && (View.MyRole == Role.Runner || View.MyRole == Role.Fielder);
            bool want = may && BallView.Showing && input.TrackInput.ClientValue && !input.LookInput.ClientValue;
            eye = may ? Mathf.MoveTowards(eye, want ? 1f : 0f, Time.deltaTime * 6f) : 0f;
            if (eye <= 0f) return;
            Vector3 to = View.ToWorld(BallView.Position) - cam.transform.position;
            if (to.sqrMagnitude < 0.04f) return;
            var round = Quaternion.LookRotation(to);
            if (want)
            {
                // Everyone else sees your head turn, as far as heads go.
                Vector3 a = VectorMath.WrapEulerAngles((Quaternion.Inverse(cam.PlayerBody.transform.rotation) * round).eulerAngles);
                input.LookAngleInput.ClientValue = Vector3.Lerp(input.LookAngleInput.ClientValue, VectorMath.Vector2Clamp(a, input.MinimumLookAngle, input.MaximumLookAngle), Time.deltaTime * 10f);
            }
            cam.transform.rotation = Quaternion.Slerp(cam.transform.rotation, round, Mathf.SmoothStep(0f, 1f, eye));
        }

        /// <summary>Your own body, which you only see from outside it.</summary>
        private static void Show(bool on)
        {
            if (on == shown || moved == null || moved.PlayerBody == null || moved.PlayerBody.MeshRendererHider == null) return;
            shown = on;
            if (on) moved.PlayerBody.MeshRendererHider.ShowMeshRenderers(); else moved.PlayerBody.MeshRendererHider.HideMeshRenderers();
        }

        /// <summary>Back behind your own eyes.</summary>
        private static void StepIn()
        {
            if (moved != null)
            {
                moved.transform.localPosition = home;
                if (moved.IsEnabled) Show(false);
            }
            moved = null;
            shown = false;
            seat = Vector3.zero;
        }

        public static void Restore()
        {
            StepIn();
            if (level != null) level.InitialLookAngle = SettingsManager.CameraAngle;
            level = null;
            if (reaching != null && zoomed) reaching.fieldOfView = fov;
            zoomed = false;
            eye = 0f;
            if (reaching != null) { reaching.farClipPlane = reach; reaching.nearClipPlane = near; }
            reaching = null;
        }
    }
}
