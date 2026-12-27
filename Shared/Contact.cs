using UnityEngine;

namespace Slapball
{
    /// <summary>The bat as a line from the knob to the end of the barrel.</summary>
    public struct BatLine
    {
        public Vector3 Knob, End;
        public BatLine(Vector3 knob, Vector3 end) { Knob = knob; End = end; }
        public Vector3 At(float along) => Vector3.LerpUnclamped(Knob, End, along);
        public static BatLine Lerp(in BatLine a, in BatLine b, float t) => new BatLine(Vector3.Lerp(a.Knob, b.Knob, t), Vector3.Lerp(a.End, b.End, t));
    }

    /// <summary>The bats to choose from: a small one's easy to hit with, a big one hits harder and further from you.</summary>
    public struct BatSize
    {
        public string Name, Does;
        public float Length, Thick, Power, Help;
        public float Sweet;     // how big its sweet spot is, next to a regular one's
        public const int Regular = 1;
        public static readonly BatSize[] All =
        {
            new BatSize { Name = "Small", Does = "big sweet spot, less power", Length = 0.92f, Thick = 0.85f, Power = 0.92f, Help = 0.2f, Sweet = 1.35f },
            new BatSize { Name = "Regular", Does = "a bit of both", Length = 1f, Thick = 1f, Power = 1f, Help = 0f, Sweet = 1f },
            new BatSize { Name = "Big", Does = "more power, tiny sweet spot", Length = 1.08f, Thick = 1.3f, Power = 1.1f, Help = -0.2f, Sweet = 0.65f },
        };
        public static BatSize Of(int size) => All[Mathf.Clamp(size, 0, All.Length - 1)];
    }

    public struct Meeting { public float When, Along, Under; public Vector3 Normal, Ball; }

    /// <summary>Bat on ball. Where they touch and how the bat is moving decide everything; there are no dice.</summary>
    public static class Contact
    {
        public const float BatRadius = 0.055f;
        /// <summary>The sweet spot, along the bat: its middle, and how far it goes to either side. It's the bright band on the bat.</summary>
        public const float Sweet = 0.8f, SweetHalf = 0.075f;
        private const float Plenty = 23f;   // m/s of bat
        /// <summary>How much timing and height are played up: degrees of loft for a metre under it, and the spread of early and late.</summary>
        private const float LiftPerMetre = 130f, Spray = 1.9f;
        /// <summary>The knob is this far along the game's stick, so the bat is held at arm's length.</summary>
        public const float KnobAt = 0.25f;

        /// <summary>
        /// Where a bat is, for a stick with its hands and end here. A hockey stick hangs half a metre down to its end; a bat
        /// held like that comes down on top of everything, so it's lifted most of the way to level. The client draws it
        /// with this too, so the bat you see is the bat that hits.
        /// </summary>
        public static BatLine Bat(Vector3 knob, Vector3 end, float length = 1f)
        {
            float droop = knob.y - end.y;
            var bat = new BatLine(knob + Vector3.down * (droop * 0.35f), end + Vector3.up * (droop * 0.4f));
            bat.End = bat.At(length);
            return bat;
        }

        /// <summary>
        /// First moment in this step (0 to 1) the ball touches the bat. Both are walked together, so neither can pass
        /// through the other between steps. Height is how much of a miss above or below is let off: timing is the game,
        /// and height only shapes the hit. Help (0 to 1) is a beginner's bat: thicker, and easier still on height.
        /// </summary>
        public static bool Sweep(in BatLine was, in BatLine now, Vector3 ballWas, Vector3 ballNow, float reach, float height, float help, out Meeting m)
        {
            m = default;
            help = Mathf.Clamp01(help);
            reach += 0.1f * help;
            height = Mathf.Lerp(Mathf.Clamp01(height), 0.9f, help);
            float travel = (now.End - was.End).magnitude + (ballNow - ballWas).magnitude;
            int slices = Mathf.Clamp(Mathf.CeilToInt(travel / 0.02f), 2, 64);
            for (int i = 0; i <= slices; i++)
            {
                float t = (float)i / slices;
                var bat = BatLine.Lerp(was, now, t);
                Vector3 ball = Vector3.Lerp(ballWas, ballNow, t), line = bat.End - bat.Knob;
                float along = Mathf.Clamp01(Vector3.Dot(ball - bat.Knob, line) / Mathf.Max(line.sqrMagnitude, 1e-6f));
                Vector3 off = ball - bat.At(along);
                float under = off.y;
                off.y *= 1f - height;
                if (off.sqrMagnitude > reach * reach) continue;
                m = new Meeting { When = t, Along = along, Under = under, Ball = ball, Normal = off.sqrMagnitude > 1e-8f ? off.normalized : (ballWas - ballNow).normalized };
                return true;
            }
            return false;
        }

        /// <summary>
        /// The ball off the bat: the usual collision (q is how lively that part of the bat is, about 0.2 at the sweet
        /// spot), along a line between where the bat really touched it and the way the bat was going. Under the ball
        /// lifts it, over it drives it down, early pulls it and late pushes it. Those last two are played up, so the same
        /// swing a twentieth of a second out is down the line or foul.
        /// </summary>
        public static bool Hit(Vector3 pitch, Vector3 bat, in Meeting m, float power, float assist, float loft, float help, out Vector3 off, float sweet = 1f)
        {
            off = pitch;
            help = Mathf.Clamp01(help);
            // Swinging harder always helps, but past this it's worth less and less: where it's hit counts for more.
            float quick = bat.magnitude;
            if (quick > Plenty) bat *= (Plenty + (quick - Plenty) * 0.35f) / quick;
            bat *= power;
            // The game's stick always slopes down to its end and comes over the top, so taken literally nearly everything
            // would be driven into the dirt: the ups and downs of the swing and the touch count for less.
            bat.y *= 0.5f;
            Vector3 way = m.Normal;
            way.y *= 0.65f;
            way = way.sqrMagnitude > 1e-6f ? way.normalized : Vector3.up;
            float speed = bat.magnitude;
            if (speed > 2f)
            {
                Vector3 aim = bat / speed;
                loft = Mathf.Clamp(loft + m.Under * (1f - 0.6f * help) * (m.Under > 0f ? LiftPerMetre : LiftPerMetre * 0.65f), -20f, 62f);
                aim = (aim + Vector3.up * (Mathf.Tan(loft * Mathf.Deg2Rad) * new Vector2(aim.x, aim.z).magnitude)).normalized;
                way = Vector3.Lerp(way, aim, assist * Mathf.InverseLerp(2f, 9f, speed)).normalized;
            }
            float closing = Vector3.Dot(pitch - bat, way);
            if (closing >= 0f) return false;
            float good = Quality(m.Along, sweet), q = Mathf.Lerp(-0.2f, 0.21f, good);
            Vector3 glance = pitch - way * Vector3.Dot(pitch, way);
            off = Vector3.ClampMagnitude(way * (Vector3.Dot(pitch, way) - (1f + q) * closing) + glance * 0.3f, 47f);
            float bearing = Mathf.Atan2(off.x, off.z) * Mathf.Rad2Deg, wider = Mathf.Clamp(bearing * Mathf.Lerp(Spray, 1f, help), -140f, 140f);
            if (assist <= 0f || Mathf.Abs(bearing) > 90f) return true;
            float flat = new Vector2(off.x, off.z).magnitude, b = wider * Mathf.Deg2Rad;
            off = new Vector3(Mathf.Sin(b) * flat, off.y, Mathf.Cos(b) * flat);
            return true;
        }

        /// <summary>1 on the sweet spot, falling away to nothing over the wood either side of it.</summary>
        public static float Quality(float along, float sweet = 1f) => 1f - Mathf.SmoothStep(0f, 1f, (Mathf.Abs(along - Sweet) - SweetHalf * sweet) / 0.13f);

        /// <summary>How far from a batter's middle the sweet spot comes through, for a bat of this size: measured from real swings.</summary>
        public static float SweetReach(int size) => 0.88f + 1.19f * BatSize.Of(size).Length;
    }
}
