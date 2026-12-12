using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using UnityEngine;

namespace SpeedrunTools
{
    /// <summary>
    /// First launch: if FPS Limit Mod settings are found, offer to copy its caps and binds into a profile called
    /// "Imported", optionally turning single pad buttons into Select chords and switching the old mod off
    /// (moved to plugins_disabled, as the GTW mod manager does). Nothing is deleted.
    /// </summary>
    internal static class Importer
    {
        public static bool Show;
        private static float _shownAt = -1f;
        /// <summary>Pad presses are ignored for a moment after the dialog appears, so a held button can't dismiss it unseen.</summary>
        public static bool Settled => _shownAt >= 0f && Time.unscaledTime - _shownAt > 1.5f;
        private static bool _chord = true, _disable = true;
        private static List<(int fps, KeyCode key)> _kb, _pad;

        public static bool Available => File.Exists(OtherMods.FpsLimitCfg);

        public static void Init()
        {
            if (!Store.Settings.ImportOffered && Available)
            {
                Read();
                Plugin.Log.LogInfo($"FPS Limit Mod settings found: {_kb.Count} keyboard and {_pad.Count} controller caps.");
                if (_kb.Count + _pad.Count > 0) { Show = true; _shownAt = -1f; }
                else { Store.Settings.ImportOffered = true; Store.MarkSettings(); }
            }
        }

        private static void Read()
        {
            _kb = new List<(int, KeyCode)>();
            _pad = new List<(int, KeyCode)>();
            var sections = new Dictionary<string, Dictionary<string, string>>();
            string section = "";
            foreach (var raw in File.ReadAllLines(OtherMods.FpsLimitCfg))
            {
                var line = raw.Trim();
                if (line.StartsWith("[") && line.EndsWith("]")) { section = line.Trim('[', ']'); continue; }
                if (line.Length == 0 || line.StartsWith("#")) continue;
                int eq = line.IndexOf('=');
                if (eq < 0) continue;
                if (!sections.TryGetValue(section, out var d)) sections[section] = d = new Dictionary<string, string>();
                d[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
            }
            void Take(string sec, string keyName, List<(int, KeyCode)> into)
            {
                if (!sections.TryGetValue(sec, out var d) || !d.TryGetValue("Count", out var cs) || !int.TryParse(cs, out int n)) return;
                for (int i = 0; i < n; i++)
                    if (d.TryGetValue(keyName + i, out var k) && d.TryGetValue("Value" + i, out var v) && OtherMods.TryKey(k, out var code) && int.TryParse(v, out int fps))
                        into.Add((fps, code));
            }
            Take("KeyboardBindings", "Key", _kb);
            Take("ControllerBindings", "Button", _pad);
        }

        private static void Import()
        {
            var p = Defaults.NewProfile("Imported");
            p.Presets.Clear();
            foreach (var (fps, key) in _kb) p.Presets.Add(new FpsPreset { Fps = fps, Key = Bind.Of(key) });
            foreach (var (fps, button) in _pad)
            {
                var b = PadBind(button);
                var slot = p.Presets.FirstOrDefault(x => x.Fps == fps && x.Pad.Empty);
                if (slot != null) slot.Pad = b;
                else p.Presets.Add(new FpsPreset { Fps = fps, Pad = b });
            }
            // A chord the old mod used beats one of our own global pad binds: those are cleared rather than doing two things.
            foreach (var (name, get, clear) in Globals())
                if (p.Presets.Any(x => x.Pad.SameAs(get()))) { Plugin.Log.LogInfo($"Cleared the {name} pad bind: an imported cap uses it."); clear(); }
            Store.MarkSettings();
            Store.Use(Store.Add(p));
            string moved = "";
            var dll = OtherMods.FpsLimitPluginPath();
            if (_disable && dll != null)
            {
                try
                {
                    var dest = Path.Combine(Paths.BepInExRootPath, "plugins_disabled", Path.GetFileName(dll));
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    if (File.Exists(dest)) File.Delete(dest);
                    File.Move(dll, dest);
                    moved = " FPS Limit Mod is switched off from the next launch.";
                }
                catch (Exception e) { moved = " Couldn't switch FPS Limit Mod off: " + e.Message; }
            }
            Plugin.Log.LogInfo($"Imported {p.Presets.Count} caps from FPS Limit Mod.{moved}");
            Toast.Show("IMPORTED FPS LIMIT MOD", $"{p.Presets.Count} caps");
        }

        private static IEnumerable<(string, Func<Bind>, Action)> Globals()
        {
            var s = Store.Settings;
            yield return ("cycle caps", () => s.CyclePad, () => s.CyclePad = new Bind());
            yield return ("hide all", () => s.HidePad, () => s.HidePad = new Bind());
            yield return ("reset grabs", () => s.ResetPad, () => s.ResetPad = new Bind());
            yield return ("next profile", () => s.NextProfilePad, () => s.NextProfilePad = new Bind());
        }

        private static Bind PadBind(KeyCode button) => _chord && button != KeyCode.JoystickButton6 ? Bind.Of(KeyCode.JoystickButton6, button) : Bind.Of(button);

        private static void Close()
        {
            Plugin.Log.LogInfo("Import dialog closed.");
            Show = false;
            Store.Settings.ImportOffered = true;
            Store.MarkSettings();
        }

        private static float _height = 560f;
        private static GUIStyle _capStyle, _bindStyle, _note;

        /// <summary>Drawn like the "First launch" board on the design canvas.</summary>
        public static void Draw()
        {
            if (!Show) return;
            if (_kb == null) Read();
            if (_shownAt < 0f) { _shownAt = Time.unscaledTime; Ui.ResetFocus(99); }
            if (_capStyle == null || _capStyle.font != Theme.Mono)
            {
                _capStyle = new GUIStyle(Theme.MonoBold) { fontSize = 14, wordWrap = false, alignment = TextAnchor.MiddleLeft, fixedHeight = 26, padding = new RectOffset(0, 0, 0, 0) };
                _note = new GUIStyle(Theme.Tiny) { wordWrap = false, alignment = TextAnchor.MiddleLeft, fixedHeight = 44 };
                _capStyle.normal.textColor = Theme.Text;
                _bindStyle = new GUIStyle(Theme.Small) { fontSize = 13, wordWrap = false, alignment = TextAnchor.MiddleRight, fixedHeight = 26, padding = new RectOffset(0, 0, 0, 0) };
                _bindStyle.normal.textColor = Theme.Dim;
            }
            float s = Menu.Scale;
            var old = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
            float w = Screen.width / s, h = Screen.height / s;
            const float W = 780f, PadX = 28f, PadY = 24f, Inner = W - PadX * 2;
            Theme.Fill(new Rect(0, 0, w, h), new Color(8 / 255f, 9 / 255f, 12 / 255f, 0.62f));
            var win = new Rect(Mathf.Round(w / 2f - W / 2f), Mathf.Round(h / 2f - _height / 2f), W, _height);
            Theme.Box(win, Theme.Panel, 12);
            Ui.BeginFrame();
            GUILayout.BeginArea(new Rect(win.x + PadX, win.y + PadY, Inner, h));
            GUILayout.BeginVertical();
            GUILayout.Label("FIRST LAUNCH", Theme.Caps);
            GUILayout.Space(6);
            var h1 = new GUIStyle(Theme.Title) { fontSize = 24 };
            GUILayout.Label("Bring over your FPS Limit Mod setup?", h1);
            GUILayout.Space(6);
            var lead = new GUIStyle(Theme.Body) { wordWrap = true };
            lead.normal.textColor = Theme.Dim;
            Theme.Para("Speedrun Tools found FPS Limit Mod settings. It can copy its caps and binds into a new profile, so your fingers already know them.", lead, Inner);
            GUILayout.Space(16);
            GUILayout.BeginHorizontal();
            float half = (Inner - 12) / 2f;
            List("KEYBOARD CAPS", _kb.Select(x => (x.fps, Bind.Name(x.key))), half);
            GUILayout.Space(12);
            List("CONTROLLER CAPS", _pad.Select(x => (x.fps, _chord && x.key != KeyCode.JoystickButton6 ? "Select + " + Bind.Name(x.key) : Bind.Name(x.key))), half);
            GUILayout.EndHorizontal();
            GUILayout.Space(16);
            Option("Turn single pad buttons into Select chords", "So pressing X in-game never changes the cap", _chord, v => _chord = v, Inner);
            if (OtherMods.FpsLimitPluginPath() != null)
            {
                GUILayout.Space(10);
                Option("Switch FPS Limit Mod off", "Moves it to plugins_disabled so the two don't fight over the frame rate", _disable, v => _disable = v, Inner);
            }
            var taken = Globals().Where(g => _pad.Any(x => PadBind(x.key).SameAs(g.Item2()))).Select(g => $"{g.Item2()} ({g.Item1})").ToList();
            if (taken.Count > 0)
            {
                GUILayout.Space(12);
                var warn = new GUIStyle(Theme.Small) { wordWrap = true };
                warn.normal.textColor = Theme.Warn;
                Theme.Para($"Already used here: {string.Join(", ", taken)}. Importing clears those so each press does one thing; you can rebind them in Menu & binds.", warn, Inner);
            }
            GUILayout.Space(18);
            Theme.Fill(GUILayoutUtility.GetRect(Inner + PadX * 2, 1, GUILayout.Width(Inner)), Theme.Divider);
            GUILayout.Space(16);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Nothing is deleted. You can import again from Profiles.", _note);
            GUILayout.FlexibleSpace();
            Ui.Button("Start fresh", Theme.Btn, () => Close());
            GUILayout.Space(10);
            Ui.Button("Import as “Imported”", Theme.PrimaryBtn, () => { Import(); Close(); });
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();
            if (Event.current.type == EventType.Repaint) _height = GUILayoutUtility.GetLastRect().height + PadY * 2;
            GUILayout.EndArea();
            Ui.EndFrame();
            GUI.matrix = old;
        }

        private static void List(string title, IEnumerable<(int fps, string bind)> rows, float width)
        {
            GUILayout.BeginVertical(Theme.Card, GUILayout.Width(width));
            var t = new GUIStyle(Theme.Caps) { fontSize = 13 };
            GUILayout.Label(title, t);
            GUILayout.Space(8);
            bool any = false;
            foreach (var (fps, bind) in rows)
            {
                any = true;
                GUILayout.BeginHorizontal(GUILayout.Height(26));
                GUILayout.Label(fps == 0 ? "uncapped" : fps + " FPS", _capStyle);
                GUILayout.FlexibleSpace();
                GUILayout.Label(bind, _bindStyle);
                GUILayout.EndHorizontal();
            }
            if (!any) GUILayout.Label("none", _bindStyle);
            GUILayout.EndVertical();
        }

        /// <summary>A canvas checkbox: 22 px, filled with the primary colour and a tick when on.</summary>
        private static void Option(string title, string desc, bool value, Action<bool> set, float width)
        {
            var r = GUILayoutUtility.GetRect(width, 44, GUILayout.Width(width), GUILayout.Height(44));
            bool hit = Ui.Hit(r, out bool hover);
            var box = new Rect(r.x, r.y + 2, 22, 22);
            if (value)
            {
                Theme.Box(box, Theme.Primary, 5);
                // a glyph, not rotated lines: rotation inside a layout area lands in the wrong place
                Theme.Write(new Rect(box.x, box.y - 1, box.width, box.height), "✓", Theme.OnPrimary, 16, TextAnchor.MiddleCenter, true);
            }
            else Theme.Box(box, hover ? new Color(1f, 1f, 1f, 0.06f) : Color.clear, 5, Theme.Faint);
            if (value && hover) Theme.Box(box, new Color(1f, 1f, 1f, 0.08f), 5);
            Theme.Write(new Rect(r.x + 34, r.y, width - 34, 26), title, Theme.Text, 14, TextAnchor.MiddleLeft, true);
            Theme.Write(new Rect(r.x + 34, r.y + 24, width - 34, 18), desc, Theme.Muted, 12);
            if (hit) set(!value);
        }
    }
}
