using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace Slapball.Server
{
    /// <summary>One player on the field: their job, their spot, and their bat or throwing hand.</summary>
    internal sealed class Skater
    {
        /// <summary>The movement patches run on every body every step: this is their quick way to "is this one ours".</summary>
        public static readonly Dictionary<Movement, Skater> ByMovement = new Dictionary<Movement, Skater>();

        public readonly Player Player;
        public PlayerBody Body { get; private set; }
        public Stick Stick { get; private set; }
        public Role Role;
        public bool Placed;
        public Vector3 Station;                 // park space
        public Vector2 Spot;                    // m a batter has moved from the station: towards the plate, and up the field
        public Quaternion Facing = Quaternion.identity;
        public PlayerHandedness Hand;           // when they were placed
        public BatLine Before, Now;             // park space
        public float SettledAt;                 // a fresh stick swings itself into place: that's not a swing
        public int Bat = BatSize.Regular, Sort;   // the bat and the pitch they've chosen
        public float SetOffAt { get; private set; }
        private bool steered;                   // they've been turned towards first, and it's up to them now
        private Movement movement;

        /// <summary>They've hit it, and they're away.</summary>
        public void SetOff()
        {
            Role = Role.Runner;
            SetOffAt = Time.fixedTime;
            steered = false;
        }

        public Skater(Player player) { Player = player; }

        public ulong Id => Player != null ? Player.OwnerClientId : Protocol.Nobody;
        public bool Ready => Player != null && Body != null && Stick != null && Body.Rigidbody != null && Stick.Rigidbody != null;
        public Vector3 Position => Field.ToPark(Body.Rigidbody.position);
        public Vector3 EndVelocity(float dt) => (Now.End - Before.End) / dt;

        /// <summary>
        /// Where a batter stands in the box. The keys move it and it stays there, from pitch to pitch and at bat to at bat.
        /// It's kept as towards the plate, not left or right, so it's the same distance off it from either side.
        /// </summary>
        public Vector3 Stance => Station + new Vector3(Spot.x * Side, 0f, Spot.y);

        public void MoveInBox(Vector2 keys, float dt)
        {
            const float pace = 0.8f;   // m/s: a tap's a few centimetres
            Spot.x = Mathf.Clamp(Spot.x + keys.x * Side * pace * dt, -Shuffle.x, Shuffle.x);
            Spot.y = Mathf.Clamp(Spot.y + keys.y * pace * dt, -Shuffle.y, Shuffle.y);
        }

        /// <summary>How far they can shuffle from their spot, side to side and up and down the field; none for fielders, who run free.</summary>
        public Vector2 Shuffle => Role == Role.Batter ? new Vector2(0.5f, 0.45f) : Role == Role.Pitcher ? new Vector2(0.8f, 0.2f) : new Vector2(1.2f, 0.8f);

        /// <summary>Follow the player's current body and stick: both are new objects after every spawn.</summary>
        public void Refresh()
        {
            if (!ReferenceEquals(Body, Player.PlayerBody))
            {
                if (!(movement is null)) ByMovement.Remove(movement);
                Body = Player.PlayerBody;
                movement = Body != null ? Body.Movement : null;
                if (!(movement is null)) ByMovement[movement] = this;
                if (Body != null) Untouchable(Body, true);
            }
            if (ReferenceEquals(Stick, Player.Stick)) return;
            Stick = Player.Stick;
            if (Stick == null) return;
            Untouchable(Stick, true);
            Before = Now = Read();
            SettledAt = Time.fixedTime + 0.4f;
        }

        public void Advance()
        {
            Before = Now;
            Now = Read();
        }

        private BatLine Read()
        {
            Vector3 p = Stick.Rigidbody.position;
            Quaternion q = Stick.Rigidbody.rotation;
            Vector3 hand = p + q * Stick.ShaftHandleLocalPosition, end = p + q * Stick.BladeHandleLocalPosition;
            Vector3 knob = Field.ToPark(Vector3.LerpUnclamped(hand, end, Contact.KnobAt));
            end = Field.ToPark(end);
            return Role == Role.Batter ? Contact.Bat(knob, end, BatSize.Of(Bat).Length) : new BatLine(knob, end);
        }

        /// <summary>
        /// Which side of the plate they bat from: +1 is the third base side. It goes by the setting, not by where the stick
        /// is, which for a moment after changing sides is still the old one.
        /// </summary>
        public float Side => Player.Handedness == PlayerHandedness.Left ? 1f : -1f;

        /// <summary>Put them on a spot with a fresh body, so nobody slides across the field to get there.</summary>
        public void Place(Role role, Vector3 at, Quaternion facing)
        {
            Role = role;
            Station = at;
            Facing = facing;
            Hand = Player.Handedness;
            Placed = true;
            Vector3 world = Field.ToWorld(role == Role.Batter ? Stance : at);
            if (Player.PlayerPosition != null) world.y = Player.PlayerPosition.transform.position.y;
            Player.Server_SpawnCharacter(world, facing, PlayerRole.Attacker);
            Refresh();
        }

        /// <summary>
        /// Round the bases on edges: quick to get going, a wide enough turn to have to think about, and a glide when you
        /// let go. The game's own skating takes most of the way to first to get up to speed.
        /// </summary>
        public void Skate(Rigidbody rb, Vector2 keys, bool stop, Vector3 forward, float dt)
        {
            float turn = keys.x * 3.2f;
            if (!steered)
            {
                float off = Vector3.SignedAngle(forward, Park.First - Position, Vector3.up) * Mathf.Deg2Rad;
                turn = Mathf.Clamp(off * 12f, -8f, 8f);
                if (Mathf.Abs(off) < 0.12f || Time.fixedTime - SetOffAt > 0.8f) steered = true;
            }
            rb.AddTorque(Vector3.up * Mathf.Clamp(turn - rb.angularVelocity.y, -45f * dt, 45f * dt), ForceMode.VelocityChange);
            if (!Body.Hover.IsGrounded) return;
            Vector3 v = rb.linearVelocity;
            v.y = 0f;
            Vector3 now = v;
            float speed = v.magnitude, ahead = Vector3.Dot(v, forward), top = Rules.Now.SkateSpeed;
            if (speed > 0.3f && ahead > -0.3f * speed) now = Vector3.RotateTowards(v, forward * speed, 15f * dt / Mathf.Max(speed, 3f), 0f);   // carve
            if (stop || !steered) now = Vector3.MoveTowards(now, Vector3.zero, 15f * dt);
            else if (keys.y > 0.05f) now = Vector3.MoveTowards(now, forward * top, 8f * dt);
            else if (keys.y < -0.05f) now = Vector3.MoveTowards(now, forward * -3f, 12f * dt);
            else now = Vector3.MoveTowards(now, Vector3.zero, 1f * dt);
            rb.AddForce(now - v, ForceMode.VelocityChange);
        }

        public void Release()
        {
            if (!(movement is null)) ByMovement.Remove(movement);
            if (Body != null) Untouchable(Body, false);
            if (Stick != null) Untouchable(Stick, false);
            Body = null;
            Stick = null;
            movement = null;
        }

        /// <summary>
        /// The pitcher stays on the mound, whatever they press and wherever the game puts them: past their shuffle there's
        /// no going.
        /// </summary>
        public void KeepToMound()
        {
            const float slack = 0.05f;
            var rb = Body.Rigidbody;
            Vector3 off = Position - Station, v = rb.linearVelocity;
            Vector3 back = new Vector3(Mathf.Clamp(off.x, -Shuffle.x - slack, Shuffle.x + slack) - off.x, 0f, Mathf.Clamp(off.z, -Shuffle.y - slack, Shuffle.y + slack) - off.z);
            if (back == Vector3.zero) return;
            rb.position += back;
            if (v.x * back.x < 0f) v.x = 0f;
            if (v.z * back.z < 0f) v.z = 0f;
            rb.linearVelocity = v;
            if (back.sqrMagnitude < 0.25f) return;
            // Put back from somewhere else altogether: the ball comes along, and that's not a throw.
            Stick.Rigidbody.position += back;
            Before = Now = Read();
            SettledAt = Time.fixedTime + 0.4f;
        }

        private static readonly AccessTools.FieldRef<SoftCollider, LayerMask> Pushes = AccessTools.FieldRefAccess<SoftCollider, LayerMask>("layerMask");

        /// <summary>
        /// Players and their sticks go straight through each other. That's their colliders, and the push the game gives
        /// people who are merely close.
        /// </summary>
        private static void Untouchable(Component thing, bool on)
        {
            int people = LayerMask.GetMask("Player", "Player Mesh", "Stick");
            foreach (var c in thing.GetComponentsInChildren<Collider>(true))
                c.excludeLayers = on ? c.excludeLayers | people : c.excludeLayers & ~people;
            // It pushes them off the boards too, which is to stay. Only bodies have one, and as it comes it minds players.
            foreach (var s in thing.GetComponentsInChildren<SoftCollider>(true))
                Pushes(s) = on ? Pushes(s) & ~people : Pushes(s) | LayerMask.GetMask("Player");
        }
    }

    /// <summary>
    /// Running instead of skating. The pitcher and the dugout keep to their spots and can only shuffle; the batter
    /// moves about the box and stays where they stop; a fielder turns with left and right and runs with forward and back.
    /// </summary>
    [HarmonyPatch(typeof(Movement), "FixedUpdate")]
    internal static class MovementPatch
    {
        private static bool Prefix(Movement __instance)
        {
            if (!Match.On || !Skater.ByMovement.TryGetValue(__instance, out var s) || !s.Ready || !s.Placed) return true;
            Step(s);
            return false;
        }

        private static void Step(Skater s)
        {
            var body = s.Body;
            var rb = body.Rigidbody;
            var input = s.Player.PlayerInput;
            if (s.Role == Role.Pitcher && !rb.isKinematic) s.KeepToMound();
            if (rb.isKinematic || input == null || !body.IsUpright || body.KeepUpright.Balance < 0.9f) return;
            float dt = Time.fixedDeltaTime;
            Vector2 keys = input.MoveInput.ServerValue;
            Vector3 forward = rb.rotation * Vector3.forward;
            forward.y = 0f;
            forward.Normalize();
            const float most = 4.2f;   // rad/s
            if (s.Role == Role.Runner) { s.Skate(rb, Match.Film ? Vector2.zero : keys, Match.Film || input.StopInput.ServerValue, forward, dt); return; }
            float turn;
            Vector3 wish;
            if (s.Role == Role.Fielder)
            {
                turn = keys.x * most;
                wish = input.StopInput.ServerValue ? Vector3.zero : forward * (keys.y * Rules.Now.RunSpeed * (keys.y < 0f ? 0.6f : 1f));
            }
            else
            {
                turn = Vector3.SignedAngle(forward, s.Facing * Vector3.forward, Vector3.up) * Mathf.Deg2Rad * 9f;
                Vector3 to;
                if (s.Role == Role.Batter)
                {
                    if (Match.Stage == Stage.Ready || Match.Stage == Stage.Pitch) s.MoveInBox(keys, dt);   // on the menu they're picking things
                    to = s.Stance - s.Position;
                }
                else
                {
                    // The batter and the pitcher see the field from opposite ends, so the keys go the way each one's screen does.
                    float way = s.Role == Role.Pitcher ? -1f : 1f;
                    to = s.Station + new Vector3(keys.x * s.Shuffle.x, 0f, keys.y * s.Shuffle.y) * way - s.Position;
                }
                to.y = 0f;
                wish = Vector3.ClampMagnitude(to * 6f, 3f);
            }
            turn = Mathf.Clamp(turn, -most, most);
            rb.AddTorque(Vector3.up * Mathf.Clamp(turn - rb.angularVelocity.y, -45f * dt, 45f * dt), ForceMode.VelocityChange);
            if (!body.Hover.IsGrounded) return;
            Vector3 v = rb.linearVelocity;
            v.y = 0f;
            rb.AddForce(Vector3.ClampMagnitude(wish - v, 26f * dt), ForceMode.VelocityChange);
        }

        internal static bool Ours(Rigidbody rb) =>
            Match.On && rb != null && rb.TryGetComponent<Movement>(out var m) && Skater.ByMovement.ContainsKey(m);
    }

    /// <summary>No jumping on the mound.</summary>
    [HarmonyPatch(typeof(PlayerBody), nameof(PlayerBody.Jump))]
    internal static class JumpPatch
    {
        private static bool Prefix(PlayerBody __instance) =>
            !Match.On || __instance.Movement == null || !Skater.ByMovement.TryGetValue(__instance.Movement, out var s) || s.Role != Role.Pitcher;
    }

    /// <summary>Skate edges fight the shuffle.</summary>
    [HarmonyPatch(typeof(Skate), "FixedUpdate")]
    internal static class SkatePatch
    {
        private static bool Prefix(Skate __instance) => !MovementPatch.Ours(__instance.Rigidbody);
    }

    /// <summary>And the lean into a turn would tip a quick one over.</summary>
    [HarmonyPatch(typeof(VelocityLean), "FixedUpdate")]
    internal static class LeanPatch
    {
        private static bool Prefix(VelocityLean __instance) => !MovementPatch.Ours(__instance.Rigidbody);
    }
}
