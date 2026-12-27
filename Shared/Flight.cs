using UnityEngine;

namespace Slapball
{
    public enum Bump : byte { None, Ground, Wall, Over }

    /// <summary>
    /// The ball in the air and on the ground. Always walked in the same small steps from the moment it's let go, so the
    /// server and every client get the same path from one message and nothing has to be streamed.
    /// </summary>
    public sealed class Flight
    {
        public const float Step = 1f / 240f, Radius = 0.11f, Gravity = 9.81f, Drag = 0.0058f;
        private const float GroundBounce = 0.45f, GroundGrip = 0.76f, Roll = 5f, WallBounce = 0.42f;

        public Vector3 Position, Velocity;
        public Vector3 Break;            // what the spin does to a pitch, m/s2, until it touches something
        public int Steps { get; private set; }
        public float Age => Steps * Step;
        public bool Bounced { get; private set; }     // it has been on the ground
        public bool Outside { get; private set; }     // it has left the park
        public Vector3 LeftAt { get; private set; }   // where it went over the wall
        public bool LeftOverFence { get; private set; }
        public bool Still => Bounced && Position.y < Radius + 0.02f && Velocity.sqrMagnitude < 0.09f;

        public Flight(Vector3 position, Vector3 velocity, Vector3 spin = default)
        {
            Position = position;
            Velocity = velocity;
            Break = spin;
        }

        public Flight Copy() => (Flight)MemberwiseClone();

        /// <summary>One step on. Says what it touched, if anything.</summary>
        public Bump Tick()
        {
            const float dt = Step;
            Steps++;
            var bump = Bump.None;
            bool rolling = Bounced && Position.y <= Radius + 0.001f && Mathf.Abs(Velocity.y) < 0.01f;
            Vector3 was = Position;
            if (rolling)
            {
                float v = Velocity.magnitude;
                Velocity = v > Roll * dt ? Velocity * ((v - Roll * dt) / v) : Vector3.zero;
            }
            else Velocity += (Vector3.down * Gravity + Break - Velocity * (Drag * Velocity.magnitude)) * dt;
            Position += Velocity * dt;

            if (!Outside && Walls(was)) bump = Outside ? Bump.Over : Bump.Wall;

            if (Position.y < Radius && Velocity.y <= 0f && !rolling)
            {
                Position.y = Radius;
                float down = -Velocity.y;
                Velocity = new Vector3(Velocity.x * GroundGrip, down > 0.9f ? down * GroundBounce : 0f, Velocity.z * GroundGrip);
                Break = Vector3.zero;
                Bounced = true;
                if (bump == Bump.None) bump = Bump.Ground;
            }
            return bump;
        }

        private bool Walls(Vector3 was)
        {
            foreach (var w in Park.Walls)
            {
                // Outward only: a ball that has just bounced off is on its way in.
                float into = Vector3.Dot(Velocity, w.Inward);
                if (into >= 0f) continue;
                float before = Vector3.Dot(was - w.A, w.Inward) - Radius, after = Vector3.Dot(Position - w.A, w.Inward) - Radius;
                if (after > 0f || before < -0.3f) continue;
                Vector3 at = Vector3.Lerp(was, Position, Mathf.Clamp01(before / Mathf.Max(before - after, 1e-6f)));
                Vector3 along = w.B - w.A;
                float s = Vector3.Dot(at - w.A, along) / along.sqrMagnitude;
                if (s < -0.02f || s > 1.02f) continue;
                if (at.y > Mathf.Lerp(w.HeightA, w.HeightB, s))
                {
                    Outside = true;
                    LeftAt = at;
                    LeftOverFence = w.Fence;
                    return true;
                }
                Velocity = (Velocity - w.Inward * ((1f + WallBounce) * into)) * 0.85f;
                Position = at + w.Inward * 0.002f;
                Break = Vector3.zero;
                return true;
            }
            return false;
        }
    }
}
