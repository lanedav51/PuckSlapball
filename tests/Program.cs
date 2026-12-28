using System;
using System.Linq;
using Slapball;
using UnityEngine;

// The park, the ball, the bat and the book, checked outside the game: dotnet run --project tests
static class Program
{
    static int failed;
    static readonly System.Random Rng = new System.Random(3);
    static float R(float a, float b) => a + (b - a) * (float)Rng.NextDouble();

    static void Check(string what, bool ok, string detail = "")
    {
        Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}  {detail}");
        if (!ok) failed++;
    }

    static Flight Fly(float speed, float up, float bearing)
    {
        float a = bearing * Mathf.Deg2Rad, u = up * Mathf.Deg2Rad;
        return new Flight(Park.Home + Vector3.up, new Vector3(Mathf.Sin(a) * Mathf.Cos(u), Mathf.Sin(u), Mathf.Cos(a) * Mathf.Cos(u)) * speed);
    }

    static float Up(Vector3 v) => Mathf.Atan2(v.y, new Vector2(v.x, v.z).magnitude) * Mathf.Rad2Deg;
    static float Side(Vector3 v) => Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg;

    static int Main()
    {
        TestPark(); TestFlight(); TestPitching(); TestBat(); TestBook(); TestTurns(); TestPlays(); TestRating(); Season(); Eased(); Games();
        Console.WriteLine(failed == 0 ? "All good." : $"{failed} failed.");
        return failed;
    }

    static void TestPark()
    {
        var walls = Park.Walls;
        Check("players are kept inside the network's box, and start there", Park.PlayersReach < 24.5f && walls.All(w => Mathf.Abs(w.A.z) < 49f)
            && Enumerable.Range(0, 6).All(i => Mathf.Abs(Park.Dugout(true, i).x) < Park.PlayersReach - .5f) && Park.Snowmen.All(s => Mathf.Abs(s.At.x) < Park.PlayersReach - .5f));
        Check("walls face the mound", walls.All(w => Vector3.Dot(Park.Mound - w.A, w.Inward) > 0f));
        Check("walls close up", Enumerable.Range(0, walls.Length).All(i => (walls[i].B - walls[(i + 1) % walls.Length].A).magnitude < 0.01f));
        Check("fence distances", Mathf.Abs(Park.FenceAt(0) - 67) < .1f && Mathf.Abs(Park.FenceAt(45) - 55) < .1f, $"centre {Units.Distance(Park.FenceAt(0))}, alley {Units.Distance(Park.FenceAt(22.5f))}, lines {Units.Distance(Park.FenceAt(45))}");
        Check("everyone stands inside", Park.Snowmen.Select(s => s.At).Concat(Enumerable.Range(0, 6).SelectMany(i => new[] { Park.Dugout(true, i), Park.Dugout(false, i) }))
            .All(p => walls.All(w => Vector3.Dot(p - w.A, w.Inward) > 1f || !Between(w, p))));
    }

    static bool Between(Park.Wall w, Vector3 p)
    {
        float s = Vector3.Dot(p - w.A, w.B - w.A);
        return s > 0 && s < (w.B - w.A).sqrMagnitude;
    }

    static void TestFlight()
    {
        var walls = Park.Walls;
        bool Homer(float v, float up, float b)
        {
            var f = Fly(v, up, b);
            while (!f.Outside && !f.Bounced) f.Tick();
            return f.Outside && f.LeftOverFence;
        }
        Check("38 m/s at 30 degrees clears centre", Homer(38, 30, 0));
        Check("26 m/s doesn't", !Homer(26, 30, 0));
        Check("a hard liner stays in down the line", !Homer(34, 8, 42));
        Check("so does a lazy fly", !Homer(24, 38, 42));
        Check("a well hit one clears it", Homer(33, 32, 42));
        float shortest = 999;
        for (int way = -44; way <= 44; way++) for (int up = 15; up < 60; up += 3) for (float v = 20; v < 45; v += .5f)
        {
            var f = Fly(v, up, way);
            while (!f.Outside && !f.Bounced) f.Tick();
            if (f.Outside && f.LeftOverFence) shortest = Mathf.Min(shortest, Park.FromHome(f.LeftAt));
        }
        Check("no cheap home runs", shortest > 54f, $"the shortest leaves {Units.Distance(shortest)} out");
        int leaks = 0, rolling = 0;
        for (int i = 0; i < 4000; i++)
        {
            var f = Fly(R(5, 47), R(-20, 70), R(0, 360));
            for (int k = 0; k < 240 * 30 && !f.Still; k++) f.Tick();
            if (!f.Still) rolling++;
            if (!f.Outside && (walls.Any(w => Vector3.Dot(f.Position - w.A, w.Inward) < -.1f) || Park.Fair(f.Position) && Park.FromHome(f.Position) > Park.FenceAt(Park.Bearing(f.Position)) + 0.1f)) leaks++;
        }
        Check("4000 random balls never leak through a wall", leaks == 0, $"{leaks}");
        Check("and all come to rest", rolling == 0, $"{rolling}");
        Flight a = Fly(35, 25, 10), b = Fly(35, 25, 10);
        for (int i = 0; i < 1000; i++) { a.Tick(); b.Tick(); }
        Check("the same start is the same path", a.Position == b.Position);
    }

    static void TestPitching()
    {
        float worst = 0, quick = 9, slow = 0;
        int bounced = 0;
        for (int i = 0; i < 500; i++)
        {
            var hand = Park.Mound + new Vector3(R(-1.5f, 1.5f), R(.3f, 2.3f), -2f);
            var t = Pitching.Throw(hand, hand, R(7, 25), Vector2.zero, i % 5);
            var f = new Flight(t.From, t.Velocity, t.Break);
            Vector3 was = f.Position;
            while (f.Position.z > Park.HomeZ && f.Age < 4) { was = f.Position; f.Tick(); }
            if (f.Bounced) { bounced++; continue; }
            var at = Vector3.Lerp(was, f.Position, Mathf.InverseLerp(was.z, f.Position.z, Park.HomeZ));
            worst = Mathf.Max(worst, new Vector2(at.x - t.Target.x, at.y - t.Target.y).magnitude);
            quick = Mathf.Min(quick, f.Age); slow = Mathf.Max(slow, f.Age);
        }
        Check("pitches go where they're aimed", worst < .03f && bounced < 25, $"worst {worst * 100:0.0} cm, {quick:0.00} to {slow:0.00} s to the plate, {bounced} in the dirt");

        int Throws(int steps, Func<int, Grip> grip, Func<int, Vector3> hand, out float speed)
        {
            var wind = new Windup(); int n = 0; speed = 0;
            for (int i = 0; i < steps; i++) if (wind.Step(grip(i), Vector3.up, hand(i), .01f, out _, out float s)) { n++; speed = s; }
            return n;
        }
        Vector3 Arm(int i) => Vector3.down * (18 * Mathf.Sin(Mathf.PI * Mathf.Min(1, i / 30f)));
        Grip Until(int i, int end, Grip then = Grip.Released) => i < end ? Grip.Held : then;
        int one = Throws(100, i => Until(i, 25), Arm, out float got);
        Check("letting go throws once, at the swing's fastest", one == 1 && Mathf.Abs(got - 18) < .5f, $"{one} at {got:0.0}");
        Check("swinging without the button isn't a pitch", Throws(100, i => Grip.Released, Arm, out _) == 0);
        Check("nor is swinging while still holding on", Throws(100, i => Grip.Held, Arm, out _) == 0);
        Check("a menu opening isn't a pitch", Throws(100, i => Until(i, 25, Grip.Dropped), Arm, out _) == 0);
        Check("a tap isn't a pitch", Throws(100, i => Until(i, 5), Arm, out _) == 0);
        Check("letting go of a still ball lobs it", Throws(100, i => Until(i, 50), i => Vector3.zero, out float lob) == 1 && lob == 0);
        Check("an old swing doesn't count", Throws(200, i => Until(i, 100), Arm, out float stale) == 1 && stale < 1, $"{stale:0.0}");
        var from = Park.Mound + new Vector3(0, 1.3f, -1);
        var set = Enumerable.Range(0, 5).Select(k => Pitching.Throw(from, from, 18, Vector2.zero, k)).ToArray();
        Check("each sort of pitch is its own", set.Select(p => p.Break).Distinct().Count() == 5 && set.All(p => p.Speed <= set[0].Speed) && set[4].Speed == set.Min(p => p.Speed), string.Join(", ", set.Select(p => $"{p.Name} {Units.Speed(p.Speed)}")));
    }

    // The batter's 2.2 m from the plate and turns a level bat through it.
    static BatLine Bat(float degrees, float y)
    {
        float a = degrees * Mathf.Deg2Rad;
        var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
        var pivot = Park.Home + new Vector3(-2.2f, y, 0);
        return new BatLine(pivot + d * 1.2f, pivot + d * 2.43f);
    }

    /// <summary>Swings at spin deg/s, square this many seconds before (or after) the ball's over the plate.</summary>
    static bool Swing(float early, float y, float spin, out Vector3 off, out float along, float ease = 0f, float power = Power, float inside = 0f, float sweet = 1f, float height = Help, float forgive = Forgive, float speed = 19f)
    {
        const float dt = .01f;
        var plate = Park.Home + new Vector3(inside, .95f, 0);
        var v = new Vector3(0, 0, -speed);
        off = Vector3.zero; along = 0;
        for (int i = -10; i < 10; i++)
        {
            float t0 = i * dt, t1 = t0 + dt;
            BatLine a = Bat((t0 + early) * spin, y), b = Bat((t1 + early) * spin, y);
            if (!Contact.Sweep(a, b, plate + v * t0, plate + v * t1, Flight.Radius + Contact.BatRadius + forgive, height, ease, out var m)) continue;
            along = m.Along;
            return Contact.Hit(v, (b.At(m.Along) - a.At(m.Along)) / dt, m, power, Assist, Loft, ease, out off, sweet);
        }
        return false;
    }

    const float Forgive = .05f, Help = .45f, Power = 1.12f, Assist = .6f, Loft = 22;   // the server's defaults

    static void TestBat()
    {
        bool hit = Swing(0, .92f, 650, out var good, out float along);
        Check("a square swing is a hard fair ball", hit && good.magnitude > 30 && Mathf.Abs(Side(good)) < 30 && Up(good) is > 5 and < 45, $"{good.magnitude:0.0} m/s, up {Up(good):0}, bearing {Side(good):0}, {along:0.00} along");
        Swing(0, .86f, 650, out var under, out _);
        bool topped = Swing(0, 1.05f, 650, out var over, out _);
        Swing(0, .92f, 650, out var tip, out float far, inside: .3f); Swing(0, .92f, 650, out var hands, out float near, inside: -.3f);
        Check("off the sweet spot it's much weaker", tip.magnitude < good.magnitude - 6 && hands.magnitude < good.magnitude - 6, $"{hands.magnitude:0} / {good.magnitude:0} / {tip.magnitude:0} m/s at {near:0.00}, {along:0.00}, {far:0.00}");
        Check("under it goes up, over it goes down", Up(under) > Up(good) && topped && Up(over) < Up(good), $"{Up(under):0} / {Up(good):0} / {Up(over):0}");
        bool e = Swing(.02f, .92f, 650, out var early, out _), l = Swing(-.02f, .92f, 650, out var late, out _);
        Check("early pulls, late pushes", e && l && Side(early) < Side(good) && Side(late) > Side(good), $"{Side(early):0} / {Side(good):0} / {Side(late):0}");
        Check("well over it misses", !Swing(0, 1.7f, 650, out _, out _));
        bool b = Swing(0, .95f, 40, out var bunt, out _);
        Check("a still bat is a bunt", b && bunt.magnitude < 12, $"{bunt.magnitude:0.0} m/s");
        Swing(0, .92f, 350, out var soft, out _);
        Check("slower swings hit softer", soft.magnitude < good.magnitude - 5, $"{soft.magnitude:0.0} m/s");
    }

    static void TestBook()
    {
        var b = new Scorebook();
        for (int i = 0; i < 3; i++) b.Record(Call.Single);
        b.Record(Call.HomeRun);
        Check("a grand slam is four", b.Red == 4 && b.Bases == 0);
        b.Record(Call.Double); b.Record(Call.Single);
        Check("second to third on a single", b.Bases == 5 && b.Red == 4);
        for (int i = 0; i < 3; i++) b.Record(Call.Ball);
        Check("ball four is a walk", b.Record(Call.Ball) == Call.Walk && b.Bases == 7);
        for (int i = 0; i < 4; i++) b.Record(Call.Ball);
        Check("walking in a run", b.Red == 5 && b.Bases == 7);
        for (int i = 0; i < 5; i++) b.Record(Call.Foul);
        Check("nobody fouls out", b.Strikes == 2 && b.Outs == 0);
        Check("strike three", b.Record(Call.Strike) == Call.Strikeout && b.Outs == 1);
        b.Record(Call.FlyOut); b.Record(Call.GroundOut);
        Check("three out, sides change", b.Bottom && b.SideChanged && b.Bases == 0 && b.Outs == 0);
        var w = new Scorebook { Innings = 1 };
        for (int i = 0; i < 3; i++) w.Record(Call.FlyOut);
        w.Record(Call.HomeRun);
        Check("walk-off", w.Over && w.Blue == 1);
        var x = new Scorebook { Innings = 1 };
        for (int i = 0; i < 6; i++) x.Record(Call.FlyOut);
        Check("level after the last is a tie", x.Over && x.Red == x.Blue);
        var y = new Scorebook { Innings = 1, ExtraInnings = true };
        for (int i = 0; i < 6; i++) y.Record(Call.FlyOut);
        Check("or extra innings if you like", !y.Over && y.Inning == 2 && !y.Bottom);
        var m = new Scorebook();
        for (int i = 0; i < 5; i++) m.Record(Call.HomeRun);
        for (int i = 0; i < 3; i++) m.Record(Call.FlyOut);
        bool going = !m.Over;
        for (int i = 0; i < 3; i++) m.Record(Call.FlyOut);
        Check("five up after an inning is enough", going && m.Over && m.ByMercy);
        Check("the line score adds up", b.Line.Count == 2 && b.Line[0] == 5, string.Join(" ", b.Line));
        var p = new Scorebook { Practice = true };
        for (int i = 0; i < 9; i++) p.Record(Call.FlyOut);
        var bf = new Scorebook { BlueFirst = true, Innings = 1 };
        bf.Record(Call.HomeRun);
        for (int i = 0; i < 3; i++) bf.Record(Call.FlyOut);
        bool lastUp = !bf.Over && !bf.BlueBats && bf.Blue == 1;
        bf.Record(Call.Single); bf.Record(Call.HomeRun);
        Check("Blue can bat first, and Red walks it off", lastUp && bf.Over && bf.Red == 2);
        Check("the home run film runs forwards, from the swing to past the fence", Enumerable.Range(20, 74).All(i => Film.Clock(i * .1f + .1f, 3.2f) >= Film.Clock(i * .1f, 3.2f)) && Film.Clock(Film.Swing, 3.2f) < -.4f && Film.Clock(Film.End, 3.2f) > 4f);
        Check("practice never ends", !p.Over && p.Outs == 0 && p.Inning == 1);
    }

    static void TestRating()
    {
        float r = 0; int games = 0;
        while (r < 1000 && games < 200) { r += Rating.Change(r, r, games % 4 == 3 ? -2 : 2); games++; }
        Check("winning three in four makes an All-Star", games is > 15 and < 60, $"{games} games");
        Check("nobody goes below nothing, a tie with your equal is nothing", Rating.Change(5, 5, -6) >= -5 && Rating.Change(400, 400, 0) == 0);
    }

    static void TestTurns()
    {
        var t = new Turns();
        string Line() => string.Join(",", t.Line);
        t.Sync(new ulong[] { 1, 2, 3 }); t.Done(1);
        Check("the batting order goes round", Line() == "2,3,1", Line());
        t.Sync(new ulong[] { 1, 2, 3, 4 });
        Check("somebody new bats last, and the batter stays up", Line() == "2,3,1,4", Line());
        t.Sync(new ulong[] { 1, 2, 4 });
        Check("somebody leaving moves nobody else about", Line() == "2,1,4", Line());
        t.Sync(new ulong[] { 1, 4 }); t.Done(2);
        Check("a batter who's left doesn't cost the next one their go", Line() == "1,4", Line());
        var b = new Scorebook(); bool fresh = !b.Begun; b.Record(Call.Strike);
        Check("a game's begun from the first strike", fresh && b.Begun);
    }

    static int races, safe, tags, caught, plays, hung;
    static float farthest, longest;

    /// <summary>A whole play as the server runs it, with a runner who decides for himself, or one who does as he's told.</summary>
    static string Play(Vector3 from, Vector3 v, float drops, int stopAt = 0, float pace = 1f)
    {
        var f = new Flight(from, v);
        var field = new Defence(); var infield = new Infield(field); var run = new Running(); var man = new AutoRunner(R(.1f, .7f));
        field.Struck(f, 1f);
        bool fair = false, dropped = false, held = false;
        plays++;
        for (float t = 0; t < 40; t += .01f)
        {
            man.Tick(.01f * pace);
            if (stopAt == 0) man.Think(infield.Until); else man.To = stopAt;
            run.Update(man.At, man.Velocity);
            if (held)
            {
                field.Move(.01f);
                var say = infield.Step(.01f, run);
                if (say == Infield.Verdict.Throw && infield.Relay.Base == 1) races++;
                if (say is Infield.Verdict.None or Infield.Verdict.Throw) continue;
                longest = Mathf.Max(longest, t);
                if (say == Infield.Verdict.Out) { if (run.Reached > 0) { tags++; return "TagOut" + run.Reached; } return "GroundOut"; }
                if (infield.Words == "Safe at first") safe++;
                return run.Reached == 4 ? "HomeRun" : ((Call)((int)Call.Single + run.Reached - 1)).ToString();
            }
            for (int k = 0; k < 3 && !held; k++)
            {
                var bump = f.Tick();
                float o = Park.FromHome(f.Position);
                if (bump == Bump.Over) return !f.LeftOverFence ? "Foul" : f.Bounced || dropped ? "Double" : "HomeRun";
                if (!fair && (bump == Bump.Wall || f.Bounced && o > Park.BasePath || f.Still)) { if (Park.Fair(f.Position)) fair = true; else return "Foul"; }
                int by = field.Step(f);
                if (by < 0) continue;
                if (f.Bounced && !fair) { if (!Park.Fair(f.Position)) return "Foul"; fair = true; }   // touched, so it's one or the other
                farthest = Mathf.Max(farthest, Defence.Flat(field.At[by], f.Position));
                if (!dropped && R(0, 1) < drops * Defence.DropChance(f.Velocity.magnitude))
                {
                    if (!Park.Fair(f.Position)) return "Foul";
                    dropped = fair = true;
                    f = new Flight(f.Position, new Vector3(R(-1.6f, 1.6f), 3, R(-1.6f, 1.6f)));
                    field.Dropped(f, by);
                    continue;
                }
                if (!f.Bounced && !dropped) { caught++; return "FlyOut"; }
                held = true;
                infield.PickedUp(by, f.Position);
            }
        }
        hung++; if (hung < 4) Console.WriteLine($"HUNG held {held} run {run.Reached} off {run.Off} lead {run.Lead} at {run.At} ball {f.Position} {f.Velocity} fair {fair} chaser {field.Chaser} {field.At[field.Chaser]} until {field.Until} relay {infield.Relay.Thrower}>{infield.Relay.Receiver} b{infield.Relay.Base}");
        return "GroundOut";
    }

    static Call Write(Scorebook b, string how) => how.StartsWith("TagOut") ? b.Record(Call.TagOut, how[6] - '0') : b.Record(how is "Miss" or "Look" ? Call.Strike : Enum.Parse<Call>(how));

    static void TestPlays()
    {
        var home = Park.Home + Vector3.up;
        Vector3 To(float bearing, float speed, float up) => Fly(speed, up, bearing).Velocity;
        Check("a sharp grounder to short is out at first", Play(home, To(-14, 26, -3), 0f, 1) == "GroundOut");
        Check("standing at the plate is out", Play(home, To(20, 30, 8), 0f, 1, .02f) == "GroundOut");
        Check("a single's a single if he stops there", Play(home, To(0, 27, 9), 0f, 1) == "Single");
        Check("and he's tagged if he won't stop", Play(home, To(0, 27, 9), 0f, 4).StartsWith("TagOut"), Play(home, To(0, 27, 9), 0f, 4));
        Check("a slow runner's thrown out from the outfield", Play(home, To(0, 27, 9), 0f, 1, .35f) == "GroundOut");
        // Nothing's caught by somebody who wasn't there.
        int magic = 0; float quickest = 0;
        for (int i = 0; i < 3000; i++)
        {
            var f = new Flight(home, To(R(-45, 45), R(8, 40), R(-10, 60))); var field = new Defence(); field.Struck(f, 1f);
            var was = field.At.ToArray();
            for (int k = 0; k < 240 * 12 && !f.Outside; k++)
            {
                f.Tick(); int by = field.Step(f);
                for (int j = 0; j < was.Length; j++) { quickest = Mathf.Max(quickest, Defence.Flat(field.At[j], was[j]) / Flight.Step); was[j] = field.At[j]; }
                if (by < 0) continue;
                if (Defence.Flat(field.At[by], f.Position) > 1.26f || f.Position.y > 2.31f || Defence.Flat(field.At[by], Park.Snowmen[by].At) > Defence.Slide * (f.Age - Defence.React) + .1f) magic++;
                break;
            }
        }
        Check("every catch is by somebody who really got there", magic == 0 && quickest < Defence.Slide * 1.01f, $"{magic} of 3000, fastest {quickest:0.0} m/s");
        var b = new Scorebook(); b.Record(Call.Double); b.Record(Call.TagOut, 1);
        Check("tagged past first, the others keep their bases", b.Bases == 4 && b.Outs == 1);
        var r = new Running(); r.Update(Park.First, Vector3.zero);
        r.Update(Park.First + (Park.First - Park.Home).normalized * 6, Vector3.zero);
        Check("running through first is safe", r.Reached == 1 && !r.Off);
        r.Update(Vector3.Lerp(Park.First, Park.Second, .5f), Vector3.zero);
        Check("halfway to second isn't", r.Off);
        r = new Running(); r.Update(Park.Second, Vector3.zero);
        Check("no cutting the corner", r.Reached == 0);
    }

    /// <summary>One pitch from a side of this level to one of that.</summary>
    static string OnePitch(float arm, float eye, int thrown, ref float last)
    {
        Func<float> dice = () => (float)Rng.NextDouble();
        var p = Computer.Pitch(arm, Pitching.Tired(thrown), dice);
        var plan = Computer.Swing(p, eye, last, dice);
        last = p.Speed;
        var f = new Flight(p.From, p.Velocity, p.Break);
        bool zone = false, crossed = false;
        const float dt = .01f;
        for (float t = 0; f.Position.z > Park.HomeZ - 2f && t < 4; t += dt)
        {
            Vector3 start = f.Position, was = start;
            while (f.Age + Flight.Step <= t + dt)
            {
                was = f.Position; f.Tick();
                if (!crossed && f.Position.z <= Park.HomeZ) { crossed = true; zone = !f.Bounced && Pitching.InZone(Vector3.Lerp(was, f.Position, Mathf.InverseLerp(was.z, f.Position.z, Park.HomeZ))); }
            }
            BatLine a = Computer.Bat(plan, t), b = Computer.Bat(plan, t + dt);
            if (!Contact.Sweep(a, b, start, f.Position, Flight.Radius + Contact.BatRadius + Forgive, Help, 0f, out var m)) continue;
            if (Contact.Hit(f.Velocity, (b.At(m.Along) - a.At(m.Along)) / dt, m, Power, Assist, Loft, 0f, out var off)) return Play(m.Ball, off, 1f);
        }
        return plan.At >= 0 ? "Miss" : zone ? "Look" : "Ball";
    }

    /// <summary>Whole games, side against side, for how many runs they're worth and whether the better side wins.</summary>
    static void Games()
    {
        void Series(string what, float red, float blue, out float runs, out float redWins)
        {
            const int n = 1500;
            int total = 0, wins = 0, ties = 0, mercy = 0, pitches = 0, pa = 0, quiet = 0;
            var tally = new System.Collections.Generic.Dictionary<string, int>();
            for (int g = 0; g < n; g++)
            {
                var book = new Scorebook();
                int[] thrown = new int[2]; float[] last = new float[2];
                while (!book.Over)
                {
                    int s = book.Bottom ? 1 : 0;
                    string how = OnePitch(s == 0 ? blue : red, s == 0 ? red : blue, thrown[s]++, ref last[s]);
                    pitches++;
                    tally[how] = tally.TryGetValue(how, out int c) ? c + 1 : 1;
                    var call = Write(book, how); if (how.StartsWith("TagOut")) tally["TagOut"] = tally.TryGetValue("TagOut", out int tg) ? tg + 1 : 1;
                    if (call is Call.Walk or Call.Strikeout) tally[call.ToString()] = tally.TryGetValue(call.ToString(), out int k) ? k + 1 : 1;
                    if (book.BatterDone) pa++;
                }
                total += book.Red + book.Blue; if (book.Red > book.Blue) wins++; else if (book.Red == book.Blue) ties++;
                if (book.ByMercy) mercy++; if (book.Red + book.Blue == 0) quiet++;
            }
            float T(string k) => tally.TryGetValue(k, out int c) ? c : 0;
            runs = total / 2f / n; redWins = wins / (float)(n - ties);
            float play = T("FlyOut") + T("GroundOut") + T("TagOut") + T("Single") + T("Double") + T("Triple") + T("HomeRun");
            Console.WriteLine($"     {what}: {runs:0.0} runs a side, {(float)pitches / n:0} pitches, red wins {redWins:P0} of those won, ties {(float)ties / n:P0}, mercy {(float)mercy / n:P0}, no runs {(float)quiet / n:P0}");
            Console.WriteLine($"         a turn at bat: strikeout {T("Strikeout") / pa:P0}, walk {T("Walk") / pa:P0}, home run {T("HomeRun") / pa:P0}; hits {(play - T("FlyOut") - T("GroundOut") - T("TagOut")) / play:P0} of balls in play (1B {T("Single") / play:P0} 2B {T("Double") / play:P0} 3B {T("Triple") / play:P0} HR {T("HomeRun") / play:P0}); swings that miss {T("Miss") / (T("Miss") + T("Foul") + play):P0}, fouls {T("Foul") / (T("Miss") + T("Foul") + play):P0}");
        }
        Series("rookies  0.05 v 0.05", .05f, .05f, out float low, out _);
        Series("regulars 0.50 v 0.50", .5f, .5f, out float even, out _);
        Series("all-stars  1.0 v 1.0", 1f, 1f, out float high, out _);
        Series("regular v rookie    ", .5f, .05f, out _, out float better);
        Series("slugger v rookie    ", .9f, .05f, out _, out float best);
        Console.WriteLine($"     {plays} plays: throws to first {races}, safe {safe / (float)races:P0}; caught {caught / (float)plays:P0}, tagged {tags / (float)plays:P1}; longest {longest:0.0} s, never ended {hung}");
        Check("every play ends, and nobody caught one out of reach", hung == 0 && longest < 25f && farthest < 1.26f, $"{farthest:0.00} m");
        Check("one to four runs a side whoever's playing", low is > 1.1f and < 4.2f && even is > 1.8f and < 4.2f && high is > 1.8f and < 4.2f);   // quick outfielders: rookies don't hit it past them often
        Check("better players win, and not every time", better is > .55f and < .9f && best > better);
    }

    /// <summary>What HitHelp does for somebody who's often early, late, high or low.</summary>
    static void Eased()
    {
        float N() => (R(0, 1) + R(0, 1) + R(0, 1) + R(0, 1) - 2f) * 1.73f;
        (float Fair, float Hits, float Homers) Go(float ease, float late, float high, float power = Power, float wide = .15f, float slow = 420, float quick = 720, float sweet = 1f, float height = Help, float forgive = Forgive, float speed = 19f)
        {
            const int n = 8000;
            int fair = 0, hits = 0, foul = 0, homers = 0;
            for (int i = 0; i < n; i++)
            {
                if (!Swing(N() * late, .95f + N() * high, R(slow, quick), out var v, out _, ease, power, N() * wide, sweet, height, forgive, speed)) continue;
                string how = Play(Park.Home + Vector3.up, v, 1f);
                if (how == "Foul") { foul++; continue; }
                fair++;
                if (how == "HomeRun") homers++;
                if (how is not ("FlyOut" or "GroundOut") && !how.StartsWith("TagOut")) hits++;
            }
            Console.WriteLine($"     help {ease:0.00}, off by {late * 1000:0} ms and {high * 100:0} cm: miss {(n - fair - foul) / (float)n:P0}, foul {foul / (float)n:P0}, fair {fair / (float)n:P0}, hits {hits / (float)n:P0} of swings, home runs {homers / (float)n:P0} ({homers / (float)Math.Max(1, fair):P0} of fair balls)");
            return (fair / (float)n, hits / (float)n, homers / (float)Math.Max(1, fair));
        }
        foreach (var bat in BatSize.All) { Console.Write($"     {bat.Name,-8}"); Go(Mathf.Clamp01(.3f + bat.Help), .05f, .33f, Power * bat.Power, sweet: bat.Sweet); Console.Write("             sharp: "); Go(Mathf.Clamp01(.3f + bat.Help), .02f, .12f, Power * bat.Power, .1f, sweet: bat.Sweet); Console.Write("              hard: "); Go(Mathf.Clamp01(.3f + bat.Help), .025f, .15f, Power * bat.Power, .15f, 650, 820, bat.Sweet); }
        foreach (var (who, late, high) in new[] { ("a good eye", .025f, .15f), ("an ordinary one", .045f, .28f) })
        {
            float was = 1f;
            foreach (var h in Hitting.All)
            {
                Console.Write($"     {h.Name,-7}{who}: ");
                var got = Go(.3f * h.Help, late, high, wide: .15f, slow: 600, quick: 780, height: Help * h.Height, forgive: Forgive * h.Forgive, speed: 17f * h.Pace);
                Check($"{h.Name} is harder than the last, and can be done", got.Hits < was && got.Hits > .12f, $"{got.Hits:P0}");
                was = got.Hits;
            }
        }
        foreach (var (late, high) in new[] { (.03f, .2f), (.045f, .3f), (.06f, .4f) })
        {
            var hard = Go(0f, late, high); var easy = Go(.3f, late, high); Go(.6f, late, high);
            Check("the help helps, and isn't a gift", easy.Fair > hard.Fair && easy.Hits > hard.Hits && easy.Hits < .68f);
        }
    }

    /// <summary>A few thousand swings by a decent hitter, to see that the park and the snowmen make a game of it.</summary>
    static void Season()
    {
        var tally = new System.Collections.Generic.Dictionary<string, int>();
        int inPlay = 0, n = 6000;
        for (int i = 0; i < n; i++)
        {
            string how = "miss";
            if (Swing(R(-.04f, .04f), .95f + R(-.2f, .2f), R(420, 720), out var v, out _, 0f, Power, R(-.25f, .25f)))
            {
                how = Play(Park.Home + Vector3.up, v, 1f);
                if (how.StartsWith("TagOut")) how = "TagOut";
                if (how == "Foul") how = "foul";
                if (how != "foul") inPlay++;
            }
            tally[how] = tally.TryGetValue(how, out int c) ? c + 1 : 1;
        }
        foreach (var t in tally.OrderByDescending(t => t.Value)) Console.WriteLine($"     {t.Key,-10} {100f * t.Value / n:0.0}%");
        float On(params string[] k) => k.Sum(x => tally.TryGetValue(x, out int c) ? c : 0) / (float)inPlay;
        float hits = On("Single", "Double", "Triple", "HomeRun"), homers = On("HomeRun");
        Check("a third to two thirds of a decent hitter's balls in play are hits", hits is > .33f and < .67f, $"{hits:P0}");
        Check("home runs are a treat", homers is > .04f and < .15f, $"{homers:P0} of balls in play");
    }
}
