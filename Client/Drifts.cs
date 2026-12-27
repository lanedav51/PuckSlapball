using System.Collections.Generic;
using UnityEngine;

namespace Slapball.Client
{
    /// <summary>The snowman on the mound when no player is, and the one at bat for the computer's team.</summary>
    internal static class Drifts
    {
        private static readonly List<Object> owned = new List<Object>();
        private static readonly GameObject[] arms = new GameObject[2], hitters = new GameObject[2];
        private static readonly GameObject[] bats = new GameObject[2];
        private static float windupAt = -100f, threwAt = -100f;

        public static void Windup() { windupAt = Time.time; }
        public static void Threw() { threwAt = Time.time; }

        public static void Tick(Transform park)
        {
            if (arms[0] == null) Make(park);
            var s = View.Now;
            int fielding = s.BlueBats ? 0 : 1, batting = 1 - fielding;
            bool playing = s.Stage != Stage.Waiting && s.Stage != Stage.Menu && s.Stage != Stage.GameOver;
            bool pitching = playing && s.Pitcher == Protocol.Nobody, hitting = playing && s.Computer == batting + 1 && s.Batter == Protocol.Nobody;
            for (int i = 0; i < 2; i++)
            {
                Set(arms[i], pitching && i == fielding);
                Set(hitters[i], hitting && i == batting);
                Set(bats[i], hitting && i == batting);
            }
            if (pitching)
            {
                // Back, a hold, then over the top as the ball goes.
                float back = Mathf.SmoothStep(0f, 1f, (Time.time - windupAt) / 0.7f), over = Mathf.Clamp01((Time.time - threwAt) / 0.12f), rest = Mathf.Clamp01((Time.time - threwAt - 0.5f) / 0.6f);
                float lean = windupAt > threwAt ? -24f * back : Mathf.Lerp(Mathf.Lerp(-24f, 28f, over), 0f, rest);
                arms[fielding].transform.localPosition = Park.Mound + Vector3.forward * 0.2f;
                arms[fielding].transform.localRotation = Quaternion.LookRotation(Vector3.back) * Quaternion.Euler(lean, windupAt > threwAt ? 25f * back : 0f, 0f);
            }
            if (!hitting) return;
            var bat = Computer.Bat(BallView.Plan, BallView.SincePitch);
            float wag = BallView.Pitched || BallView.InPlay ? 0f : Mathf.Sin(Time.time * 5f) * 0.05f;
            bats[batting].transform.localPosition = bat.Knob;
            bats[batting].transform.localRotation = Quaternion.LookRotation(bat.End - bat.Knob + Vector3.up * wag);
            Vector3 way = bat.Knob - (Park.Home + new Vector3(-Computer.StandOff + BallView.Plan.Lean, bat.Knob.y, 0f));
            hitters[batting].transform.localPosition = Park.Home + new Vector3(-Computer.StandOff + BallView.Plan.Lean, 0f, 0f) + way.normalized * 0.45f;   // close enough to hold it
            hitters[batting].transform.localRotation = Quaternion.LookRotation(Vector3.Lerp(Vector3.right, way.normalized, 0.45f));
        }

        private static void Set(GameObject o, bool on) { if (o.activeSelf != on) o.SetActive(on); }

        private static void Make(Transform park)
        {
            for (int i = 0; i < 2; i++)
            {
                arms[i] = ParkModel.Snowman(park, owned, i == 1);
                hitters[i] = ParkModel.Snowman(park, owned, i == 1, false);
                bats[i] = ParkModel.Bat(park, owned, 1.23f, i == 1 ? ParkModel.BlueTeam : ParkModel.RedTeam);
            }
        }

        public static void Clear()
        {
            for (int i = 0; i < 2; i++)
            {
                if (arms[i] != null) Object.Destroy(arms[i]);
                if (hitters[i] != null) Object.Destroy(hitters[i]);
                if (bats[i] != null) Object.Destroy(bats[i]);
                arms[i] = hitters[i] = bats[i] = null;
            }
            foreach (var o in owned) if (o != null) Object.Destroy(o);
            owned.Clear();
        }
    }

    /// <summary>
    /// Who's on base, running round by themselves. They set off when it's hit, and the call says how far they get. The
    /// score never depends on them: if they and the server disagree, they're put where it says.
    /// </summary>
    internal static class Runners
    {
        private sealed class Runner { public GameObject Man; public float At; public int From, To; public float Pace = 7f; public bool Out; public float OutAt; public AutoRunner Self; }

        private static readonly List<Object> owned = new List<Object>();
        private static readonly List<Runner> runners = new List<Runner>();
        private static readonly Vector3[] bases = { Park.Home, Park.First, Park.Second, Park.Third, Park.Home };
        private static readonly GameObject[] model = new GameObject[2];   // copied for each runner
        private static bool blue;

        public static void Hit(Transform park)
        {
            if (View.Now.Practice && View.Now.Computer == 0) return;
            Settle(park);
            NextBase.Reached = 0;
            // Everyone who has to go is off. A player who's hit it skates for themselves; the Drifts' runner is drawn here.
            foreach (var r in runners) if (Forced((int)r.At)) r.To = (int)r.At + 1;
            foreach (var r in runners) r.Pace = AutoRunner.Speed;
            if (View.Now.Batter != Protocol.Nobody) return;
            Add(park, 0f, 1);
            runners[runners.Count - 1].Self = new AutoRunner();
        }

        /// <summary>The runner's touched a base or set off for another, and everyone ahead keeps ahead.</summary>
        public static void Heading(in BallNote n)
        {
            NextBase.Reached = n.Reached;
            int to = (int)n.Strength;
            foreach (var r in runners)
            {
                if (r.Out) continue;
                if (r.Self != null) r.Self.To = Mathf.Max(r.Self.To, to);
                else if (n.Reached > 0) { r.To = Mathf.Min(4, r.From + to); r.Pace = AutoRunner.Speed; }
            }
        }

        private static bool Forced(int at)
        {
            for (int b = at - 1; b >= 1; b--) if (!runners.Exists(r => (int)r.At == b)) return false;
            return true;
        }

        public static void Called(Transform park, in CallNote c)
        {
            if (View.Now.Practice && View.Now.Computer == 0) return;
            int bases = c.Call == Call.Single ? 1 : c.Call == Call.Double ? 2 : c.Call == Call.Triple ? 3 : c.Call == Call.HomeRun ? 4 : 0;
            if (c.Call == Call.TagOut)
            {
                foreach (var r in runners) if (r.Self != null) { r.Out = true; r.OutAt = Time.time; }
                return;
            }
            if (c.Call == Call.Walk)
            {
                foreach (var r in runners) { r.At = Mathf.Round(r.At); r.To = (int)r.At; }
                foreach (var r in runners) if (Forced(r.To)) r.To++;
                Add(park, 0f, 1);
            }
            else if (bases > 0)
                foreach (var r in runners) { r.To = Mathf.Min(4, r.From + bases); if (r.Self != null) r.Self.To = Mathf.Max(r.Self.To, r.To); }
            else if (c.Call == Call.FlyOut || c.Call == Call.GroundOut || c.Call == Call.Foul)
                foreach (var r in runners)
                {
                    r.To = r.From;
                    if (r.From != 0) continue;
                    r.Out = true;
                    r.OutAt = Time.time;
                }
            float time = c.Call == Call.HomeRun ? 4.6f : 1.9f;
            foreach (var r in runners) r.Pace = Mathf.Max(7f, Mathf.Abs(r.To - r.At) * Park.BasePath / time);
        }

        public static void Tick(Transform park)
        {
            if (View.Now.Stage == Stage.Ready || View.Now.Stage == Stage.GameOver || View.Now.Stage == Stage.Menu) Settle(park);
            for (int i = runners.Count - 1; i >= 0; i--)
            {
                var r = runners[i];
                bool gone = r.Out && Time.time - r.OutAt > 0.5f || r.At >= 4f;
                if (gone) { Object.Destroy(r.Man); runners.RemoveAt(i); continue; }
                float before = r.At;
                if (r.Self != null)
                {
                    r.Self.Tick(Time.deltaTime);
                    if (r.Out) r.To = Mathf.CeilToInt(r.At);
                    r.At = r.Self.Gone / Park.BasePath;
                }
                else r.At = Mathf.MoveTowards(r.At, r.To, r.Pace / Park.BasePath * Time.deltaTime);
                Place(r, r.At - before);
                bool away = !Film.Rolling;   // not in the film
                if (r.Man.activeSelf != away) r.Man.SetActive(away);
            }
        }

        private static void Place(Runner r, float moved)
        {
            int leg = Mathf.Clamp((int)r.At, 0, 3);
            Vector3 a = bases[leg], b = bases[leg + 1];
            // Off the line a little, so the batter isn't run through, with a hop to every stride.
            float hop = moved != 0f ? Mathf.Abs(Mathf.Sin(r.At * 20f)) * 0.28f : 0f;
            r.Man.transform.localPosition = Vector3.Lerp(a, b, r.At - leg) + new Vector3(0f, hop, 0f) + (a - Park.Mound).normalized * 0.5f;
            var look = moved < 0f ? a - b : moved > 0f ? b - a : Park.Home - r.Man.transform.localPosition + Vector3.forward * 0.01f;
            look.y = 0f;
            if (look.sqrMagnitude > 0.01f) r.Man.transform.localRotation = Quaternion.LookRotation(look) * Quaternion.Euler(moved != 0f ? 12f : 0f, 0f, 0f);
            if (r.Out) r.Man.transform.localScale = Vector3.one * (0.8f * Mathf.Clamp01(1f - (Time.time - r.OutAt) / 0.5f));
        }

        /// <summary>As the book has it.</summary>
        private static void Settle(Transform park)
        {
            int want = View.Now.Practice ? 0 : View.Now.Bases, have = 0;
            bool moving = false;
            foreach (var r in runners) { if (r.At != r.To || r.To < 1 || r.To > 3 || r.Out) moving = true; else have |= 1 << r.To - 1; }
            if (!moving && have == want && blue == View.Now.BlueBats) { foreach (var r in runners) r.From = r.To; return; }
            Send();
            blue = View.Now.BlueBats;
            for (int b = 1; b <= 3; b++) if ((want >> b - 1 & 1) != 0) Add(park, b, b);
        }

        private static void Add(Transform park, float at, int to)
        {
            int side = View.Now.BlueBats ? 1 : 0;
            if (model[side] == null)
            {
                model[side] = ParkModel.Snowman(park, owned, side == 1, false);
                model[side].SetActive(false);
            }
            var man = Object.Instantiate(model[side], park, false);
            man.SetActive(true);
            var r = new Runner { Man = man, At = at, From = (int)at, To = to };
            r.Man.transform.localScale = Vector3.one * 0.8f;
            Place(r, 0f);
            runners.Add(r);
        }

        private static void Send()
        {
            foreach (var r in runners) if (r.Man != null) Object.Destroy(r.Man);
            runners.Clear();
        }

        public static void Clear()
        {
            Send();
            for (int i = 0; i < 2; i++) { if (model[i] != null) Object.Destroy(model[i]); model[i] = null; }
            foreach (var o in owned) if (o != null) Object.Destroy(o);
            owned.Clear();
        }
    }
}
