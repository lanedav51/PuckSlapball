using UnityEngine;

namespace Slapball
{
    public struct Pitch { public Vector3 From, Velocity, Break, Target; public float Speed; public string Name; }

    /// <summary>
    /// You pitch by holding the button, swinging the ball and letting go. You choose the sort, how
    /// fast you swing is how fast it goes, and where your hand is at its fastest is where it's headed.
    /// </summary>
    public static class Pitching
    {
        public const float Slowest = 12.5f, Fastest = 24.5f;
        public const float SwingFrom = 7f, SwingFull = 30f;   // m/s of hand speed

        public struct Sort { public string Name, Does; public float Speed; public Vector3 Break; }

        /// <summary>What a pitcher can choose from. Left and right are as the pitcher sees them.</summary>
        public static readonly Sort[] Sorts =
        {
            new Sort { Name = "Heater", Does = "fast and straight", Speed = 1f, Break = new Vector3(0f, 2.5f, 0f) },
            new Sort { Name = "Hammer", Does = "drops", Speed = 0.86f, Break = new Vector3(0f, -4.5f, 0f) },
            new Sort { Name = "Sweeper", Does = "breaks left", Speed = 0.9f, Break = new Vector3(6f, -0.5f, 0f) },
            new Sort { Name = "Tailer", Does = "breaks right", Speed = 0.9f, Break = new Vector3(-6f, -0.5f, 0f) },
            new Sort { Name = "Floater", Does = "slow, to fool them", Speed = 0.68f, Break = Vector3.zero },
        };
        public const int Floater = 4;

        public static Pitch Throw(Vector3 hand, Vector3 fastestAt, float peak, Vector2 wild, int sort, float tired = 0f)
        {
            var kind = Sorts[Mathf.Clamp(sort, 0, Sorts.Length - 1)];
            float effort = Mathf.InverseLerp(SwingFrom, SwingFull, peak);
            float speed = Mathf.Max(11f, Mathf.Lerp(Slowest, Fastest, effort) * kind.Speed * (1f - 0.14f * tired));
            var target = new Vector3(Mathf.Clamp((fastestAt.x - Park.Mound.x) * 0.45f, -0.8f, 0.8f),
                Mathf.Lerp(0.3f, 1.65f, Mathf.InverseLerp(0.45f, 2.1f, fastestAt.y)), Park.HomeZ);
            // Flat out is hard to place.
            float loose = 0.05f + 0.22f * Mathf.InverseLerp(0.7f, 1f, effort) + 0.22f * tired;
            target += new Vector3(wild.x, wild.y, 0f) * loose;
            return Aim(hand, target, speed, kind.Break, kind.Name);
        }

        /// <summary>
        /// The start that brings it to the target through gravity, drag and its own break: a guess, then corrected by
        /// flying it.
        /// </summary>
        public static Pitch Aim(Vector3 from, Vector3 target, float speed, Vector3 spin, string name)
        {
            float time = Vector3.Distance(from, target) / speed;
            Vector3 v = (target - from) / time - (Vector3.down * Flight.Gravity + spin) * (0.5f * time);
            for (int i = 0; i < 8; i++)
            {
                if (!Arrive(from, v, spin, out var at, out float took)) break;
                Vector3 miss = target - at;
                miss.z = 0f;
                if (miss.sqrMagnitude < 1e-6f) break;
                v += miss / took;
            }
            return new Pitch { From = from, Velocity = v, Break = spin, Target = target, Speed = speed, Name = name };
        }

        /// <summary>Where a pitch crosses the plate, in the air as if there were no ground.</summary>
        private static bool Arrive(Vector3 from, Vector3 v, Vector3 spin, out Vector3 at, out float took)
        {
            at = from;
            took = 0f;
            for (int i = 0; i < 1200; i++)
            {
                Vector3 was = at;
                v += (Vector3.down * Flight.Gravity + spin - v * (Flight.Drag * v.magnitude)) * Flight.Step;
                at += v * Flight.Step;
                took += Flight.Step;
                if (at.z > Park.HomeZ) continue;
                at = Vector3.Lerp(was, at, Mathf.InverseLerp(was.z, at.z, Park.HomeZ));
                return true;
            }
            return false;
        }

        /// <summary>How tired an arm is, 0 to 1, after this many pitches in a game: slower and wilder.</summary>
        public static float Tired(int pitches) => Mathf.InverseLerp(25f, 60f, pitches);

        public static bool InZone(Vector3 at)
        {
            const float edge = Flight.Radius * 0.5f;
            return Mathf.Abs(at.x) <= Park.ZoneHalf + edge && at.y >= Park.ZoneLow - edge && at.y <= Park.ZoneHigh + edge;
        }
    }

    /// <summary>The throw button, client to server. Dropped: a menu opened or the like, so it's not a throw.</summary>
    public enum Grip : byte { Released, Held, Dropped }

    /// <summary>
    /// Watches the pitcher's hand while the button's held, and says how it was moving when they let go: the fastest of the
    /// last moments, so letting go a touch after the quick part doesn't cost them the pitch.
    /// </summary>
    public sealed class Windup
    {
        public const float ShortestHold = 0.12f, Memory = 0.25f;   // s
        private struct Moment { public Vector3 Hand, Velocity; public float At; }
        private readonly System.Collections.Generic.Queue<Moment> moments = new System.Collections.Generic.Queue<Moment>();
        private float held;

        public void Reset()
        {
            moments.Clear();
            held = 0f;
        }

        /// <summary>True on the step the ball's let go.</summary>
        public bool Step(Grip grip, Vector3 hand, Vector3 velocity, float dt, out Vector3 at, out float speed)
        {
            at = hand;
            speed = 0f;
            if (grip == Grip.Dropped) { Reset(); return false; }
            if (grip == Grip.Held || held > 0f) moments.Enqueue(new Moment { Hand = hand, Velocity = velocity, At = held });
            if (grip == Grip.Held)
            {
                held += dt;
                while (moments.Peek().At < held - Memory) moments.Dequeue();
                return false;
            }
            bool thrown = held >= ShortestHold;
            foreach (var m in moments)
            {
                float v = m.Velocity.magnitude;
                if (v <= speed) continue;
                speed = v;
                at = m.Hand;
            }
            Reset();
            return thrown;
        }
    }
}
