using System;
using UnityEngine;

namespace Slapball
{
    /// <summary>A computer batter's swing, decided as the ball's let go: when the bat's square, how high, how fast. Sent with the pitch.</summary>
    public struct BatPlan
    {
        public float At;        // s after the pitch; below 0 is no swing
        public float High, Spin;   // m, degrees/s
        public float Lean;      // m it steps in (or back) to get the sweet spot to it
        public static readonly BatPlan None = new BatPlan { At = -1f, High = 1f };
    }

    /// <summary>
    /// The Drifts: the computer's team, for when the other side's empty. It pitches and hits with the same ball and the
    /// same bat as a player. Its level is a player's rating over 1000: 0 is a first game, 1 an All-Star.
    /// </summary>
    public static class Computer
    {
        public const string Team = "Drifts";
        public const float StandOff = 2.2f;
        private const float Back = -115f, Through = 100f;

        /// <summary>Where its bat is, this long after the pitch. The client draws it with this too.</summary>
        public static BatLine Bat(in BatPlan p, float age)
        {
            float a = (p.At < 0f ? Back : Mathf.Clamp((age - p.At) * p.Spin, Back, Through)) * Mathf.Deg2Rad;
            var way = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            Vector3 middle = Park.Home + new Vector3(-StandOff + p.Lean, p.High, 0f);
            return new BatLine(middle + way * 1.2f, middle + way * 2.43f);
        }

        /// <summary>Better ones throw harder, break it more, change speeds and work the edges.</summary>
        public static Pitch Pitch(float level, float tired, Func<float> dice, float pace = 1f)
        {
            float R(float a, float b) => Mathf.Lerp(a, b, dice());
            float skill = Mathf.Clamp01(level);
            float speed = Mathf.LerpUnclamped(13.5f, 21.5f, Mathf.Min(level, 1.3f)) * R(0.93f, 1.06f) * (1f - 0.12f * tired) * pace;
            int sort = dice() < Mathf.Lerp(0.1f, 0.28f, skill) ? Pitching.Floater : Mathf.Min((int)(dice() * Pitching.Floater), Pitching.Floater - 1);
            var kind = Pitching.Sorts[sort];
            speed *= sort == Pitching.Floater ? 0.74f : Mathf.Lerp(1.06f, 1.06f * kind.Speed, 0.6f);
            const float half = Park.ZoneHalf, mid = (Park.ZoneLow + Park.ZoneHigh) * 0.5f, tall = (Park.ZoneHigh - Park.ZoneLow) * 0.5f;
            float edge = Mathf.Lerp(0.2f, 0.75f, skill) * (1f - 0.5f * tired);
            float X() { float x = R(-1f, 1f); return Mathf.Sign(x) * Mathf.Lerp(Mathf.Abs(x) * 0.8f, 0.85f, edge * dice()); }
            float x = X(), y = X();
            if (dice() < Mathf.Lerp(0.3f, 0.4f, skill))
            {
                float off = R(1.25f, 1.9f);
                if (dice() < 0.6f) x = Mathf.Sign(x) * off; else y = Mathf.Sign(y) * off;
            }
            float bend = Mathf.Lerp(0.25f, 1f, skill);
            var from = Park.Mound + new Vector3(R(-0.3f, 0.3f), 1.5f, -0.6f);
            return Pitching.Aim(from, new Vector3(x * half, Mathf.Max(0.2f, mid + y * tall), Park.HomeZ), Mathf.Clamp(speed, 11f, 24.5f),
                kind.Break * bend, kind.Name);
        }

        /// <summary>
        /// Whether, when and where it swings. Speed, break, a change of speed and the edges of the plate all fool it, the
        /// weaker the more.
        /// </summary>
        public static BatPlan Swing(in Pitch p, float level, float lastSpeed, Func<float> dice)
        {
            var ball = new Flight(p.From, p.Velocity, p.Break);
            Vector3 was = ball.Position;
            while (ball.Position.z > Park.HomeZ && ball.Age < 4f) { was = ball.Position; ball.Tick(); }
            var at = Vector3.Lerp(was, ball.Position, Mathf.InverseLerp(was.z, ball.Position.z, Park.HomeZ));
            float skill = Mathf.Clamp(level, 0f, 1.3f);
            float outside = Mathf.Max(0f, Mathf.Max(Mathf.Abs(at.x) - Park.ZoneHalf, Mathf.Max(Park.ZoneLow - at.y, at.y - Park.ZoneHigh)));
            bool strike = Pitching.InZone(at) && !ball.Bounced;
            float eager = strike ? Mathf.Lerp(0.66f, 0.86f, skill) : Mathf.Lerp(0.4f, 0.22f, skill) * Mathf.Clamp01(1f - outside / 0.7f);
            if (dice() > eager) return BatPlan.None;

            float fast = Mathf.InverseLerp(Pitching.Slowest, Pitching.Fastest, p.Speed);
            float change = lastSpeed > 0f ? Mathf.Abs(p.Speed - lastSpeed) / 10f : 0f;
            float bend = new Vector2(p.Break.x / 6f, p.Break.y / 4.5f).magnitude;
            float late = Mathf.LerpUnclamped(0.052f, 0.04f, skill) * Mathf.Lerp(0.75f, 1.45f, fast) * (1f + 0.5f * change);
            float wide = Mathf.LerpUnclamped(0.32f, 0.26f, skill) * (0.8f + 0.45f * bend) * (outside > 0f ? 1.4f : 1f);
            float steps = Mathf.Lerp(0.142f, 0.123f, skill * 2f);
            float Bell() => dice() + dice() + dice() + dice() - 2f;   // about -2 to 2, spread 0.58
            return new BatPlan
            {
                At = Mathf.Max(0.05f, ball.Age + Bell() * 1.73f * late),
                High = Mathf.Clamp(at.y - 0.03f + Bell() * 1.73f * wide, 0.25f, 1.9f),
                Spin = Mathf.Lerp(620f, 645f, skill) * Mathf.Lerp(0.88f, 1.08f, dice()),
                Lean = Mathf.Clamp(at.x + Bell() * 1.73f * steps, -0.6f, 0.6f),
            };
        }
    }

    /// <summary>What a player's worth: 0 to begin with, 1000 is an All-Star, and the computer's team keeps pace with it.</summary>
    public static class Rating
    {
        public static int Change(float mine, float theirs, int margin)
        {
            float expected = 1f / (1f + Mathf.Pow(10f, (theirs - mine) / 500f));
            float result = margin > 0 ? 1f : margin < 0 ? 0f : 0.5f;
            float change = (result - expected) * 100f * (1f + 0.12f * (Mathf.Min(Mathf.Abs(margin), 6) - 1));
            if (margin == 0) change = (result - expected) * 60f;
            if (change < 0f) change *= Mathf.Lerp(0.25f, 1f, mine / 600f);   // easy on beginners
            return Mathf.Max(-(int)mine, Mathf.RoundToInt(change));
        }

        public static string Title(float rating) => rating < 250f ? "Rookie" : rating < 600f ? "Regular" : rating < 1000f ? "Slugger" : "All-Star";
    }

    /// <summary>
    /// What the numbers on screen say. The park's a bit over half size, so speeds and distances are given as they'd be on
    /// a full one: that's how fast a pitch feels, and how far a home run looks.
    /// </summary>
    public static class Units
    {
        public const float FullSize = 1.8f;
        public static string Speed(float ms) => $"{ms * FullSize * 2.237f:0} mph";
        public static string Distance(float m) => $"{m * FullSize * 3.281f:0} ft";
    }
}
