using System;
using UnityEngine;

namespace Slapball
{
    /// <summary>A throw from one snowman to another, after so long to get it out of the glove. -1 is nobody in particular.</summary>
    public struct Relay
    {
        public int Thrower, Receiver, Base;     // which base it's going to; 0 is back to the mound
        public Vector3 From, To;
        public float Hold, Fly;
        public bool Carried => Thrower >= 0 && Thrower == Receiver;   // quicker to run it there
        public float Takes => Hold + Fly;
    }

    /// <summary>
    /// The snowmen, where they really are. They set off for where they can first get to the ball, no faster than they
    /// slide, and only have it when it's within reach. Stepped with the ball, so it's the same on every machine.
    /// </summary>
    public sealed class Defence
    {
        public const float Near = 2.8f, Far = 3.5f;     // m/s after the ball, in the infield and out
        public const float Slide = 6.5f, React = 0.55f, High = 2.3f, Hand = 1.5f, Hold = 0.45f, ThrowSpeed = 23f;
        /// <summary>Snowmen have cold hands: now and then one drops it, a hard one more often, and it takes this long to pick up again.</summary>
        public const float Fumble = 1.3f;
        public static float DropChance(float speed) => 0.05f + 0.08f * Mathf.InverseLerp(18f, 36f, speed);

        public readonly Vector3[] At = new Vector3[Park.Snowmen.Length];
        private readonly Vector3[] goal = new Vector3[Park.Snowmen.Length];
        public int Chaser { get; private set; } = -1;      // who's after it, or has it
        public Vector3 Meet { get; private set; }          // where he'll get it
        private float clock, meetAt, skill = 1f, lockedUntil;
        private int locked = -1;
        private bool loose;

        public Defence() { Reset(); }

        public void Reset()
        {
            for (int i = 0; i < At.Length; i++) At[i] = goal[i] = Park.Snowmen[i].At;
            Chaser = locked = -1;
        }

        /// <summary>How near a snowman's middle a ball has to be: an arm and a glove, and less of one for a hard one.</summary>
        public static float Reach(float speed) => Mathf.Lerp(1.25f, 0.85f, Mathf.InverseLerp(14f, 34f, speed));

        public static float Flat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

        /// <summary>It's been hit.</summary>
        public void Struck(Flight ball, float skill)
        {
            Reset();
            this.skill = skill;
            clock = 0f;
            Plan(ball);
        }

        /// <summary>One of them's dropped it, and needs a moment.</summary>
        public void Dropped(Flight ball, int by)
        {
            locked = by;
            lockedUntil = clock + Fumble;
            Plan(ball);
        }

        private float Pace(int i) => (i > Park.ThirdBase && i < Park.Catcher ? Far : Near) * (skill > 0f ? skill : 1f);
        private float Ready(int i) => i == locked ? Mathf.Max(lockedUntil, React) : i == Park.Catcher ? 0.6f : React;

        /// <summary>Who can get to it first, and where.</summary>
        private void Plan(Flight ball)
        {
            var b = ball.Copy();
            Chaser = -1;
            loose = true;
            for (int n = 0; n < 240 * 20 && Chaser < 0 && !b.Outside; n++)
            {
                b.Tick();
                if ((n & 3) != 0 && !b.Still || b.Position.y > High - 0.2f || skill <= 0f && !b.Still) continue;
                float when = clock + (n + 1) * Flight.Step, reach = Reach(b.Velocity.magnitude) * 0.75f, soonest = float.MaxValue;
                for (int i = 0; i < At.Length; i++)
                {
                    float there = Mathf.Max(clock, Ready(i)) + Mathf.Max(0f, Flat(At[i], b.Position) - reach) / Pace(i);
                    if (there >= soonest || there > when && !b.Still) continue;
                    soonest = there;
                    Chaser = i;
                    meetAt = Mathf.Max(when, there);
                }
            }
            Meet = Ground(b.Position);
            for (int i = 0; i < goal.Length; i++) goal[i] = Park.Snowmen[i].At;
            if (Chaser < 0)
            {
                // It's going out: the nearest goes to watch it.
                int near = 0;
                for (int i = 1; i < At.Length; i++) if (Flat(At[i], Meet) < Flat(At[near], Meet)) near = i;
                Chaser = near;
                meetAt = float.MaxValue;
                Meet = Ground(Vector3.Lerp(At[near], b.Position, 0.8f));
            }
            // Outfielders back each other up; somebody goes to every base.
            for (int i = Park.ThirdBase + 1; i < Park.Catcher; i++) goal[i] = Vector3.Lerp(goal[i], Meet, 0.3f);
            for (int b2 = 1; b2 <= 4; b2++) goal[Covers(b2)] = Running.Base(b2);
            goal[Park.Catcher] = Park.Home;
            goal[Chaser] = Meet;
        }

        private static Vector3 Ground(Vector3 p) => new Vector3(p.x, 0f, p.z);

        /// <summary>Who's going to be at a base, when somebody's off after the ball.</summary>
        public int Covers(int to)
        {
            int c = Chaser;
            switch (to)
            {
                case 1: return c == Park.FirstBase ? Park.SecondBase : Park.FirstBase;
                case 2: return c == Park.SecondBase || c == Park.FirstBase ? Park.Shortstop : c == Park.Shortstop || c == Park.ThirdBase ? Park.SecondBase
                    : Meet.x > 0f ? Park.Shortstop : Park.SecondBase;   // whichever's on the far side from the ball
                case 3: return c == Park.ThirdBase ? Park.Shortstop : Park.ThirdBase;
                default: return Park.Catcher;
            }
        }

        /// <summary>A step with the ball loose. Whoever's got it, or -1.</summary>
        public int Step(Flight ball)
        {
            Move(Flight.Step);
            if (ball.Position.y > High || skill <= 0f && !ball.Still) return -1;
            float reach = Reach(ball.Velocity.magnitude);
            for (int i = 0; i < At.Length; i++)
                if (clock >= Ready(i) && Flat(At[i], ball.Position) < reach) { Chaser = i; return i; }
            return -1;
        }

        /// <summary>And with it in somebody's hands or on its way to them.</summary>
        public void Move(float dt)
        {
            clock += dt;
            for (int i = 0; i < At.Length; i++) if (clock > Ready(i)) At[i] = Vector3.MoveTowards(At[i], goal[i], (i == Chaser && loose ? Pace(i) : Slide) * dt);
        }

        /// <summary>Somebody has it: he stops where he is.</summary>
        public void Has(int who) { loose = false; if (who >= 0) { Chaser = who; goal[who] = At[who]; } }

        /// <summary>From somebody (or a player, -1, at a place) to a base: thrown to whoever's covering it, or run there if that's quicker.</summary>
        public Relay To(int to, int by, Vector3 from)
        {
            Vector3 at = Running.Base(to);
            int cover = Covers(to);
            var r = new Relay { Thrower = by, Receiver = cover, Base = to, From = from, To = at + Vector3.up * Hand, Fly = Flat(from, at) / ThrowSpeed };
            r.Hold = Mathf.Max(Hold, Flat(At[cover], at) / Slide - r.Fly);
            float run = by >= 0 ? Flat(At[by], at) / Slide : float.MaxValue;
            if (by < 0 || cover != by && run >= r.Takes) return r;
            r.Receiver = by;
            r.Hold = 0f;
            r.Fly = run;
            return r;
        }

        public static Relay ToMound(int by, Vector3 from) =>
            new Relay { Thrower = by, Receiver = -1, From = from, To = Park.Mound + Vector3.up * Hand, Hold = Hold + 0.3f, Fly = Flat(from, Park.Mound) / ThrowSpeed };

        public void Throw(in Relay r)
        {
            if (r.Receiver >= 0) goal[r.Receiver] = Ground(r.To);
        }

        /// <summary>s until whoever's after it has it.</summary>
        public float Until => Mathf.Max(0f, meetAt - clock);
    }

    /// <summary>How far round somebody's got. It's only where they are that counts: a base is theirs when they touch it.</summary>
    public sealed class Running
    {
        public const float Touch = 1.5f, Tag = 2f;
        private static readonly Vector3[] bases = { Park.Home, Park.First, Park.Second, Park.Third, Park.Home };
        public static Vector3 Base(int n) => bases[Mathf.Clamp(n, 0, 4)];

        public Vector3 At, Velocity;
        public int Reached { get; private set; }    // the last base they've touched; 4 is home
        public float Lead { get; private set; }     // m from there towards the next
        public bool Off { get; private set; }       // between bases, where they can be tagged
        public int Next => Mathf.Min(4, Reached + 1);

        public void Update(Vector3 at, Vector3 velocity)
        {
            At = at;
            Velocity = velocity;
            if (Reached >= 4) { Off = false; return; }
            if (To(Next) < Touch) { Reached++; Off = false; }
            Lead = Reached >= 4 ? 0f : Vector3.Dot(At - Base(Reached), Way);
            // Running through a base is fine: it's setting off for the next that isn't.
            if (Lead > 3f && To(Reached) > 3f) Off = true;
            else if (To(Reached) < Touch || Lead < 1f) Off = false;
        }

        private Vector3 Way => (Base(Reached + 1) - Base(Reached)).normalized;
        public float To(int b) => Defence.Flat(At, Base(b));
        public bool GoingBack => Vector3.Dot(Velocity, Way) < -1f;
        /// <summary>s to the next base, more or less.</summary>
        public float Until => Mathf.Max(0f, To(Next) - Touch) / Mathf.Max(5f, Vector3.Dot(Velocity, Way));
        /// <summary>The base they're making for, or on.</summary>
        public int Heading => Reached == 0 ? 1 : Reached < 4 && Off && !GoingBack ? Reached + 1 : Reached;
    }

    /// <summary>A runner with nobody to skate for it: the Drifts', who weigh up whether to take another base.</summary>
    public sealed class AutoRunner
    {
        public const float Speed = 6.9f, Gain = 6f, Start = 0.4f;
        public float Gone;              // m round the bases
        public int To = 1;
        private float speed, wait = Start;
        private readonly float nerve;

        public AutoRunner(float nerve = 0.3f) { this.nerve = nerve; }

        public Vector3 At
        {
            get { int leg = Mathf.Clamp((int)(Gone / Park.BasePath), 0, 3); return Vector3.Lerp(Running.Base(leg), Running.Base(leg + 1), Gone / Park.BasePath - leg); }
        }
        public Vector3 Velocity => speed <= 0f ? Vector3.zero : (Running.Base(To) - Running.Base(To - 1)).normalized * speed;

        public void Tick(float dt)
        {
            wait -= dt;
            if (wait > 0f) return;
            float goal = To * Park.BasePath;
            speed = Gone >= goal ? 0f : Mathf.Min(Speed, speed + Gain * dt);
            Gone = Mathf.Min(goal, Gone + speed * dt);
        }

        private float Until(int b) => Mathf.Max(0f, wait) + (b * Park.BasePath - Gone) / Speed + (Speed - speed) / Gain * 0.5f;

        /// <summary>Coming up to a base (or on it): carry on if there's time before the ball gets to the next.</summary>
        public void Think(Func<int, float> ball)
        {
            if (To < 4 && To * Park.BasePath - Gone < 3.5f && Until(To + 1) + nerve < ball(To + 1)) To++;
        }
    }

    /// <summary>
    /// What the side in the field does once somebody has the ball, until the runner's out or has stopped. First base is
    /// a race with the throw. Past that he has to be tagged, by whoever has the ball at the base he's making for.
    /// </summary>
    public sealed class Infield
    {
        public enum Verdict { None, Throw, Safe, Out }
        private const float Deep = 27f, Settled = 0.6f, Caught = 4f;

        private readonly Defence field;
        public Relay Relay { get; private set; }
        public string Words { get; private set; } = "";
        private bool flying, held;
        private int holder, at;             // at: the base the ball's at, or 0
        private Vector3 where;
        private float left, still, trapped;

        public Infield(Defence field) { this.field = field; }

        public void PickedUp(int by, Vector3 ball)
        {
            held = true;
            holder = by;
            where = ball;
            field.Has(by);
        }

        /// <summary>s before the ball could be at a base, as far as anybody can tell.</summary>
        public float Until(int b)
        {
            float After(Vector3 from) => Defence.Hold + Defence.Flat(from, Running.Base(b)) / Defence.ThrowSpeed;
            if (!held) return field.Until + After(field.Meet);
            if (flying) return left + (Relay.Base == b ? 0f : After(Relay.To));
            return at == b ? 0f : After(where);
        }

        public Verdict Step(float dt, Running r)
        {
            if (!held) return Verdict.None;
            if (r.Reached >= 4) { Words = "All the way round!"; return Verdict.Safe; }
            if (flying)
            {
                if ((left -= dt) > 0f) return Verdict.None;
                flying = false;
                holder = Relay.Receiver;
                at = Relay.Base;
                where = Relay.To;
                field.Has(holder);
                Words = r.Reached == at ? "Safe at " + Name(at) : "";
            }
            int aim = 0;
            if (r.Reached == 0)
            {
                if (at == 1) { Words = r.To(1) < 4f ? "By a step" : "Out at first"; return Verdict.Out; }
                aim = 1;
                // No use throwing behind him.
                if (at == 0 && r.Until < field.To(1, holder, where).Takes - 0.5f && Vector3.Dot(r.Velocity, Park.First - Park.Home) > 0f) aim = 2;
                still = 0f;
            }
            else if (r.Off)
            {
                still = 0f;
                if (at == r.Next || at == r.Reached) trapped += dt;
                if ((at == r.Next || at == r.Reached && r.GoingBack) && r.To(at) < Running.Tag) { Words = "Tagged at " + Name(at); return Verdict.Out; }
                if (trapped > Caught) { Words = "Run down between bases"; return Verdict.Out; }
                aim = r.GoingBack && r.To(r.Next) > 5f ? r.Reached : r.Next;
                if (aim != at && aim == r.Next && aim < 4 && r.Until < field.To(aim, holder, where).Takes - 0.5f) aim++;
            }
            else if (at == 0 && Park.FromHome(where) > Deep) aim = r.Next;      // in from the outfield, ahead of him
            else if ((still += dt) > Settled) return Verdict.Safe;
            if (aim == 0 || aim == at) return Verdict.None;
            Relay = field.To(aim, holder, where);
            field.Throw(Relay);
            left = Relay.Takes;
            flying = true;
            return Verdict.Throw;
        }

        public static string Name(int b) => b == 1 ? "first" : b == 2 ? "second" : b == 3 ? "third" : "home";
    }
}
