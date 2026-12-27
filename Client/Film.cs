using System.Collections.Generic;
using UnityEngine;

namespace Slapball.Client
{
    /// <summary>
    /// A home run, again: the swing as it was really swung, slowly, then up through the park with the ball, then over the
    /// wall. The batter's drawn from what this screen saw at the time; the ball's flown afresh.
    /// </summary>
    internal static class Film
    {
        private struct Pose { public Vector3 At, Size; public Quaternion Turn; }
        private sealed class Part { public MeshRenderer From; public GameObject Ghost; }
        private sealed class Frame { public double When; public Pose[] Body; public Vector3 Knob, End; }

        private const float Remember = 1.6f;
        private static readonly List<Object> owned = new List<Object>();
        private static readonly List<Part> parts = new List<Part>();
        private static readonly List<Frame> frames = new List<Frame>();
        private static readonly List<Renderer> hidden = new List<Renderer>();
        private static PlayerBody filmed;
        private static GameObject cast, bat;
        private static BallNote pitch, hit;
        private static double pitchedAt, hitAt;
        private static bool ready, rolling, burst;
        private static float flightTime, clock;
        private static Vector3 way, over;
        private static float open = 1f;             // which side of the plate the batter's facing
        private static Flight ball;
        private static bool afterHit;
        private static int shot;

        public static float T => Time.time - View.FilmBegan;
        /// <summary>From the ball going out to the end of it.</summary>
        public static bool Going => ready && T < Slapball.Film.End + 0.5f;
        /// <summary>The replay part.</summary>
        public static bool Rolling => rolling;
        public static ulong Hitter => hit.By;
        public static float PitchAge => (float)(hitAt - pitchedAt) + Mathf.Min(clock, 0.6f);
        public static Vector3 Ball => ball != null ? ball.Position : hit.At;
        public static bool Out => ball != null && ball.Outside;
        /// <summary>Since the last cut, for the flash.</summary>
        public static float SinceCut { get; private set; } = 9f;

        public static void Threw(in BallNote n, double due) { Cut(); pitch = n; pitchedAt = due; }

        public static void Struck(in BallNote n, double due)
        {
            hit = n;
            hitAt = due;
            var f = new Flight(n.At, n.Velocity);
            while (!f.Outside && f.Age < 12f) f.Tick();
            ready = f.Outside && f.LeftOverFence && n.By != Protocol.Nobody;
            flightTime = f.Age;
            over = f.LeftAt;
            way = new Vector3(n.Velocity.x, 0f, n.Velocity.z).normalized;
        }

        public static void Tick(Transform park)
        {
            SinceCut += Time.deltaTime;
            Remembering();
            bool roll = Going && T >= Slapball.Film.Swing && View.Now.Stage == Stage.Result;
            if (roll && !rolling) Begin(park);
            else if (!roll && rolling) Stop();
            if (rolling) Play();
        }

        // ---------------------------------------------------------------- what the batter did

        private static void Remembering()
        {
            var stage = View.Now.Stage;
            if (rolling || stage != Stage.Pitch && !(stage == Stage.InPlay && BallView.HitAgo < 0.7f)) return;
            var gear = Scene.GearOf(View.Now.Batter);
            var body = gear != null && gear.Stick != null && gear.Stick.Player != null ? gear.Stick.Player.PlayerBody : null;
            if (body == null) return;
            if (body != filmed)
            {
                Forget();
                filmed = body;
                bool own = View.Now.Batter == View.Me;
                foreach (var r in body.GetComponentsInChildren<MeshRenderer>())
                {
                    // Your own is there, only switched off.
                    var f = r.GetComponent<MeshFilter>();
                    if (f == null || f.sharedMesh == null || !r.enabled && !(own && body.MeshRendererHider != null && body.MeshRendererHider.meshRenderers.Contains(r))) continue;
                    parts.Add(new Part { From = r });
                }
            }
            var now = new Frame { When = Time.timeAsDouble, Body = new Pose[parts.Count], Knob = View.ToPark(gear.Knob), End = View.ToPark(gear.Tip) };
            for (int i = 0; i < parts.Count; i++)
            {
                if (parts[i].From == null) continue;
                var t = parts[i].From.transform;
                now.Body[i] = new Pose { At = View.ToPark(t.position), Turn = t.rotation, Size = t.lossyScale };
            }
            frames.Add(now);
            while (frames.Count > 0 && now.When - frames[0].When > Remember) frames.RemoveAt(0);
        }

        private static void Forget()
        {
            foreach (var p in parts) if (p.Ghost != null) Object.Destroy(p.Ghost);
            parts.Clear();
            frames.Clear();
            filmed = null;
        }

        // ---------------------------------------------------------------- playing it

        private static void Begin(Transform park)
        {
            rolling = true;
            burst = false;
            shot = -1;
            ball = null;
            cast = new GameObject("SlapballFilm");
            cast.transform.SetParent(park, false);
            foreach (var p in parts)
            {
                if (p.From == null) continue;
                p.Ghost = new GameObject("SlapballFilmPart");
                p.Ghost.transform.SetParent(cast.transform, false);
                p.Ghost.AddComponent<MeshFilter>().sharedMesh = p.From.GetComponent<MeshFilter>().sharedMesh;
                var r = p.Ghost.AddComponent<MeshRenderer>();
                r.sharedMaterials = p.From.sharedMaterials;
                if (p.From.HasPropertyBlock())
                {
                    var block = new MaterialPropertyBlock();
                    p.From.GetPropertyBlock(block);
                    r.SetPropertyBlock(block);
                }
            }
            if (frames.Count > 0)
            {
                bat = ParkModel.Bat(cast.transform, owned, 1f, View.Now.BlueBats ? ParkModel.BlueTeam : ParkModel.RedTeam);
                open = -Mathf.Sign(frames[frames.Count / 2].Knob.x - Park.Home.x);
            }
            // The real one's halfway up the first base line.
            if (filmed != null)
                foreach (var r in filmed.GetComponentsInChildren<Renderer>())
                    if (!r.forceRenderingOff) { r.forceRenderingOff = true; hidden.Add(r); }
        }

        private static void Stop()
        {
            rolling = false;
            foreach (var r in hidden) if (r != null) r.forceRenderingOff = false;
            hidden.Clear();
            foreach (var p in parts) p.Ghost = null;    // they go with the cast
            if (cast != null) Object.Destroy(cast);
            cast = bat = null;
            foreach (var o in owned) if (o != null) Object.Destroy(o);
            owned.Clear();
            ball = null;
            BallView.Snip();
        }

        /// <summary>The next pitch is on.</summary>
        public static void Cut()
        {
            if (rolling) Stop();
            ready = false;
            View.FilmBegan = -100f;
            frames.Clear();
        }

        private static void Play()
        {
            clock = Slapball.Film.Clock(T, flightTime);
            int now = T < Slapball.Film.Rise ? 0 : T < Slapball.Film.Over ? 1 : 2;
            if (now != shot)
            {
                shot = now;
                SinceCut = 0f;
                BallView.Snip();
                if (now == 0) Scene.Places();
            }
            Fly();
            if (!burst && Out) { burst = true; Fx.Fireworks(); }
            if (frames.Count == 0) return;
            int i = 0;
            while (i < frames.Count - 1 && frames[i].When < hitAt + clock) i++;
            var b = frames[i];
            var a = frames[Mathf.Max(0, i - 1)];
            float part = b.When > a.When ? Mathf.Clamp01((float)((hitAt + clock - a.When) / (b.When - a.When))) : 0f;
            for (int k = 0; k < parts.Count && k < b.Body.Length && k < a.Body.Length; k++)
            {
                var g = parts[k].Ghost;
                if (g == null || b.Body[k].Size == Vector3.zero || a.Body[k].Size == Vector3.zero) continue;
                g.transform.localPosition = Vector3.Lerp(a.Body[k].At, b.Body[k].At, part);
                g.transform.localRotation = Quaternion.Slerp(a.Body[k].Turn, b.Body[k].Turn, part);
                g.transform.localScale = b.Body[k].Size;
            }
            var size = BatSize.Of(View.Now.Bats.TryGetValue(Hitter, out byte held) ? held : BatSize.Regular);
            var line = Contact.Bat(Vector3.Lerp(a.Knob, b.Knob, part), Vector3.Lerp(a.End, b.End, part), size.Length);
            Vector3 along = line.End - line.Knob;
            if (along.sqrMagnitude < 0.01f) return;
            bat.transform.localPosition = line.Knob;
            bat.transform.localRotation = Quaternion.LookRotation(along);
            bat.transform.localScale = new Vector3(size.Thick, size.Thick, along.magnitude);
        }

        /// <summary>The pitch in, then the hit out, in the same steps as they first took.</summary>
        private static void Fly()
        {
            bool hitNow = clock >= 0f;
            float age = hitNow ? clock : Mathf.Max(0f, PitchAge);
            if (ball == null || hitNow != afterHit || ball.Age > age + 0.05f)
            {
                ball = hitNow ? new Flight(hit.At, hit.Velocity) : new Flight(pitch.At, pitch.Velocity, pitch.Break);
                if (hitNow && !afterHit) BallView.Field.Struck(ball, hit.Skill);
                afterHit = hitNow;
            }
            while (ball.Age + Flight.Step <= age)
            {
                ball.Tick();
                if (hitNow) BallView.Field.Step(ball);
            }
        }

        /// <summary>Where the camera is, in the park.</summary>
        public static void Shot(out Vector3 at, out Vector3 look, out float wide)
        {
            Vector3 b = Ball, across = new Vector3(way.z, 0f, -way.x);
            if (shot <= 0)
            {
                // Down low in front of them, drifting in as it's hit.
                float part = Mathf.InverseLerp(Slapball.Film.Swing, Slapball.Film.Rise, T);
                at = Park.Home + Vector3.Lerp(new Vector3(open * 2.9f, 0.95f, 2.6f), new Vector3(open * 2.3f, 1.05f, 2.2f), part);
                look = Park.Home + new Vector3(-open * 0.75f, 1.1f, 0f);
                wide = Mathf.Lerp(56f, 50f, part);
                return;
            }
            if (shot == 1)
            {
                // From the infield grass as it goes over.
                at = Park.Home + way * 8f + across * 3.5f + Vector3.up * 1.2f;
                look = b;
                wide = Mathf.Lerp(62f, 30f, Mathf.InverseLerp(8f, 45f, (b - at).magnitude));
                return;
            }
            // Up beside the wall where it leaves, on the side nearer the middle.
            float side = Vector3.Dot(across, -over) > 0f ? 1f : -1f;
            at = new Vector3(over.x, 0f, over.z) + across * (side * 9f) - way * 5f;
            float fence = Park.FenceHeight(Park.Bearing(over));
            at.y = fence + 1.5f;
            look = Vector3.Lerp(new Vector3(over.x, over.y, over.z), b, 0.85f);
            wide = 58f;
        }

        public static void Clear()
        {
            if (rolling) Stop();
            Forget();
            ready = false;
        }
    }
}
