using System.Collections.Generic;
using System.Linq;

namespace Slapball.Server
{
    /// <summary>
    /// What the mode switcher holds on to, by name: every mode has one of these with the same things on it. With Led on,
    /// this mode's own menu is out of the way: the switcher's has the settings, and it says what comes after a game.
    /// </summary>
    internal static class Hosted
    {
        public const float Patience = 45f;      // s to be told what's next, before just playing it again
        public static bool Led { get; set; }
        public static bool On => Match.On;
        /// <summary>A game's finished, and it's holding for whatever's next.</summary>
        public static bool Over => Match.Stage == Stage.GameOver;
        /// <summary>Goes up now and then in the games that never finish. These all do, or are practice.</summary>
        public static int Breathers { get; set; }

        public static void Play(string game, Dictionary<string, int> how)
        {
            int Of(string what, int otherwise) => how.TryGetValue(what, out int n) ? n : otherwise;
            bool blueFirst = Of("first", 0) == 1;
            if (how.TryGetValue("start", out int start))        // by yourself it's whether you bat first, whichever side you're on
            {
                var me = PlayerRegistry.GetPlayers().FirstOrDefault(p => p != null && !p.IsBot && PlayerUtils.IsPlayingTeam(p.Team));
                blueFirst = (me != null && me.Team == PlayerTeam.Blue) == (start == 0);
            }
            Match.Start(new Setup
            {
                Kind = game == "derby" ? GameKind.Derby : game == "strikeouts" ? GameKind.Strikeouts : game == "batting" ? GameKind.Hitting : game == "pitching" ? GameKind.Pitching : GameKind.Game,
                Innings = (byte)Of("innings", 3), Hitting = (byte)Of("hitting", Hitting.Normal), BlueFirst = blueFirst,
            });
        }

        public static void TurnOff() => Match.TurnOff();
    }
}
