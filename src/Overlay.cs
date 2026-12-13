using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SpeedrunTools
{
    /// <summary>
    /// The HUD widgets and the layout editor, drawn like the "HUD", "New widgets" and "Layout editor" boards on the
    /// design canvas. Sizes are in board units (the boards show a 1280×720 screen) and scale with the screen height,
    /// the profile's HUD scale and each widget's own size; positions are fractions of the screen, so a layout looks
    /// the same at any resolution.
    /// </summary>
    internal static class Overlay
    {
        public static bool HideAll;
        public static bool Editing;
        private static string _selected = Ids.Fps;
        private static bool _dragging, _resizing;
        private static Vector2 _grabOffset;
        private static float _startScale, _startX;
        public static bool Snap = true;
        private static bool _guideV, _guideH;
        private static Dictionary<string, WidgetPlace> _before; // to put back on Esc

        private static Inputs _in;
        private static readonly Queue<(float t, Vector2 v)> _trail = new Queue<(float, Vector2)>();

        private static float Screen1 => Screen.height / 720f;
        public const float MinScale = 0.2f, MaxScale = 2.5f;
        private static float Unit => Screen1 * Mathf.Clamp(Store.Active.HudScale, MinScale, MaxScale);
        /// <summary>The verification label never goes below half, so it stays readable on a run video.</summary>
        // opacity fades a widget's background only; its text and graphics stay fully visible, so any widget can go to 0%
        private static float MinOpacity(string id) => 0f;
        private static float _bg = 1f; // the background opacity of the widget being drawn

        /// <summary>A widget's background panel, faded by its opacity. A border (the Practice Mod warning) stays solid.</summary>
        private static void Bg(Rect r, Color fill, float radius, Color? border = null)
        {
            fill.a *= _bg;
            // drawn into a texture, a see-through fill keeps only a² of its alpha: give it √a so it shows as a
            if (BehindMenu.Drawing) fill.a = Mathf.Sqrt(fill.a);
            if (fill.a < 0.004f && !border.HasValue) return;
            Theme.Box(r, fill, radius, border);
        }
        private static float OpacityOf(string id, WidgetPlace w) => Mathf.Clamp(w.Opacity, MinOpacity(id), 1f);

        private static float UnitOf(WidgetPlace w) => Unit * Mathf.Clamp(w.Scale, MinScale, MaxScale);

        private static Color Slash => Theme.SlashGrey;
        private static readonly Color Ink = new Color(0x0E / 255f, 0x1A / 255f, 0x12 / 255f);

        public static void Update()
        {
            _in = GameHooks.Read();
            InputViewer.Tick(_in);
            float now = Time.unscaledTime;
            _trail.Enqueue((now, new Vector2(_in.MoveX, _in.MoveY)));
            while (_trail.Count > 0 && now - _trail.Peek().t > 0.25f) _trail.Dequeue();
            if (Editing) EditKeys();
        }

        // ---------- sizes ----------

        private static Vector2 BaseSize(string id, WidgetPlace w)
        {
            switch (id)
            {
                case Ids.Fps: return w.Style == "full" ? new Vector2(196, 114) : new Vector2(196, 56);
                case Ids.Grabs: return w.Style == "splits" ? new Vector2(160, 20 + 6 * 17 + 6) : new Vector2(196, 42);
                case Ids.Pods: return w.Style == "number" ? new Vector2(196, 42) : w.Style == "full" ? new Vector2(196, 58 + PodRows().Count * 16 + 6) : new Vector2(196, 58);
                case Ids.Attempts: return new Vector2(196, 68);
                case Ids.Times: return new Vector2(262, 20 + ((w.Style == "full" ? GameHooks.ChapterCount : 5) + 2) * 17 + 8);
                case Ids.Inputs: return InputViewer.Size(InputStyle(w));
                case Ids.Toast: return new Vector2(300, 36);
                case Ids.Label: return new Vector2(Theme.Measure(LabelText(w), 11, false, true).x + 16, 20);
                default: return new Vector2(196, 42);
            }
        }

        private static Rect RectOf(string id)
        {
            var w = Store.Active.W(id);
            var s = BaseSize(id, w) * UnitOf(w);
            float x = Mathf.Clamp(w.X * Screen.width, 0, Mathf.Max(0, Screen.width - s.x));
            float y = Mathf.Clamp(w.Y * Screen.height, 0, Mathf.Max(0, Screen.height - s.y));
            return new Rect(x, y, s.x, s.y);
        }

        // ---------- drawing ----------

        public static void Draw()
        {
            var p = Store.Active;
            bool streamingHide = Store.Settings.StreamFiles && Store.Settings.HideOverlaysWhenStreaming;
            // building a level in the GTW Level Editor: nothing shows (not even the label) until you play it
            if (!Editing && Store.Settings.HideInLevelEditor && LevelEditorLink.Editing) return;
            // the opening, title and loading screens show only the verification label (and the FPS-switch message)
            bool outOfPlay = !Editing && GameHooks.OutOfPlay;
            // the game's pause and settings menus: nothing is drawn over them; the overlays go on a layer behind instead
            if (!Editing && Pause.GameMenuShown && !BehindMenu.Drawing) return;
            foreach (var id in Ids.All)
            {
                var w = p.W(id);
                bool show = Editing ? w.On || id == _selected : w.On && (!HideAll && !streamingHide && !outOfPlay || id == Ids.Label);
                if (id == Ids.Toast) show = Editing ? p.ToastOnSwitch || id == _selected : p.ToastOnSwitch && Toast.Visible && !HideAll;
                if (!show) continue;
                var old = GUI.color;
                _bg = OpacityOf(id, w);
                // in the layout editor, widgets that are switched off show faded as a whole
                float alpha = Editing && (id == Ids.Toast ? !p.ToastOnSwitch : !w.On) ? 0.4f : 1f;
                GUI.color = new Color(old.r, old.g, old.b, old.a * alpha);
                DrawWidget(id, w, RectOf(id), UnitOf(w));
                GUI.color = old;
                _bg = 1f;
            }
            if (!Editing && !Store.Settings.MenuSeen && !Menu.Open) MenuHint();
            if (Editing) DrawEditor();
        }

        /// <summary>Shown on the label while the Practice Mod is loaded: runs made with it don't count for the leaderboard.</summary>
        public const string PracticeTag = "PRACTICE MOD ON";

        public static string LabelText(WidgetPlace w)
        {
            string practice = OtherMods.PracticeLoaded ? " · " + PracticeTag : "";
            if (w.Style == "short")
            {
                string v = string.Join(".", Plugin.Version.Split('.').Take(2));
                string cap = Fps.PrevCap >= 0 && Fps.ChangedAt >= 0 ? $"{Cap(Fps.PrevCap)}→{Fps.CapText}" : Fps.CapText;
                string at = Fps.ChangedAt >= 0 ? $" @ {(int)(Fps.ChangedAt / 60):00}:{(int)(Fps.ChangedAt % 60):00}" : "";
                return $"ST {v} · cap {cap}{at}{practice}";
            }
            return $"SpeedrunTools {Plugin.Version} · cap {Fps.CapText} · {Store.Active.Name}{practice}";
        }

        private static void LabelWidget(WidgetPlace w, Rect r, float u)
        {
            string text = LabelText(w);
            bool practice = OtherMods.PracticeLoaded;
            Bg(r, new Color(0f, 0f, 0f, 0.6f), Mathf.Round(4 * u), practice ? Theme.Bad : (Color?)null);
            if (practice) text = text.Replace(PracticeTag, $"<color=#{ColorUtility.ToHtmlStringRGB(Theme.Bad)}>{PracticeTag}</color>");
            Theme.Write(new Rect(r.x + 8 * u, r.y, r.width, r.height), text, Theme.Soft, 11 * u, TextAnchor.MiddleLeft, false, true);
        }

        private static string Cap(int c) => c < 0 ? "game" : c == 0 ? "off" : c.ToString();

        private static string Signed(int d) => d > 0 ? "+" + d : d.ToString();

        private static void DrawWidget(string id, WidgetPlace w, Rect r, float u)
        {
            switch (id)
            {
                case Ids.Fps: FpsWidget(w, r, u); break;
                case Ids.Grabs: if (w.Style == "splits") Splits(r, u); else Grabs(r, u); break;
                case Ids.Pods: Pods(w, r, u); break;
                case Ids.Attempts: Attempts(r, u); break;
                case Ids.Times: Times(w, r, u); break;
                case Ids.Label: LabelWidget(w, r, u); break;
                case Ids.Toast: ToastWidget(r, u); break;
                case Ids.Inputs: InputViewer.Draw(r, u, InputStyle(w), _in, _trail); break;
            }
        }

        private static void FpsWidget(WidgetPlace w, Rect r, float u)
        {
            Bg(r, Theme.Hud, Mathf.Round(8 * u));
            string cur = Fps.Current > 0 ? Mathf.RoundToInt(Fps.Current).ToString() : "--";
            string low = Fps.Low < float.MaxValue ? Mathf.RoundToInt(Fps.Low).ToString() : "--";
            bool dipped = Fps.Cap > 0 && Fps.Low < Fps.Cap - 2;
            float x = r.x + 12 * u;

            if (w.Style != "full")
            {
                var big = Theme.Measure(cur, 34 * u, true, true);
                Theme.Write(new Rect(x, r.y, big.x, r.height), cur, Theme.Text, 34 * u, TextAnchor.MiddleLeft, true, true);
                Theme.Write(new Rect(x + big.x + 5 * u, r.y + 4 * u, 40 * u, r.height), "FPS", Theme.Dim, 13 * u, TextAnchor.MiddleLeft, true);
                var right = new Rect(r.x, r.y + 10 * u, r.width - 12 * u, 18 * u);
                Theme.Write(right, "cap " + Fps.CapText, Theme.Dim, 12 * u, TextAnchor.MiddleRight);
                right.y += 17 * u;
                Theme.Write(right, "low " + low, dipped ? Theme.Warn : Theme.Dim, 12 * u, TextAnchor.MiddleRight);
                return;
            }

            // full: number row, lows row, frame-time graph
            float y = r.y + 10 * u;
            var b2 = Theme.Measure(cur, 30 * u, true, true);
            Theme.Write(new Rect(x, y, b2.x, 34 * u), cur, Theme.Text, 30 * u, TextAnchor.MiddleLeft, true, true);
            Theme.Write(new Rect(x + b2.x + 5 * u, y + 4 * u, 40 * u, 34 * u), "FPS", Theme.Dim, 12 * u, TextAnchor.MiddleLeft, true);
            Theme.Write(new Rect(r.x, y + 4 * u, r.width - 12 * u, 34 * u), "cap " + Fps.CapText, Theme.Dim, 11 * u, TextAnchor.MiddleRight);
            y += 34 * u + 6 * u;
            float cw = (r.width - 24 * u) / 3f;
            Theme.Write(new Rect(x, y, cw, 14 * u), "low " + low, dipped ? Theme.Warn : Theme.Dim, 11 * u, TextAnchor.MiddleLeft, false, true);
            Theme.Write(new Rect(x + cw, y, cw, 14 * u), "1% " + (Fps.OnePercentLow > 0 ? Mathf.RoundToInt(Fps.OnePercentLow).ToString() : "--"), Theme.Dim, 11 * u, TextAnchor.MiddleCenter, false, true);
            Theme.Write(new Rect(x + cw * 2, y, cw, 14 * u), Fps.FrameMs.ToString("0.0") + " ms", Theme.Dim, 11 * u, TextAnchor.MiddleRight, false, true);
            y += 14 * u + 6 * u;

            // the dashed line is the cap's frame time (or 16.7 ms) at two thirds of the height
            var g = new Rect(x, y, r.width - 24 * u, 36 * u);
            float target = Fps.Cap > 0 ? 1000f / Fps.Cap : 16.7f;
            float ty = g.y + g.height * (24f / 36f);
            for (float dx = 0; dx < g.width; dx += 8 * u)
                Theme.Fill(new Rect(g.x + dx, ty, Mathf.Min(4 * u, g.width - dx), Mathf.Max(1f, 1f * u)), new Color(1f, 1f, 1f, 0.3f));
            var pts = Fps.GraphOrdered().ToArray();
            float step = g.width / (pts.Length - 1);
            float Y(float ms) => g.yMax - (g.yMax - ty) * Mathf.Max(0f, ms / target);
            for (int i = 1; i < pts.Length; i++)
            {
                if (pts[i - 1] <= 0f || pts[i] <= 0f) continue;
                var a = new Vector2(g.x + (i - 1) * step, Mathf.Max(g.y, Y(pts[i - 1])));
                var b = new Vector2(g.x + i * step, Mathf.Max(g.y, Y(pts[i])));
                Theme.Line(a, b, Theme.HudAccent, Mathf.Max(1f, 2f * u));
            }
        }

        private static void Grabs(Rect r, float u)
        {
            Bg(r, Theme.Hud, Mathf.Round(8 * u));
            Theme.Write(new Rect(r.x + 12 * u, r.y, 120 * u, r.height), "GRABS", Theme.Dim, 13 * u, TextAnchor.MiddleLeft, true);
            float right = r.xMax - 12 * u;
            var pb = RunStats.Pb;
            if (pb != null && pb.Grabs.Length > 0)
            {
                int c = Mathf.Clamp(GameHooks.Chapter, 0, pb.Grabs.Length - 1);
                int d = RunStats.Grabs - pb.Grabs.Take(c + 1).Sum();
                if (d != 0)
                {
                    string ds = Signed(d);
                    var m = Theme.Measure(ds, 14 * u, true, true);
                    Theme.Write(new Rect(right - m.x, r.y + 2 * u, m.x, r.height), ds, d > 0 ? Theme.Bad : Theme.Good, 14 * u, TextAnchor.MiddleLeft, true, true);
                    right -= m.x + 6 * u;
                }
            }
            Theme.Write(new Rect(r.x, r.y, right - r.x, r.height), RunStats.Grabs.ToString(), Theme.Text, 22 * u, TextAnchor.MiddleRight, true, true);
        }

        private static void Splits(Rect r, float u)
        {
            Bg(r, Theme.Hud, Mathf.Round(8 * u));
            var pb = RunStats.Pb;
            float rowH = 17 * u, cx = r.x + 12 * u, cw = r.width - 24 * u;
            float c1 = cw - (26 + 26 + 30) * u;
            float yy = r.y + 10 * u;
            void Row(string name, string run, string pbv, string d, Color dc, Color nameC, bool bold, bool header = false)
            {
                Theme.Write(new Rect(cx, yy, c1, rowH), Fit(name, 11 * u, bold, c1 - 4 * u), nameC, 11 * u, TextAnchor.MiddleLeft, bold);
                Theme.Write(new Rect(cx + c1, yy, 26 * u, rowH), run, header ? Theme.Muted : Theme.Text, 11 * u, TextAnchor.MiddleRight, bold || header, !header);
                Theme.Write(new Rect(cx + c1 + 26 * u, yy, 26 * u, rowH), pbv, Theme.Muted, 11 * u, TextAnchor.MiddleRight, header, !header);
                Theme.Write(new Rect(cx + c1 + 52 * u, yy, 30 * u, rowH), d, dc, 11 * u, TextAnchor.MiddleRight, true, !header);
                yy += rowH;
            }
            Row("GRABS", "RUN", "PB", "+/-", Theme.Muted, Theme.Dim, true, true);
            if (LevelEditorLink.CustomLevel)
            {
                // custom levels (Level Editor) have no splits or PB
                yy += 4 * u;
                Theme.Write(new Rect(cx, yy, cw, rowH * 2), "Custom level\nno splits or PB", Theme.Muted, 11 * u, TextAnchor.UpperLeft);
                yy = r.yMax - rowH - 8 * u;
                Row("Total", RunStats.Grabs.ToString(), "-", "", Theme.Muted, Theme.Text, true);
                return;
            }
            int n = GameHooks.SplitCount;
            int cur = Mathf.Clamp(GameHooks.Chapter, 0, n - 1);
            int from = Mathf.Clamp(cur - 3, 0, Mathf.Max(0, n - 4));
            for (int i = from; i < from + 4 && i < n; i++)
            {
                int run = RunStats.SplitGrabs[i];
                bool has = pb != null && i < pb.Grabs.Length;
                int d = has ? run - pb.Grabs[i] : 0;
                bool future = i > cur;
                Row(GameHooks.ChapterShort(i), future ? "" : run.ToString(), has ? pb.Grabs[i].ToString() : "-",
                    future || !has || d == 0 ? "" : Signed(d), d > 0 ? Theme.Bad : Theme.Good,
                    i == cur ? Theme.Text : future ? Theme.Muted : Theme.Soft, i == cur);
            }
            yy += 3 * u;
            Theme.Fill(new Rect(cx, yy - 2 * u, cw, Mathf.Max(1f, 1f * u)), new Color(1f, 1f, 1f, 0.15f));
            int pbTot = pb != null ? pb.Grabs.Take(cur + 1).Sum() : 0;
            int td = RunStats.Grabs - pbTot;
            Row("Total", RunStats.Grabs.ToString(), pb != null ? pbTot.ToString() : "-", pb == null || td == 0 ? "" : Signed(td), td > 0 ? Theme.Bad : Theme.Good, Theme.Text, true);
        }

        /// <summary>
        /// Split times: this run's time per split against your best, and how many times you've finished / started
        /// each split. A new best shows gold. The last row is your sum of best.
        /// </summary>
        private static void Times(WidgetPlace w, Rect r, float u)
        {
            Bg(r, Theme.Hud, Mathf.Round(8 * u));
            float rowH = 17 * u, cx = r.x + 12 * u, cw = r.width - 24 * u;
            float wName = 38 * u, wTime = 56 * u, wBest = 56 * u, wDelta = 48 * u;
            float yy = r.y + 10 * u;
            void Row(string name, string time, string best, string delta, string tries, Color nameC, Color timeC, Color deltaC, bool bold, bool header = false)
            {
                float x = cx;
                Theme.Write(new Rect(x, yy, wName, rowH), name, nameC, 11 * u, TextAnchor.MiddleLeft, bold || header); x += wName;
                Theme.Write(new Rect(x, yy, wTime, rowH), time, header ? Theme.Muted : timeC, 11 * u, TextAnchor.MiddleRight, bold || header, !header); x += wTime;
                Theme.Write(new Rect(x, yy, wBest, rowH), best, Theme.Muted, 11 * u, TextAnchor.MiddleRight, header, !header); x += wBest;
                Theme.Write(new Rect(x, yy, wDelta, rowH), delta, header ? Theme.Muted : deltaC, 11 * u, TextAnchor.MiddleRight, true, !header); x += wDelta;
                Theme.Write(new Rect(x, yy, cx + cw - x, rowH), tries, Theme.Muted, 11 * u, TextAnchor.MiddleRight, header, !header);
                yy += rowH;
            }
            Row("SPLIT", "TIME", "BEST", "+/-", "DONE", Theme.Dim, Theme.Muted, Theme.Muted, true, true);
            if (LevelEditorLink.CustomLevel || GameHooks.DoinklerPortfolio)
            {
                yy += 4 * u;
                Theme.Write(new Rect(cx, yy, cw, rowH), "Not tracked in this mode", Theme.Muted, 11 * u);
                return;
            }
            var rec = SplitTimes.Record();
            int n = GameHooks.ChapterCount;
            int cur = Mathf.Clamp(SplitTimes.Current >= 0 ? SplitTimes.Current : GameHooks.Chapter, 0, n - 1);
            int rows = w.Style == "full" ? n : 5;
            int from = rows >= n ? 0 : Mathf.Clamp(cur - 3, 0, Mathf.Max(0, n - rows));
            for (int i = from; i < from + rows && i < n; i++)
            {
                bool future = i > cur, now = i == cur;
                float t = future ? 0f : GameHooks.LevelSeconds(i);
                float best = rec.Best[i];
                bool gold = SplitTimes.GoldThisRun[i];
                string delta = "";
                Color dc = Theme.Good;
                if (!future && t > 0f && best > 0f && !gold)
                {
                    float d = t - best;
                    // the running split only shows a delta once it's behind (ahead isn't known until it ends)
                    if (!now || d > 0f) { delta = SplitTimes.Delta(d); dc = d > 0f ? Theme.Bad : Theme.Good; }
                }
                if (gold) { delta = "best"; dc = Theme.Warn; }
                Row(GameHooks.ChapterShort(i), future || t <= 0f ? "" : SplitTimes.Format(t), SplitTimes.Format(best), delta,
                    $"{rec.Finished[i]}/{rec.Started[i]}",
                    now ? Theme.Text : future ? Theme.Muted : Theme.Soft, gold ? Theme.Warn : Theme.Text, dc, now);
            }
            yy += 3 * u;
            Theme.Fill(new Rect(cx, yy - 2 * u, cw, Mathf.Max(1f, 1f * u)), new Color(1f, 1f, 1f, 0.15f));
            Row("SoB", "", SplitTimes.Format(rec.SumOfBest), rec.Complete ? "" : rec.WithBest + "/" + rec.Best.Length, "", Theme.Text, Theme.Text, Theme.Muted, true);
        }

        /// <summary>Cuts a name with "…" so it fits a column (long chapter names in the splits table).</summary>
        private static string Fit(string text, float size, bool bold, float width)
        {
            if (Theme.Measure(text, size, bold).x <= width) return text;
            for (int n = text.Length - 1; n > 1; n--)
            {
                string t = text.Substring(0, n).TrimEnd() + "…";
                if (Theme.Measure(t, size, bold).x <= width) return t;
            }
            return text.Substring(0, 1);
        }

        private static readonly List<int> _podRows = new List<int>();

        /// <summary>The splits listed in the full podcast style: those with podcasts to get, plus any where one was heard anyway.</summary>
        private static List<int> PodRows()
        {
            _podRows.Clear();
            for (int s = 0; s < Podcasts.Splits; s++)
                if (Podcasts.TargetOf(s) > 0 || Podcasts.HeardIn(s) > 0) _podRows.Add(s);
            return _podRows;
        }

        private static void Pods(WidgetPlace w, Rect r, float u)
        {
            Bg(r, Theme.Hud, Mathf.Round(8 * u));
            int n = GameHooks.Podcasts, total = GameHooks.PodcastTotal;
            float top = w.Style == "number" ? r.height : 42 * u;
            Theme.Write(new Rect(r.x + 12 * u, r.y, 120 * u, top), "PODCASTS", Theme.Dim, 13 * u, TextAnchor.MiddleLeft, true);
            if (GameHooks.Doinkler)
            {
                // the Doinkler levels have no podcasts: say so rather than show the main game's
                Theme.Write(new Rect(r.x + 12 * u, r.y, r.width - 24 * u, top), "None in Doinkler", Theme.Muted, 12 * u, TextAnchor.MiddleRight);
                return;
            }
            string of = "/" + total;
            var m = Theme.Measure(of, 16 * u, true, true);
            Theme.Write(new Rect(r.xMax - 12 * u - m.x, r.y + 2 * u, m.x, top), of, Slash, 16 * u, TextAnchor.MiddleLeft, true, true);
            Theme.Write(new Rect(r.x, r.y, r.width - 12 * u - m.x - 1 * u, top), n.ToString(), Theme.Text, 22 * u, TextAnchor.MiddleRight, true, true);
            if (w.Style == "number") return;
            var bar = new Rect(r.x + 12 * u, r.y + 44 * u, r.width - 24 * u, 4 * u);
            if (w.Style == "full")
            {
                // one row per split with podcasts: heard while that split was current / its number, and what's left
                int cur = GameHooks.DoinklerSpecial ? -1 : GameHooks.Chapter;
                float y = r.y + 56 * u;
                foreach (int s in PodRows())
                {
                    var (heard, target) = Podcasts.InSplit(s);
                    int left = Mathf.Max(0, target - heard);
                    bool now = s == cur;
                    var row = new Rect(r.x + 12 * u, y, r.width - 24 * u, 16 * u);
                    if (now) Theme.Box(new Rect(r.x + 6 * u, y, r.width - 12 * u, 16 * u), new Color(1f, 1f, 1f, 0.08f), Mathf.Round(3 * u));
                    Theme.Write(row, GameHooks.ChapterShort(s), now ? Theme.Text : Theme.Dim, 12 * u, TextAnchor.MiddleLeft, true, true);
                    Theme.Write(new Rect(row.x + 42 * u, y, 50 * u, row.height), $"{heard}/{target}", left == 0 ? Theme.Good : Theme.Text, 12 * u, TextAnchor.MiddleLeft, false, true);
                    Theme.Write(row, left == 0 ? "done" : left + " left", left == 0 ? Theme.Good : now ? Theme.Text : Theme.Muted, 12 * u, TextAnchor.MiddleRight, false, true);
                    y += 16 * u;
                }
            }
            Theme.Box(bar, new Color(1f, 1f, 1f, 0.15f), Mathf.Round(2 * u));
            float f = Mathf.Clamp01(n / (float)Mathf.Max(1, total));
            if (f > 0f) Theme.Box(new Rect(bar.x, bar.y, Mathf.Max(bar.height, bar.width * f), bar.height), Theme.HudAccent, Mathf.Round(2 * u));
        }

        private static void Attempts(Rect r, float u)
        {
            Bg(r, Theme.Hud, Mathf.Round(8 * u));
            var top = new Rect(r.x + 12 * u, r.y + 8 * u, r.width - 24 * u, 32 * u);
            Theme.Write(top, "ATTEMPT", Theme.Dim, 12 * u, TextAnchor.MiddleLeft, true);
            Theme.Write(top, "#" + Store.Active.Attempts, Theme.Text, 24 * u, TextAnchor.MiddleRight, true, true);
            Theme.Write(new Rect(r.x + 12 * u, r.yMax - 26 * u, r.width - 24 * u, 18 * u),
                $"today {RunStats.Today}  /  finished {RunStats.Finished}", Theme.Muted, 11 * u);
        }

        private static void ToastWidget(Rect r, float u)
        {
            bool sample = Editing && !Toast.Visible;
            string title = sample ? "FPS CAP: 144" : Toast.Title;
            string detail = sample ? "Preset 2" : Toast.Detail;
            var tm = Theme.Measure(title, 15 * u, true, true);
            var dm = string.IsNullOrEmpty(detail) ? Vector2.zero : Theme.Measure(detail, 13 * u);
            float gap = dm.x > 0 ? 10 * u : 0;
            float w = 14 * u + tm.x + gap + dm.x + 14 * u;
            var pill = new Rect(r.center.x - w / 2f, r.y, w, r.height);
            Bg(pill, new Color(18 / 255f, 20 / 255f, 26 / 255f, 0.88f), Mathf.Round(8 * u));
            Theme.Write(new Rect(pill.x + 14 * u, pill.y, tm.x, pill.height), title, Theme.Secondary, 15 * u, TextAnchor.MiddleLeft, true, true);
            if (dm.x > 0) Theme.Write(new Rect(pill.x + 14 * u + tm.x + gap, pill.y, dm.x, pill.height), detail, Theme.Dim, 13 * u);
        }

        /// <summary>The "F1 / hold Select: tools menu" pill in the bottom-right, until the menu has been opened once.</summary>
        private static void MenuHint()
        {
            float u = Screen1;
            var s = Store.Settings;
            string pad = s.MenuPad.Keys.Count == 1 ? "hold " + s.MenuPad : s.MenuPad.ToString();
            string text = $"{s.MenuKey} / {pad}: tools menu";
            var m = Theme.Measure(text, 12 * u);
            var r = new Rect(Screen.width - 16 * u - m.x - 20 * u, Screen.height - 74 * u - 26 * u, m.x + 20 * u, 26 * u);
            Theme.Box(r, new Color(0f, 0f, 0f, 0.6f), Mathf.Round(6 * u));
            Theme.Write(r, text, Theme.Soft, 12 * u, TextAnchor.MiddleCenter);
        }

        private static string InputStyle(WidgetPlace w)
        {
            if (w.Style == "sticks" || w.Style == "keys" || w.Style == "bars") return w.Style;
            return _in.Controller ? "sticks" : "keys";
        }

        // ---------- the layout editor ----------

        private static Rect _inspector, _pill; // in screen pixels
        private static GUIStyle _arrow, _sizeText;

        public static void StartEditing()
        {
            _before = Store.Active.Widgets.ToDictionary(kv => kv.Key, kv => new WidgetPlace { On = kv.Value.On, X = kv.Value.X, Y = kv.Value.Y, Scale = kv.Value.Scale, Opacity = kv.Value.Opacity, Style = kv.Value.Style });
            Editing = true;
            _dragging = _resizing = false;
            if (!Store.Active.W(_selected).On) _selected = Ids.All.FirstOrDefault(id => Store.Active.W(id).On) ?? Ids.Fps;
        }

        private static void DrawEditor()
        {
            float u1 = Screen1;
            // grid and guides
            float g = 32f * u1;
            var gc = new Color(1f, 1f, 1f, 0.06f);
            for (float x = 0; x < Screen.width; x += g) Theme.Fill(new Rect(x, 0, 1, Screen.height), gc);
            for (float y = 0; y < Screen.height; y += g) Theme.Fill(new Rect(0, y, Screen.width, 1), gc);
            if (_guideV) Theme.Fill(new Rect(Screen.width / 2f - 1, 0, 2, Screen.height), Theme.Pink);
            if (_guideH) Theme.Fill(new Rect(0, Screen.height / 2f - 1, Screen.width, 2), Theme.Pink);

            foreach (var id in Ids.All)
            {
                var w = Store.Active.W(id);
                bool on = id == Ids.Toast ? Store.Active.ToastOnSwitch : w.On;
                if (!on && id != _selected) continue;
                var r = RectOf(id);
                var o = new Rect(r.x - 4, r.y - 4, r.width + 8, r.height + 8);
                bool sel = id == _selected;
                Theme.Dashed(o, sel ? Theme.Warn : new Color(1f, 1f, 1f, 0.35f), sel ? 2f : 1f, 6f);
                if (!sel) continue;
                string chip = $"{Ids.Name(id)} · {Mathf.RoundToInt(w.Scale * 100)}%{(on ? "" : " · hidden")}";
                var cs = Theme.Measure(chip, 11 * u1, true);
                var cr = new Rect(o.x, o.y - 26 * u1 + 4, cs.x + 16 * u1, 20 * u1);
                if (cr.y < 0) cr.y = o.yMax + 6 * u1;
                Theme.Box(cr, Theme.Warn, Mathf.Round(4 * u1));
                Theme.Write(cr, chip, new Color(0x1A / 255f, 0x14 / 255f, 0x08 / 255f), 11 * u1, TextAnchor.MiddleCenter, true);
                var h = Handle(r);
                Theme.Box(new Rect(h.x - 2, h.y - 2, h.width + 4, h.height + 4), Theme.EditorBg, 5);
                Theme.Box(h, Theme.Warn, 3);
            }

            Inspector();
            Mouse();
        }

        /// <summary>The top pill and the bottom inspector, drawn at the menu's scale.</summary>
        private static void Inspector()
        {
            if (_arrow == null || _arrow.font != Theme.Sans)
            {
                _arrow = new GUIStyle(Theme.BtnSmall) { fontSize = 18, padding = new RectOffset(0, 0, 0, 0) };
                _sizeText = new GUIStyle(Theme.MonoBold) { alignment = TextAnchor.MiddleCenter, fontSize = 15 };
            }
            float s = Menu.Scale;
            float sw = Screen.width / s, sh = Screen.height / s;
            const float H = 112f;
            // dock at the top when the selected widget is under the panel, or when the panel would hide more widget area at the bottom
            var sel = RectOf(_selected);
            float bandH = (H + 12) * s;
            bool top = sel.yMax > Screen.height - bandH;
            if (!top && sel.y >= bandH) // never cover the selected widget
            {
                float under = 0f, over = 0f;
                foreach (var id in Ids.All)
                {
                    bool on = id == Ids.Toast ? Store.Active.ToastOnSwitch : Store.Active.W(id).On;
                    if (!on) continue;
                    var r = RectOf(id);
                    under += r.width * Mathf.Max(0f, r.yMax - Mathf.Max(r.y, Screen.height - bandH));
                    over += r.width * Mathf.Max(0f, Mathf.Min(r.yMax, bandH) - r.y);
                }
                top = under > over;
            }
            var area = top ? new Rect(0, 0, sw, H) : new Rect(0, sh - H, sw, H);
            _inspector = new Rect(area.x * s, area.y * s, area.width * s, area.height * s);

            var old = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));

            // the top pill
            _pill = Rect.zero;
            if (!top)
            {
                const string text = "Layout mode · drag a widget to move it · drag its corner to resize";
                var m = Theme.Measure(text, 13);
                var pr = new Rect(sw / 2f - m.x / 2f - 16, 14, m.x + 32, 32);
                Theme.Box(pr, new Color(18 / 255f, 20 / 255f, 26 / 255f, 0.9f), 8);
                Theme.Write(pr, text, Theme.Text, 13, TextAnchor.MiddleCenter);
                _pill = new Rect(pr.x * s, pr.y * s, pr.width * s, pr.height * s);
            }

            Theme.Fill(area, Theme.EditorBg);
            Theme.Fill(new Rect(area.x, top ? area.yMax - 1 : area.y, area.width, 1), Theme.Divider);
            var w = Store.Active.W(_selected);
            float x = 22, y = area.y + 14, rowH = 44;

            // name and position
            Theme.Write(new Rect(x, y - 2, 240, 26), Ids.Name(_selected), Theme.Text, 16, TextAnchor.MiddleLeft, true);
            Theme.Write(new Rect(x, y + 20, 240, 22), $"X {Mathf.RoundToInt(w.X * 100)}%  Y {Mathf.RoundToInt(w.Y * 100)}%", Theme.Muted, 12, TextAnchor.MiddleLeft, false, true);
            x += 165;

            // widths come from the text, so the game's wider font doesn't spill out of the controls
            float LabelW(string t) => Theme.Measure(t, 13).x + 8;
            float BtnW(string t, GUIStyle st, float min) => Mathf.Max(min, st.CalcSize(new GUIContent(t)).x + 24);

            // size and opacity: label, −, value, +
            void Stepper(string label, string value, System.Action down, System.Action up)
            {
                float labelW = LabelW(label);
                Theme.Write(new Rect(x, y, labelW, rowH), label, Theme.Dim, 13);
                x += labelW;
                if (GUI.Button(new Rect(x, y, 40, rowH), "−", _arrow)) down();
                x += 40;
                GUI.Label(new Rect(x, y, 54, rowH), value, _sizeText);
                x += 54;
                if (GUI.Button(new Rect(x, y, 40, rowH), "+", _arrow)) up();
                x += 40 + 18;
            }
            Stepper("Size", Mathf.RoundToInt(w.Scale * 100) + "%", () => Resize(-0.1f), () => Resize(0.1f));
            Stepper("Opacity", Mathf.RoundToInt(OpacityOf(_selected, w) * 100) + "%", () => Fade(-0.1f), () => Fade(0.1f));

            // snap to a corner or edge
            float snapW = LabelW("Snap to");
            Theme.Write(new Rect(x, y, snapW, rowH), "Snap to", Theme.Dim, 13);
            x += snapW;
            string[] arrows = { "↖", "↑", "↗", "↙", "↘" };
            for (int i = 0; i < arrows.Length; i++)
            {
                if (GUI.Button(new Rect(x, y, 36, rowH), arrows[i], _arrow)) Anchor(i);
                x += 36 + 4;
            }
            x += 10;

            var snapStyle = Snap ? Theme.PrimarySmall : Theme.BtnSmall;
            float toggleW = BtnW("Snap: off", snapStyle, 90); // sized for the longer label, so it doesn't jump
            if (GUI.Button(new Rect(x, y, toggleW, rowH), Snap ? "Snap: on" : "Snap: off", snapStyle)) Snap = !Snap;
            x += toggleW + 6;
            if (GUI.Button(new Rect(x, y, BtnW("Reset", Theme.BtnSmall, 64), rowH), "Reset", Theme.BtnSmall))
            {
                var d = Defaults.Widget(_selected);
                w.X = d.X; w.Y = d.Y; w.Scale = 1f; w.Opacity = 1f;
                Store.MarkProfile();
            }
            float saveW = BtnW("Save layout", Theme.PrimarySmall, 124), cancelW = BtnW("Cancel", Theme.BtnSmall, 80);
            if (GUI.Button(new Rect(sw - 22 - saveW, y, saveW, rowH), "Save layout", Theme.PrimarySmall)) Finish(true);
            if (GUI.Button(new Rect(sw - 22 - saveW - 8 - cancelW, y, cancelW, rowH), "Cancel", Theme.BtnSmall)) Finish(false);

            Theme.Write(new Rect(22, y + rowH + 10, sw - 44, 22),
                "Click a widget to select it · [ ] next widget · arrows nudge (Shift: ×10) · wheel resizes · Enter save · Ctrl+Z cancel      " + (Pad.PlayStation ? "Pad: R1 next · stick moves · Square/Triangle size · Cross save · Circle cancel" : "Pad: RB next · stick moves · X/Y size · A save · B cancel"),
                Theme.Muted, 12);
            GUI.matrix = old;
        }

        private static void Anchor(int i)
        {
            var w = Store.Active.W(_selected);
            var size = RectOf(_selected).size;
            float m = 16f * Screen1;
            float left = m, right = Screen.width - m - size.x, mid = (Screen.width - size.x) / 2f;
            float topY = m, bottom = Screen.height - m - size.y;
            Vector2 p;
            switch (i)
            {
                case 0: p = new Vector2(left, topY); break;
                case 1: p = new Vector2(mid, topY); break;
                case 2: p = new Vector2(right, topY); break;
                case 3: p = new Vector2(left, bottom); break;
                default: p = new Vector2(right, bottom); break;
            }
            w.X = p.x / Screen.width;
            w.Y = p.y / Screen.height;
            Store.MarkProfile();
        }

        /// <summary>Leaves the layout editor and goes back to the menu; <paramref name="save"/> false puts the layout back.</summary>
        private static void Finish(bool save)
        {
            if (!save && _before != null)
            {
                foreach (var kv in _before)
                {
                    var w = Store.Active.W(kv.Key);
                    w.On = kv.Value.On; w.X = kv.Value.X; w.Y = kv.Value.Y; w.Scale = kv.Value.Scale; w.Opacity = kv.Value.Opacity; w.Style = kv.Value.Style;
                }
                Store.MarkProfile();
            }
            _before = null;
            Editing = false;
            _dragging = _resizing = false;
            _guideV = _guideH = false;
            Store.Flush();
            Menu.Open = true;
            Ui.ResetFocus();
        }

        private static Rect Handle(Rect r) => new Rect(r.xMax + 4 - 8, r.yMax + 4 - 8, 16, 16);

        private static void Mouse()
        {
            var e = Event.current;
            var m = e.mousePosition;
            if (e.type == EventType.MouseDown && e.button == 0 && !_inspector.Contains(m) && !_pill.Contains(m))
            {
                var sel = RectOf(_selected);
                if (Handle(sel).Contains(m)) { _resizing = true; _startScale = Store.Active.W(_selected).Scale; _startX = m.x; e.Use(); return; }
                foreach (var id in Ids.All.Reverse())
                {
                    var w = Store.Active.W(id);
                    bool on = id == Ids.Toast ? Store.Active.ToastOnSwitch : w.On;
                    if (!on && id != _selected) continue;
                    var r = RectOf(id);
                    if (!r.Contains(m)) continue;
                    _selected = id;
                    _dragging = true;
                    _grabOffset = m - r.position;
                    e.Use();
                    return;
                }
            }
            else if (e.type == EventType.MouseDrag && (_dragging || _resizing))
            {
                var w = Store.Active.W(_selected);
                if (_dragging) Place(_selected, m - _grabOffset);
                else
                {
                    var bs = BaseSize(_selected, w) * Unit;
                    float s = (bs.x * _startScale + (m.x - _startX)) / bs.x;
                    if (Snap) s = Mathf.Round(s * 20f) / 20f;
                    w.Scale = Mathf.Clamp(s, MinScale, MaxScale);
                }
                Store.MarkProfile();
                e.Use();
            }
            else if (e.type == EventType.MouseUp && (_dragging || _resizing))
            {
                _dragging = _resizing = false;
                _guideV = _guideH = false;
                e.Use();
            }
        }

        private static void Place(string id, Vector2 topLeft)
        {
            var w = Store.Active.W(id);
            var size = RectOf(id).size;
            float x = topLeft.x, y = topLeft.y;
            _guideV = _guideH = false;
            if (Snap)
            {
                float g = 8f * Screen1, edge = 16f * Screen1;
                x = Mathf.Round(x / g) * g;
                y = Mathf.Round(y / g) * g;
                if (Mathf.Abs(x + size.x / 2f - Screen.width / 2f) < 12f) { x = Screen.width / 2f - size.x / 2f; _guideV = true; }
                if (Mathf.Abs(y + size.y / 2f - Screen.height / 2f) < 12f) { y = Screen.height / 2f - size.y / 2f; _guideH = true; }
                if (x < edge * 1.5f) x = Mathf.Max(0, Mathf.Round(x / edge) * edge);
                if (y < edge * 1.5f) y = Mathf.Max(0, Mathf.Round(y / edge) * edge);
                if (Screen.width - (x + size.x) < edge * 1.5f) x = Screen.width - size.x - edge;
                if (Screen.height - (y + size.y) < edge * 1.5f) y = Screen.height - size.y - edge;
            }
            x = Mathf.Clamp(x, 0, Screen.width - size.x);
            y = Mathf.Clamp(y, 0, Screen.height - size.y);
            w.X = x / Screen.width;
            w.Y = y / Screen.height;
        }

        private static void Resize(float d)
        {
            var w = Store.Active.W(_selected);
            w.Scale = Mathf.Clamp(Mathf.Round((w.Scale + d) * 20f) / 20f, MinScale, MaxScale);
            Store.MarkProfile();
        }

        private static void Fade(float d)
        {
            var w = Store.Active.W(_selected);
            w.Opacity = Mathf.Clamp(Mathf.Round((OpacityOf(_selected, w) + d) * 10f) / 10f, MinOpacity(_selected), 1f);
            Store.MarkProfile();
        }

        private static void NextWidget(int dir)
        {
            int i = System.Array.IndexOf(Ids.All, _selected);
            _selected = Ids.All[(i + dir + Ids.All.Length) % Ids.All.Length];
        }

        /// <summary>Keyboard and pad controls of the layout editor (mouse is handled in OnGUI).</summary>
        private static void EditKeys()
        {
            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || Pad.Down(Pad.A)) { Finish(true); return; }
            // Esc would also open the game's pause menu, so the keyboard cancel is Ctrl+Z
            bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            if ((ctrl && Input.GetKeyDown(KeyCode.Z)) || Pad.Down(Pad.B)) { Finish(false); return; }
            if (Input.GetKeyDown(KeyCode.RightBracket) || Pad.Down(Pad.RB)) NextWidget(1);
            if (Input.GetKeyDown(KeyCode.LeftBracket) || Pad.Down(Pad.LB)) NextWidget(-1);
            if (Input.GetKeyDown(KeyCode.Equals) || Input.GetKeyDown(KeyCode.KeypadPlus) || Pad.Down(Pad.Y)) Resize(0.1f);
            if (Input.GetKeyDown(KeyCode.Minus) || Input.GetKeyDown(KeyCode.KeypadMinus) || Pad.Down(Pad.X)) Resize(-0.1f);
            float wheel = Input.mouseScrollDelta.y;
            if (wheel != 0f) Resize(wheel > 0 ? 0.05f : -0.05f);

            var r = RectOf(_selected);
            float step = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift) ? 10f : 1f;
            var nudge = Vector2.zero;
            if (Input.GetKeyDown(KeyCode.LeftArrow)) nudge.x -= step;
            if (Input.GetKeyDown(KeyCode.RightArrow)) nudge.x += step;
            if (Input.GetKeyDown(KeyCode.UpArrow)) nudge.y -= step;
            if (Input.GetKeyDown(KeyCode.DownArrow)) nudge.y += step;
            var stick = Pad.HasRewiredPad ? Pad.Stick() : GameHooks.MenuAxes(); // the game's UI axes move with the mouse too
            if (stick.sqrMagnitude > 0.04f) nudge += new Vector2(stick.x, -stick.y) * 400f * Screen1 * Time.unscaledDeltaTime;
            if (nudge != Vector2.zero)
            {
                bool snap = Snap; Snap = false; // nudges are exact
                Place(_selected, r.position + nudge);
                Snap = snap;
                Store.MarkProfile();
            }
        }
    }
}
