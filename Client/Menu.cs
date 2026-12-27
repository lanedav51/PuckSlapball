using UnityEngine;
using UnityEngine.InputSystem;

namespace Slapball.Client
{
    /// <summary>What to play: a game, practice or a challenge. The wheel or left and right change what's picked, up and down go between the rows, and a click plays.</summary>
    internal static class Menu
    {
        public static readonly string[] Kinds = { "Game", "Practice", "Challenge" };
        private static readonly int[] lengths = { 1, 3, 5, 7, 9 };
        private static int kind, innings = 1, start, practice, challenge, hitting = Hitting.Normal;
        private static bool open;
        private static float askedAt = -100f;

        public static int Row { get; private set; }
        public static int Kind => kind;
        public static bool Mine => View.Now.Chooser == View.Me || View.Now.Chooser == Protocol.Nobody;
        private static bool Versus => PlayerRegistry.CountPlayersByTeam(PlayerTeam.Red) > 0 && PlayerRegistry.CountPlayersByTeam(PlayerTeam.Blue) > 0;

        /// <summary>The rows under the first, for what's picked there.</summary>
        public static (string Title, string[] Choices, int Chosen)[] Rows
        {
            get
            {
                switch (kind)
                {
                    case 0:
                        return new[]
                        {
                            ("Innings", System.Array.ConvertAll(lengths, n => n.ToString()), innings),
                            Versus ? ("Bats first", new[] { "Red", "Blue" }, start) : ("You start", new[] { "Batting", "Pitching" }, start),
                            Hard,
                        };
                    case 1: return practice == 0 ? new[] { ("Practise", new[] { "Batting", "Pitching" }, practice), Hard } : new[] { ("Practise", new[] { "Batting", "Pitching" }, practice) };
                    default: return challenge == 0 ? new[] { ("Challenge", new[] { "Home Run Derby", "Strikeouts" }, challenge), Hard } : new[] { ("Challenge", new[] { "Home Run Derby", "Strikeouts" }, challenge) };
                }
            }
        }

        private static (string, string[], int) Hard => ("Hitting", System.Array.ConvertAll(Hitting.All, h => h.Name), hitting);

        public static string About
        {
            get
            {
                if (Row > 0 && Row <= Rows.Length && Rows[Row - 1].Title == "Hitting") return Hitting.Of(hitting).Does;
                switch (kind)
                {
                    case 0: return Versus ? "Red against Blue." : $"You against the {Computer.Team}. They get better as you do.";
                    case 1: return practice == 0 ? "Pitch after pitch to hit, for as long as you like." : $"The {Computer.Team} bat, you pitch, for as long as you like.";
                    default: return challenge == 0 ? $"Any swing that isn't a home run is an out. You get {Challenge.Goes}." : $"{Challenge.Goes} batters, each better than the last. How many can you strike out?";
                }
            }
        }

        public static void Tick(bool typing, bool blocked, Mouse mouse, Keyboard keys)
        {
            if (View.Now.Stage != Stage.Menu) { open = false; return; }
            if (!open)
            {
                open = true;
                Row = 0;
                hitting = View.Now.Hitting;
                var was = View.Now.Kind;
                kind = was == GameKind.Game ? 0 : was == GameKind.Hitting || was == GameKind.Pitching ? 1 : 2;
                for (int i = 0; i < lengths.Length; i++) if (lengths[i] == View.Now.Innings) innings = i;
            }
            if (!Mine) return;
            int over = 0, down = 0;
            bool play = false;
            if (!typing)
            {
                if (keys.leftArrowKey.wasPressedThisFrame || InputManager.TurnLeftAction.WasPressedThisFrame()) over--;
                if (keys.rightArrowKey.wasPressedThisFrame || InputManager.TurnRightAction.WasPressedThisFrame()) over++;
                if (keys.upArrowKey.wasPressedThisFrame || InputManager.MoveForwardAction.WasPressedThisFrame()) down--;
                if (keys.downArrowKey.wasPressedThisFrame || InputManager.MoveBackwardAction.WasPressedThisFrame()) down++;
                play = keys.enterKey.wasPressedThisFrame;
            }
            if (!blocked)
            {
                float wheel = mouse.scroll.ReadValue().y;
                if (wheel != 0f && Time.unscaledTime - askedAt > 0.12f) { askedAt = Time.unscaledTime; over += wheel > 0f ? -1 : 1; }
                play |= mouse.leftButton.wasPressedThisFrame;
            }
            Row = Mathf.Clamp(Row + down, 0, Rows.Length);
            if (over != 0) Change(over);
            if (play) Net.Send(Ask.Play, Chosen);
        }

        private static void Change(int by)
        {
            int Turn(int now, int n) => (now + by + n) % n;
            if (Row == 0) kind = Turn(kind, Kinds.Length);
            else if (Rows[Row - 1].Title == "Hitting") hitting = Turn(hitting, Hitting.All.Length);
            else if (kind == 1) practice = Turn(practice, 2);
            else if (kind == 2) challenge = Turn(challenge, 2);
            else if (Row == 1) innings = Turn(innings, lengths.Length);
            else start = Turn(start, 2);
        }

        private static Setup Chosen
        {
            get
            {
                bool blue = PlayerRegistry.LocalPlayer != null && PlayerRegistry.LocalPlayer.Team == PlayerTeam.Blue;
                return new Setup
                {
                    Kind = kind == 0 ? GameKind.Game : kind == 1 ? (practice == 0 ? GameKind.Hitting : GameKind.Pitching) : challenge == 0 ? GameKind.Derby : GameKind.Strikeouts,
                    Innings = (byte)lengths[innings],
                    Hitting = (byte)hitting,
                    BlueFirst = Versus ? start == 1 : blue == (start == 0),
                };
            }
        }
    }
}
