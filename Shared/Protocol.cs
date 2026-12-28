using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Slapball
{
    public enum Stage : byte { Off, Waiting, Ready, Pitch, InPlay, Result, GameOver, Menu }
    public enum Role : byte { Bench, Batter, Pitcher, Fielder, Runner }
    public enum BallEvent : byte { Gone, Held, Windup, Pitched, Hit, Caught, Dropped, Thrown, Run }

    /// <summary>Everything a client needs to draw the game: sent twice a second and whenever it changes.</summary>
    public struct Snapshot
    {
        public Stage Stage;
        public float Ground;            // the world's height of the park's ground
        public byte Inning, Innings, Balls, Strikes, Outs, Bases, Red, Blue;
        public bool BlueBats, BlueFirst, Practice;     // practice: the challenges too, with no score kept
        public GameKind Kind;
        public byte Hitting;
        public ulong Chooser;           // whose menu it is; nobody's is anybody's
        public Entry[] Entries;         // everyone's go at a challenge
        public ulong Batter, Pitcher;
        public byte Computer;           // whose side the computer's playing: 0 nobody's, 1 Red's, 2 Blue's
        public ushort Level;            // and how good it is, as a rating
        public byte Tired;              // the pitcher's arm, 0 to 100
        public byte[] Line;             // runs in each half
        public Dictionary<ulong, Role> Roles;
        public Dictionary<ulong, byte> Bats;    // everyone's choice of bat
    }

    public struct BallNote
    {
        public BallEvent What;
        public ulong By;
        public Vector3 At, Velocity, Break;
        public float Strength;          // how well it was hit, 0 to 1; or which snowman; or for Run, the base they're making for
        public byte Reached;            // for Run: and the last they've touched; with a hit: 1 off the sweet spot
        public float Skill;             // with a hit: the snowmen's
        public string Words;
        public BatPlan Bat;             // with a pitch to the computer: its swing
        public Relay Relay;             // with a throw
    }

    public struct CallNote
    {
        public Call Call;
        public byte Runs;
        public float Metres;
        public bool SideChanged;
        public string Name, Words;
    }

    /// <summary>What a player asks for on the menu, or with its key.</summary>
    public enum Ask : byte { Play, Menu, Skip }

    /// <summary>The messages. Both mods build this file; change the number in the names when the layout changes,
    /// or anything both sides work out for themselves (the flight, the snowmen): an old client would show it wrong.</summary>
    public static class Protocol
    {
        public const string Down = "Slapball/8", Hello = "Slapball/hello/8", Hands = "Slapball/hands/8", Menu = "Slapball/menu/8";
        public const ulong Nobody = ulong.MaxValue;
        public enum Kind : byte { State, Ball, Call }

        public static FastBufferWriter Write(in Snapshot s)
        {
            var w = new FastBufferWriter(512, Allocator.Temp, 8192);
            w.WriteValueSafe((byte)Kind.State);
            w.WriteValueSafe((byte)s.Stage);
            w.WriteValueSafe(s.Ground);
            w.WriteValueSafe(s.Inning); w.WriteValueSafe(s.Innings);
            w.WriteValueSafe(s.Balls); w.WriteValueSafe(s.Strikes); w.WriteValueSafe(s.Outs); w.WriteValueSafe(s.Bases);
            w.WriteValueSafe(s.Red); w.WriteValueSafe(s.Blue);
            w.WriteValueSafe(s.BlueBats); w.WriteValueSafe(s.BlueFirst); w.WriteValueSafe(s.Practice);
            w.WriteValueSafe((byte)s.Kind); w.WriteValueSafe(s.Hitting); w.WriteValueSafe(s.Chooser);
            w.WriteValueSafe((byte)s.Entries.Length);
            foreach (var e in s.Entries) { w.WriteValueSafe(e.Id); w.WriteValueSafe(e.Score); w.WriteValueSafe(e.Used); w.WriteValueSafe(e.Longest); }
            w.WriteValueSafe(s.Batter); w.WriteValueSafe(s.Pitcher);
            w.WriteValueSafe(s.Computer); w.WriteValueSafe(s.Level); w.WriteValueSafe(s.Tired);
            w.WriteValueSafe((byte)s.Line.Length);
            foreach (byte runs in s.Line) w.WriteValueSafe(runs);
            w.WriteValueSafe((byte)s.Roles.Count);
            foreach (var r in s.Roles) { w.WriteValueSafe(r.Key); w.WriteValueSafe((byte)((byte)r.Value | (s.Bats.TryGetValue(r.Key, out byte size) ? size : BatSize.Regular) << 4)); }
            return w;
        }

        public static Snapshot ReadState(ref FastBufferReader r)
        {
            var s = new Snapshot { Roles = new Dictionary<ulong, Role>(), Bats = new Dictionary<ulong, byte>() };
            r.ReadValueSafe(out byte stage); s.Stage = (Stage)stage;
            r.ReadValueSafe(out s.Ground);
            r.ReadValueSafe(out s.Inning); r.ReadValueSafe(out s.Innings);
            r.ReadValueSafe(out s.Balls); r.ReadValueSafe(out s.Strikes); r.ReadValueSafe(out s.Outs); r.ReadValueSafe(out s.Bases);
            r.ReadValueSafe(out s.Red); r.ReadValueSafe(out s.Blue);
            r.ReadValueSafe(out s.BlueBats); r.ReadValueSafe(out s.BlueFirst); r.ReadValueSafe(out s.Practice);
            r.ReadValueSafe(out byte kind); s.Kind = (GameKind)kind; r.ReadValueSafe(out s.Hitting);
            r.ReadValueSafe(out s.Chooser); r.ReadValueSafe(out byte goes);
            s.Entries = new Entry[goes];
            for (int i = 0; i < goes; i++) { var e = new Entry(); r.ReadValueSafe(out e.Id); r.ReadValueSafe(out e.Score); r.ReadValueSafe(out e.Used); r.ReadValueSafe(out e.Longest); s.Entries[i] = e; }
            r.ReadValueSafe(out s.Batter); r.ReadValueSafe(out s.Pitcher);
            r.ReadValueSafe(out s.Computer); r.ReadValueSafe(out s.Level); r.ReadValueSafe(out s.Tired);
            r.ReadValueSafe(out byte halves);
            s.Line = new byte[halves];
            for (int i = 0; i < halves; i++) r.ReadValueSafe(out s.Line[i]);
            r.ReadValueSafe(out byte n);
            for (int i = 0; i < n; i++)
            {
                r.ReadValueSafe(out ulong id); r.ReadValueSafe(out byte role);
                s.Roles[id] = (Role)(role & 15);
                s.Bats[id] = (byte)(role >> 4);
            }
            return s;
        }

        public static FastBufferWriter Write(in BallNote b)
        {
            var w = new FastBufferWriter(256, Allocator.Temp, 1024);
            w.WriteValueSafe((byte)Kind.Ball);
            w.WriteValueSafe((byte)b.What); w.WriteValueSafe(b.By);
            w.WriteValueSafe(b.At); w.WriteValueSafe(b.Velocity); w.WriteValueSafe(b.Break);
            w.WriteValueSafe(b.Strength); w.WriteValueSafe(b.Words ?? "");
            w.WriteValueSafe(b.Bat.At); w.WriteValueSafe(b.Bat.High); w.WriteValueSafe(b.Bat.Spin); w.WriteValueSafe(b.Bat.Lean);
            w.WriteValueSafe(b.Reached); w.WriteValueSafe(b.Skill);
            if (b.What != BallEvent.Thrown) return w;
            var t = b.Relay;
            w.WriteValueSafe((sbyte)t.Thrower); w.WriteValueSafe((sbyte)t.Receiver); w.WriteValueSafe((byte)t.Base);
            w.WriteValueSafe(t.From); w.WriteValueSafe(t.To); w.WriteValueSafe(t.Hold); w.WriteValueSafe(t.Fly);
            return w;
        }

        public static BallNote ReadBall(ref FastBufferReader r)
        {
            var b = new BallNote();
            r.ReadValueSafe(out byte what); b.What = (BallEvent)what;
            r.ReadValueSafe(out b.By);
            r.ReadValueSafe(out b.At); r.ReadValueSafe(out b.Velocity); r.ReadValueSafe(out b.Break);
            r.ReadValueSafe(out b.Strength); r.ReadValueSafe(out b.Words);
            r.ReadValueSafe(out b.Bat.At); r.ReadValueSafe(out b.Bat.High); r.ReadValueSafe(out b.Bat.Spin); r.ReadValueSafe(out b.Bat.Lean);
            r.ReadValueSafe(out b.Reached); r.ReadValueSafe(out b.Skill);
            if (b.What != BallEvent.Thrown) return b;
            r.ReadValueSafe(out sbyte thrower); r.ReadValueSafe(out sbyte receiver); r.ReadValueSafe(out byte to);
            b.Relay.Thrower = thrower; b.Relay.Receiver = receiver; b.Relay.Base = to;
            r.ReadValueSafe(out b.Relay.From); r.ReadValueSafe(out b.Relay.To); r.ReadValueSafe(out b.Relay.Hold); r.ReadValueSafe(out b.Relay.Fly);
            return b;
        }

        public static FastBufferWriter Write(in CallNote c)
        {
            var w = new FastBufferWriter(256, Allocator.Temp, 1024);
            w.WriteValueSafe((byte)Kind.Call);
            w.WriteValueSafe((byte)c.Call); w.WriteValueSafe(c.Runs); w.WriteValueSafe(c.Metres);
            w.WriteValueSafe(c.SideChanged); w.WriteValueSafe(c.Name ?? ""); w.WriteValueSafe(c.Words ?? "");
            return w;
        }

        public static CallNote ReadCall(ref FastBufferReader r)
        {
            var c = new CallNote();
            r.ReadValueSafe(out byte call); c.Call = (Call)call;
            r.ReadValueSafe(out c.Runs); r.ReadValueSafe(out c.Metres);
            r.ReadValueSafe(out c.SideChanged); r.ReadValueSafe(out c.Name); r.ReadValueSafe(out c.Words);
            return c;
        }
    }
}
