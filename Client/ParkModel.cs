using System.Collections.Generic;
using UnityEngine;

namespace Slapball.Client
{
    /// <summary>
    /// Frostline Park: a small-town ballpark on a winter evening. Frosted turf mown in rings, brick-red dirt, timber
    /// fences, pines and snowed-in hills outside, stands round home and lamps on tall poles. All built from
    /// <see cref="Park"/>, so what you see is what the ball bounces off.
    /// </summary>
    public static class ParkModel
    {
        private static readonly Color TurfA = Hex(0x4F9A7A), TurfB = Hex(0x5BA886), Foul = Hex(0x478C70), Dirt = Hex(0xA8593F), DirtDark = Hex(0x8E4A35),
            Chalk = Hex(0xF6FAFC), Snow = Hex(0xDCE8F0), SnowShade = Hex(0xBFD2E0), Timber = Hex(0x24506B), TimberLight = Hex(0x2F6483), Cap = Hex(0xF2B544),
            Pine = Hex(0x1F4D45), PineLight = Hex(0x2C6156), Bark = Hex(0x54382B), Steel = Hex(0x6F7F8C), Concrete = Hex(0x8FA0AD), Lamp = Hex(0xFFF1C9),
            BlueSeat = Hex(0x3C6FB0), RedSeat = Hex(0xB5483F), Dark = Hex(0x1B2A36), Coal = Hex(0x22262B), Carrot = Hex(0xF08A2C);

        public static readonly Color SweetColour = new Color(1f, 0.36f, 0.12f);
        public static Color RedTeam => RedSeat;
        public static Color BlueTeam => BlueSeat;

        /// <summary>The middle of the scoreboard over centre field.</summary>
        public static readonly Vector3 Board = new Vector3(0f, 9.5f, 38f);

        public static readonly Color[] Sky = { Hex(0xF7B58A), Hex(0xB98DB0), Hex(0x4E6FA8), Hex(0x223B6B) };   // horizon to overhead

        private static Color Hex(int rgb) => new Color((rgb >> 16 & 255) / 255f, (rgb >> 8 & 255) / 255f, (rgb & 255) / 255f);

        /// <summary>The whole park at y = 0. Everything it makes is in the list, to be destroyed with it.</summary>
        public static GameObject Build(List<Object> owned)
        {
            var root = new GameObject("FrostlinePark");
            Ground(root.transform, owned);
            Walls(root.transform, owned);
            Stands(root.transform, owned);
            Outside(root.transform, owned);
            Lamps(root.transform, owned);
            SkyDome(root.transform, owned);
            return root;
        }

        // ------------------------------------------------------------------ the field

        private static void Ground(Transform root, List<Object> owned)
        {
            var s = new Shapes();
            // Snow as far as the hills, then the foul ground, cut to the walls.
            s.Sector(Snow, Vector3.zero, 0f, 220f, 0f, 360f, -0.06f, 48);
            var middle = Park.Mound;
            foreach (var w in Park.Walls) s.Triangle(Foul, middle, w.A, w.B);

            // Fair ground in mown rings about home, each cut off where it meets the fence.
            const int arcs = 36;
            for (int ring = 0; ring < 17; ring++)
            {
                float near = ring * 4f, far = near + 4f;
                for (int i = 0; i < arcs; i++)
                {
                    float a = -45f + 90f * i / arcs, b = a + 90f / arcs;
                    float fa = Park.FenceAt(a), fb = Park.FenceAt(b);
                    if (near >= fa && near >= fb) continue;
                    Vector3 P(float bearing, float r, float fence)
                    {
                        float t = bearing * Mathf.Deg2Rad;
                        r = Mathf.Min(r, fence);
                        return Park.Home + new Vector3(Mathf.Sin(t) * r, 0.01f, Mathf.Cos(t) * r);
                    }
                    var colour = ring % 2 == 0 ? TurfA : TurfB;
                    if (near > 0f) s.Triangle(colour, P(a, near, fa), P(b, far, fb), P(b, near, fb));
                    s.Triangle(colour, P(a, near, fa), P(a, far, fa), P(b, far, fb));
                }
            }

            // The infield: a dirt arc behind the bases with a turf diamond inside it, and round patches where people stand.
            s.Sector(Dirt, Park.Home, 0f, 27f, -47f, 47f, 0.02f, 40);
            Vector3 In(Vector3 corner, float by) { var c = (Park.Home + Park.Second) * 0.5f; return Vector3.Lerp(corner, c, by); }
            Vector3 up = Vector3.up * 0.03f;
            s.Quad(TurfB, In(Park.Home, 0.16f) + up, In(Park.Third, 0.13f) + up, In(Park.Second, 0.13f) + up, In(Park.First, 0.13f) + up);
            s.Sector(Dirt, Park.Home, 0f, 4.2f, 0f, 360f, 0.036f, 40);
            s.Sector(Dirt, Park.Mound, 0f, 2.6f, 0f, 360f, 0.036f, 36);
            s.Sector(DirtDark, Park.Mound, 0f, 1.7f, 0f, 360f, 0.042f, 32);
            foreach (var b in new[] { Park.First, Park.Second, Park.Third }) s.Sector(Dirt, b, 0f, 2.1f, 0f, 360f, 0.033f, 28);
            // A dirt track in front of the fence, so you know it's coming.
            for (int i = 0; i < arcs; i++)
            {
                float a = -45f + 90f * i / arcs, b = a + 90f / arcs;
                Vector3 oa = Park.OnFence(a), ob = Park.OnFence(b), h = Vector3.up * 0.025f;
                Vector3 ia = Vector3.MoveTowards(oa, Park.Home, 3f), ib = Vector3.MoveTowards(ob, Park.Home, 3f);
                s.Quad(Dirt, ia + h, oa + h, ob + h, ib + h);
            }

            // Chalk
            const float chalk = 0.05f;
            foreach (float side in new[] { -45f, 45f })
            {
                float t = side * Mathf.Deg2Rad;
                var way = new Vector3(Mathf.Sin(t), 0f, Mathf.Cos(t));
                s.Stripe(Chalk, Park.Home + way * 1.2f, Park.OnFence(side), 0.1f, chalk);
            }
            foreach (float x in new[] { -2.1f, 2.1f })
            {
                Vector3 m = Park.Home + new Vector3(x, 0f, 0f);
                Vector3 a = m + new Vector3(-0.75f, 0f, -1.1f), b = m + new Vector3(-0.75f, 0f, 1.1f), c = m + new Vector3(0.75f, 0f, 1.1f), d = m + new Vector3(0.75f, 0f, -1.1f);
                s.Stripe(Chalk, a, b, 0.07f, chalk); s.Stripe(Chalk, b, c, 0.07f, chalk); s.Stripe(Chalk, c, d, 0.07f, chalk); s.Stripe(Chalk, d, a, 0.07f, chalk);
            }
            // Home plate, its point toward the backstop; the bases; the rubber.
            Vector3 H(float x, float z) => Park.Home + new Vector3(x, 0.056f, z);
            s.Quad(Chalk, H(-0.42f, 0f), H(-0.42f, 0.42f), H(0.42f, 0.42f), H(0.42f, 0f));
            s.Triangle(Chalk, H(-0.42f, 0f), H(0.42f, 0f), H(0f, -0.42f));
            foreach (var b in new[] { Park.First, Park.Second, Park.Third }) s.Box(Chalk, b + Vector3.up * 0.07f, new Vector3(0.6f, 0.1f, 0.6f), Quaternion.Euler(0f, 45f, 0f));
            s.Box(Chalk, Park.Mound + Vector3.up * 0.05f, new Vector3(0.8f, 0.05f, 0.2f));
            s.Build("Field", root, owned);
        }

        // ------------------------------------------------------------------ fences

        private static void Walls(Transform root, List<Object> owned)
        {
            var s = new Shapes();
            var net = new Shapes();
            int n = 0;
            foreach (var w in Park.Walls)
            {
                Vector3 along = w.B - w.A, back = -w.Inward * 0.3f, ha = Vector3.up * w.HeightA, hb = Vector3.up * w.HeightB;
                bool backstop = !w.Fence && Mathf.Max(w.HeightA, w.HeightB) > 5f;
                if (backstop)
                {
                    // A low wall with netting up to where the ball stops bouncing.
                    Vector3 low = Vector3.up * 1.2f;
                    s.Quad(Timber, w.A, w.A + low, w.B + low, w.B);
                    s.Quad(Cap, w.A + low, w.A + low + back, w.B + low + back, w.B + low);
                    int posts = Mathf.Max(2, Mathf.RoundToInt(along.magnitude / 5f));
                    for (int i = 0; i <= posts; i++)
                    {
                        float t = (float)i / posts, h = Mathf.Lerp(w.HeightA, w.HeightB, t);
                        s.Box(Steel, Vector3.Lerp(w.A, w.B, t) + back + Vector3.up * (h * 0.5f), new Vector3(0.14f, h, 0.14f));
                    }
                    for (float up = 1.8f; up < 9f; up += 0.6f) Wire(net, w, up, 0f, 1f);
                    int strands = Mathf.RoundToInt(along.magnitude / 0.6f);
                    for (int i = 0; i <= strands; i++)
                    {
                        float t = (float)i / strands;
                        net.Box(Steel, Vector3.Lerp(w.A, w.B, t) + Vector3.up * (0.6f + Mathf.Lerp(w.HeightA, w.HeightB, t) * 0.5f), new Vector3(0.015f, Mathf.Max(0.1f, Mathf.Lerp(w.HeightA, w.HeightB, t) - 1.2f), 0.015f));
                    }
                    continue;
                }
                // Boards standing side by side, in two blues.
                int boards = Mathf.Max(1, Mathf.RoundToInt(along.magnitude / 1.4f));
                for (int i = 0; i < boards; i++)
                {
                    float t0 = (float)i / boards, t1 = (i + 1f) / boards;
                    Vector3 a = Vector3.Lerp(w.A, w.B, t0), b = Vector3.Lerp(w.A, w.B, t1), ua = Vector3.Lerp(ha, hb, t0), ub = Vector3.Lerp(ha, hb, t1);
                    s.Quad(n++ % 2 == 0 ? Timber : TimberLight, a, a + ua, b + ub, b);
                    s.Quad(Timber, b + back, b + back + ub, a + back + ua, a + back);
                    s.Quad(Snow, a + ua, a + ua + back, b + ub + back, b + ub);
                }
                // A yellow line along the top: over it is out of here.
                Vector3 band = Vector3.up * 0.22f, off = w.Inward * 0.02f;
                if (w.Fence) s.Quad(Cap, w.A + ha - band + off, w.A + ha + off, w.B + hb + off, w.B + hb - band + off);
            }
            foreach (float side in new[] { -45f, 45f })
            {
                s.Lathe(Cap, Park.OnFence(side), 10, new Vector2(0.14f, 0f), new Vector2(0.14f, 14f), new Vector2(0f, 14f));
                s.Box(Cap, Park.OnFence(side) + new Vector3(-Mathf.Sign(side) * 0.45f, 10f, 0f), new Vector3(0.7f, 6f, 0.04f));
            }
            s.Build("Fences", root, owned);
            net.Build("Netting", root, owned);
        }

        private static void Wire(Shapes net, in Park.Wall w, float up, float from, float to)
        {
            float a = w.HeightA, b = w.HeightB;
            if (up > Mathf.Max(a, b)) return;
            // Only as far along as the wall's that high.
            if (a < up) from = Mathf.InverseLerp(a, b, up);
            if (b < up) to = Mathf.InverseLerp(a, b, up);
            Vector3 p = Vector3.Lerp(w.A, w.B, from), q = Vector3.Lerp(w.A, w.B, to);
            if ((q - p).magnitude < 0.05f) return;
            net.Box(Steel, (p + q) * 0.5f + Vector3.up * up, new Vector3(0.015f, 0.015f, (q - p).magnitude), Quaternion.LookRotation(q - p));
        }

        // ------------------------------------------------------------------ the stands

        private static void Stands(Transform root, List<Object> owned)
        {
            var s = new Shapes();
            var rng = new System.Random(11);
            var coats = new[] { Hex(0xD9584A), Hex(0x3F7FC4), Hex(0xF2B544), Hex(0x6DB08A), Hex(0xE9E3D5), Hex(0x8C5E9E), Hex(0x2D3E50) };
            var faces = new[] { Hex(0xF0C9A4), Hex(0xC98F64), Hex(0x8D5B3C), Hex(0x5F3D2A) };
            foreach (var w in Park.Walls)
            {
                if (w.Fence) continue;
                Vector3 along = w.B - w.A, way = along.normalized, back = -w.Inward;
                float length = along.magnitude;
                Quaternion turn = Quaternion.LookRotation(way);
                Vector3 middle = (w.A + w.B) * 0.5f;
                bool blue = middle.x > 0f;
                const int rows = 7;
                for (int row = 0; row < rows; row++)
                {
                    float up = 1.6f + row * 0.62f, deep = 1.6f + row * 1.05f;
                    s.Box(row % 2 == 0 ? Concrete : Steel, middle + back * deep + Vector3.up * (up * 0.5f), new Vector3(1.05f, up, length), turn);
                    s.Box(Mathf.Abs(middle.x) < 1f ? Timber : blue ? BlueSeat : RedSeat, middle + back * (deep + 0.2f) + Vector3.up * (up + 0.2f), new Vector3(0.4f, 0.12f, length - 0.6f), turn);
                    for (float t = 0.6f; t < length - 0.6f; t += 0.75f)
                    {
                        if (rng.NextDouble() > 0.62) continue;
                        // Someone wrapped up for the weather: a coat, a head and a bobble hat.
                        Vector3 seat = w.A + way * t + back * (deep + 0.15f) + Vector3.up * (up + 0.26f);
                        var coat = coats[rng.Next(coats.Length)];
                        s.Lathe(coat, seat, 6, new Vector2(0.24f, 0f), new Vector2(0.2f, 0.45f), new Vector2(0.09f, 0.56f));
                        s.Ball(faces[rng.Next(faces.Length)], seat + Vector3.up * 0.68f, 0.14f, 6);
                        s.Lathe(coats[rng.Next(coats.Length)], seat + Vector3.up * 0.72f, 6, new Vector2(0.155f, 0f), new Vector2(0.1f, 0.13f), new Vector2(0f, 0.18f));
                    }
                }
                // A roof over the back rows, heavy with snow.
                Vector3 eave = middle + back * 6.2f + Vector3.up * 8.6f;
                Quaternion tilt = turn * Quaternion.Euler(0f, 0f, 7f);
                s.Box(Timber, eave, new Vector3(6.4f, 0.2f, length), tilt);
                s.Box(Snow, eave + Vector3.up * 0.2f, new Vector3(6.6f, 0.26f, length + 0.2f), tilt);
                for (float t = 1f; t < length; t += 6f) s.Box(Steel, w.A + way * t + back * 8.6f + Vector3.up * 4.4f, new Vector3(0.2f, 8.8f, 0.2f));
            }
            // Dugouts: a bench, a back and a flat roof, either side.
            foreach (float side in new[] { -1f, 1f })
            {
                Vector3 at = Park.BySideWall(side, 8.5f, 2.1f);
                var turn = Quaternion.LookRotation(Park.SideWay(side));   // along the wall
                void Part(Color colour, float x, float y, float z, Vector3 size) => s.Box(colour, at + turn * new Vector3(x * side, y, z), size, turn);
                Part(side > 0f ? BlueSeat : RedSeat, 0.6f, 0.9f, 0f, new Vector3(0.15f, 1.8f, 9f));
                Part(Bark, 0f, 0.45f, 0f, new Vector3(0.6f, 0.1f, 8.6f));
                Part(Timber, -0.1f, 2.5f, 0f, new Vector3(2.2f, 0.14f, 9.4f));
                Part(Snow, -0.1f, 2.64f, 0f, new Vector3(2.3f, 0.18f, 9.5f));
                foreach (float z in new[] { -4.4f, 4.4f }) Part(Steel, -1.05f, 1.25f, z, new Vector3(0.12f, 2.5f, 0.12f));
            }
            Vector3 board = Board - Vector3.up * Board.y;
            foreach (float x in new[] { -7f, 7f }) s.Box(Steel, board + new Vector3(x, 4f, 0f), new Vector3(0.6f, 8f, 0.6f));
            s.Box(Dark, board + Vector3.up * 9.5f, new Vector3(18f, 6f, 0.5f));
            s.Box(Cap, board + new Vector3(0f, 12.65f, 0f), new Vector3(18.6f, 0.3f, 0.7f));
            s.Box(Cap, board + new Vector3(0f, 6.4f, 0f), new Vector3(18.6f, 0.25f, 0.7f));
            s.Box(Snow, board + new Vector3(0f, 12.95f, 0f), new Vector3(18.8f, 0.35f, 1f));
            s.Build("Stands", root, owned);
        }

        // ------------------------------------------------------------------ outside

        private static void Outside(Transform root, List<Object> owned)
        {
            var s = new Shapes();
            var rng = new System.Random(5);
            float R(float a, float b) => a + (b - a) * (float)rng.NextDouble();
            for (int i = 0; i < 150; i++)
            {
                float a = R(-68f, 68f) * Mathf.Deg2Rad, r = R(74f, 128f);
                Vector3 at = Park.Home + new Vector3(Mathf.Sin(a) * r, 0f, Mathf.Cos(a) * r);
                if (Mathf.Abs(at.x) < 12f && at.z < 50f) continue;   // the scoreboard
                float h = R(5f, 11f);
                s.Lathe(Bark, at, 6, new Vector2(0.28f, 0f), new Vector2(0.24f, h * 0.2f));
                for (int k = 0; k < 4; k++)
                {
                    float up = h * (0.14f + 0.2f * k), wide = h * (0.25f - 0.05f * k), tall = h * 0.32f;
                    s.Lathe(k % 2 == 0 ? Pine : PineLight, at + Vector3.up * up, 7, new Vector2(wide, 0f), new Vector2(wide * 0.45f, tall * 0.62f));
                    s.Lathe(Snow, at + Vector3.up * (up + tall * 0.62f), 7, new Vector2(wide * 0.47f, 0f), new Vector2(0f, tall * 0.45f));
                }
            }
            for (int i = 0; i < 22; i++)
            {
                float a = i * Mathf.PI * 2f / 22f + R(-0.1f, 0.1f), r = R(165f, 200f), h = R(18f, 46f), wide = R(38f, 62f);
                s.Lathe(i % 2 == 0 ? SnowShade : Snow, new Vector3(Mathf.Sin(a) * r, -1f, Mathf.Cos(a) * r), 9, new Vector2(wide, 0f), new Vector2(wide * 0.55f, h * 0.55f), new Vector2(wide * 0.2f, h * 0.9f), new Vector2(0f, h));
            }
            s.Build("Outside", root, owned);
        }

        private static void Lamps(Transform root, List<Object> owned)
        {
            var s = new Shapes();
            var lit = new Shapes();
            foreach (var foot in new[] { new Vector3(-37f, 0f, -34f), new Vector3(37f, 0f, -34f), new Vector3(-46f, 0f, 13f), new Vector3(46f, 0f, 13f), new Vector3(-23f, 0f, 36f), new Vector3(23f, 0f, 36f) })
            {
                s.Lathe(Steel, foot, 8, new Vector2(0.4f, 0f), new Vector2(0.22f, 21f));
                Quaternion turn = Quaternion.LookRotation(new Vector3(0f, 0f, -14f) - foot) * Quaternion.Euler(18f, 0f, 0f);
                Vector3 head = foot + Vector3.up * 22f;
                s.Box(Dark, head, new Vector3(5f, 2.4f, 0.3f), turn);
                for (int x = 0; x < 4; x++) for (int y = 0; y < 2; y++)
                    lit.Box(Lamp, head + turn * new Vector3(-1.8f + x * 1.2f, -0.55f + y * 1.1f, 0.2f), new Vector3(0.95f, 0.85f, 0.12f), turn);
            }
            s.Build("LampPosts", root, owned);
            lit.Build("Lamps", root, owned, 0f, 0f, 2.2f);
        }

        /// <summary>A dome coloured by height: dusk at the hills, deep blue overhead.</summary>
        private static void SkyDome(Transform root, List<Object> owned)
        {
            const int around = 40, rings = 14;
            const float radius = 230f;
            var corners = new List<Vector3>(); var colours = new List<Color>(); var triangles = new List<int>();
            for (int r = 0; r <= rings; r++)
            {
                float up = Mathf.Lerp(-6f, 90f, (float)r / rings) * Mathf.Deg2Rad, t = Mathf.Clamp01(Mathf.Sin(up)) * 3f;
                int k = Mathf.Min(2, (int)t);
                Color c = Color.Lerp(Sky[k], Sky[k + 1], t - k);
                for (int i = 0; i <= around; i++)
                {
                    float a = i * Mathf.PI * 2f / around;
                    corners.Add(new Vector3(Mathf.Sin(a) * Mathf.Cos(up), Mathf.Sin(up), Mathf.Cos(a) * Mathf.Cos(up)) * radius);
                    colours.Add(c);
                    if (r == rings || i == around) continue;
                    int v = r * (around + 1) + i;
                    triangles.Add(v); triangles.Add(v + 1); triangles.Add(v + around + 1);
                    triangles.Add(v + 1); triangles.Add(v + around + 2); triangles.Add(v + around + 1);
                }
            }
            var mesh = new Mesh { name = "Sky" };
            mesh.SetVertices(corners); mesh.SetColors(colours); mesh.SetTriangles(triangles, 0);
            var go = new GameObject("Sky");
            go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            var material = Materials.Flat();
            if (material != null) { material.renderQueue = 2450; owned.Add(material); }   // before anything else see-through
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            owned.Add(mesh);
        }

        // ------------------------------------------------------------------ people and things

        /// <summary>A fielder: three snowballs, a cap and a big leather glove, facing +z.</summary>
        public static GameObject Snowman(Transform root, List<Object> owned, bool blue, bool glove = true)
        {
            var s = new Shapes();
            var team = blue ? BlueSeat : RedSeat;
            s.Ball(Snow, new Vector3(0f, 0.5f, 0f), 0.62f, 14, 0.9f);
            s.Ball(Snow, new Vector3(0f, 1.3f, 0f), 0.46f, 14, 0.95f);
            s.Ball(Snow, new Vector3(0f, 1.93f, 0f), 0.32f, 12);
            s.Lathe(team, new Vector3(0f, 1.62f, 0f), 12, new Vector2(0.34f, 0f), new Vector2(0.36f, 0.06f), new Vector2(0.3f, 0.14f));   // scarf
            s.Lathe(team, new Vector3(0f, 2.05f, 0f), 12, new Vector2(0.325f, 0f), new Vector2(0.29f, 0.16f), new Vector2(0.14f, 0.27f), new Vector2(0f, 0.29f));
            s.Box(team, new Vector3(0f, 2.07f, 0.38f), new Vector3(0.42f, 0.04f, 0.3f));   // the cap's peak
            foreach (float x in new[] { -0.11f, 0.11f }) s.Ball(Coal, new Vector3(x, 1.98f, 0.29f), 0.04f, 6);
            s.Place = Matrix4x4.TRS(new Vector3(0f, 1.9f, 0.28f), Quaternion.Euler(90f, 0f, 0f), Vector3.one);
            s.Lathe(Carrot, Vector3.zero, 7, new Vector2(0.055f, 0f), new Vector2(0f, 0.3f));
            s.Place = Matrix4x4.identity;
            for (int i = 0; i < 3; i++) s.Ball(Coal, new Vector3(0f, 1.1f + i * 0.18f, 0.44f - Mathf.Abs(i - 1) * 0.02f), 0.045f, 6);
            s.Box(Bark, new Vector3(0.62f, 1.42f, 0.16f), new Vector3(0.62f, 0.05f, 0.05f), Quaternion.Euler(0f, -22f, 18f));
            s.Box(Bark, new Vector3(-0.62f, 1.42f, 0.16f), new Vector3(0.62f, 0.05f, 0.05f), Quaternion.Euler(0f, 22f, -18f));
            if (glove) s.Ball(DirtDark, new Vector3(-0.95f, 1.54f, 0.32f), 0.24f, 10, 1.1f);
            return s.Build("Snowman", root, owned);
        }

        /// <summary>The catcher: squat, so the batter sees over him, in a mask and pads with a big mitt out in front.</summary>
        public static GameObject Catcher(Transform root, List<Object> owned, bool blue)
        {
            var s = new Shapes();
            var team = blue ? BlueSeat : RedSeat;
            s.Ball(Snow, new Vector3(0f, 0.36f, 0f), 0.46f, 14, 0.85f);
            s.Ball(Snow, new Vector3(0f, 0.86f, 0.02f), 0.27f, 12);
            s.Ball(team, new Vector3(0f, 0.4f, 0.12f), 0.4f, 12, 0.85f);   // the chest pad
            s.Lathe(team, new Vector3(0f, 0.93f, 0f), 12, new Vector2(0.285f, 0f), new Vector2(0.25f, 0.13f), new Vector2(0.12f, 0.22f), new Vector2(0f, 0.24f));
            for (int i = 0; i < 3; i++) s.Box(Coal, new Vector3(0f, 0.77f + i * 0.08f, 0.31f), new Vector3(0.36f, 0.02f, 0.02f));
            for (int i = -1; i <= 1; i++) s.Box(Coal, new Vector3(i * 0.12f, 0.85f, 0.31f), new Vector3(0.02f, 0.24f, 0.02f));
            foreach (float x in new[] { -0.09f, 0.09f }) s.Ball(Coal, new Vector3(x, 0.9f, 0.25f), 0.035f, 6);
            s.Box(Bark, new Vector3(0.24f, 0.62f, 0.38f), new Vector3(0.05f, 0.05f, 0.4f), Quaternion.Euler(0f, -28f, 0f));
            s.Ball(DirtDark, new Vector3(0.1f, 0.64f, 0.62f), 0.21f, 12, 1.1f);
            s.Ball(Dirt, new Vector3(0.1f, 0.64f, 0.7f), 0.15f, 10);
            return s.Build("Catcher", root, owned);
        }

        /// <summary>The mark over a snowman who's dropped it.</summary>
        public static GameObject Oops(Transform root, List<Object> owned)
        {
            var s = new Shapes();
            s.Lathe(Cap, new Vector3(0f, 0.28f, 0f), 10, new Vector2(0.05f, 0f), new Vector2(0.13f, 0.6f), new Vector2(0f, 0.66f));
            s.Ball(Cap, new Vector3(0f, 0.1f, 0f), 0.1f, 10);
            return s.Build("Oops", root, owned, 0f, 0f, 0.8f);
        }

        /// <summary>A bat along +z from the knob, this long: ash barrel, taped grip in the team's colour.</summary>
        public static GameObject Bat(Transform root, List<Object> owned, float length, Color team)
        {
            var s = new Shapes { Place = Matrix4x4.Rotate(Quaternion.Euler(90f, 0f, 0f)) };
            float L(float t) => length * t;
            s.Lathe(Color.Lerp(team, Color.black, 0.15f), Vector3.zero, 14, new Vector2(0f, 0f), new Vector2(0.034f, 0.004f), new Vector2(0.036f, 0.02f), new Vector2(0.02f, 0.04f), new Vector2(0.018f, L(0.3f)));
            s.Lathe(Hex(0xE0B77C), new Vector3(0f, 0f, 0f), 14, new Vector2(0.018f, L(0.3f)), new Vector2(0.026f, L(0.45f)), new Vector2(0.043f, L(0.62f)), new Vector2(0.053f, L(0.8f)));
            s.Lathe(Hex(0xE0B77C), Vector3.zero, 14, new Vector2(0.053f, L(0.8f)), new Vector2(0.055f, L(0.95f)), new Vector2(0.045f, L(0.985f)), new Vector2(0f, L(1f)));
                        var bat = s.Build("Bat", root, owned, 0.45f);
            // The sweet spot, bright enough to see in mid-swing, with a dark ring at either end.
            float low = Contact.Sweet - Contact.SweetHalf, high = Contact.Sweet + Contact.SweetHalf;
            var band = new Shapes { Place = Matrix4x4.Rotate(Quaternion.Euler(90f, 0f, 0f)) };
            band.Lathe(SweetColour, Vector3.zero, 14, new Vector2(0.05f, L(low)), new Vector2(0.059f, L(low)), new Vector2(0.06f, L(high)), new Vector2(0.05f, L(high)));
            foreach (float end in new[] { low, high })
                band.Lathe(Hex(0x3A2A20), Vector3.zero, 14, new Vector2(0.05f, L(end - 0.006f)), new Vector2(0.0615f, L(end - 0.006f)), new Vector2(0.0615f, L(end + 0.006f)), new Vector2(0.05f, L(end + 0.006f)));
            var sweet = band.Build("SweetSpot", root, owned, 0.3f, 0f, 0.55f);
            sweet.transform.SetParent(bat.transform, false);
            return bat;
        }

        /// <summary>The pitcher's sling along +z: a leather strap with a cup at the end the ball sits in.</summary>
        public static GameObject Sling(Transform root, List<Object> owned, float length)
        {
            var s = new Shapes { Place = Matrix4x4.Rotate(Quaternion.Euler(90f, 0f, 0f)) };
            s.Lathe(DirtDark, Vector3.zero, 8, new Vector2(0f, 0f), new Vector2(0.03f, 0f), new Vector2(0.03f, 0.16f), new Vector2(0.012f, 0.19f), new Vector2(0.012f, length - 0.16f));
            s.Lathe(Dirt, Vector3.zero, 12, new Vector2(0.012f, length - 0.16f), new Vector2(0.08f, length - 0.1f), new Vector2(0.118f, length));
            return s.Build("Sling", root, owned);
        }

        /// <summary>A fielder's glove on a pole, along +z.</summary>
        public static GameObject Glove(Transform root, List<Object> owned, float length, Color team)
        {
            var s = new Shapes { Place = Matrix4x4.Rotate(Quaternion.Euler(90f, 0f, 0f)) };
            s.Lathe(Color.Lerp(team, Color.black, 0.15f), Vector3.zero, 10, new Vector2(0f, 0f), new Vector2(0.022f, 0f), new Vector2(0.022f, length - 0.2f));
            s.Place = Matrix4x4.identity;
            s.Ball(DirtDark, new Vector3(0f, 0f, length - 0.05f), 0.2f, 12, 0.55f);
            for (int i = -2; i <= 2; i++) s.Ball(Dirt, new Vector3(i * 0.085f, 0f, length + 0.13f - Mathf.Abs(i) * 0.03f), 0.065f, 8);
            return s.Build("Glove", root, owned);
        }

        /// <summary>The ball: white hide with two red seams.</summary>
        public static GameObject Baseball(Transform root, List<Object> owned)
        {
            var s = new Shapes();
            s.Ball(Hex(0xFBFBF6), Vector3.zero, Flight.Radius, 18);
            Vector3 Seam(float t)
            {
                // The curve that wraps a ball in two matching pieces.
                float a = Mathf.PI / 2f - (Mathf.PI / 2f - 0.44f) * Mathf.Cos(t), b = t / 2f + 0.44f * Mathf.Sin(2f * t);
                return new Vector3(Mathf.Sin(a) * Mathf.Cos(b), Mathf.Sin(a) * Mathf.Sin(b), Mathf.Cos(a));
            }
            for (int i = 0; i < 72; i++)
            {
                float t = i * 4f * Mathf.PI / 72f;
                Vector3 n = Seam(t), next = Seam(t + 4f * Mathf.PI / 72f);
                s.Box(Hex(0xD0312D), n * (Flight.Radius * 1.005f), new Vector3(0.012f, 0.006f, (next - n).magnitude * Flight.Radius), Quaternion.LookRotation(next - n, n));
            }
            return s.Build("Baseball", root, owned, 0.25f, 0f, 0.35f);
        }
    }
}
