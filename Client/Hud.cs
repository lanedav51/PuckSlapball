using UnityEngine;

namespace Slapball.Client
{
    /// <summary>The count, the bases, the last call, and a line on what to do.</summary>
    internal sealed class Hud
    {
        private static readonly Color Panel = new Color(0.06f, 0.12f, 0.18f, 0.82f), Gold = new Color(1f, 0.83f, 0.42f), Soft = new Color(1f, 1f, 1f, 0.85f),
            Off = new Color(1f, 1f, 1f, 0.2f), RedTeam = new Color(0.86f, 0.33f, 0.28f), BlueTeam = new Color(0.3f, 0.55f, 0.9f), Green = new Color(0.45f, 0.85f, 0.55f);

        private GUIStyle text;
        private Matrix4x4 screen;

        public void Draw()
        {
            float scale = Screen.height / 1080f, width = Screen.width / scale;
            GUI.matrix = screen = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            text ??= new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, wordWrap = false, clipping = TextClipping.Overflow };
            if (Film.Going)
            {
                HomeRun(width);
                return;
            }
            if (View.Now.Stage == Stage.Menu)
            {
                Choosing(width);
                return;
            }
            if (Setup.Challenge) Card(24f, 150f); else Bug(24f, 150f);
            Big(width);
            Notes(width);
            LineScore(width);
            Hint(width);
            Bases(width);
            if (Net.ChoosingPitch) Choices("Your pitch", Pitching.Sorts.Length, Net.Sort, i => Pitching.Sorts[i].Name, i => Pitching.Sorts[i].Does);
            else if (Net.ChoosingBat) Choices("Your bat", BatSize.All.Length, Net.Bat, i => BatSize.All[i].Name, i => BatSize.All[i].Does);
        }

        private static Setup Setup => new Setup { Kind = View.Now.Kind };
        private static string Key(UnityEngine.InputSystem.InputAction action, string otherwise)
        {
            string name = action != null ? UnityEngine.InputSystem.InputActionRebindingExtensions.GetBindingDisplayString(action).Trim(' ', '+') : null;
            return string.IsNullOrEmpty(name) ? otherwise : name == "LMB" ? "left click" : name == "RMB" ? "right click" : name;
        }

        // ---------------------------------------------------------------- the menu

        private void Choosing(float width)
        {
            float x = width * 0.5f, y = 250f;
            Box(new Rect(0f, 0f, width, 1080f), new Color(0.03f, 0.07f, 0.12f, 0.45f));
            Label(new Rect(x - 600f, 120f, 1200f, 90f), "SLAPBALL", 84, Gold, TextAnchor.MiddleCenter);
            Label(new Rect(x - 600f, 200f, 1200f, 36f), "at Frostline Park", 24, Soft, TextAnchor.MiddleCenter);
            if (!Menu.Mine)
            {
                Label(new Rect(x - 600f, y + 60f, 1200f, 50f), $"{Who(View.Now.Chooser)} is choosing what to play", 32, Color.white, TextAnchor.MiddleCenter);
                return;
            }
            const float card = 300f, gap = 20f;
            float left = x - (3f * card + 2f * gap) * 0.5f;
            for (int i = 0; i < 3; i++)
            {
                bool on = i == Menu.Kind;
                var r = new Rect(left + i * (card + gap), y, card, 110f);
                Box(r, on ? new Color(0.13f, 0.27f, 0.38f, 0.95f) : Panel);
                if (on) Box(new Rect(r.x, r.yMax - 6f, card, 6f), Menu.Row == 0 ? Gold : Soft);
                Label(r, Menu.Kinds[i], 36, on ? Color.white : new Color(1f, 1f, 1f, 0.55f), TextAnchor.MiddleCenter);
            }
            var rows = Menu.Rows;
            float wide = 3f * card + 2f * gap, down = y + 140f;
            for (int n = 0; n < rows.Length; n++, down += 78f)
            {
                bool here = Menu.Row == n + 1;
                Box(new Rect(left, down, wide, 66f), Panel);
                if (here) Box(new Rect(left, down, 6f, 66f), Gold);
                Label(new Rect(left + 24f, down, 220f, 66f), rows[n].Title, 24, here ? Gold : Soft, TextAnchor.MiddleLeft);
                float each = (wide - 260f) / rows[n].Choices.Length;
                for (int i = 0; i < rows[n].Choices.Length; i++)
                {
                    bool on = i == rows[n].Chosen;
                    var r = new Rect(left + 250f + i * each, down + 8f, each - 8f, 50f);
                    if (on) Box(r, here ? new Color(1f, 0.83f, 0.42f, 0.3f) : new Color(1f, 1f, 1f, 0.14f));
                    Label(r, rows[n].Choices[i], 25, on ? Color.white : new Color(1f, 1f, 1f, 0.5f), TextAnchor.MiddleCenter);
                }
            }
            Label(new Rect(x - 600f, down + 12f, 1200f, 40f), Menu.About, 24, Color.white, TextAnchor.MiddleCenter);
            float pulse = 0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * 4f);
            Label(new Rect(x - 600f, down + 70f, 1200f, 60f), "Click to play", 42, new Color(Gold.r, Gold.g, Gold.b, pulse), TextAnchor.MiddleCenter);
            Label(new Rect(x - 700f, 985f, 1400f, 34f), "Up and down to pick a row, left and right or the scroll wheel to change it.", 21, Soft, TextAnchor.MiddleCenter);
        }

        private static string Who(ulong id)
        {
            foreach (var p in PlayerRegistry.GetPlayers()) if (p != null && p.OwnerClientId == id) return p.Username.ToString();
            return "Somebody";
        }

        // ---------------------------------------------------------------- challenges

        /// <summary>The score, and a mark for every go.</summary>
        private void Card(float x, float y)
        {
            var s = View.Now;
            bool derby = s.Kind == GameKind.Derby;
            ulong up = derby ? s.Batter : s.Pitcher;
            var e = System.Array.Find(s.Entries, a => a.Id == up);
            if (e.Id != up && s.Entries.Length > 0) e = s.Entries[0];
            Box(new Rect(x, y, 330f, 176f), Panel);
            Label(new Rect(x + 14f, y + 4f, 310f, 38f), Challenge.Name(s.Kind), 22, Gold, TextAnchor.MiddleLeft);
            Label(new Rect(x + 14f, y + 42f, 90f, 76f), e.Score.ToString(), 64, Color.white, TextAnchor.MiddleLeft);
            Label(new Rect(x + 104f, y + 52f, 210f, 30f), derby ? (e.Score == 1 ? "home run" : "home runs") : e.Score == 1 ? "strikeout" : "strikeouts", 20, Soft, TextAnchor.MiddleLeft);
            if (derby && e.Longest > 0f) Label(new Rect(x + 104f, y + 80f, 210f, 28f), "Longest " + Units.Distance(e.Longest), 17, Soft, TextAnchor.MiddleLeft);
            if (!derby)
            {
                Dots(x + 106f, y + 90f, "B", s.Balls, 3, Green);
                Dots(x + 186f, y + 90f, "S", s.Strikes, 2, Gold);
            }
            for (int i = 0; i < Challenge.Goes; i++) Box(new Rect(x + 14f + i * 30f, y + 128f, 24f, 10f), i < e.Used ? RedTeam : Off);
            int left = Challenge.Goes - e.Used;
            Label(new Rect(x + 14f, y + 142f, 310f, 28f), derby ? $"{left} out{(left == 1 ? "" : "s")} left" : $"{left} batter{(left == 1 ? "" : "s")} left, this one's rated {s.Level}", 16, Soft, TextAnchor.MiddleLeft);
            if (s.Entries.Length < 2) return;
            for (int i = 0; i < s.Entries.Length && i < 8; i++)
                Label(new Rect(x + 14f, y + 182f + i * 24f, 310f, 24f), $"{s.Entries[i].Score}   {Who(s.Entries[i].Id)}", 17, s.Entries[i].Id == up ? Color.white : Soft, TextAnchor.MiddleLeft);
        }

        // ---------------------------------------------------------------- a home run

        private void HomeRun(float width)
        {
            float t = Film.T, x = width * 0.5f;
            var c = View.LastCall;
            if (Film.Rolling)
            {
                float flash = Mathf.Clamp01(1f - Film.SinceCut / 0.35f);
                if (flash > 0f) Box(new Rect(0f, 0f, width, 1080f), new Color(1f, 1f, 1f, flash * 0.9f));
                Box(new Rect(0f, 0f, width, 110f), Color.black);
                Box(new Rect(0f, 970f, width, 110f), Color.black);
                if (Time.unscaledTime % 1f < 0.6f) Box(new Rect(60f, 45f, 20f, 20f), RedTeam);
                Label(new Rect(94f, 30f, 300f, 50f), "REPLAY", 34, Color.white, TextAnchor.MiddleLeft);
                if (Film.Hitter == View.Me) Label(new Rect(width - 460f, 30f, 400f, 50f), "Click to skip", 22, Soft, TextAnchor.MiddleRight);
                Label(new Rect(x - 600f, 980f, 1200f, 50f), $"{c.Name}   {Units.Distance(c.Metres)}", 32, Gold, TextAnchor.MiddleCenter);
            }
            // Big as it goes, and big again as it lands.
            const float again = Slapball.Film.Over + 1.1f;
            float since = t < Slapball.Film.Swing ? t : t - again;
            if (since < 0f) return;
            float fade = t < Slapball.Film.Swing ? Mathf.Clamp01((Slapball.Film.Swing - t) * 5f) : Mathf.Clamp01((Slapball.Film.End + 0.3f - t) * 4f);
            Letters("HOME RUN", x, 400f, 210, since, fade);
            float count = Mathf.SmoothStep(0f, 1f, (since - 0.5f) / 0.8f);
            if (since > 0.5f) Label(new Rect(x - 600f, 540f, 1200f, 80f), Units.Distance(c.Metres * count), 64, new Color(1f, 1f, 1f, fade), TextAnchor.MiddleCenter);
            if (c.Runs > 1 && since > 0.9f) Label(new Rect(x - 600f, 615f, 1200f, 50f), c.Runs == 4 ? "GRAND SLAM" : $"{c.Runs} runs score", 40, new Color(Gold.r, Gold.g, Gold.b, fade), TextAnchor.MiddleCenter);
        }

        /// <summary>One at a time, each with a bounce, then a wave along the lot.</summary>
        private void Letters(string what, float x, float y, int size, float since, float fade)
        {
            float each = size * 0.76f, along = 0f, all = 0f;
            foreach (char letter in what) all += letter == ' ' ? each * 0.45f : each;
            float left = x - all * 0.5f;
            for (int i = 0; i < what.Length; i++)
            {
                float t = since - i * 0.07f, mine = along;
                along += what[i] == ' ' ? each * 0.45f : each;
                if (t < 0f || what[i] == ' ') continue;
                float big = 1f + 1.6f * Mathf.Exp(-t * 11f) - 0.22f * Mathf.Exp(-t * 6f) * Mathf.Sin(t * 22f);
                float hop = t > 0.7f ? -18f * Mathf.Max(0f, Mathf.Sin((t - 0.7f) * 6f)) : 0f;
                var at = new Vector3(left + mine + each * 0.5f, y + hop, 0f);
                var box = new Rect(-size, -size, size * 2f, size * 2f);
                GUI.matrix = screen * Matrix4x4.TRS(at, Quaternion.Euler(0f, 0f, (i % 2 == 0 ? -4f : 4f)), new Vector3(big, big, 1f));
                var letter = what[i].ToString();
                var edge = new Color(0.55f, 0.12f, 0.08f, fade);
                foreach (var way in around) Label(new Rect(box.x + way.x * 7f, box.y + way.y * 7f, box.width, box.height), letter, size, edge, TextAnchor.MiddleCenter);
                Label(box, letter, size, Color.Lerp(new Color(1f, 0.74f, 0.18f, fade), new Color(1f, 0.95f, 0.6f, fade), 0.5f + 0.5f * Mathf.Sin(since * 7f - i * 0.6f)), TextAnchor.MiddleCenter);
            }
            GUI.matrix = screen;
        }

        private static readonly Vector2[] around = { new Vector2(1f, 0f), new Vector2(-1f, 0f), new Vector2(0f, 1f), new Vector2(0f, -1f), new Vector2(0.7f, 0.7f), new Vector2(-0.7f, 0.7f), new Vector2(0.7f, -0.7f), new Vector2(-0.7f, -0.7f) };

        /// <summary>Changing sides, and the way back to the menu.</summary>
        private void Notes(float width)
        {
            var s = View.Now;
            if (Time.unscaledTime - Net.SwappedAt < 1.6f && View.MyRole != Role.Fielder)
                Label(new Rect(width * 0.5f - 400f, 900f, 800f, 40f), s.Stage == Stage.Ready ? "Changing sides" : "Changing sides for the next pitch", 26, Gold, TextAnchor.MiddleCenter);
            if (!Menu.Mine) return;
            if (Net.Sure) Label(new Rect(width * 0.5f - 400f, 640f, 800f, 50f), "Press M again to stop this and go to the menu", 30, Gold, TextAnchor.MiddleCenter);
            else if (s.Stage == Stage.Ready || s.Stage == Stage.GameOver) Label(new Rect(width - 344f, 1030f, 320f, 30f), "M for the menu", 17, Soft, TextAnchor.MiddleRight);
        }

        /// <summary>What the scroll wheel's going through.</summary>
        private void Choices(string title, int n, int chosen, System.Func<int, string> name, System.Func<int, string> does)
        {
            const float x = 24f, wide = 330f;
            float y = Setup.Challenge && View.Now.Entries.Length > 1 ? 346f + 24f * Mathf.Min(8, View.Now.Entries.Length) : 372f;
            Box(new Rect(x, y, wide, 44f + n * 34f), Panel);
            Label(new Rect(x + 14f, y + 4f, wide, 34f), title, 18, Gold, TextAnchor.MiddleLeft);
            Label(new Rect(x, y + 4f, wide - 14f, 34f), "scroll wheel", 14, Soft, TextAnchor.MiddleRight);
            for (int i = 0; i < n; i++)
            {
                float row = y + 40f + i * 34f;
                bool on = i == chosen;
                if (on) { Box(new Rect(x, row, wide, 32f), new Color(1f, 0.83f, 0.42f, 0.2f)); Box(new Rect(x, row, 6f, 32f), Gold); }
                Label(new Rect(x + 16f, row, 100f, 32f), name(i), 20, on ? Color.white : Soft, TextAnchor.MiddleLeft);
                Label(new Rect(x + 116f, row, wide - 120f, 32f), does(i), 15, on ? Color.white : new Color(1f, 1f, 1f, 0.55f), TextAnchor.MiddleLeft);
            }
        }

        private void Bug(float x, float y)
        {
            var s = View.Now;
            if (s.Practice)
            {
                Box(new Rect(x, y, 250f, 44f), Panel);
                Label(new Rect(x + 14f, y, 230f, 44f), Challenge.Name(s.Kind), 22, Gold, TextAnchor.MiddleLeft);
                return;
            }
            Box(new Rect(x, y, 250f, 150f), Panel);
            Row(x, y, Name(false), s.Red, RedTeam, !s.BlueBats);
            Row(x, y + 40f, Name(true), s.Blue, BlueTeam, s.BlueBats);
            Label(new Rect(x + 14f, y + 84f, 120f, 26f), s.Inning > s.Innings ? $"Extra, {s.Inning}" : $"Inning {s.Inning} of {s.Innings}", 16, Soft, TextAnchor.MiddleLeft);
            Dots(x + 14f, y + 116f, "B", s.Balls, 3, Green);
            Dots(x + 94f, y + 116f, "S", s.Strikes, 2, Gold);
            Dots(x + 156f, y + 116f, "O", s.Outs, 3, RedTeam);
            Base(x + 214f, y + 62f, (s.Bases & 1) != 0);
            Base(x + 192f, y + 40f, (s.Bases & 2) != 0);
            Base(x + 170f, y + 62f, (s.Bases & 4) != 0);
            if (s.Computer != 0) Label(new Rect(x + 14f, y + 154f, 240f, 24f), $"The {Computer.Team}: {Rating.Title(s.Level)}, {s.Level}", 15, Soft, TextAnchor.MiddleLeft);
            if (s.Tired > 25) Label(new Rect(x + 14f, y + 176f, 240f, 24f), s.Tired > 70 ? "The pitcher's worn out" : "The pitcher's tiring", 15, Gold, TextAnchor.MiddleLeft);
        }

        public static string Name(bool blue) => View.Now.Computer == (blue ? 2 : 1) ? Computer.Team : blue ? "Blue" : "Red";

        /// <summary>Runs by inning, between halves and at the end.</summary>
        private void LineScore(float width)
        {
            var s = View.Now;
            float since = Time.unscaledTime - View.CalledAt;
            bool over = s.Stage == Stage.GameOver;
            if (s.Practice || s.Line == null || !over && !(View.LastCall.SideChanged && s.Stage == Stage.Result && since > 1.2f)) return;
            int innings = Mathf.Max(s.Innings, (s.Line.Length + 1) / 2);
            float wide = 190f + innings * 52f + 70f, x = (width - wide) * 0.5f, y = 400f;
            Box(new Rect(x, y, wide, 138f), Panel);
            for (int i = 0; i < innings; i++) Label(new Rect(x + 170f + i * 52f, y + 6f, 52f, 30f), (i + 1).ToString(), 17, Soft, TextAnchor.MiddleCenter);
            Label(new Rect(x + wide - 76f, y + 6f, 60f, 30f), "R", 17, Gold, TextAnchor.MiddleCenter);
            for (int t = 0; t < 2; t++)
            {
                float row = y + 40f + t * 46f;
                Box(new Rect(x, row, 6f, 42f), t == 0 ? RedTeam : BlueTeam);
                Label(new Rect(x + 20f, row, 150f, 42f), Name(t == 1), 24, Color.white, TextAnchor.MiddleLeft);
                for (int i = 0; i < innings; i++)
                {
                    int half = i * 2 + (t == 1 == s.BlueFirst ? 0 : 1);
                    if (half < s.Line.Length) Label(new Rect(x + 170f + i * 52f, row, 52f, 42f), s.Line[half].ToString(), 24, Color.white, TextAnchor.MiddleCenter);
                }
                Label(new Rect(x + wide - 76f, row, 60f, 42f), (t == 0 ? s.Red : s.Blue).ToString(), 28, Gold, TextAnchor.MiddleCenter);
            }
        }

        private void Row(float x, float y, string team, int score, Color colour, bool atBat)
        {
            Box(new Rect(x, y, 6f, 40f), colour);
            Label(new Rect(x + 16f, y, 70f, 40f), team, 22, atBat ? Color.white : Soft, TextAnchor.MiddleLeft);
            Label(new Rect(x + 80f, y, 50f, 40f), score.ToString(), 28, Color.white, TextAnchor.MiddleRight);
            if (atBat) Box(new Rect(x + 72f, y + 16f, 8f, 8f), Gold);
        }

        private void Dots(float x, float y, string name, int lit, int of, Color colour)
        {
            Label(new Rect(x, y - 4f, 16f, 22f), name, 16, Soft, TextAnchor.MiddleLeft);
            for (int i = 0; i < of; i++) Box(new Rect(x + 18f + i * 16f, y + 1f, 12f, 12f), i < lit ? colour : Off);
        }

        private void Base(float x, float y, bool on)
        {
            GUI.matrix = screen * Matrix4x4.TRS(new Vector3(x, y, 0f), Quaternion.Euler(0f, 0f, 45f), Vector3.one);
            Box(new Rect(-12f, -12f, 24f, 24f), on ? Gold : Off);
            GUI.matrix = screen;
        }

        private void Big(float width)
        {
            float x = width * 0.5f, since = Time.unscaledTime - View.CalledAt;
            var c = View.LastCall;
            float last = c.Call == Call.HomeRun ? 3.4f : 2.2f;
            if (c.Call == Call.HomeRun && since < last && Units.Distance(c.Metres) is var far)
            {
                float a = Mathf.Clamp01((last - since) * 2f);
                Letters("HOME RUN", x, 300f, 170, since, a);
                Label(new Rect(x - 500f, 415f, 1000f, 60f), c.Metres > 0f ? far : c.Words ?? "", 44, new Color(1f, 1f, 1f, a), TextAnchor.MiddleCenter);
                if (c.Runs > 0) Label(new Rect(x - 500f, 470f, 1000f, 40f), c.Runs == 1 ? "1 run scores" : $"{c.Runs} runs score", 28, new Color(1f, 1f, 1f, a), TextAnchor.MiddleCenter);
            }
            else if (since < last)
            {
                float a = Mathf.Clamp01((last - since) * 2f), pop = 1f + 0.35f * Mathf.Exp(-since * 9f);
                string big = c.Call == Call.Short ? (c.Metres > 0f ? Units.Distance(c.Metres) : "Missed") : Words(c.Call);
                Color colour = c.Call >= Call.Single || c.Call == Call.Walk ? Gold : Color.white;
                colour.a = a;
                Label(new Rect(x - 500f, 210f, 1000f, 120f), big, Mathf.RoundToInt(68f * pop), colour, TextAnchor.MiddleCenter);
                string small = c.Words ?? "";
                if (c.Runs > 0) small += (small.Length > 0 ? "   " : "") + (c.Runs == 1 ? "1 run scores" : $"{c.Runs} runs score");
                if (c.SideChanged) small += (small.Length > 0 ? "   " : "") + "Change sides";
                Label(new Rect(x - 500f, 322f, 1000f, 40f), small, 28, new Color(1f, 1f, 1f, a), TextAnchor.MiddleCenter);
            }
            if (View.Now.Stage == Stage.GameOver && Setup.Challenge) Standings(x);
            else if (View.Now.Stage == Stage.GameOver)
            {
                bool red = View.Now.Red > View.Now.Blue, tie = View.Now.Red == View.Now.Blue;
                Label(new Rect(x - 500f, 210f, 1000f, 120f), tie ? "It's a tie" : Name(!red) + (View.Now.Computer == (red ? 1 : 2) ? " win" : " wins"), 92, tie ? Gold : red ? RedTeam : BlueTeam, TextAnchor.MiddleCenter);
            }
            float pitched = Time.unscaledTime - View.PitchedAt, hit = Time.unscaledTime - View.HitAt;
            if (pitched > 0.5f && pitched < 3f) Label(new Rect(width - 344f, 150f, 320f, 34f), View.PitchWords, 24, Soft, TextAnchor.MiddleRight);
            if (hit < 3f) Label(new Rect(width - 444f, 184f, 420f, 34f), View.HitWords, 24, Gold, TextAnchor.MiddleRight);
            if (hit < 1.5f && View.SweetHit)
            {
                var c2 = ParkModel.SweetColour;
                Label(new Rect(x - 400f, 640f, 800f, 70f), "SWEET SPOT!", Mathf.RoundToInt(46f * (1f + 0.5f * Mathf.Exp(-hit * 10f))), new Color(c2.r, Mathf.Lerp(c2.g, 0.85f, 0.4f), c2.b, Mathf.Clamp01((1.5f - hit) * 3f)), TextAnchor.MiddleCenter);
            }
        }

        private void Standings(float x)
        {
            var list = new System.Collections.Generic.List<Entry>(View.Now.Entries);
            list.Sort((a, b) => a.Score != b.Score ? b.Score - a.Score : b.Longest.CompareTo(a.Longest));
            bool derby = View.Now.Kind == GameKind.Derby;
            Label(new Rect(x - 600f, 200f, 1200f, 100f), Challenge.Name(View.Now.Kind), 72, Gold, TextAnchor.MiddleCenter);
            for (int i = 0; i < list.Count && i < 8; i++)
            {
                float y = 330f + i * 74f;
                Box(new Rect(x - 420f, y, 840f, 66f), Panel);
                Label(new Rect(x - 396f, y, 460f, 66f), Who(list[i].Id), 30, Color.white, TextAnchor.MiddleLeft);
                Label(new Rect(x - 20f, y, 420f, 66f), derby ? $"{list[i].Score} home run{(list[i].Score == 1 ? "" : "s")}{(list[i].Longest > 0f ? ", " + Units.Distance(list[i].Longest) : "")}" : $"{list[i].Score} of {Challenge.Goes} struck out", 26, Gold, TextAnchor.MiddleRight);
            }
        }

        private void Hint(float width)
        {
            if (View.Now.Stage != Stage.Ready && View.Now.Stage != Stage.Waiting) return;
            string hint;
            switch (View.MyRole)
            {
                case Role.Batter: hint = "Draw the bat back, then swing the orange part of it through the ball. Movement keys move you, and you stay there. X changes sides."; break;
                case Role.Pitcher: hint = Net.Winding ? "Now swing the ball, and let go to throw it!" : "Hold left click, swing the ball, and let go to throw. A faster swing is a faster pitch, and it goes where your hand was."; break;
                case Role.Fielder: hint = $"Get your glove or yourself to the ball. Hold {Key(InputManager.TrackAction, "left click")} to keep your eyes on it."; break;
                case Role.Bench: hint = "You're up soon."; break;
                default: hint = "Join a team to play."; break;
            }
            Label(new Rect(width * 0.5f - 700f, 985f, 1400f, 34f), hint, 21, Soft, TextAnchor.MiddleCenter);
        }

        /// <summary>For whoever's skating: where to, and where the ball is.</summary>
        private void Bases(float width)
        {
            if (!NextBase.Running) return;
            int on = NextBase.Reached;
            string To(int b) => b == 4 ? "home" : Infield.Name(b);
            string what, ball;
            {
                what = on == 0 ? "Skate to first!" : on >= 4 ? "Home!" : $"You're safe at {To(on)}. Stop there, or go for {To(on + 1)}";
                ball = BallView.Throwing ? (BallView.Relay.Base > 0 ? $"The throw's going to {To(BallView.Relay.Base)}" : "") : BallView.InPlay ? "The ball's loose" : "They've got the ball";
            }
            Label(new Rect(width * 0.5f - 600f, 820f, 1200f, 50f), what, 34, Gold, TextAnchor.MiddleCenter);
            // Looking at the ball, the base can be anywhere: point to it.
            var cam = PlayerRegistry.LocalPlayer != null && PlayerRegistry.LocalPlayer.PlayerCamera != null ? PlayerRegistry.LocalPlayer.PlayerCamera.UnityCamera : null;
            if (cam != null && on < 4)
            {
                float off = Vector3.SignedAngle(Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up), Vector3.ProjectOnPlane(View.ToWorld(Slapball.Running.Base(on + 1)) - cam.transform.position, Vector3.up), Vector3.up);
                var tint = NextBase.Danger ? new Color(1f, 0.45f, 0.38f) : Gold;
                if (off < -42f) Label(new Rect(50f, 500f, 400f, 60f), "\u25C4 " + To(on + 1), 40, tint, TextAnchor.MiddleLeft);
                else if (off > 42f) Label(new Rect(width - 450f, 500f, 400f, 60f), To(on + 1) + " \u25BA", 40, tint, TextAnchor.MiddleRight);
            }
            Label(new Rect(width * 0.5f - 600f, 868f, 1200f, 36f), ball, 24, NextBase.Danger ? new Color(1f, 0.45f, 0.38f) : Color.white, TextAnchor.MiddleCenter);
            Label(new Rect(width * 0.5f - 700f, 985f, 1400f, 34f), "Forward to skate, left and right to turn, stop to hold a base. " + $"Hold {Key(InputManager.TrackAction, "left click")} to watch the ball.", 21, Soft, TextAnchor.MiddleCenter);
        }

        private static string Words(Call c)
        {
            switch (c)
            {
                case Call.Ball: return "Ball";
                case Call.Strike: return "Strike";
                case Call.Foul: return "Foul ball";
                case Call.Walk: return "Walk";
                case Call.Strikeout: return "Strikeout";
                case Call.FlyOut: return "Caught, out";
                case Call.GroundOut: return "Thrown out";
                case Call.TagOut: return "Tagged out";
                case Call.Single: return "Single";
                case Call.Double: return "Double";
                case Call.Triple: return "Triple";
                case Call.HomeRun: return "HOME RUN";
                default: return "";
            }
        }

        private static void Box(Rect r, Color c)
        {
            GUI.color = c;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
        }

        private void Label(Rect r, string what, int size, Color c, TextAnchor anchor)
        {
            if (string.IsNullOrEmpty(what)) return;
            GUI.color = Color.white;
            text.fontSize = size;
            text.alignment = anchor;
            text.normal.textColor = new Color(0f, 0f, 0f, c.a * 0.6f);
            text.Draw(new Rect(r.x + 2f, r.y + 2f, r.width, r.height), what, false, false, false, false);
            text.normal.textColor = c;
            text.Draw(r, what, false, false, false, false);
        }
    }
}
