using System.Collections.Generic;
using UnityEngine;

namespace Slapball
{
    /// <summary>
    /// Frostline Park, as numbers: the server builds its colliders from this, the client its scenery, and the ball flies
    /// against it on both. Ground is y = 0 here; the world's ice height is added on the way in and out.
    /// It has a real park's proportions at 1 to <see cref="Units.FullSize"/>: 325 ft down the lines, 375 in the alleys and
    /// 395 to centre. The game's network clamps bodies to 25 m either side and 50 m either end, but the ball and the
    /// snowmen aren't bodies, so only players are kept to that (<see cref="PlayersReach"/>).
    /// </summary>
    public static class Park
    {
        public const float HomeZ = -34f, BasePath = 16f, MoundDistance = 12f;
        public const float Line = 55f, Centre = 67f, LineAngle = 45f;
        public const float PlayersReach = 24.4f;     // m either side of the middle, where players have to stop

        /// <summary>Where the wall beside the dugouts meets the backstop's. Above the walls, which are made from it.</summary>
        private static readonly Vector3 SideCorner = new Vector3(23.5f, 0f, -34f);
        public static readonly Vector3 Home = new Vector3(0f, 0f, HomeZ);
        public static readonly Vector3 Mound = new Vector3(0f, 0f, HomeZ + MoundDistance);
        public static readonly Vector3 First = Home + new Vector3(0.70711f, 0f, 0.70711f) * BasePath;
        public static readonly Vector3 Second = Home + new Vector3(0f, 0f, 1.41421f) * BasePath;
        public static readonly Vector3 Third = Home + new Vector3(-0.70711f, 0f, 0.70711f) * BasePath;

        /// <summary>The strike zone, over the plate.</summary>
        public const float ZoneHalf = 0.42f, ZoneLow = 0.5f, ZoneHigh = 1.4f;

        public struct Wall
        {
            public Vector3 A, B;         // along the ground
            public float HeightA, HeightB;
            public bool Fence;           // fair territory: over it is a home run
            public Vector3 Inward;       // which way is the field
        }

        public static readonly Wall[] Walls = MakeWalls();

        /// <summary>The snowmen: where each stands.</summary>
        public struct Spot { public Vector3 At; }

        public static readonly Spot[] Snowmen =
        {
            new Spot { At = new Vector3(10.2f, 0f, -20.5f) },
            new Spot { At = new Vector3(5f, 0f, -12.5f) },
            new Spot { At = new Vector3(-5f, 0f, -12.5f) },
            new Spot { At = new Vector3(-10.2f, 0f, -20.5f) },
            new Spot { At = new Vector3(-18.5f, 0f, 2f) },
            new Spot { At = new Vector3(0f, 0f, 12f) },
            new Spot { At = new Vector3(18.5f, 0f, 2f) },
            new Spot { At = new Vector3(0f, 0f, HomeZ - 2.1f) },
        };
        /// <summary>Which is which: right to left round the infield, then the outfield, then the catcher.</summary>
        public const int FirstBase = 0, SecondBase = 1, Shortstop = 2, ThirdBase = 3, Catcher = 7;

        /// <summary>Where the team at bat waits. Blue's is on the first base side.</summary>
        public static Vector3 Dugout(bool blue, int seat) => BySideWall(blue ? 1f : -1f, 4f + seat % 6 * 1.8f, 4.9f);

        /// <summary>Which way the wall beside the dugouts goes, up to the foul pole.</summary>
        public static Vector3 SideWay(float side)
        {
            var to = (OnFence(LineAngle) - SideCorner).normalized;
            return new Vector3(to.x * side, 0f, to.z);
        }
        /// <summary>So far along it from the corner, and so far out from it.</summary>
        public static Vector3 BySideWall(float side, float along, float out_)
        {
            var way = SideWay(side);
            return new Vector3(SideCorner.x * side, 0f, SideCorner.z) + way * along + new Vector3(-way.z * side, 0f, way.x * side) * out_;
        }

        /// <summary>How far the fence is at this many degrees off centre.</summary>
        public static float FenceAt(float degrees) => Line + (Centre - Line) * Mathf.Cos(2f * Mathf.Min(LineAngle, Mathf.Abs(degrees)) * Mathf.Deg2Rad);

        /// <summary>And how high: a little higher towards the poles, where it's nearer.</summary>
        public static float FenceHeight(float degrees) =>
            Mathf.Lerp(2.6f, 3.4f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(12f, 38f, Mathf.Abs(degrees))));

        /// <summary>Degrees off a line from home through second: right field is positive.</summary>
        public static float Bearing(Vector3 p) => Mathf.Atan2(p.x - Home.x, p.z - Home.z) * Mathf.Rad2Deg;

        public static float FromHome(Vector3 p) => new Vector2(p.x - Home.x, p.z - Home.z).magnitude;

        public static bool Fair(Vector3 p) => Mathf.Abs(Bearing(p)) <= LineAngle + 0.15f;

        public static Vector3 OnFence(float degrees)
        {
            float a = degrees * Mathf.Deg2Rad;
            return Home + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * FenceAt(degrees);
        }

        private static Wall[] MakeWalls()
        {
            var points = new List<Vector3>();
            var heights = new List<float>();
            for (int i = 0; i <= 18; i++)
            {
                float a = -LineAngle + i * 5f;
                points.Add(OnFence(a));
                heights.Add(FenceHeight(a));
            }
            int fences = points.Count - 1;
            // Foul ground, from the right field pole round behind home and back up to the left field pole.
            void Corner(float x, float z, float h) { points.Add(new Vector3(x, 0f, z)); heights.Add(h); }
            Corner(SideCorner.x, SideCorner.z, 4f); Corner(17f, -43f, 9f); Corner(-17f, -43f, 9f); Corner(-SideCorner.x, SideCorner.z, 4f);
            var walls = new Wall[points.Count];
            for (int i = 0; i < walls.Length; i++)
            {
                int j = (i + 1) % points.Count;
                Vector3 along = (points[j] - points[i]).normalized;
                walls[i] = new Wall
                {
                    A = points[i], B = points[j], HeightA = heights[i], HeightB = heights[j],
                    Fence = i < fences, Inward = new Vector3(along.z, 0f, -along.x),
                };
            }
            return walls;
        }
    }
}
