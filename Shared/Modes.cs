using UnityEngine;

namespace Slapball
{
    /// <summary>What's being played, as chosen on the menu.</summary>
    public enum GameKind : byte { Game, Hitting, Pitching, Derby, Strikeouts }

    public struct Setup
    {
        public GameKind Kind;
        public byte Innings;
        public bool BlueFirst;      // which side bats first
        public byte Hitting;        // how hard it is for players: see Hitting
        public bool Challenge => Kind == GameKind.Derby || Kind == GameKind.Strikeouts;
    }

    /// <summary>
    /// How hard hitting is for players; the Drifts' own is their rating's business. Easy is the rules as they're set, and
    /// the others let off less: how far over or under the ball the bat can be, how thick it is, and what's thrown at you.
    /// </summary>
    public struct Hitting
    {
        public string Name, Does;
        public float Help, Height, Forgive;     // of what the rules give
        public float Pace, Arm;                 // times as fast, and this much better a pitcher
        public const byte Normal = 1;
        public static readonly Hitting[] All =
        {
            new Hitting { Name = "Easy", Does = "Get the timing right and you'll hit it.", Help = 1f, Height = 1f, Forgive = 1f, Pace = 1f, Arm = 0f },
            new Hitting { Name = "Normal", Does = "Timing and height both matter, and the pitches move more.", Help = 0.33f, Height = 0.5f, Forgive = 0.5f, Pace = 1.06f, Arm = 0.2f },
            new Hitting { Name = "Hard", Does = "Fast pitches, late breaks, and the bat's only as big as it looks.", Help = 0f, Height = 0.2f, Forgive = 0f, Pace = 1.13f, Arm = 0.4f },
        };
        public static Hitting Of(int n) => All[Mathf.Clamp(n, 0, All.Length - 1)];
    }

    /// <summary>One player's go at a challenge.</summary>
    public struct Entry
    {
        public ulong Id;
        public byte Score, Used;    // home runs or strikeouts; outs or batters gone
        public float Longest;       // m, in the derby
    }

    /// <summary>
    /// The derby: ten outs, and any swing that isn't a home run is one. The strikeout challenge: ten batters, each better
    /// than the last.
    /// </summary>
    public static class Challenge
    {
        public const int Goes = 10;

        /// <summary>How good the next batter is: a first game to a bit past an All-Star.</summary>
        public static int Batter(int used) => 100 + 110 * Mathf.Clamp(used, 0, Goes - 1);

        /// <summary>A fat one over the plate, a little quicker with every home run.</summary>
        public static Pitch Lob(float speed, int homers, System.Func<float> dice)
        {
            float R(float a, float b) => Mathf.Lerp(a, b, dice());
            var from = Park.Mound + new Vector3(R(-0.2f, 0.2f), 1.5f, -0.6f);
            var target = new Vector3(R(-0.28f, 0.28f), R(0.7f, 1.15f), Park.HomeZ);
            return Pitching.Aim(from, target, speed * R(0.95f, 1.05f) * (1f + 0.02f * Mathf.Min(homers, 15)), Pitching.Sorts[0].Break * 0.5f, "Lob");
        }

        public static string Name(GameKind kind) => kind == GameKind.Derby ? "Home Run Derby" : kind == GameKind.Strikeouts ? "Strikeout Challenge"
            : kind == GameKind.Hitting ? "Batting practice" : kind == GameKind.Pitching ? "Pitching practice" : "Game";
    }

    /// <summary>
    /// The home run film, in seconds from when it clears the fence: watch it go, then again slowly from the swing, up
    /// through the park, and over the wall. The clock it plays by is seconds from the crack of the bat.
    /// </summary>
    public static class Film
    {
        public const float Swing = 2f, Rise = 4.6f, Over = 6.7f, End = 9.4f, Skippable = 1.2f;
        private const float Early = 0.5f, Late = 0.12f, Before = 0.55f, After = 0.85f;

        /// <summary>When in the hit to show, for one that took this long to get out.</summary>
        public static float Clock(float t, float flight)
        {
            float back = Mathf.Max(Late, flight - Before);
            if (t < Rise) return Mathf.Lerp(-Early, Late, Mathf.InverseLerp(Swing, Rise, t));
            if (t < Over) return Mathf.Lerp(Late, back, Mathf.InverseLerp(Rise, Over, t));
            return Mathf.Lerp(back, flight + After, Mathf.InverseLerp(Over, End, t));
        }
    }
}
