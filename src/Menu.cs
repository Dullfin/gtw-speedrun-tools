using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace SpeedrunTools
{
    /// <summary>
    /// The tools menu, laid out like the "Settings menu" board on the design canvas: a 980-wide panel with a
    /// header, six tabs and a footer, drawn at the board's proportions (1280×800) on any screen. Opened with the
    /// menu key or by holding Select. While it's open the game is dimmed, the cursor is free and the player and
    /// camera get no input.
    /// </summary>
    internal static class Menu
    {
        public static bool Open;
        private static string _tab = "overlays";
        /// <summary>The frame Esc closed the menu: the game mustn't also see that Esc and open its pause menu.</summary>
        public static int EscClosedAt = -10;
        private static Vector2 _scroll;
        private static float _selectHeldSince = -1f;
        private static bool _selectUsedForChord;

        private const float W = 980f, DefaultH = 717f, MinH = 420f, HeaderH = 70f, FooterH = 46f, NavW = 200f;
        private const float MinZoom = 0.6f, Grip = 20f;
        private static float H = DefaultH;
        private const float CW = 715f; // content column width
        private static float BodyH => H - HeaderH - FooterH - 2f;

        private static readonly string[] Tabs = { "overlays", "fps", "profiles", "obs", "theme", "binds" };
        private static readonly string[] TabNames = { "Overlays", "FPS switcher", "Profiles", "Stream (OBS)", "Theme", "Menu & binds" };

        // rebinding
        private static string _capturing, _clashSlot, _clashTab;
        private static bool _clashPad;
        private static Bind _clashBind;
        private static Action<Bind> _clashApply;
        private static OtherMods.Taken _clash;

        // other state
        private static string _opts;          // which overlay row has its options open
        private static string _editColour;    // "primary" / "secondary" while its picker is open
        private static string _hex;
        private static bool _renaming;
        private static string _rename = "";
        private static string _note;
        private static float _noteUntil;
        private static bool _dropOpen;
        private static Rect _dropRect, _listRect;

        private static GUIStyle _num, _fpsRow, _fpsRowOn, _tile, _hintLine, _rowLabel;

        // ---------- opening ----------

        public static void UpdateKeys()
        {
            var s = Store.Settings;
            if (Capture.Active) return;
            if (s.MenuKey.Pressed()) { Ui.PadMode = false; Toggle(); }

            // pad: hold the bind (Select by default) for 0.8 s; a chord made with it cancels
            if (s.MenuPad.Keys.Count == 1)
            {
                var k = s.MenuPad.Trigger;
                if (Pad.Down(k)) { _selectHeldSince = Time.unscaledTime; _selectUsedForChord = false; }
                if (Pad.Held(k))
                {
                    int other = Pad.AnyDown();
                    if (other >= 0 && Pad.Key(other) != k) _selectUsedForChord = true;
                    if (_selectHeldSince >= 0f && !_selectUsedForChord && Time.unscaledTime - _selectHeldSince > 0.8f) { _selectHeldSince = -1f; Ui.PadMode = true; Toggle(); }
                }
                else _selectHeldSince = -1f;
            }
            else if (s.MenuPad.Pressed()) { Ui.PadMode = true; Toggle(); }

            // Esc closes too; the game's own Esc (its pause menu) is held off for that frame, see EscClosedAt
            if (Open && Input.GetKeyDown(KeyCode.Escape)) { Toggle(); EscClosedAt = Time.frameCount; return; }
            // Start (Options) is the pad's Esc; unless the menu's own pad bind uses it, which then does the closing
            if (Open && Pad.Down(Pad.Start) && !s.MenuPad.Keys.Contains(Pad.Key(Pad.Start))) { Toggle(); EscClosedAt = Time.frameCount; return; }

            // B steps out of a tab's options to the tab list first, then closes
            if (Open && Pad.Down(Pad.B) && _clash == null) { if (Ui.TryEndEdit()) { } else if (Ui.InContent) Ui.BackToNav(); else Toggle(); }
        }

        public static void Toggle()
        {
            Open = !Open;
            if (Open)
            {
                Ui.ResetFocus();
                OtherMods.Load();
                if (!Store.Settings.MenuSeen) { Store.Settings.MenuSeen = true; Store.MarkSettings(); }
            }
            else { Capture.Cancel(); _capturing = null; _clash = null; _dropOpen = false; _renaming = false; _confirmPb = null; _moving = _sizing = false; Store.Flush(); }
        }

        /// <summary>Mouse wheel over the menu (IMGUI doesn't receive wheel events in this game).</summary>
        public static void Wheel()
        {
            if (!Open) return;
            float w = Input.mouseScrollDelta.y;
            if (w != 0f) _scroll.y = Mathf.Max(0f, _scroll.y - w * 60f);
        }

        private static void Note(string text) { _note = text; _noteUntil = Time.unscaledTime + 4f; }

        /// <summary>The board-to-screen scale every tools screen uses (the layout editor panel and the import dialog too).</summary>
        public static float Scale => Mathf.Min(Screen.width / 1280f, Screen.height / 800f);

        // moving and resizing the window
        private static bool _moving, _sizing;
        private static Vector2 _grab, _startPx;
        private static float _startZoom, _startH;
        private static float _lastHeaderClick = -1f;

        /// <summary>The largest zoom at which the window still fits the screen.</summary>
        private static float MaxZoom => Mathf.Max(MinZoom, Mathf.Min(Screen.width / (W * Scale), Screen.height / (MinH * Scale)));

        /// <summary>Drag the header to move the window, drag the corner grip to resize it (sideways: size, up/down: height); double-click the header to reset.</summary>
        private static void MoveAndResize(Rect win, float s)
        {
            var st = Store.Settings;
            var e = Event.current;
            var m = e.mousePosition;
            var grip = new Rect(win.xMax - Grip - 4, win.yMax - Grip - 4, Grip + 4, Grip + 4);
            var header = new Rect(win.x, win.y, win.width, HeaderH);
            var profile = new Rect(win.xMax - 22 - 220 - 80, win.y, 220 + 80 + 22, HeaderH); // the profile dropdown keeps its clicks
            if (e.type == EventType.MouseDown && e.button == 0)
            {
                if (grip.Contains(m))
                {
                    _sizing = true; _startPx = m * s; _startZoom = st.MenuZoom; _startH = H;
                    e.Use();
                }
                else if (header.Contains(m) && !profile.Contains(m))
                {
                    if (Time.unscaledTime - _lastHeaderClick < 0.35f) { st.MenuX = st.MenuY = -1f; st.MenuZoom = 1f; st.MenuHeight = DefaultH; Store.MarkSettings(); _lastHeaderClick = -1f; }
                    else { _moving = true; _grab = m - win.position; _lastHeaderClick = Time.unscaledTime; }
                    e.Use();
                }
            }
            else if (e.type == EventType.MouseDrag && (_moving || _sizing))
            {
                if (_moving)
                {
                    var p = (m - _grab) * s; // window top-left in screen pixels
                    st.MenuX = Mathf.Clamp01(p.x / Screen.width);
                    st.MenuY = Mathf.Clamp01(p.y / Screen.height);
                }
                else
                {
                    var d = m * s - _startPx; // pixels moved since the grab
                    st.MenuZoom = Mathf.Clamp(_startZoom + d.x / (W * Scale), MinZoom, MaxZoom);
                    st.MenuHeight = Mathf.Max(MinH, _startH + d.y / (Scale * st.MenuZoom));
                }
                e.Use();
            }
            else if (e.type == EventType.MouseUp && (_moving || _sizing))
            {
                _moving = _sizing = false;
                Store.MarkSettings();
                e.Use();
            }
        }

        private static void DrawGrip(Rect win)
        {
            var c = new Color(1f, 1f, 1f, _sizing ? 0.7f : 0.35f);
            for (int i = 1; i <= 3; i++)
            {
                float o = i * 5f;
                Theme.Line(new Vector2(win.xMax - 6 - o, win.yMax - 6), new Vector2(win.xMax - 6, win.yMax - 6 - o), c, 1.4f);
            }
        }

        // ---------- the window ----------

        public static void Draw()
        {
            if (!Open) return;
            Styles();
            var st = Store.Settings;
            st.MenuZoom = Mathf.Clamp(st.MenuZoom, MinZoom, MaxZoom); // a different resolution can make an old size too big
            float s = Scale * st.MenuZoom;
            var old = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
            float sw = Screen.width / s, sh = Screen.height / s;
            H = Mathf.Clamp(st.MenuHeight, MinH, Mathf.Max(MinH, sh));
            var e = Event.current;
            if (e.type == EventType.ScrollWheel) e.Use(); // handled in Wheel()

            // no dimming, so changes to the overlays show behind the window; it stays wholly on screen
            float x = st.MenuX < 0f ? sw / 2f - W / 2f : st.MenuX * sw;
            float y = st.MenuY < 0f ? sh / 2f - H / 2f : st.MenuY * sh;
            var win = new Rect(Mathf.Round(Mathf.Clamp(x, 0f, Mathf.Max(0f, sw - W))), Mathf.Round(Mathf.Clamp(y, 0f, Mathf.Max(0f, sh - H))), W, H);
            if (!_dropOpen) MoveAndResize(win, s);
            Theme.Box(win, Theme.Panel, 12);

            // an open profile list sits on top, so it takes clicks before anything under it
            if (_dropOpen && e.type == EventType.MouseDown)
            {
                if (_listRect.Contains(e.mousePosition))
                {
                    int i = Mathf.FloorToInt((e.mousePosition.y - _listRect.y - 4) / 36f);
                    if (i >= 0 && i < Store.Profiles.Count) Store.Use(Store.Profiles[i]);
                    _dropOpen = false;
                    e.Use();
                }
                else if (!_dropRect.Contains(e.mousePosition)) { _dropOpen = false; e.Use(); }
            }

            Ui.BeginFrame();
            Header(win);
            Theme.Fill(new Rect(win.x, win.y + HeaderH, W, 1), Theme.Divider);

            // tabs
            Ui.Region(Ui.Nav);
            GUILayout.BeginArea(new Rect(win.x, win.y + HeaderH + 1, NavW, BodyH));
            GUILayout.Space(14);
            for (int i = 0; i < Tabs.Length; i++)
            {
                string id = Tabs[i];
                GUILayout.BeginHorizontal(); GUILayout.Space(14);
                Ui.Button(TabNames[i], _tab == id ? Theme.TabOn : Theme.TabOff, () => { if (_tab != id) Ui.ForgetContent(); _tab = id; _scroll = Vector2.zero; _opts = null; _editColour = null; }, GUILayout.Width(NavW - 28));
                if (_tab == id) Ui.MarkActive();
                GUILayout.EndHorizontal();
                GUILayout.Space(6);
            }
            GUILayout.EndArea();
            Theme.Fill(new Rect(win.x + NavW, win.y + HeaderH + 1, 1, BodyH), Theme.Divider);

            // content
            Ui.Region(Ui.Content);
            GUILayout.BeginArea(new Rect(win.x + NavW + 1, win.y + HeaderH + 1, W - NavW - 1, BodyH));
            _scroll = GUILayout.BeginScrollView(_scroll, false, false, GUILayout.Width(W - NavW - 1), GUILayout.Height(BodyH));
            GUILayout.Space(20);
            // no stretching: spare height would otherwise go to the rows that centre their controls
            GUILayout.BeginHorizontal(GUILayout.ExpandHeight(false)); GUILayout.Space(26);
            GUILayout.BeginVertical(GUILayout.Width(CW), GUILayout.ExpandHeight(false));
            switch (_tab)
            {
                case "overlays": OverlaysTab(); break;
                case "fps": FpsTab(); break;
                case "profiles": ProfilesTab(); break;
                case "obs": ObsTab(); break;
                case "theme": ThemeTab(); break;
                case "binds": BindsTab(); break;
            }
            GUILayout.Space(20);
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
            GUILayout.FlexibleSpace(); // takes the spare height of short tabs (a spacer outweighs the rows' own centring space)
            if (Ui.FocusMoved && e.type == EventType.Repaint)
            {
                Ui.FocusMoved = false;
                var fr = Ui.FocusRect;
                if (fr.yMax > _scroll.y + BodyH - 20) _scroll.y = fr.yMax - BodyH + 20;
                else if (fr.y < _scroll.y + 10) _scroll.y = Mathf.Max(0, fr.y - 20);
            }
            GUILayout.EndScrollView();
            GUILayout.EndArea();

            Ui.Region(Ui.Header); // the profile list drops down from the header
            Footer(win);
            DrawGrip(win);
            if (_dropOpen) DropList();
            Ui.EndFrame();
            GUI.matrix = old;
        }

        private static void Styles()
        {
            if (_num != null && _num.font == Theme.Mono && _fpsRowOn.normal.background != null) return;
            _num = new GUIStyle(Theme.Plain) { font = Theme.Mono, fontSize = 15, fontStyle = FontStyle.Bold, fixedHeight = 40, alignment = TextAnchor.MiddleLeft, padding = new RectOffset(4, 4, 0, 0) };
            foreach (var st in new[] { _num.normal, _num.hover, _num.active }) st.textColor = Theme.Muted;
            _fpsRow = new GUIStyle(Theme.RowTight) { padding = new RectOffset(4, 4, 8, 8) };
            _fpsRowOn = new GUIStyle(Theme.RowTightOn) { padding = new RectOffset(4, 4, 8, 8) };
            _tile = new GUIStyle(Theme.Small) { alignment = TextAnchor.MiddleLeft, wordWrap = true, fontSize = 13 };
            _hintLine = new GUIStyle(Theme.Hint) { wordWrap = false, alignment = TextAnchor.MiddleLeft };
            _rowLabel = new GUIStyle(Theme.Body) { wordWrap = false, alignment = TextAnchor.MiddleLeft, fixedHeight = 40 };
        }

        private static void Header(Rect win)
        {
            float cy = win.y + HeaderH / 2f;
            var t = Theme.Measure("Speedrun Tools", 22, true);
            Theme.Write(new Rect(win.x + 22, cy - 16, t.x + 4, 32), "Speedrun Tools", Theme.Text, 22, TextAnchor.MiddleLeft, true);
            Theme.Write(new Rect(win.x + 22 + t.x + 12, cy - 13, 80, 32), "v" + Plugin.Version, Theme.Secondary, 13, TextAnchor.MiddleLeft);

            _dropRect = new Rect(win.xMax - 22 - 220, cy - 19, 220, 38);
            Theme.Write(new Rect(_dropRect.x - 70, cy - 12, 60, 24), "Profile", Theme.Dim, 13, TextAnchor.MiddleRight);
            bool hit = Ui.Hit(_dropRect, out bool hover);
            Theme.Box(_dropRect, hover || _dropOpen ? new Color(0.08f, 0.09f, 0.115f) : Theme.Field, 6, Theme.FieldBorder);
            Theme.Write(new Rect(_dropRect.x + 12, _dropRect.y, _dropRect.width - 40, _dropRect.height), Store.Active.Name, Theme.Text, 14);
            Chevron(new Vector2(_dropRect.xMax - 18, _dropRect.center.y), _dropOpen);
            if (hit) _dropOpen = !_dropOpen;
        }

        private static void Chevron(Vector2 c, bool up)
        {
            float d = up ? -1 : 1;
            Theme.Line(new Vector2(c.x - 5, c.y - 2.5f * d), new Vector2(c.x, c.y + 2.5f * d), Theme.Dim, 1.6f);
            Theme.Line(new Vector2(c.x, c.y + 2.5f * d), new Vector2(c.x + 5, c.y - 2.5f * d), Theme.Dim, 1.6f);
        }

        private static void DropList()
        {
            int n = Store.Profiles.Count;
            _listRect = new Rect(_dropRect.x, _dropRect.yMax + 4, _dropRect.width, n * 36 + 8);
            Theme.Box(_listRect, Theme.Field, 6, Theme.FieldBorder);
            var m = Event.current.mousePosition;
            for (int i = 0; i < n; i++)
            {
                var r = new Rect(_listRect.x + 4, _listRect.y + 4 + i * 36, _listRect.width - 8, 36);
                bool on = Store.Profiles[i] == Store.Active;
                if (on) Theme.Box(r, Theme.Tint, 4);
                else if (r.Contains(m)) Theme.Box(r, new Color(1f, 1f, 1f, 0.06f), 4);
                Theme.Write(new Rect(r.x + 10, r.y, r.width - 20, r.height), Store.Profiles[i].Name, Theme.Text, 14, TextAnchor.MiddleLeft, on);
            }
        }

        private static void Footer(Rect win)
        {
            float y = win.yMax - FooterH;
            Theme.Fill(new Rect(win.x, y, W, 1), Theme.Divider);
            bool note = _note != null && Time.unscaledTime < _noteUntil;
            string left = note ? _note : $"{Store.Settings.MenuKey} close · changes save to the active profile";
            Theme.Write(new Rect(win.x + 22, y + 1, W / 2f, FooterH - 1), left, note ? Theme.Good : Theme.Dim, 13);
            Theme.Write(new Rect(win.x + W / 2f, y + 1, W / 2f - 34, FooterH - 1), Pad.PlayStation ? "Pad: stick move · Cross select · ←/→ change · Circle close" : "Pad: stick move · A select · ←/→ change · B close", Theme.Dim, 13, TextAnchor.MiddleRight);
        }

        // ---------- layout helpers ----------

        private static void Intro(string text) { Theme.Para(text, Theme.Desc, CW); GUILayout.Space(5); }

        /// <summary>Puts a control in the vertical middle of a row.</summary>
        private static void Middle(Action draw)
        {
            GUILayout.BeginVertical(); GUILayout.FlexibleSpace();
            draw();
            GUILayout.FlexibleSpace(); GUILayout.EndVertical();
        }

        private static string OnOff(bool v) => v ? "On" : "Off";

        /// <summary>
        /// Starts a row's inner line at a fixed height: the text column's height, or the controls' if taller. A fixed
        /// height keeps IMGUI from handing a short tab's spare height to rows that centre their controls.
        /// </summary>
        private static void Line(float textH, float controlsH = 40f) =>
            GUILayout.BeginHorizontal(GUILayout.Height(Mathf.Max(textH, controlsH)));

        private static float NameH(string name) => Theme.Name.CalcHeight(new GUIContent(name), 1000f);

        /// <summary>A row of buttons where the chosen one is filled with the primary colour.</summary>
        private static void Segmented(string[] values, string[] labels, string current, Action<string> set)
        {
            GUILayout.BeginHorizontal();
            for (int i = 0; i < values.Length; i++)
            {
                string v = values[i];
                Ui.Button(labels[i], v == current ? Theme.PrimarySmall : Theme.BtnSmall, () => set(v));
                if (i < values.Length - 1) GUILayout.Space(8);
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
        }

        // ---------- Overlays ----------

        private static readonly (string id, string desc)[] Widgets =
        {
            (Ids.Fps, "Frame rate, cap, lows and a frame-time graph"),
            (Ids.Inputs, "Steering and camera sticks, plus Grab"),
            (Ids.Grabs, "Total, or per split against your PB"),
            (Ids.Pods, "Podcasts heard out of 19"),
            (Ids.Times, "Best time per split, saved automatically, with split attempts"),
            (Ids.Attempts, "Runs started, today and all-time"),
            (Ids.Label, "Mod version, cap and profile in a corner"),
        };

        private static void OverlaysTab()
        {
            var p = Store.Active;
            Intro("Switch each widget on or off. Use Edit layout to drag them around the screen.");
            foreach (var (id, desc) in Widgets) WidgetRow(id, desc);
            GUILayout.Space(9);
            GUILayout.BeginHorizontal();
            Ui.Button("Edit layout", Theme.PrimaryBtn, () => { Overlay.StartEditing(); Open = false; });
            GUILayout.Space(10);
            Percent("HUD scale", new[] { 0.25f, 0.4f, 0.5f, 0.6f, 0.75f, 0.9f, 1f, 1.1f, 1.25f, 1.5f }, p.HudScale, v => p.HudScale = v);
            GUILayout.Space(10);
            Ui.Button((Overlay.HideAll ? "Show all (" : "Hide all (") + Store.Settings.HideKey + ")", () => Overlay.HideAll = !Overlay.HideAll);
            GUILayout.Space(10);
            var st = Store.Settings;
            Ui.Button("Pause game in menu: " + OnOff(st.PauseWithMenu), () => { st.PauseWithMenu = !st.PauseWithMenu; Store.MarkSettings(); });
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            if (OtherMods.LevelEditorFound)
            {
                GUILayout.Space(10);
                GUILayout.BeginHorizontal();
                Ui.Button("Hide overlays while building in the Level Editor: " + OnOff(st.HideInLevelEditor), () => { st.HideInLevelEditor = !st.HideInLevelEditor; Store.MarkSettings(); });
                GUILayout.FlexibleSpace();
                GUILayout.EndHorizontal();
            }
        }

        /// <summary>A "Name: 75%" choice over a list of fractions; a value set elsewhere (like a hand-edited profile) still shows.</summary>
        private static void Percent(string name, float[] steps, float current, Action<float> set)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var list = steps.ToList();
            if (!list.Any(s => Mathf.Abs(s - current) < 0.001f)) { list.Add(current); list.Sort(); }
            Ui.Choice(list.Select(s => s.ToString("0.###", inv)).ToArray(), list.Select(s => $"{name}: {Mathf.RoundToInt(s * 100)}%").ToArray(),
                current.ToString("0.###", inv),
                v => { set(float.Parse(v, inv)); Store.MarkProfile(); }, Theme.Btn);
        }

        private static string _confirmPb; // the PB whose Reset was clicked once, waiting for Confirm

        /// <summary>A saved grab PB with a two-step reset (it can't be undone).</summary>
        private static void PbRow(string key, string name)
        {
            var s = Store.Settings;
            s.Pbs.TryGetValue(key, out var pb);
            string info = pb == null ? "none saved" : $"{(int)(pb.Seconds / 60)}:{pb.Seconds % 60:00.00} · {pb.Grabs.Sum()} grabs";
            GUILayout.BeginHorizontal(GUILayout.Height(40));
            Middle(() => GUILayout.Label(name, Theme.FieldTitle));
            GUILayout.Space(10);
            Middle(() => GUILayout.Label(info, Theme.Desc));
            GUILayout.FlexibleSpace();
            if (pb != null)
            {
                if (_confirmPb == key)
                {
                    Middle(() => Ui.Button("Keep it", Theme.BtnSmall, () => _confirmPb = null));
                    GUILayout.Space(8);
                    Middle(() => Ui.Button("Yes, delete PB", Theme.PrimarySmall, () => { s.Pbs.Remove(key); Store.MarkSettings(); _confirmPb = null; }));
                }
                else Middle(() => Ui.Button("Reset PB", Theme.BtnSmall, () => _confirmPb = key));
            }
            GUILayout.EndHorizontal();
        }

        /// <summary>A category's best splits and split attempts, with a two-step reset (it can't be undone).</summary>
        private static void TimesRow(string key, string name)
        {
            var s = Store.Settings;
            s.SplitRecords.TryGetValue(key, out var rec);
            string info = "nothing saved";
            bool any = false;
            if (rec != null)
            {
                rec.Fit();
                int starts = rec.Started.Sum(), bests = rec.Best.Count(b => b > 0f);
                any = starts > 0 || bests > 0;
                if (any) info = $"sum of best {SplitTimes.Format(rec.SumOfBest)} ({bests}/{rec.Best.Length}) · {starts} split attempts";
            }
            string confirm = "times:" + key;
            GUILayout.BeginHorizontal(GUILayout.Height(40));
            Middle(() => GUILayout.Label(name, Theme.FieldTitle));
            GUILayout.Space(10);
            Middle(() => GUILayout.Label(info, Theme.Desc));
            GUILayout.FlexibleSpace();
            if (any)
            {
                if (_confirmPb == confirm)
                {
                    Middle(() => Ui.Button("Keep", Theme.BtnSmall, () => _confirmPb = null));
                    GUILayout.Space(8);
                    Middle(() => Ui.Button("Yes, reset", Theme.PrimarySmall, () => { s.SplitRecords.Remove(key); Store.MarkSettings(); _confirmPb = null; }));
                }
                else Middle(() => Ui.Button("Reset", Theme.BtnSmall, () => _confirmPb = confirm));
            }
            GUILayout.EndHorizontal();
        }

        private static void WidgetRow(string id, string desc)
        {
            var p = Store.Active;
            var w = p.W(id);
            bool open = _opts == id;
            GUILayout.BeginVertical(Theme.Row);
            Line(NameH(Ids.Name(id)) + 3 + Theme.ParaHeight(desc, Theme.Desc, 500));
            GUILayout.BeginVertical();
            GUILayout.Label(Ids.Name(id), Theme.Name);
            GUILayout.Space(3);
            Theme.Para(desc, Theme.Desc, 500);
            GUILayout.EndVertical();
            GUILayout.FlexibleSpace();
            Middle(() => Ui.Button(open ? "Close" : "Options", Theme.Outline, () => _opts = open ? null : id));
            GUILayout.Space(14);
            Middle(() => Ui.Switch(w.On, v => { w.On = v; Store.MarkProfile(); }));
            GUILayout.EndHorizontal();
            if (open)
            {
                GUILayout.Space(12);
                Theme.Fill(GUILayoutUtility.GetRect(CW - 28, 1), Theme.Divider);
                GUILayout.Space(12);
                void Style(string[] v, string[] l, string fallback)
                {
                    GUILayout.Label("STYLE", Theme.Caps);
                    GUILayout.Space(6);
                    Segmented(v, l, v.Contains(w.Style) ? w.Style : fallback, s => { w.Style = s; Store.MarkProfile(); });
                }
                switch (id)
                {
                    case Ids.Fps: Style(new[] { "simple", "full" }, new[] { "Simple", "Lows + frame graph" }, "simple"); break;
                    case Ids.Inputs:
                        Style(new[] { "auto", "sticks", "keys", "bars" }, new[] { "Auto (follows your device)", "Sticks", "Keys + mouse", "Bars" }, "auto");
                        GUILayout.Space(12);
                        GUILayout.BeginHorizontal();
                        Percent("Mouse sensitivity", new[] { 0.25f, 0.5f, 0.75f, 1f, 1.5f, 2f, 3f, 5f }, p.MouseSensitivity, v => p.MouseSensitivity = v);
                        GUILayout.Space(10);
                        Middle(() => GUILayout.Label("How far the camera display moves for a mouse swipe", Theme.Desc));
                        GUILayout.FlexibleSpace();
                        GUILayout.EndHorizontal();
                        break;
                    case Ids.Grabs:
                        Style(new[] { "total", "splits" }, new[] { "Total", "Per split vs PB" }, "total");
                        GUILayout.Space(12);
                        GUILayout.BeginHorizontal();
                        GUILayout.BeginVertical();
                        GUILayout.Label("Reset grabs when you teleport", Theme.FieldTitle);
                        Theme.Para("Practice Mod checkpoints and other teleports start the count again", Theme.Desc, 500);
                        GUILayout.EndVertical();
                        GUILayout.FlexibleSpace();
                        Middle(() => Ui.Switch(p.ResetGrabsOnCheckpoint, v => { p.ResetGrabsOnCheckpoint = v; Store.MarkProfile(); }));
                        GUILayout.EndHorizontal();
                        GUILayout.Space(12);
                        PbRow("main", "Main game PB");
                        PbRow("doinkler", "Doinkler Special PB");
                        break;
                    case Ids.Pods: Style(new[] { "bar", "number", "full" }, new[] { "Count + bar", "Count only", "Full: list by split" }, "bar"); break;
                    case Ids.Times:
                        Style(new[] { "window", "full" }, new[] { "5 splits around the current one", "Full list (all 11)" }, "window");
                        GUILayout.Space(12);
                        Theme.Para("Bests save by themselves when you finish a split, timed like the game's own speedrun timer. A split doesn't count for a best if the Practice Mod teleported you or changed game speed during it, but it still counts as an attempt. DONE shows finished / started.", Theme.Desc, CW - 40);
                        GUILayout.Space(10);
                        TimesRow("main", "Main game");
                        TimesRow("doinkler", "Doinkler Special");
                        break;
                    case Ids.Attempts:
                        GUILayout.BeginHorizontal();
                        Middle(() => GUILayout.Label("Attempts on this profile", Theme.FieldTitle));
                        GUILayout.Space(14);
                        Ui.IntField("attempts", p.Attempts, v => { p.Attempts = v; Store.MarkProfile(); }, 0, 999999, Theme.CapField, GUILayout.Width(120));
                        GUILayout.Space(10);
                        Ui.Button("Reset to 0", Theme.BtnSmall, () => { p.Attempts = 0; Store.MarkProfile(); });
                        GUILayout.FlexibleSpace();
                        GUILayout.EndHorizontal();
                        break;
                    case Ids.Label: Style(new[] { "full", "short" }, new[] { "Version · cap · profile", "Short, with the last cap change" }, "full"); break;
                }
            }
            GUILayout.EndVertical();
        }

        // ---------- FPS switcher ----------

        private static void FpsTab()
        {
            var p = Store.Active;
            var s = Store.Settings;
            GUILayout.BeginVertical(Theme.Row);
            Line(NameH("FPS switcher") + 3 + Theme.ParaHeight("Off: no caps or cap binds, and the game's own frame-rate setting applies. The FPS display still works.", Theme.Desc, 500));
            GUILayout.BeginVertical();
            GUILayout.Label("FPS switcher", Theme.Name);
            GUILayout.Space(3);
            Theme.Para("Off: no caps or cap binds, and the game's own frame-rate setting applies. The FPS display still works.", Theme.Desc, 500);
            GUILayout.EndVertical();
            GUILayout.FlexibleSpace();
            Middle(() => Ui.Switch(s.FpsSwitcherOn, Fps.SetSwitcher));
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();
            GUILayout.Space(12);
            if (!s.FpsSwitcherOn) return;
            Intro("Each cap gets its own key and pad button. Click a cap to type a new number, click a bind to rebind it, click the number on the left to switch to that cap now.");
            float col = (CW - 8 - 40 - 140 - 44 - 40) / 2f;
            GUILayout.BeginHorizontal();
            GUILayout.Space(8);
            GUILayout.Label("#", Theme.Caps, GUILayout.Width(36)); GUILayout.Space(10);
            GUILayout.Label("FPS CAP", Theme.Caps, GUILayout.Width(140)); GUILayout.Space(10);
            GUILayout.Label("KEYBOARD", Theme.Caps, GUILayout.Width(col)); GUILayout.Space(10);
            GUILayout.Label("CONTROLLER", Theme.Caps, GUILayout.Width(col));
            GUILayout.EndHorizontal();
            GUILayout.Space(5);
            for (int i = 0; i < p.Presets.Count; i++)
            {
                var pr = p.Presets[i];
                int idx = i;
                GUILayout.BeginHorizontal(Fps.PresetIndex == i ? _fpsRowOn : _fpsRow);
                Ui.Button((i + 1).ToString(), _num, () => Fps.Set(pr.Fps, idx), GUILayout.Width(40));
                GUILayout.Space(10);
                Ui.IntField("cap" + i, pr.Fps, v => { pr.Fps = v; Store.MarkProfile(); if (Fps.PresetIndex == idx) Fps.Set(v, idx, false); }, 0, 1000, Theme.CapField, GUILayout.Width(140));
                GUILayout.Space(10);
                BindButton("fps" + i + "k", "fps", pr.Key, false, b => { pr.Key = b; Store.MarkProfile(); }, col);
                GUILayout.Space(10);
                BindButton("fps" + i + "p", "fps", pr.Pad, true, b => { pr.Pad = b; Store.MarkProfile(); }, col);
                GUILayout.Space(10);
                Ui.Button("×", Theme.Remove, () => { p.Presets.RemoveAt(idx); if (Fps.PresetIndex == idx) Fps.PresetIndex = -1; Store.MarkProfile(); }, GUILayout.Width(44));
                GUILayout.EndHorizontal();
            }
            if (_clash != null && _clashTab == "fps") ClashBox();
            GUILayout.Space(5);
            GUILayout.BeginHorizontal();
            Ui.Button("+ Add cap", Theme.PrimaryBtn, () => { p.Presets.Add(new FpsPreset { Fps = 30 }); Store.MarkProfile(); });
            GUILayout.Space(10);
            Ui.Button($"Cycle caps: {s.CycleKey} / {s.CyclePad}", () => { _tab = "binds"; _scroll = Vector2.zero; });
            GUILayout.Space(10);
            Ui.Button("Show toast on switch: " + OnOff(p.ToastOnSwitch), () => { p.ToastOnSwitch = !p.ToastOnSwitch; Store.MarkProfile(); });
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            GUILayout.Space(10);
            GUILayout.BeginHorizontal();
            Ui.Button("Put the last cap back at launch: " + OnOff(s.ReapplyCapOnLaunch), () => { s.ReapplyCapOnLaunch = !s.ReapplyCapOnLaunch; Store.MarkSettings(); });
            GUILayout.Space(10);
            Ui.Button(Fps.Cap < 0 ? "Using the game's own cap" : "Use the game's own cap", () => Fps.Release());
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            GUILayout.Space(10);
            Theme.Para("Tip: type 0 for uncapped. VSync is switched off while a cap is set.", Theme.Tiny, CW);
        }

        // ---------- Profiles ----------

        private static string Short(string id) =>
            id == Ids.Fps ? "FPS" : id == Ids.Inputs ? "inputs" : id == Ids.Grabs ? "grabs" : id == Ids.Pods ? "podcasts" : id == Ids.Attempts ? "attempts" : id == Ids.Times ? "split times" : id == Ids.Label ? "label" : id;

        private static string NoneIfEmpty(Bind b) => b == null || b.Empty ? "none" : b.ToString();

        private static void ProfilesTab()
        {
            Intro("A profile saves which widgets are on, where they sit, your FPS caps, every bind and your colours.");
            foreach (var pr in Store.Profiles.ToList())
            {
                bool active = pr == Store.Active;
                var on = Ids.All.Where(id => id != Ids.Toast && pr.W(id).On).Select(Short).ToList();
                if (on.Count > 0) on[0] = char.ToUpperInvariant(on[0][0]) + on[0].Substring(1);
                string caps = pr.Presets.Count == 0 ? "no caps" : (pr.Presets.Count == 1 ? "cap " : "caps ") + string.Join(" / ", pr.Presets.Select(x => x.Fps == 0 ? "off" : x.Fps.ToString()));
                string summary = $"{(on.Count == 0 ? "No widgets" : string.Join(", ", on))} · {caps}";
                GUILayout.BeginVertical(active ? Theme.RowOn : Theme.Row);
                Line((active && _renaming ? 34f : NameH(pr.Name)) + 3 + Theme.ParaHeight(summary, Theme.Desc, 340));
                GUILayout.BeginVertical(GUILayout.Width(340));
                if (active && _renaming)
                {
                    var ev = Event.current;
                    if (ev.type == EventType.KeyDown && (ev.keyCode == KeyCode.Return || ev.keyCode == KeyCode.KeypadEnter)) { FinishRename(); ev.Use(); }
                    _rename = Ui.Field(_rename, GUILayout.Width(300));
                }
                else GUILayout.Label(pr.Name, Theme.Name);
                GUILayout.Space(3);
                Theme.Para(summary, Theme.Desc, 340);
                GUILayout.EndVertical();
                GUILayout.FlexibleSpace();
                if (active)
                {
                    Middle(() =>
                    {
                        GUILayout.BeginHorizontal();
                        GUILayout.Label("Swap:", _hintLine);
                        BindButton("swapk", "profiles", pr.SwapKey, false, b => { pr.SwapKey = b; Store.MarkProfile(); }, 0, Theme.Plain, NoneIfEmpty(pr.SwapKey));
                        GUILayout.Label("·", _hintLine);
                        BindButton("swapp", "profiles", pr.SwapPad, true, b => { pr.SwapPad = b; Store.MarkProfile(); }, 0, Theme.Plain, NoneIfEmpty(pr.SwapPad));
                        GUILayout.EndHorizontal();
                    });
                }
                else Middle(() => GUILayout.Label($"Swap: {NoneIfEmpty(pr.SwapKey)} · {NoneIfEmpty(pr.SwapPad)}", _hintLine));
                GUILayout.Space(14);
                Middle(() => Ui.Button(active ? "Active" : "Use", active ? Theme.PrimarySmall : Theme.BtnSmall, () => { if (!active) { Store.Use(pr); _renaming = false; } }, GUILayout.MinWidth(84)));
                GUILayout.EndHorizontal();
                GUILayout.EndVertical();
            }
            if (_clash != null && _clashTab == "profiles") ClashBox();
            GUILayout.Space(5);
            GUILayout.BeginHorizontal();
            Ui.Button("New profile", Theme.PrimaryBtn, () => { Store.Use(Store.Add(Defaults.NewProfile("Profile"))); Note("New profile made."); });
            GUILayout.Space(10);
            Ui.Button("Duplicate", () => { Store.Use(Store.Duplicate(Store.Active)); Note("Copied."); });
            GUILayout.Space(10);
            Ui.Button(_renaming ? "Save name" : "Rename", () => { if (_renaming) FinishRename(); else { _renaming = true; _rename = Store.Active.Name; } });
            GUILayout.Space(10);
            Ui.Button("Copy share code", () => { GUIUtility.systemCopyBuffer = Store.ShareCode(Store.Active); Note("Share code copied to the clipboard."); });
            GUILayout.Space(10);
            Ui.Button("Paste code", () =>
            {
                var added = Store.FromShareCode(GUIUtility.systemCopyBuffer ?? "");
                if (added != null) { Store.Use(added); Note($"Added “{added.Name}”."); }
                else Note("The clipboard doesn't hold a Speedrun Tools share code.");
            });
            GUILayout.Space(10);
            Ui.Button("Delete", () =>
            {
                if (Store.Profiles.Count <= 1) { Note("You need at least one profile."); return; }
                string n = Store.Active.Name;
                Store.Delete(Store.Active);
                Note($"Deleted “{n}”.");
            });
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            if (Importer.Available)
            {
                GUILayout.Space(10);
                GUILayout.BeginVertical(Theme.Row);
                Line(NameH("FPS Limit Mod settings found") + 3 + Theme.ParaHeight("Copy its caps and binds into a new profile", Theme.Desc, 500));
                GUILayout.BeginVertical(GUILayout.Width(500));
                GUILayout.Label("FPS Limit Mod settings found", Theme.Name);
                GUILayout.Space(3);
                Theme.Para("Copy its caps and binds into a new profile", Theme.Desc, 500);
                GUILayout.EndVertical();
                GUILayout.FlexibleSpace();
                Middle(() => Ui.Button("Import…", Theme.Outline, () => Importer.Show = true));
                GUILayout.EndHorizontal();
                GUILayout.EndVertical();
            }
        }

        private static void FinishRename()
        {
            _renaming = false;
            if (!string.IsNullOrWhiteSpace(_rename) && _rename != Store.Active.Name) { Store.Rename(Store.Active, _rename.Trim()); Note("Renamed."); }
        }

        // ---------- Stream (OBS) ----------

        private static void ObsTab()
        {
            var s = Store.Settings;
            Intro("Writes each value to its own text file, so you can add them to OBS as Text sources (“Read from file”) in your own style.");
            GUILayout.BeginVertical(Theme.Row);
            Line(NameH("Write stream files") + 3 + 18);
            GUILayout.BeginVertical(GUILayout.Width(420));
            GUILayout.Label("Write stream files", Theme.Name);
            GUILayout.Space(3);
            GUILayout.Label("BepInEx/SpeedrunTools/stream/", new GUIStyle(Theme.MonoSmall) { fontSize = 12, wordWrap = false, normal = { textColor = Theme.Muted } });
            GUILayout.EndVertical();
            GUILayout.FlexibleSpace();
            Middle(() => Ui.Button("Open folder", Theme.Outline, () => { Directory.CreateDirectory(StreamFiles.Folder); Application.OpenURL("file:///" + StreamFiles.Folder.Replace('\\', '/')); }));
            GUILayout.Space(14);
            Middle(() => Ui.Switch(s.StreamFiles, v => { s.StreamFiles = v; Store.MarkSettings(); }));
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();
            GUILayout.Space(2);

            var files = StreamFiles.Values().ToList();
            float half = (CW - 8) / 2f;
            var nameStyle = new GUIStyle(Theme.MonoSmall) { wordWrap = false };
            var valueStyle = new GUIStyle(Theme.MonoBold) { alignment = TextAnchor.MiddleRight, clipping = TextClipping.Clip };
            valueStyle.normal.textColor = s.StreamFiles ? Theme.Text : Theme.Faint;
            for (int i = 0; i < files.Count; i += 2)
            {
                GUILayout.BeginHorizontal();
                for (int j = i; j < i + 2 && j < files.Count; j++)
                {
                    var (name, value) = files[j];
                    GUILayout.BeginHorizontal(Theme.Chip, GUILayout.Width(half));
                    GUILayout.Label(name, nameStyle, GUILayout.Width(120));
                    GUILayout.Label(s.StreamFiles ? value : "not written", valueStyle, GUILayout.Width(half - 24 - 124));
                    GUILayout.EndHorizontal();
                    if (j == i) GUILayout.Space(8);
                }
                GUILayout.EndHorizontal();
                GUILayout.Space(-2);
            }
            GUILayout.Space(10);
            GUILayout.BeginHorizontal();
            int rate = Mathf.RoundToInt(s.StreamRate);
            Ui.Choice(new[] { "1", "2", "4", "10" }, new[] { "Update: once a second", "Update: 2 times a second", "Update: 4 times a second", "Update: 10 times a second" },
                rate.ToString(), v => { s.StreamRate = int.Parse(v); Store.MarkSettings(); }, Theme.Btn);
            GUILayout.Space(10);
            Ui.Button("Hide in-game overlays while streaming: " + OnOff(s.HideOverlaysWhenStreaming), () => { s.HideOverlaysWhenStreaming = !s.HideOverlaysWhenStreaming; Store.MarkSettings(); });
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            GUILayout.Space(10);
            Theme.Para("The verification label stays on screen even when the other overlays are hidden.", Theme.Tiny, CW);
        }

        // ---------- Theme ----------

        private static readonly (string name, string p, string s)[] Presets =
        {
            ("Office Green", "#2B8051", "#7FB4FF"), ("Sunset", "#C2561E", "#4FD1C5"), ("Royal", "#5B4BC4", "#FFC857"), ("Ocean", "#1F6FB2", "#FF8C69"),
            ("Neon", "#B0287A", "#3EE6C8"), ("Forest", "#4F7A28", "#F2C14E"), ("Slate", "#4A5368", "#E6E9EF"), ("Colour-blind safe", "#0F6CBD", "#F2A33A"),
        };

        private static void ThemeTab()
        {
            var p = Store.Active;
            Intro("Colours for the menu and overlays, saved per profile. Click a swatch to change it.");
            float card = (CW - 12) / 2f;
            GUILayout.BeginHorizontal();
            ColourCard("primary", "Primary", "Buttons, switches, steering stick", Theme.Primary, card);
            GUILayout.Space(12);
            ColourCard("secondary", "Secondary", "Camera stick, highlights", Theme.Secondary, card);
            GUILayout.EndHorizontal();
            if (_editColour != null) ColourEditor();

            GUILayout.Space(9);
            GUILayout.Label("STYLE", Theme.Caps);
            GUILayout.Space(8);
            GUILayout.BeginHorizontal();
            float half = (CW - 8) / 2f;
            LookTile("tools", "Speedrun Tools", "Blue-grey panels", half);
            GUILayout.Space(8);
            LookTile("game", "Get To Work", "The game's own HUD look (default)", half);
            GUILayout.EndHorizontal();

            GUILayout.Space(14);
            GUILayout.Label("SUGGESTED THEMES", Theme.Caps);
            GUILayout.Space(8);
            float tile = (CW - 24) / 4f;
            for (int row = 0; row < 2; row++)
            {
                GUILayout.BeginHorizontal();
                for (int c = 0; c < 4; c++)
                {
                    var t = Presets[row * 4 + c];
                    var r = GUILayoutUtility.GetRect(tile, 48, GUILayout.Width(tile), GUILayout.Height(48));
                    bool on = string.Equals(t.p, p.Primary, StringComparison.OrdinalIgnoreCase) && string.Equals(t.s, p.Secondary, StringComparison.OrdinalIgnoreCase);
                    bool clicked = Ui.Hit(r, out bool hover);
                    if (on)
                    {
                        Theme.Box(r, new Color(1f, 1f, 1f, 0.10f), 8, Theme.Text);
                        Theme.Box(new Rect(r.x + 1, r.y + 1, r.width - 2, r.height - 2), Color.clear, 7, Theme.Text);
                    }
                    else Theme.Box(r, new Color(1f, 1f, 1f, hover ? 0.07f : 0.04f), 8);
                    Theme.Tex(new Rect(r.x + 10, r.center.y - 9, 18, 18), Theme.Disc, Theme.Parse(t.p, Color.gray));
                    Theme.Tex(new Rect(r.x + 20, r.center.y - 11, 22, 22), Theme.Disc, new Color(23 / 255f, 25 / 255f, 33 / 255f));
                    Theme.Tex(new Rect(r.x + 22, r.center.y - 9, 18, 18), Theme.Disc, Theme.Parse(t.s, Color.gray));
                    if (Event.current.type == EventType.Repaint) GUI.Label(new Rect(r.x + 48, r.y, r.width - 54, r.height), t.name, _tile);
                    if (clicked) { p.Primary = t.p; p.Secondary = t.s; _hex = null; Store.MarkProfile(); }
                    if (c < 3) GUILayout.Space(8);
                }
                GUILayout.EndHorizontal();
                GUILayout.Space(8);
            }

            // preview strip
            GUILayout.Space(6);
            var strip = GUILayoutUtility.GetRect(CW, 68, GUILayout.Width(CW), GUILayout.Height(68));
            Theme.Box(strip, Theme.Field, 8);
            float x = strip.x + 16, cy = strip.center.y;
            var bt = Theme.Measure("Button", 13, true);
            var br = new Rect(x, cy - 16, bt.x + 28, 32);
            Theme.Box(br, Theme.Primary, 6);
            Theme.Write(br, "Button", Theme.OnPrimary, 13, TextAnchor.MiddleCenter, true);
            x = br.xMax + 18;
            Ui.DrawSwitch(new Rect(x, cy - 13, 44, 26), true);
            x += 44 + 18;
            MiniStick(new Rect(x, cy - 22, 44, 44), new Vector2(-0.55f, 0.6f), Theme.HudAccent);
            x += 44 + 18;
            MiniStick(new Rect(x, cy - 22, 44, 44), new Vector2(0.7f, -0.12f), Theme.Secondary);
            x += 44 + 18;
            Theme.Write(new Rect(x, cy - 18, strip.xMax - 16 - x, 18), "FPS CAP → 144", Theme.Secondary, 13, TextAnchor.MiddleLeft, true, true);
            var bar = new Rect(x, cy + 6, strip.xMax - 16 - x, 4);
            Theme.Box(bar, new Color(1f, 1f, 1f, 0.15f), 2);
            Theme.Box(new Rect(bar.x, bar.y, bar.width * 0.6f, 4), Theme.HudAccent, 2);

            GUILayout.Space(12);
            float btn = Mathf.Max(Theme.Contrast(Theme.Primary, Color.white), Theme.Contrast(Theme.Primary, Theme.Ink));
            float sec = Theme.Contrast(Theme.Secondary, new Color(23 / 255f, 25 / 255f, 33 / 255f));
            // button labels are bold, so 3:1 reads comfortably (the bar WCAG sets for large or bold text)
            bool ok = btn >= 3f && sec >= 3f;
            string msg = ok ? $"Readable ({btn:0.0}:1 · {sec:0.0}:1)"
                : btn < 3f ? $"Low button contrast ({btn:0.0}:1)" : $"Secondary too dark ({sec:0.0}:1)";
            GUILayout.BeginHorizontal();
            var ms = new GUIStyle(Theme.Hint) { fontStyle = FontStyle.Bold, wordWrap = false, alignment = TextAnchor.MiddleLeft, fixedHeight = 44 };
            ms.normal.textColor = ok ? Theme.Good : Theme.Warn;
            GUILayout.Label(msg, ms, GUILayout.Width(400));
            GUILayout.FlexibleSpace();
            Ui.Button("Reset to default", () => { p.Primary = Theme.GamePrimary; p.Secondary = Theme.GameSecondary; p.Look = "game"; _hex = null; Store.MarkProfile(); });
            GUILayout.Space(10);
            Ui.Button("Copy theme code", () => { GUIUtility.systemCopyBuffer = $"{p.Primary},{p.Secondary}"; Note("Theme code copied to the clipboard."); });
            GUILayout.EndHorizontal();
        }

        /// <summary>A style tile: picking the game's style also picks its colours (the HUD's red and white).</summary>
        private static void LookTile(string look, string name, string desc, float width)
        {
            var p = Store.Active;
            var r = GUILayoutUtility.GetRect(width, 56, GUILayout.Width(width), GUILayout.Height(56));
            bool on = (p.Look == "tools" ? "tools" : "game") == look;
            bool clicked = Ui.Hit(r, out bool hover);
            if (on) Theme.Box(r, new Color(1f, 1f, 1f, 0.10f), 8, Theme.Text);
            else Theme.Box(r, new Color(1f, 1f, 1f, hover ? 0.07f : 0.04f), 8);
            Theme.Write(new Rect(r.x + 14, r.y + 8, r.width - 28, 20), name, Theme.Text, 14, TextAnchor.MiddleLeft, true);
            Theme.Write(new Rect(r.x + 14, r.y + 29, r.width - 28, 18), desc, Theme.Muted, 12, TextAnchor.MiddleLeft);
            if (!clicked || on) return;
            p.Look = look;
            if (look == "game") { p.Primary = Theme.GamePrimary; p.Secondary = Theme.GameSecondary; }
            else if (p.Primary == Theme.GamePrimary && p.Secondary == Theme.GameSecondary) { p.Primary = "#2B8051"; p.Secondary = "#7FB4FF"; }
            _hex = null;
            Store.MarkProfile();
        }

        private static void MiniStick(Rect r, Vector2 v, Color c)
        {
            Theme.Tex(r, Theme.Disc, new Color(1f, 1f, 1f, 0.06f));
            Theme.Tex(r, Theme.StickRing, new Color(1f, 1f, 1f, 0.35f));
            var pnt = new Vector2(r.center.x + v.x * r.width * 0.36f, r.center.y - v.y * r.height * 0.36f);
            Theme.Tex(new Rect(pnt.x - 6, pnt.y - 6, 12, 12), Theme.Disc, c);
        }

        private static void ColourCard(string id, string name, string desc, Color c, float width)
        {
            bool editing = _editColour == id;
            GUILayout.BeginHorizontal(editing ? Theme.RowOn : Theme.Card, GUILayout.Width(width));
            var sw = GUILayoutUtility.GetRect(48, 48, GUILayout.Width(48), GUILayout.Height(48));
            bool hit = Ui.Hit(sw, out bool hover);
            Theme.Box(sw, c, 8, hover ? new Color(1f, 1f, 1f, 0.5f) : (Color?)null);
            if (hit) { _editColour = editing ? null : id; _hex = null; }
            GUILayout.Space(12);
            GUILayout.BeginVertical();
            GUILayout.BeginHorizontal();
            GUILayout.Label(name, Theme.FieldTitle);
            GUILayout.Space(6);
            GUILayout.Label(Theme.Hex(c), new GUIStyle(Theme.MonoSmall) { wordWrap = false });
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            GUILayout.Space(2);
            Theme.Para(desc, Theme.Tiny, width - 28 - 60);
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
        }

        /// <summary>The picker under the colour cards (the canvas used the browser's colour input; this stands in for it).</summary>
        private static void ColourEditor()
        {
            var p = Store.Active;
            bool primary = _editColour == "primary";
            string hex = primary ? p.Primary : p.Secondary;
            void Set(string v) { if (primary) p.Primary = v; else p.Secondary = v; Store.MarkProfile(); }
            var c = Theme.Parse(hex, Color.gray);
            Color.RGBToHSV(c, out float h, out float s, out float v);

            GUILayout.BeginHorizontal(Theme.Row);
            GUILayout.BeginVertical(GUILayout.Width(170));
            GUILayout.Label(primary ? "Primary colour" : "Secondary colour", Theme.Name);
            GUILayout.Space(8);
            string shown = _hex ?? hex.ToUpperInvariant();
            string typed = Ui.Field(shown, GUILayout.Width(130));
            if (typed != shown) _hex = typed;
            if (_hex != null && _hex.Length == 7 && _hex.StartsWith("#") && ColorUtility.TryParseHtmlString(_hex, out _)) { Set(_hex.ToUpperInvariant()); _hex = null; }
            GUILayout.Space(8);
            Ui.Button("Done", Theme.BtnSmall, () => { _editColour = null; _hex = null; }, GUILayout.Width(130));
            GUILayout.EndVertical();
            GUILayout.Space(18);
            GUILayout.BeginVertical();
            void Slider(string label, float value, Action<float> set)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(label, Theme.Hint, GUILayout.Width(90), GUILayout.Height(24));
                Ui.Slider(value, set, 0.01f, GUILayout.Width(380), GUILayout.Height(24));
                GUILayout.EndHorizontal();
                GUILayout.Space(10);
            }
            Slider("Hue", h, nv => Set(Theme.Hex(Color.HSVToRGB(nv, s, v))));
            Slider("Colour", s, nv => Set(Theme.Hex(Color.HSVToRGB(h, nv, v))));
            Slider("Brightness", v, nv => Set(Theme.Hex(Color.HSVToRGB(h, s, nv))));
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
        }

        // ---------- Menu & binds ----------

        private static void BindsTab()
        {
            var s = Store.Settings;
            Intro("Binds that are not tied to a profile. Click one, then press the new key; hold Ctrl, Shift, Alt or Select first for a combo. Delete clears.");
            float act = 275f, col = (CW - 28 - act - 20) / 2f;
            void Row(string action, string kid, Bind key, Action<Bind> setKey, string pid, Bind pad, Action<Bind> setPad, string padLabel = null)
            {
                GUILayout.BeginHorizontal(Theme.RowTight);
                GUILayout.Label(action, _rowLabel, GUILayout.Width(act));
                GUILayout.Space(10);
                BindButton(kid, "binds", key, false, b => { setKey(b); Store.MarkSettings(); }, col);
                GUILayout.Space(10);
                BindButton(pid, "binds", pad, true, b => { setPad(b); Store.MarkSettings(); }, col, null, padLabel);
                GUILayout.EndHorizontal();
            }
            GUILayout.BeginHorizontal();
            GUILayout.Space(Theme.RowTight.padding.left);
            GUILayout.Label("ACTION", Theme.Caps, GUILayout.Width(act)); GUILayout.Space(10);
            GUILayout.Label("KEYBOARD", Theme.Caps, GUILayout.Width(col)); GUILayout.Space(10);
            GUILayout.Label("CONTROLLER", Theme.Caps, GUILayout.Width(col));
            GUILayout.EndHorizontal();
            GUILayout.Space(4);
            Row("Open / close this menu", "menuk", s.MenuKey, b => s.MenuKey = b, "menup", s.MenuPad, b => s.MenuPad = b,
                s.MenuPad.Keys.Count == 1 ? $"Hold {s.MenuPad} 1s" : null);
            if (s.FpsSwitcherOn) Row("Cycle FPS caps", "cyck", s.CycleKey, b => s.CycleKey = b, "cycp", s.CyclePad, b => s.CyclePad = b);
            Row("Hide all overlays", "hidek", s.HideKey, b => s.HideKey = b, "hidep", s.HidePad, b => s.HidePad = b);
            Row("Reset grab counter", "resk", s.ResetKey, b => s.ResetKey = b, "resp", s.ResetPad, b => s.ResetPad = b);
            Row("Restart level", "rstk", s.RestartKey, b => s.RestartKey = b, "rstp", s.RestartPad, b => s.RestartPad = b);
            Row("Next profile", "nextk", s.NextProfileKey, b => s.NextProfileKey = b, "nextp", s.NextProfilePad, b => s.NextProfilePad = b);
            if (_clash != null && _clashTab == "binds") ClashBox();
            GUILayout.Space(5);
            Theme.Para((Pad.PlayStation ? "Pad binds are chords on Create" : "Pad binds are chords on Select (View)") + " so they never clash with the game’s own buttons.", Theme.Tiny, CW);
            GUILayout.Space(10);

            if (OtherMods.Binds.Count > 0)
            {
                var clashes = AllBinds().Select(OtherMods.ClashFor).Where(x => x != null).ToList();
                var mods = OtherMods.Binds.Select(b => b.Mod).Distinct().ToList();
                string found = string.Join(" and ", mods.Select(m => m == "Practice Mod" && !string.IsNullOrEmpty(OtherMods.PracticeVersion) ? m + " " + OtherMods.PracticeVersion : m));
                bool ok = clashes.Count == 0;
                GUILayout.BeginVertical(ok ? Theme.OkBox : Theme.Alert);
                var title = new GUIStyle(Theme.Name) { fontSize = 14, wordWrap = true };
                title.normal.textColor = ok ? Theme.Good : Theme.Warn;
                Theme.Para(ok ? $"{found} found · no clashes" : $"{found} found · {clashes.Count} bind(s) also do something there", title, CW - 28);
                GUILayout.Space(4);
                Theme.Para("Every rebind is checked against their binds:", Theme.Small, CW - 28);
                foreach (var m in mods)
                    Theme.Para($"{m}: " + string.Join(" · ", OtherMods.Binds.Where(b => b.Mod == m).Select(b => $"{Bind.Name(b.Key)} {b.Action.ToLowerInvariant()}")), Theme.Small, CW - 28);
                GUILayout.EndVertical();
            }
            else Theme.Para("Practice Mod not found, so there's nothing to check binds against.", Theme.Desc, CW);
        }

        private static IEnumerable<Bind> AllBinds()
        {
            var s = Store.Settings;
            if (s.FpsSwitcherOn) { yield return s.CycleKey; yield return s.CyclePad; }
            foreach (var b in new[] { s.MenuKey, s.MenuPad, s.HideKey, s.HidePad, s.ResetKey, s.ResetPad, s.RestartKey, s.RestartPad, s.NextProfileKey, s.NextProfilePad }) yield return b;
            if (s.FpsSwitcherOn) foreach (var p in Store.Active.Presets) { yield return p.Key; yield return p.Pad; }
            yield return Store.Active.SwapKey;
            yield return Store.Active.SwapPad;
        }

        // ---------- rebinding ----------

        private static void BindButton(string slot, string tab, Bind current, bool pad, Action<Bind> set, float width, GUIStyle style = null, string label = null)
        {
            bool listening = _capturing == slot && Capture.Active;
            bool pending = _clash != null && _clashSlot == slot;
            string text = listening ? (pad ? "Press a button… (6s)" : "Press a key…")
                : pending ? _clashBind.ToString()
                : label ?? current.ToString();
            if (!listening && !pending && OtherMods.ClashFor(current) != null) text = "⚠ " + text;
            var st = listening ? Theme.Listening : pending ? Theme.Clashing : style ?? Theme.BtnSmall;
            if ((listening || pending) && style == Theme.Plain) st = new GUIStyle(st) { fixedHeight = 0, padding = new RectOffset(8, 8, 3, 3) };
            var opts = width > 0 ? new[] { GUILayout.Width(width) } : new GUILayoutOption[0];
            Ui.Button(text, st, () =>
            {
                if (listening) { Capture.Cancel(); _capturing = null; return; }
                StartCapture(slot, tab, pad, set);
            }, opts);
        }

        private static void StartCapture(string slot, string tab, bool pad, Action<Bind> set)
        {
            _clash = null;
            _capturing = slot;
            Capture.Start(pad, b =>
            {
                _capturing = null;
                var c = OtherMods.ClashFor(b);
                if (c != null) { _clash = c; _clashBind = b; _clashApply = set; _clashSlot = slot; _clashTab = tab; _clashPad = pad; }
                else set(b);
            });
        }

        private static void ClashBox()
        {
            GUILayout.Space(5);
            var title = new GUIStyle(Theme.Name) { fontSize = 14, wordWrap = true };
            title.normal.textColor = Theme.Warn;
            string head = $"{Bind.Name(_clash.Key)} is {_clash.Action.ToLowerInvariant()} in the {_clash.Mod}";
            string body = $"Pressing {_clashBind} would also trigger {_clash.Action.ToLowerInvariant()} there.";
            GUILayout.BeginVertical(Theme.Alert);
            Line(Theme.ParaHeight(head, title, 380) + 2 + Theme.ParaHeight(body, Theme.Small, 380));
            GUILayout.BeginVertical();
            Theme.Para(head, title, 380);
            GUILayout.Space(2);
            Theme.Para(body, Theme.Small, 380);
            GUILayout.EndVertical();
            GUILayout.FlexibleSpace();
            string slot = _clashSlot, tab = _clashTab; bool pad = _clashPad; var apply = _clashApply;
            Middle(() => Ui.Button(pad ? "Pick another button" : "Pick another key", Theme.PrimarySmall, () => StartCapture(slot, tab, pad, apply)));
            GUILayout.Space(10);
            Middle(() => Ui.Button("Use anyway", Theme.BtnSmall, () => { _clashApply?.Invoke(_clashBind); _clash = null; }));
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();
        }
    }
}
