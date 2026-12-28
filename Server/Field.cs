using System.Collections.Generic;
using UnityEngine;

namespace Slapball.Server
{
    /// <summary>
    /// The park's colliders, on the layers bodies already collide with, and the rink's switched off while they're there.
    /// The ball doesn't use these: it flies against <see cref="Park.Walls"/> itself, the same way on every machine.
    /// </summary>
    internal static class Field
    {
        private static GameObject root;
        private static readonly List<Collider> rink = new List<Collider>();

        /// <summary>The world's height of the ground: the ice's.</summary>
        public static float Ground { get; private set; }
        public static bool Up => root != null;

        public static Vector3 ToWorld(Vector3 park) => new Vector3(park.x, park.y + Ground, park.z);
        public static Vector3 ToPark(Vector3 world) => new Vector3(world.x, world.y - Ground, world.z);

        /// <summary>False until the rink has loaded.</summary>
        public static bool Build()
        {
            if (Up) return true;
            var level = Object.FindAnyObjectByType<Level>();
            if (level == null) return false;
            Ground = RinkUtils.GetIceHeight(Vector3.zero);
            int ice = LayerMask.NameToLayer("Ice"), boards = LayerMask.NameToLayer("Boards");
            PhysicsMaterial slippery = null;
            foreach (var c in level.GetComponentsInChildren<Collider>(true))
            {
                if (!c.enabled) continue;
                if (c.gameObject.layer == ice) slippery = c.sharedMaterial;
                c.enabled = false;
                rink.Add(c);
            }

            root = new GameObject("SlapballPark");
            Box("Ground", ice, new Vector3(0f, Ground - 1f, 0f), Quaternion.identity, new Vector3(120f, 2f, 160f), slippery);
            const float high = 14f, thick = 1f;   // taller than the walls look: only the ball leaves the park
            foreach (var w in Park.Walls)
            {
                Vector3 along = w.B - w.A, middle = (w.A + w.B) * 0.5f - w.Inward * (thick * 0.5f);
                Box("Wall", boards, ToWorld(middle) + Vector3.up * (high * 0.5f), Quaternion.LookRotation(along), new Vector3(thick, high, along.magnitude + thick), slippery);
            }
            // The network can't say where anybody is past here, so players stop at it. The fence is further out than this in
            // the corners, which are the snowmen's.
            foreach (float side in new[] { -1f, 1f })
                Box("Reach", boards, ToWorld(new Vector3(side * (Park.PlayersReach + 0.5f), high * 0.5f, 0f)), Quaternion.identity, new Vector3(1f, high, 100f), slippery);
            return true;
        }

        private static void Box(string name, int layer, Vector3 at, Quaternion turn, Vector3 size, PhysicsMaterial material)
        {
            var go = new GameObject(name) { layer = layer };
            go.transform.SetParent(root.transform, false);
            go.transform.SetPositionAndRotation(at, turn);
            var box = go.AddComponent<BoxCollider>();
            box.size = size;
            box.sharedMaterial = material;
        }

        public static void Remove()
        {
            if (root != null) Object.Destroy(root);
            root = null;
            foreach (var c in rink) if (c != null) c.enabled = true;
            rink.Clear();
        }
    }
}
