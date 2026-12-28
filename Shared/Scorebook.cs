using System.Collections.Generic;
using UnityEngine;

namespace Slapball
{
    public enum Call : byte { None, Ball, Strike, Foul, Walk, Strikeout, Short, FlyOut, GroundOut, TagOut, Single, Double, Triple, HomeRun }

    /// <summary>Balls, strikes, outs, runners and innings. Red bats first, unless BlueFirst.</summary>
    public sealed class Scorebook
    {
        public int Innings = 3, Inning = 1;
        public bool Bottom;             // the second side at bat
        public bool BlueFirst;
        public bool BlueBats => Bottom != BlueFirst;
        public int Balls, Strikes, Outs, Red, Blue;
        public bool OnFirst, OnSecond, OnThird;
        public int Mercy = 5;           // this far ahead after a full inning is the end of it; 0 plays on
        public bool ExtraInnings;       // otherwise level at the end is a tie
        public bool Over, ByMercy;
        public readonly List<int> Line = new List<int> { 0 };   // runs in each half
        public bool Practice;           // nobody's ever out
        public bool SideChanged;        // the last call ended the half
        public bool BatterDone;         // the last call ended the turn at bat
        public int RunsIn;              // runs on the last call

        /// <summary>Something's happened in it that'd be a shame to lose.</summary>
        public bool Begun => Inning > 1 || Bottom || Balls + Strikes + Outs + Red + Blue + Bases > 0;

        public int Bases => (OnFirst ? 1 : 0) | (OnSecond ? 2 : 0) | (OnThird ? 4 : 0);

        /// <summary>Writes it down. What comes back is what it amounted to: a third strike is a strikeout.
        /// Tagged out past first, everyone ahead still gets the bases the batter had reached.</summary>
        public Call Record(Call c, int reached = 0)
        {
            SideChanged = BatterDone = false;
            RunsIn = 0;
            if (Over) return Call.None;
            switch (c)
            {
                case Call.Ball:
                    if (++Balls < 4) return c;
                    c = Call.Walk;
                    Walk();
                    break;
                case Call.Strike:
                    if (++Strikes < 3) return c;
                    c = Call.Strikeout;
                    Outs++;
                    break;
                case Call.Foul:
                    if (Strikes < 2) Strikes++;
                    return c;
                case Call.FlyOut:
                case Call.GroundOut: Outs++; break;
                case Call.TagOut: Outs++; Advance(reached, 0); break;
                case Call.Single: Advance(1); break;
                case Call.Double: Advance(2); break;
                case Call.Triple: Advance(3); break;
                case Call.HomeRun: Advance(4); break;
                default: return c;
            }
            BatterDone = true;
            Balls = Strikes = 0;
            if (Practice) { Outs = 0; OnFirst = OnSecond = OnThird = false; return c; }
            // The home side needs no more than the lead in its last turn.
            if (Bottom && Inning >= Innings && LastAhead) { Over = true; return c; }
            if (Outs >= 3) EndHalf();
            return c;
        }

        private void Score(int runs)
        {
            RunsIn += runs;
            Line[Line.Count - 1] += runs;
            if (BlueBats) Blue += runs; else Red += runs;
        }

        /// <summary>The side that bats last is in front.</summary>
        private bool LastAhead => BlueFirst ? Red > Blue : Blue > Red;

        private void Walk()
        {
            if (OnFirst && OnSecond && OnThird) Score(1);
            else if (OnFirst && OnSecond) OnThird = true;
            else if (OnFirst) OnSecond = true;
            OnFirst = true;
        }

        private void Advance(int bases, int batter = 1)
        {
            int runners = (Bases << 1 | batter) << bases;   // bit 0 was the batter at home
            for (int i = 4; i < 9; i++) if ((runners >> i & 1) != 0) Score(1);
            OnFirst = (runners & 2) != 0;
            OnSecond = (runners & 4) != 0;
            OnThird = (runners & 8) != 0;
        }

        private void EndHalf()
        {
            Outs = 0;
            OnFirst = OnSecond = OnThird = false;
            SideChanged = true;
            if (!Bottom)
            {
                Bottom = true;
                if (Inning >= Innings && LastAhead) Over = true;
                else Line.Add(0);
                return;
            }
            if (Inning >= Innings) { if (Red != Blue || !ExtraInnings) { Over = true; return; } }
            else if (Mercy > 0 && Mathf.Abs(Red - Blue) >= Mercy) { Over = ByMercy = true; return; }
            Line.Add(0);
            Bottom = false;
            Inning++;
        }
    }
}
