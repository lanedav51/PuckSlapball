using System.Collections.Generic;
using UnityEngine;

namespace Slapball.Client
{
    /// <summary>Everything in the park is built from these: flat-shaded pieces gathered by colour into one mesh each.</summary>
    public sealed class Shapes
    {
        private sealed class Batch { public readonly List<Vector3> Corners = new List<Vector3>(); public readonly List<int> Triangles = new List<int>(); }

        private readonly Dictionary<Color, Batch> batches = new Dictionary<Color, Batch>();

        /// <summary>Applied to everything added, so a piece can be made about its own middle.</summary>
        public Matrix4x4 Place = Matrix4x4.identity;

        public void Triangle(Color colour, Vector3 a, Vector3 b, Vector3 c)
        {
            if (!batches.TryGetValue(colour, out var batch)) batches[colour] = batch = new Batch();
            int i = batch.Corners.Count;
            batch.Corners.Add(Place.MultiplyPoint3x4(a));
            batch.Corners.Add(Place.MultiplyPoint3x4(b));
            batch.Corners.Add(Place.MultiplyPoint3x4(c));
            batch.Triangles.Add(i); batch.Triangles.Add(i + 1); batch.Triangles.Add(i + 2);
        }

        /// <summary>Four corners, clockwise as you look at the side that shows.</summary>
        public void Quad(Color colour, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            Triangle(colour, a, b, c);
            Triangle(colour, a, c, d);
        }

        public void Box(Color colour, Vector3 middle, Vector3 size, Quaternion? turned = null)
        {
            Quaternion q = turned ?? Quaternion.identity;
            Vector3 x = q * new Vector3(size.x * 0.5f, 0f, 0f), y = q * new Vector3(0f, size.y * 0.5f, 0f), z = q * new Vector3(0f, 0f, size.z * 0.5f);
            void Side(Vector3 n, Vector3 u, Vector3 v) => Quad(colour, middle + n - u - v, middle + n - u + v, middle + n + u + v, middle + n + u - v);
            Side(x, z, y); Side(-x, -z, y); Side(y, x, z); Side(-y, -x, z); Side(z, -x, y); Side(-z, x, y);
        }

        /// <summary>A round thing about the y axis: (radius, height) pairs from the bottom up.</summary>
        public void Lathe(Color colour, Vector3 foot, int sides, params Vector2[] profile)
        {
            Vector3 At(int i, Vector2 p)
            {
                float a = i * Mathf.PI * 2f / sides;
                return foot + new Vector3(Mathf.Sin(a) * p.x, p.y, Mathf.Cos(a) * p.x);
            }
            for (int s = 0; s + 1 < profile.Length; s++)
                for (int i = 0; i < sides; i++)
                {
                    Vector3 a = At(i, profile[s]), b = At(i, profile[s + 1]), c = At(i + 1, profile[s + 1]), d = At(i + 1, profile[s]);
                    if (profile[s + 1].x > 1e-4f) Triangle(colour, a, c, b);
                    if (profile[s].x > 1e-4f) Triangle(colour, a, d, c);
                }
        }

        public void Ball(Color colour, Vector3 middle, float radius, int sides = 12, float squash = 1f)
        {
            int rings = Mathf.Max(4, sides / 2);
            var profile = new Vector2[rings + 1];
            for (int i = 0; i <= rings; i++)
            {
                float a = -Mathf.PI * 0.5f + Mathf.PI * i / rings;
                profile[i] = new Vector2(i == 0 || i == rings ? 0f : Mathf.Cos(a) * radius, Mathf.Sin(a) * radius * squash);
            }
            Lathe(colour, middle, sides, profile);
        }

        /// <summary>A flat patch on the ground between two distances from a point and two bearings.</summary>
        public void Sector(Color colour, Vector3 centre, float inside, float outside, float from, float to, float height, int steps = 24)
        {
            Vector3 At(float r, int i)
            {
                float a = Mathf.Lerp(from, to, (float)i / steps) * Mathf.Deg2Rad;
                return new Vector3(centre.x + Mathf.Sin(a) * r, height, centre.z + Mathf.Cos(a) * r);
            }
            for (int i = 0; i < steps; i++)
            {
                if (inside > 0.001f) Triangle(colour, At(inside, i), At(outside, i + 1), At(inside, i + 1));
                Triangle(colour, At(inside, i), At(outside, i), At(outside, i + 1));
            }
        }

        /// <summary>A line painted on the ground.</summary>
        public void Stripe(Color colour, Vector3 from, Vector3 to, float width, float height)
        {
            Vector3 along = (to - from).normalized, side = new Vector3(along.z, 0f, -along.x) * (width * 0.5f), up = Vector3.up * height;
            Quad(colour, from - side + up, to - side + up, to + side + up, from + side + up);
        }

        /// <summary>One object with a mesh for each colour. The meshes and materials are added to the lists, to be cleaned up with it.</summary>
        public GameObject Build(string name, Transform parent, List<Object> owned, float smooth = 0.1f, float metal = 0f, float glow = 0f)
        {
            var go = new GameObject(name);
            if (parent != null) go.transform.SetParent(parent, false);
            foreach (var b in batches)
            {
                var mesh = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                mesh.SetVertices(b.Value.Corners);
                mesh.SetTriangles(b.Value.Triangles, 0);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                var piece = new GameObject(name + " part");
                piece.transform.SetParent(go.transform, false);
                piece.AddComponent<MeshFilter>().sharedMesh = mesh;
                var material = Materials.Lit(b.Key, metal, smooth, glow);
                piece.AddComponent<MeshRenderer>().sharedMaterial = material;
                owned?.Add(mesh);
                if (material != null) owned?.Add(material);
            }
            return go;
        }
    }

    /// <summary>Materials on shaders the game has in its build.</summary>
    public static class Materials
    {
        public static Material Lit(Color colour, float metal, float smooth, float glow = 0f)
        {
            var shader = Usable("Universal Render Pipeline/Lit") ?? Usable("Universal Render Pipeline/Simple Lit") ?? Usable("Standard");
            if (shader == null) return Flat(colour);
            var m = new Material(shader) { name = "Slapball" };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", colour);
            if (m.HasProperty("_Color")) m.SetColor("_Color", colour);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metal);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            if (glow > 0f && m.HasProperty("_EmissionColor"))
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", colour * glow);
            }
            return m;
        }

        /// <summary>Unlit, see-through, and coloured by its corners.</summary>
        public static Material Flat(Color? tint = null)
        {
            var shader = Usable("Sprites/Default") ?? Usable("UI/Default");
            if (shader == null) return null;
            var m = new Material(shader) { name = "SlapballFlat" };
            m.color = tint ?? Color.white;
            return m;
        }

        private static Shader Usable(string name)
        {
            var s = Shader.Find(name);
            return s != null && s.isSupported ? s : null;
        }
    }
}
