using System.Collections.Generic;
using System.Linq;
using Unity.Netcode;
using UnityEngine;

namespace Slapball.Server
{
    /// <summary>
    /// The game: who bats, who pitches, the ball, and what each play was worth. It lives in the rink's warmup with the
    /// clock stopped, because that's the one phase where the game doesn't move people about itself.
    /// </summary>
    internal static class Match
    {
        private const float StandOff = 2.07f;      // m from the middle of the plate to the batter: a regular bat's sweet spot comes through down the middle
        private const float Settle = 0.8f;         // s before a pitch can be thrown
        private const float WindupTime = 0.9f;     // s of the snowman on the mound drawing back before it throws

        public static Stage Stage { get; private set; }
        public static bool On => Stage != Stage.Off;
        public static Scorebook Book { get; private set; } = new Scorebook();
        public static Skater Batter { get; private set; }
        public static Skater Pitcher { get; private set; }
        public static IReadOnlyList<Skater> Skaters => skaters;

        private static readonly List<Skater> skaters = new List<Skater>();
        private static readonly Windup windup = new Windup();
        private static Flight ball;
        private static Vector3 ballWas;
        private static double ballBegan;
        private static float stageAt, resultLasts, nextSweep;
        private static bool film, swung, crossed, inZone, fair, pausedClock, stopped;
        private static readonly Turns redBats = new Turns(), blueBats = new Turns(), redArms = new Turns(), blueArms = new Turns(), hitters = new Turns();
        private static readonly List<ulong> claims = new List<ulong>();   // who's asked for the mound: one a side, the latest last

        private static readonly Defence field = new Defence();
        private static Infield infield = new Infield(field);
        private static Running running = new Running();
        private static AutoRunner auto;             // who runs when it isn't a player: the Drifts, and batting practice
        private static int told;                    // where the runner was heading when the players last heard

        public static Setup Setup { get; private set; }
        private static readonly List<Entry> entries = new List<Entry>();
        public static IReadOnlyList<Entry> Entries => entries;
        private static int up = -1;                 // whose go at the challenge it is
        private static float menuSince;
        private static readonly HashSet<ulong> swaps = new HashSet<ulong>();

        /// <summary>Computer: a game, and the empty side is the Drifts. Versus: players on both. The rest are as chosen, and keep no score.</summary>
        private enum Mode { None, Hitting, Pitching, Derby, Strikeouts, Computer, Versus }
        private static Mode mode;
        private static PlayerTeam computerTeam;
        private static BatPlan plan;                                  // the computer's swing at this pitch
        private static float lastSpeed, machineAt;
        private static double squareAt, crossedAt;         // when the bat came through and the ball went by
        private static float ballHigh, batHigh;
        private static bool windingUp, dropped, rated;
        private static readonly Dictionary<ulong, int> thrown = new Dictionary<ulong, int>();

        private static readonly System.Func<float> dice = () => Random.value;
        private static bool Scored => mode == Mode.Computer || mode == Mode.Versus;
        private static bool ComputerBats => mode == Mode.Computer && Batting == computerTeam || mode == Mode.Strikeouts || mode == Mode.Pitching && Batter == null;
        public static byte ComputerSide => (byte)(mode == Mode.Computer ? (computerTeam == PlayerTeam.Red ? 1 : 2) : !ComputerBats ? 0 : Batting == PlayerTeam.Red ? 1 : 2);
        /// <summary>A home run's being shown again, and nobody has to run it out.</summary>
        public static bool Film => film && Stage == Stage.Result;
        public static int ComputerRating { get; private set; }
        private static float Level => ComputerRating / 1000f;
        private static ulong Arm => Pitcher != null ? Pitcher.Id : Protocol.Nobody;
        public static float Tired => !Scored || !thrown.TryGetValue(Arm, out int n) ? 0f : Pitching.Tired(n);

        private static bool IsServer => NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer;
        private static PlayerTeam Batting => Book.BlueBats ? PlayerTeam.Blue : PlayerTeam.Red;

        // ------------------------------------------------------------------ on and off

        public static void Start(Setup? chosen = null)
        {
            if (!IsServer) return;
            stopped = false;
            if (On) { if (chosen.HasValue) Begin(chosen.Value); else OpenMenu(); return; }
            var game = Managers.Game;
            if (game == null) return;
            if (game.Phase != GamePhase.Warmup) game.Server_SetGameState(GamePhase.Warmup, 60);
            if (!Field.Build()) return;
            Setup = Usual;
            if (chosen.HasValue) Begin(chosen.Value); else OpenMenu();
            Say("Welcome to Frostline Park! Swing your stick to bat. On the mound, choose a pitch with the scroll wheel, then hold left click, swing the ball and let go." + (Hosted.Led ? "" : " M brings back the menu."));
        }

        private static Setup Usual => new Setup { Innings = (byte)Mathf.Clamp(Rules.Now.Innings, 1, 9), Hitting = (byte)Mathf.Clamp(Rules.Now.Hitting, 0, 2) };
        /// <summary>As it is now, or as the menu would start.</summary>
        public static byte HowHard => On ? Setup.Hitting : Usual.Hitting;
        private static Hitting Hard => Hitting.Of(Setup.Hitting);

        public static void Begin(Setup chosen)
        {
            chosen.Innings = (byte)Mathf.Clamp(chosen.Innings, 1, 9);
            Setup = chosen;
            NewGame();
        }

        /// <summary>Everyone waits by the dugouts while somebody picks what to play.</summary>
        public static void OpenMenu()
        {
            NewGame();
            menuSince = Time.time;
            Enter(Stage.Menu);
            Net.SendBall(new BallNote { What = BallEvent.Gone, By = Protocol.Nobody });
        }

        /// <summary>The menu's for whoever's been here longest, or for anyone once they've had a while.</summary>
        public static ulong Chooser
        {
            get
            {
                if (Hosted.Led) return Protocol.Nobody - 1;     // there's another menu for that
                if (Stage == Stage.Menu && Time.time - menuSince > 45f) return Protocol.Nobody;
                ulong first = Protocol.Nobody;
                foreach (var s in skaters) if (s.Id < first && Net.Hears(s.Id)) first = s.Id;
                return first;
            }
        }

        public static void Asked(ulong id, Ask what, Setup setup)
        {
            var who = skaters.Find(s => s.Id == id);
            if (!On || who == null) return;
            ulong chooser = Chooser;
            bool may = chooser == Protocol.Nobody || chooser == id || who.Player.IsServerAdmin;
            switch (what)
            {
                case Ask.Play: if (may && Stage == Stage.Menu) Begin(setup); break;
                case Ask.Menu: if (may && Stage != Stage.Menu) OpenMenu(); break;
                case Ask.Skip:
                    if (Film && (id == struckBy || !skaters.Exists(s => s.Id == struckBy)) && Time.time - stageAt > Slapball.Film.Skippable) resultLasts = 0f;
                    break;
            }
        }

        private static void NewGame()
        {
            Book = new Scorebook { Innings = Mathf.Max(1, (int)Setup.Innings), BlueFirst = Setup.BlueFirst, Mercy = Rules.Now.Mercy, ExtraInnings = Rules.Now.ExtraInnings, Practice = Setup.Kind != GameKind.Game };
            mode = Mode.None;
            rated = true;
            thrown.Clear();
            lastSpeed = 0f;
            foreach (var turns in new[] { redBats, blueBats, redArms, blueArms, hitters }) turns.Clear();
            ball = null;
            film = false;
            entries.Clear();
            up = -1;
            Batter = Pitcher = null;
            foreach (var s in skaters) s.Placed = false;
            ShowScore();
            Enter(Stage.Waiting);
        }

        /// <summary>The admin turned it off: it stays off until it's asked for.</summary>
        public static void TurnOff()
        {
            stopped = true;
            Stop("That's the ball game. Back to the rink.");
        }

        public static void Stop(string why)
        {
            if (!On) return;
            Stage = Stage.Off;
            ball = null;
            Batter = Pitcher = null;
            foreach (var s in skaters) s.Release();
            Skater.ByMovement.Clear();
            Field.Remove();
            var game = Managers.Game;
            if (IsServer && game != null)
            {
                if (pausedClock && !game.IsTicking) game.Server_StartTicking();
                if (game.Phase == GamePhase.Warmup)
                {
                    game.Server_SetGameState(blueScore: 0, redScore: 0);
                    // Everyone's out in the outfield, which is the far side of the boards.
                    foreach (var s in skaters)
                    {
                        var p = s.Player;
                        if (p == null || !p.IsCharacterSpawned || p.PlayerPosition == null) continue;
                        p.Server_SpawnCharacter(p.PlayerPosition.transform.position, p.PlayerPosition.transform.rotation, p.Role);
                    }
                }
                if (why != null) Say(why);
            }
            skaters.Clear();
            pausedClock = false;
            Net.SendState();
        }

        // ------------------------------------------------------------------ every frame

        public static void Tick()
        {
            if (!IsServer) { Stop(null); return; }
            var game = Managers.Game;
            if (!On)
            {
                if (Rules.Now.AutoStart && !stopped && ApplicationManager.IsDedicatedGameServer && game != null && game.Phase == GamePhase.Warmup) Start();
                return;
            }
            if (game == null || game.Phase != GamePhase.Warmup) { Stop("Play ball another time: a hockey game is starting."); return; }
            if (game.IsTicking) { game.Server_StopTicking(); pausedClock = true; }
            if (Time.time >= nextSweep)
            {
                nextSweep = Time.time + 1f;
                foreach (var puck in PuckRegistry.GetPucks().ToList()) EventManager.Trigger(new PuckDespawnRequested(puck));
            }
            Gather();
            Equip();

            float since = Time.time - stageAt;
            switch (Stage)
            {
                case Stage.Waiting:
                    if (skaters.Count > 0) NextPitch();
                    break;
                case Stage.Menu:
                    if (skaters.Count == 0) { menuSince = Time.time; break; }
                    if (Hosted.Led) { Begin(Setup); break; }         // they'd all gone, and now somebody's here
                    ApplySwaps();
                    int blues = 0, reds = 0;
                    foreach (var s in skaters)
                    {
                        bool isBlue = s.Player.Team == PlayerTeam.Blue;
                        int seat = isBlue ? blues++ : reds++;
                        if (!s.Placed) Put(s, Role.Bench, Park.Dugout(isBlue, seat), Quaternion.LookRotation(isBlue ? Vector3.left : Vector3.right));
                    }
                    // Nobody here can see the menu: just play.
                    if (Time.time - menuSince > 8f && !skaters.Exists(s => Net.Hears(s.Id))) Begin(Usual);
                    // With others waiting on it, whoever's choosing doesn't have all day.
                    else if (Rules.Now.MenuClock > 0f && skaters.Count > 1 && Time.time - menuSince > Rules.Now.MenuClock) Begin(Usual);
                    break;
                case Stage.Ready:
                    if (skaters.Count == 0) { OpenMenu(); break; }
                    ApplySwaps();
                    if (!LineupStands()) { NextPitch(); break; }
                    // Somebody has to be up there for the machine to throw to.
                    if (Pitcher != null ? !Scored || since < Rules.Now.PitchClock : Batter == null) break;
                    if (!windingUp && (Pitcher != null || since > machineAt))
                    {
                        windingUp = true;
                        machineAt = since + WindupTime;
                        if (Pitcher == null) Net.SendBall(new BallNote { What = BallEvent.Windup, By = Protocol.Nobody });
                    }
                    else if (windingUp && since > machineAt) MachinePitch();
                    break;
                case Stage.Result:
                    if (since < resultLasts) break;
                    if (Book.Over || ChallengeOver) GameOver(); else NextPitch();
                    break;
                case Stage.GameOver:
                    if (since > (Hosted.Led ? Hosted.Patience : 10f)) { if (Hosted.Led) Begin(Setup); else OpenMenu(); }
                    break;
            }
        }

        internal static void Enter(Stage stage)
        {
            Stage = stage;
            stageAt = Time.time;
            Net.SendState();
        }

        // ------------------------------------------------------------------ who's where

        private static void Gather()
        {
            for (int i = skaters.Count - 1; i >= 0; i--)
            {
                var p = skaters[i].Player;
                if (p != null && p.IsSpawned && PlayerUtils.IsPlayingTeam(p.Team) && p.IsCharacterSpawned) continue;
                if (skaters[i] == Batter) Batter = null;
                if (skaters[i] == Pitcher) Pitcher = null;
                skaters[i].Release();
                skaters.RemoveAt(i);
            }
            bool someoneNew = false;
            foreach (var p in PlayerRegistry.GetPlayers())
            {
                if (!PlayerUtils.IsPlayingTeam(p.Team) || !p.IsCharacterSpawned || skaters.Exists(s => s.Player == p)) continue;
                skaters.Add(new Skater(p));
                someoneNew = true;
            }
            foreach (var s in skaters) s.Refresh();
            // Late arrivals go straight to a spot, but nobody's job changes with the ball in the air.
            if (someoneNew && (Stage == Stage.Pitch || Stage == Stage.InPlay || Stage == Stage.Result)) Assign(false);
        }

        /// <summary>There's a count on the batter, so the two of them see it out: changes wait for the next one.</summary>
        private static bool MidBat => Scored && Book.Balls + Book.Strikes > 0;

        /// <summary>What there are the players for. With only one side here, the computer's the other.</summary>
        private static Mode Wanted(out PlayerTeam empty)
        {
            bool red = skaters.Exists(s => s.Player.Team == PlayerTeam.Red), blue = skaters.Exists(s => s.Player.Team == PlayerTeam.Blue);
            empty = red ? PlayerTeam.Blue : PlayerTeam.Red;
            switch (Setup.Kind)
            {
                case GameKind.Hitting: return Mode.Hitting;
                case GameKind.Pitching: return Mode.Pitching;
                case GameKind.Derby: return Mode.Derby;
                case GameKind.Strikeouts: return Mode.Strikeouts;
                default:
                    if (red && blue && mode == Mode.Computer && MidBat) { empty = computerTeam; return Mode.Computer; }
                    return red && blue ? Mode.Versus : Rules.Now.Computer ? Mode.Computer : Mode.Hitting;
            }
        }

        private static bool ModeStands => Wanted(out var empty) == mode && (mode != Mode.Computer || empty == computerTeam);

        private static float TeamRating(PlayerTeam team)
        {
            var side = skaters.Where(s => s.Player.Team == team).ToList();
            return side.Count == 0 ? 0f : (float)side.Average(s => Ratings.Of(s.Player));
        }

        private static void ChooseMode()
        {
            var was = mode;
            var next = Wanted(out var empty);
            // The other side's gone home: the Drifts finish it for them, though it no longer counts.
            bool takeOver = was == Mode.Versus && next == Mode.Computer;
            // And the other way about: somebody's turned up for the Drifts' side, and plays on from the score as it is.
            bool relieved = was == Mode.Computer && next == Mode.Versus && Book.Begun;
            var theirs = computerTeam;
            if (!takeOver && !relieved) NewGame();
            if (relieved) rated = false;
            mode = next;
            computerTeam = empty;
            Book.Practice = !Scored;
            if (mode == Mode.Computer || mode == Mode.Pitching)
            {
                rated = !takeOver;
                float players = mode == Mode.Pitching ? Mathf.Max(TeamRating(PlayerTeam.Red), TeamRating(PlayerTeam.Blue)) : TeamRating(empty == PlayerTeam.Red ? PlayerTeam.Blue : PlayerTeam.Red);
                ComputerRating = Rules.Now.ComputerLevel > 0 ? Rules.Now.ComputerLevel : Mathf.RoundToInt(Mathf.Clamp(players + Random.Range(-40f, 60f), 20f, 1300f));
            }
            string them = $"the {Computer.Team}, rated {ComputerRating} ({Rating.Title(ComputerRating)})";
            Say(mode == Mode.Hitting ? "Batting practice: as many as you like, and nobody's ever out. M for the menu."
                : mode == Mode.Pitching ? "Pitching practice: as many as you like. M for the menu."
                : mode == Mode.Derby ? $"Home Run Derby! Any swing that isn't a home run is an out, and you get {Challenge.Goes}."
                : mode == Mode.Strikeouts ? $"Strikeout Challenge! {Challenge.Goes} batters, each better than the last. How many can you strike out?"
                : takeOver ? $"The other side's left, so {them}, take over from here."
                : relieved ? $"{theirs} has somebody to play for them now, and takes over from the {Computer.Team}. The score stands."
                : $"Play ball! {Book.Innings} inning{(Book.Innings == 1 ? "" : "s")}, {(mode == Mode.Computer && Batting == computerTeam ? $"the {Computer.Team} bat" : Batting + " bats")} first." + (mode == Mode.Computer ? $" You're up against {them}." : ""));
        }

        private static bool LineupStands()
        {
            if (!ModeStands) return false;
            if (Batter != null && Batter.Hand != Batter.Player.Handedness) return false;
            foreach (var s in skaters) if (!s.Placed) return false;
            Cast(out var batter, out var pitcher);
            return batter == Batter && pitcher == Pitcher;
        }

        private static void Cast(out Skater batter, out Skater pitcher)
        {
            batter = pitcher = null;
            if (skaters.Count == 0) return;
            var inOrder = skaters.OrderBy(s => s.Id).ToList();
            if (Book.Practice)
            {
                var chosen = Claimant(inOrder);
                if (Setup.Challenge)
                {
                    var going = up >= 0 && up < entries.Count ? skaters.Find(s => s.Id == entries[up].Id) : null;
                    if (mode == Mode.Derby) batter = going; else pitcher = going;
                    return;
                }
                if (mode == Mode.Pitching) pitcher = chosen ?? inOrder[0];
                else pitcher = chosen;
                var rest = pitcher;
                hitters.Sync(inOrder.Where(s => s != rest).Select(s => s.Id));
                batter = First(hitters);
                return;
            }
            var red = inOrder.Where(s => s.Player.Team == PlayerTeam.Red).ToList();
            var blue = inOrder.Where(s => s.Player.Team == PlayerTeam.Blue).ToList();
            foreach (var turns in new[] { redBats, redArms }) turns.Sync(red.Select(s => s.Id));
            foreach (var turns in new[] { blueBats, blueArms }) turns.Sync(blue.Select(s => s.Id));
            // Somebody who's just joined the computer's side waits for it to finish with this batter.
            var fielding = Book.BlueBats ? PlayerTeam.Red : PlayerTeam.Blue;
            if (mode != Mode.Computer || Batting != computerTeam) batter = First(Book.BlueBats ? blueBats : redBats);
            if (mode == Mode.Computer && fielding == computerTeam) return;
            var fields = Book.BlueBats ? red : blue;
            pitcher = MidBat && Pitcher != null && fields.Contains(Pitcher) ? Pitcher : Claimant(fields) ?? First(Book.BlueBats ? redArms : blueArms);
        }

        private static Skater First(Turns turns) => turns.Line.Count == 0 ? null : skaters.Find(s => s.Id == turns.Line[0]);

        /// <summary>Whichever of them asked for the mound last.</summary>
        private static Skater Claimant(List<Skater> among)
        {
            for (int i = claims.Count - 1; i >= 0; i--)
            {
                var s = among.Find(x => x.Id == claims[i]);
                if (s != null) return s;
            }
            return null;
        }

        private static void Assign(bool recast)
        {
            if (recast)
            {
                Cast(out var batter, out var pitcher);
                Batter = batter;
                Pitcher = pitcher;
                // With no sides to it, whoever's batting is the side at bat.
                if (!Scored && (batter ?? pitcher) != null) Book.BlueFirst = (batter ?? pitcher).Player.Team == PlayerTeam.Blue == (batter != null);
            }
            int bench = 0, field = 0;
            foreach (var s in skaters)
            {
                if (s == Batter && s.Role == Role.Runner && !recast) continue;
                if (s == Batter)
                {
                    // Right-handed stands on the third base side, facing across the plate, with the pitcher to their left.
                    float side = s.Side;
                    Put(s, Role.Batter, Park.Home + new Vector3(-side * StandOff, 0f, 0f), Quaternion.LookRotation(Vector3.right * side));
                }
                else if (s == Pitcher) Put(s, Role.Pitcher, Park.Mound, Quaternion.LookRotation(Vector3.back));
                else if (!Book.Practice && s.Player.Team == Batting)
                {
                    bool blue = s.Player.Team == PlayerTeam.Blue;
                    Put(s, Role.Bench, Park.Dugout(blue, bench++), Quaternion.LookRotation(blue ? Vector3.left : Vector3.right));
                }
                else
                {
                    var spot = Park.Snowmen[(5 + field++ * 2) % Park.Catcher].At + new Vector3(0f, 0f, 3.5f);
                    if (s.Placed && s.Role == Role.Fielder) continue;   // where they've chosen to stand is their business
                    Put(s, Role.Fielder, spot, Quaternion.LookRotation(Park.Home - spot));
                }
            }
        }

        private static void Put(Skater s, Role role, Vector3 at, Quaternion facing)
        {
            if (s.Placed && s.Role == role && s.Hand == s.Player.Handedness && (s.Station - at).sqrMagnitude < 0.01f) return;
            s.Place(role, at, facing);
        }

        public static string TakeMound(Player player)
        {
            // It's a teammate's place this takes: the other side's pitcher is their own business.
            claims.RemoveAll(id => id == player.OwnerClientId || Book.Practice || skaters.Exists(s => s.Id == id && s.Player.Team == player.Team));
            claims.Add(player.OwnerClientId);
            if (!Book.Practice && player.Team == Batting) return "You'll pitch when your side's in the field.";
            return MidBat ? "You're pitching from the next batter." : "You're pitching from the next pitch.";
        }

        public static void LeaveMound(Player player)
        {
            claims.Remove(player.OwnerClientId);
        }

        // ------------------------------------------------------------------ pitching

        private static ulong gripper = Protocol.Nobody;
        private static Grip grip;

        private static readonly Dictionary<ulong, (int Sort, int Bat)> choices = new Dictionary<ulong, (int, int)>();
        
        /// <summary>Whoever's asked to change sides does, as soon as there's no pitch on its way.</summary>
        private static void ApplySwaps()
        {
            foreach (var s in skaters)
                if (swaps.Remove(s.Id)) s.Player.Server_SetHandedness(s.Player.Handedness == PlayerHandedness.Left ? PlayerHandedness.Right : PlayerHandedness.Left);
        }

        /// <summary>Asked for again before it's happened, it's called off.</summary>
        public static void Swap(ulong id) { if (On && !swaps.Remove(id)) swaps.Add(id); }

        /// <summary>The pitch and the bat a player wants. A bat's not changed with the pitch on its way.</summary>
        public static void Choose(ulong id, int sort, int bat, bool swap)
        {
            choices[id] = (Mathf.Clamp(sort, 0, Pitching.Sorts.Length - 1), Mathf.Clamp(bat, 0, BatSize.All.Length - 1));
            if (swap) Swap(id);
        }

        private static void Equip()
        {
            bool changed = false;
            foreach (var s in skaters)
            {
                if (!choices.TryGetValue(s.Id, out var c)) continue;
                s.Sort = c.Sort;
                if (s.Bat == c.Bat || Stage == Stage.Pitch) continue;
                s.Bat = c.Bat;
                changed = true;
            }
            if (changed) Net.SendState();
        }

        /// <summary>A player's pressed or let go of the throw button. Only the pitcher's counts.</summary>
        public static void Hold(ulong id, Grip now)
        {
            if (!On || Pitcher == null || Pitcher.Id != id) return;
            gripper = id;
            grip = now;
        }

        private static void NextPitch()
        {
            if (!ModeStands) ChooseMode();
            ball = null;
            film = false;
            ApplySwaps();
            Turn();
            field.Reset();
            Assign(true);
            windup.Reset();
            swung = crossed = inZone = fair = windingUp = dropped = false;
            machineAt = Random.Range(0.7f, 1.5f);
            Enter(Stage.Ready);
            Net.SendBall(new BallNote { What = Pitcher != null ? BallEvent.Held : BallEvent.Gone, By = Pitcher != null ? Pitcher.Id : Protocol.Nobody });
        }

        private static bool ChallengeOver => Setup.Challenge && entries.Count > 0 && Next() < 0;

        /// <summary>The first in the queue who's still here with goes left.</summary>
        private static int Next() => entries.FindIndex(e => e.Used < Challenge.Goes && skaters.Exists(s => s.Id == e.Id));

        private static void Turn()
        {
            if (!Setup.Challenge) return;
            foreach (var s in skaters.OrderBy(s => s.Id)) if (!entries.Exists(e => e.Id == s.Id)) entries.Add(new Entry { Id = s.Id });
            int next = Next();
            if (next != up && next >= 0 && skaters.Count > 1) Say($"{NameOf(entries[next].Id)} is up.");
            up = next;
            if (up >= 0 && mode == Mode.Strikeouts) ComputerRating = Challenge.Batter(entries[up].Used);
        }

        private static string NameOf(ulong id) { var s = skaters.Find(x => x.Id == id); return s != null ? s.Player.Username.ToString() : "Somebody"; }

        private static void MachinePitch()
        {
            if (mode == Mode.Derby) { Throw(Challenge.Lob(Rules.Now.MachineSpeed * Hard.Pace, up >= 0 ? entries[up].Score : 0, dice), Protocol.Nobody); return; }
            if (mode == Mode.Computer && Pitcher == null) { Throw(Computer.Pitch(Level + Hard.Arm, Tired, dice, Hard.Pace), Protocol.Nobody); return; }
            var from = Park.Mound + new Vector3(Random.Range(-0.3f, 0.3f), 1.5f, -0.6f);
            // Mostly strikes, round the edges, with the odd one off the plate.
            var target = new Vector3(Random.Range(-0.5f, 0.5f), Random.Range(0.5f, 1.4f), Park.HomeZ);
            var kind = Pitching.Sorts[Random.Range(0, Pitching.Sorts.Length)];
            Throw(Pitching.Aim(from, target, Rules.Now.MachineSpeed * Hard.Pace * kind.Speed * Random.Range(1f, 1.15f), kind.Break * (0.7f + Hard.Arm), kind.Name), Protocol.Nobody);
        }

        private static void Throw(in Pitch p, ulong by)
        {
            Begin(p.From, p.Velocity, p.Break);
            swung = crossed = inZone = fair = false;
            squareAt = crossedAt = -1;
            plan = ComputerBats ? Computer.Swing(p, Level, lastSpeed, dice) : BatPlan.None;
            lastSpeed = p.Speed;
            thrown[by] = (thrown.TryGetValue(by, out int n) ? n : 0) + 1;
            Enter(Stage.Pitch);
            Net.SendBall(new BallNote { What = BallEvent.Pitched, By = by, At = p.From, Velocity = p.Velocity, Break = p.Break, Words = $"{Units.Speed(p.Speed)} {p.Name}", Bat = plan });
        }

        private static void Begin(Vector3 from, Vector3 velocity, Vector3 spin)
        {
            ball = new Flight(from, velocity, spin);
            ballWas = from;
            ballBegan = Time.fixedTimeAsDouble;
        }

        // ------------------------------------------------------------------ every physics step

        public static void FixedTick()
        {
            if (!On || !IsServer) return;
            float dt = Time.fixedDeltaTime;
            foreach (var s in skaters) if (s.Ready) s.Advance();
            switch (Stage)
            {
                case Stage.Ready:
                    if (Pitcher == null || !Pitcher.Ready || Time.time - stageAt < Settle || Time.fixedTime < Pitcher.SettledAt) { windup.Reset(); break; }
                    // Practising alone there's nobody at the plate, and that's fine. In a game, wait for the batter.
                    if (Batter == null && mode == Mode.Versus) { windup.Reset(); break; }
                    Vector3 hand = Pitcher.EndVelocity(dt) - Pitcher.Body.Rigidbody.linearVelocity;
                    if (windup.Step(gripper == Pitcher.Id ? grip : Grip.Released, Pitcher.Now.End, hand, dt, out var fastestAt, out float peak))
                        Throw(Pitching.Throw(Pitcher.Now.End, fastestAt, peak, new Vector2(Random.Range(-1f, 1f), Random.Range(-1f, 1f)), Pitcher.Sort, Tired), Pitcher.Id);
                    break;
                case Stage.Pitch: PitchStep(dt); break;
                case Stage.InPlay: Run(dt); PlayStep(dt); break;
                            }
        }

        private static void PitchStep(float dt)
        {
            Vector3 start = ball.Position;
            double age = Time.fixedTimeAsDouble - ballBegan;
            while (ball.Age + Flight.Step <= age)
            {
                ballWas = ball.Position;
                ball.Tick();
                if (crossed || ball.Position.z > Park.HomeZ) continue;
                crossed = true;
                crossedAt = ballBegan + ball.Age;
                ballHigh = ball.Position.y;
                inZone = !ball.Bounced && Pitching.InZone(Vector3.Lerp(ballWas, ball.Position, Mathf.InverseLerp(ballWas.z, ball.Position.z, Park.HomeZ)));
            }
            bool person = Batter != null && Batter.Ready && Time.fixedTime > Batter.SettledAt;
            if (person || ComputerBats)
            {
                BatLine before = person ? Batter.Before : Computer.Bat(plan, (float)age - dt), now = person ? Batter.Now : Computer.Bat(plan, (float)age);
                float quick = (now.End - before.End).magnitude / dt;
                if (Mathf.Abs(ball.Position.z - Park.HomeZ) < 4.5f && quick > Rules.Now.SwingSpeed) swung = true;
                if (quick > Rules.Now.SwingSpeed && squareAt < 0 && before.End.z < Park.HomeZ && now.End.z >= Park.HomeZ) { squareAt = Time.fixedTimeAsDouble; batHigh = now.End.y; }
                float reach = Flight.Radius + Contact.BatRadius + Rules.Now.BatForgiveness * (person ? Hard.Forgive : 1f), help = person ? Mathf.Clamp01(Rules.Now.HitHelp * Hard.Help + BatSize.Of(Batter.Bat).Help) : 0f;
                if (Contact.Sweep(before, now, start, ball.Position, reach, Rules.Now.HeightHelp * (person ? Hard.Height : 1f), help, out var m))
                {
                    Vector3 bat = (now.At(m.Along) - before.At(m.Along)) / dt;
                    if (Contact.Hit(ball.Velocity, bat, m, Rules.Now.BatPower * (person ? BatSize.Of(Batter.Bat).Power : 1f), Rules.Now.AimAssist, Rules.Now.Loft, help, out var off, person ? BatSize.Of(Batter.Bat).Sweet : 1f))
                    {
                        Begin(m.Ball, off, Vector3.zero);
                        fair = dropped = false;
                        struckBy = person ? Batter.Id : Protocol.Nobody;
                        SetOff(person);
                        Enter(Stage.InPlay);
                        float good = Contact.Quality(m.Along, person ? BatSize.Of(Batter.Bat).Sweet : 1f);
                        string where = good > 0.45f ? "" : m.Along > Contact.Sweet ? ", off the end" : ", off the handle";
                        Net.SendBall(new BallNote { What = BallEvent.Hit, Reached = (byte)(good > SweetEnough ? 1 : 0), Skill = Rules.Now.SnowmanSkill, By = person ? Batter.Id : Protocol.Nobody, At = m.Ball, Velocity = off, Strength = Mathf.InverseLerp(8f, 38f, off.magnitude), Words = Timing(off, person ? Batter.Side : 1f) + where });
                        return;
                    }
                }
            }
            if (ball.Position.z < Park.HomeZ - 2f || ball.Age > 4f) Rule(mode == Mode.Derby ? (swung ? Call.Short : Call.Ball) : swung || inZone ? Call.Strike : Call.Ball, 0f, swung ? Missed() : inZone ? "Looking" : "");
        }

        private const float SweetEnough = 0.93f;
        private static ulong struckBy = Protocol.Nobody;

        /// <summary>What the batter wants to know: was that early or late?</summary>
        private static string Timing(Vector3 off, float side)
        {
            float pushed = Park.Bearing(Park.Home + off) * side;
            return Mathf.Abs(pushed) < 14f ? "Right on time" : Mathf.Abs(pushed) < 32f ? (pushed < 0f ? "A touch early" : "A touch late") : pushed < 0f ? "Early" : "Late";
        }

        private static string Missed()
        {
            if (squareAt < 0 || crossedAt < 0) return "Swung through it";
            double late = squareAt - crossedAt;
            if (System.Math.Abs(late) > 0.05) return late > 0 ? "Too late" : "Too early";
            return batHigh > ballHigh ? "Over it" : "Under it";
        }

        /// <summary>It's been hit. A player skates it out for themselves; the Drifts' runner looks after itself.</summary>
        private static void SetOff(bool person)
        {
            field.Struck(ball, Rules.Now.SnowmanSkill);
            infield = new Infield(field);
            running = new Running();
            told = 1;
            // In practice and the derby nobody runs: it's straight on to the next one.
            auto = person && Scored ? null : new AutoRunner(Random.Range(0.1f, 0.7f));
            if (auto == null) Batter.SetOff();
        }

        private static void Run(float dt)
        {
            if (auto == null && (Batter == null || !Batter.Ready || Batter.Role != Role.Runner))
                auto = new AutoRunner { Gone = Mathf.Min(63f, running.Reached * Park.BasePath + Mathf.Max(0f, running.Lead)), To = running.Next };   // they've left: somebody finishes for them
            if (auto != null)
            {
                auto.Tick(dt);
                auto.Think(infield.Until);
                running.Update(auto.At, auto.Velocity);
            }
            else running.Update(Batter.Position, Batter.Body.Rigidbody.linearVelocity);
            int heading = auto != null ? Mathf.Max(auto.To, running.Heading) : running.Heading, now = running.Reached * 8 + heading;
            if (now == told) return;
            told = now;
            Net.SendBall(new BallNote { What = BallEvent.Run, By = auto == null ? Batter.Id : Protocol.Nobody, Strength = heading, Reached = (byte)running.Reached });
        }

        /// <summary>The ball's been hit: fly it on, and see whether it's fair, over the fence, or in somebody's hands.</summary>
        private static void PlayStep(float dt)
        {
            if (ball == null)
            {
                field.Move(dt);
                switch (infield.Step(dt, running))
                {
                    case Infield.Verdict.Throw:
                        field.Throw(infield.Relay);
                        Net.SendBall(new BallNote { What = BallEvent.Thrown, By = Protocol.Nobody, At = infield.Relay.From, Relay = infield.Relay });
                        break;
                    case Infield.Verdict.Out: Rule(running.Reached == 0 ? Call.GroundOut : Call.TagOut, 0f, infield.Words); break;
                    case Infield.Verdict.Safe: Rule(running.Reached == 4 ? Call.HomeRun : (Call)((int)Call.Single + running.Reached - 1), 0f, infield.Words); break;
                }
                return;
            }
            double age = Time.fixedTimeAsDouble - ballBegan;
            while (Stage == Stage.InPlay && ball.Age + Flight.Step <= age)
            {
                var bump = ball.Tick();
                float out_ = Park.FromHome(ball.Position);
                if (bump == Bump.Over)
                {
                    if (!ball.LeftOverFence) Rule(Call.Foul, 0f);
                    else if (ball.Bounced || dropped) Rule(Call.Double, out_);
                    else { film = mode != Mode.Derby && struckBy != Protocol.Nobody; Rule(Call.HomeRun, Carry()); }
                    return;
                }
                if (mode == Mode.Derby && (ball.Bounced || bump == Bump.Wall)) { Rule(Call.Short, out_, Park.Fair(ball.Position) ? "" : "Foul"); return; }
                // A ball's fair or foul where it first comes down, or where it passes the bases if it's down before them.
                if (!fair && (bump == Bump.Wall || ball.Bounced && out_ > Park.BasePath || ball.Still))
                {
                    if (!Park.Fair(ball.Position)) { Rule(Call.Foul, 0f); return; }
                    fair = true;
                }
                int snowman = field.Step(ball);
                if (mode == Mode.Derby)
                {
                    if (snowman < 0) continue;
                    Net.SendBall(new BallNote { What = BallEvent.Caught, By = Protocol.Nobody, At = ball.Position, Strength = snowman });
                    ball = null;
                    Rule(Call.Short, out_, "Caught");
                    return;
                }
                ulong by = Protocol.Nobody;
                if (snowman < 0 && !PlayerHasIt(out by)) continue;
                // Or where somebody first touches it, once it's down.
                if (ball.Bounced && !fair)
                {
                    if (!Park.Fair(ball.Position)) { Rule(Call.Foul, 0f); return; }
                    fair = true;
                }
                if (snowman >= 0 && !dropped && Random.value < Rules.Now.Errors * Defence.DropChance(ball.Velocity.magnitude))
                {
                    if (!Park.Fair(ball.Position)) { Rule(Call.Foul, 0f); return; }
                    dropped = fair = true;
                    float a = Random.Range(0f, 2f * Mathf.PI);
                    var loose = new Vector3(Mathf.Cos(a) * 1.6f, 3f, Mathf.Sin(a) * 1.6f);
                    Begin(ball.Position, loose, Vector3.zero);
                    field.Dropped(ball, snowman);
                    Net.SendBall(new BallNote { What = BallEvent.Dropped, By = Protocol.Nobody, At = ball.Position, Velocity = loose, Strength = snowman });
                    return;
                }
                Vector3 at = ball.Position;
                bool fly = !ball.Bounced && !dropped;
                ball = null;
                infield.PickedUp(snowman, at);
                Net.SendBall(new BallNote { What = BallEvent.Caught, By = by, At = at, Strength = snowman });
                if (!fly) return;
                Net.SendBall(new BallNote { What = BallEvent.Thrown, By = by, At = at, Relay = Defence.ToMound(snowman, at) });
                Rule(Call.FlyOut, out_);
                return;
            }
        }

        private static bool PlayerHasIt(out ulong by)
        {
            by = Protocol.Nobody;
            if (ball.Age < 0.3f || ball.Position.y > 3f) return false;
            float reach = Rules.Now.CatchReach * Defence.Reach(ball.Velocity.magnitude) / Defence.Reach(0f);   // a hard one's harder to get to
            foreach (var s in skaters)
            {
                if (!s.Ready || (s.Role != Role.Fielder && s.Role != Role.Pitcher)) continue;
                if (s.Role == Role.Pitcher && ball.Age < 0.5f) continue;   // he's only just let go of it
                Vector3 chest = s.Position + Vector3.up;
                if ((ball.Position - s.Now.End).sqrMagnitude > reach * reach && (ball.Position - chest).sqrMagnitude > reach * reach) continue;
                by = s.Id;
                return true;
            }
            return false;
        }

        /// <summary>Where a ball that's gone out would come down.</summary>
        private static float Carry()
        {
            var rest = new Flight(ball.Position, ball.Velocity);
            for (int i = 0; i < 240 * 12 && rest.Position.y > Flight.Radius; i++)
            {
                rest.Velocity += (Vector3.down * Flight.Gravity - rest.Velocity * (Flight.Drag * rest.Velocity.magnitude)) * Flight.Step;
                rest.Position += rest.Velocity * Flight.Step;
            }
            return Park.FromHome(rest.Position);
        }

        // ------------------------------------------------------------------ calls

        private static void Rule(Call call, float metres, string words = "")
        {
            bool blueUp = Book.BlueBats;
            string name = Batter != null && Batter.Player != null ? Batter.Player.Username.ToString() : ComputerBats ? "The " + Computer.Team : "";
            if (mode != Mode.Derby) call = Book.Record(call, running.Reached);
            if (up >= 0 && up < entries.Count) words = Tally(call, metres, words);
            if (Book.BatterDone && Batter != null)
            {
                hitters.Done(Batter.Id);
                (blueUp ? blueBats : redBats).Done(Batter.Id);
            }
            if (Book.SideChanged && Pitcher != null) (blueUp ? redArms : blueArms).Done(Pitcher.Id);   // a new arm next inning
            ShowScore();
            resultLasts = film ? Slapball.Film.End + 0.3f : call == Call.HomeRun ? (mode == Mode.Derby ? 3.2f : 4.5f) : call == Call.Short ? 1.9f : !Scored && call != Call.Ball && call != Call.Strike && call != Call.Foul ? 1.8f : call == Call.Ball || call == Call.Strike || call == Call.Foul ? 1.3f : 2.6f;
            if (Book.SideChanged) resultLasts += 2f;   // time to read the line score
            Enter(Stage.Result);
            Net.SendCall(new CallNote { Call = call, Runs = (byte)(Scored ? Book.RunsIn : 0), Metres = metres, SideChanged = Book.SideChanged && !Book.Over, Name = name, Words = words });
            if (call == Call.HomeRun && metres <= 0f) Say($"{name} goes all the way round! An inside-the-park home run.");
            else if (call == Call.HomeRun) Say($"{name} hits it {Units.Distance(metres)}! Home run{(Scored && Book.RunsIn > 1 ? $", {Book.RunsIn} runs" : "")}.");
        }

        /// <summary>Marks the challenge's card. What comes back goes under the call.</summary>
        private static string Tally(Call call, float metres, string words)
        {
            var e = entries[up];
            if (mode == Mode.Derby)
            {
                if (call == Call.HomeRun) { e.Score++; e.Longest = Mathf.Max(e.Longest, metres); }
                else if (call == Call.Short) e.Used++;
                else return "Let it go by";
            }
            else if (Book.BatterDone)
            {
                e.Used++;
                if (call == Call.Strikeout) e.Score++;
            }
            entries[up] = e;
            return words;
        }

        private static void Prizes()
        {
            string What(int n) => mode == Mode.Derby ? $"{n} home run{(n == 1 ? "" : "s")}" : $"{n} strikeout{(n == 1 ? "" : "s")}";
            foreach (var e in entries.OrderByDescending(e => e.Score).ThenByDescending(e => e.Longest))
            {
                var s = skaters.Find(x => x.Id == e.Id);
                if (s == null) continue;
                bool best = Records.Beat(s.Player, Setup.Kind, e.Score, out int was);
                Say($"{s.Player.Username}: {What(e.Score)}{(e.Longest > 0f ? $", the longest {Units.Distance(e.Longest)}" : "")}.{(best ? " A new personal best!" : was > 0 ? $" Their best is {was}." : "")}");
            }
        }

        private static void GameOver()
        {
            if (Setup.Challenge) { Prizes(); Enter(Stage.GameOver); return; }
            string Side(PlayerTeam t) => mode == Mode.Computer && t == computerTeam ? $"The {Computer.Team} win" : t == PlayerTeam.Red ? "Red wins" : "Blue wins";
            int red = Book.Red, blue = Book.Blue;
            Say((red == blue ? $"It's a tie, {red} all." : $"{Side(red > blue ? PlayerTeam.Red : PlayerTeam.Blue)} {Mathf.Max(red, blue)} to {Mathf.Min(red, blue)}{(Book.ByMercy ? ", called early" : "")}."));
            if (rated && Scored) Rate(red - blue);
            Enter(Stage.GameOver);
        }

        private static void Rate(int redMargin)
        {
            float red = mode == Mode.Computer && computerTeam == PlayerTeam.Red ? ComputerRating : TeamRating(PlayerTeam.Red);
            float blue = mode == Mode.Computer && computerTeam == PlayerTeam.Blue ? ComputerRating : TeamRating(PlayerTeam.Blue);
            foreach (var s in skaters)
            {
                if (s.Player.IsBot) continue;
                bool isRed = s.Player.Team == PlayerTeam.Red;
                int was = Ratings.Of(s.Player), now = was + Rating.Change(was, isRed ? blue : red, isRed ? redMargin : -redMargin);
                Ratings.Set(s.Player, now);
                string title = Rating.Title(now) != Rating.Title(was) ? $" You're {(now > was ? "now" : "back to")} {Rating.Title(now)}!" : "";
                Tell(s.Player, $"Your rating: {was} to {now}.{title}");
            }
            Ratings.Save();
        }

        private static void ShowScore()
        {
            var game = Managers.Game;
            if (game != null && (game.BlueScore != Book.Blue || game.RedScore != Book.Red)) game.Server_SetGameState(blueScore: Book.Blue, redScore: Book.Red);
        }

        private static void Tell(Player player, string message)
        {
            var chat = Managers.Chat;
            if (chat != null) chat.Server_SendChatMessage("<b>[Slapball]</b> " + message, "#ffd98f", player.OwnerClientId);
        }

        public static void Say(string message)
        {
            var chat = Managers.Chat;
            if (chat != null) chat.Server_BroadcastChatMessage("<b>[Slapball]</b> " + message, "#9fd8ff");
        }
    }
}
