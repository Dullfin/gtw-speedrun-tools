using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using UnityEngine;

namespace SpeedrunTools
{
    /// <summary>
    /// A key or button, or a chord of them (Ctrl + PageDown, Select + X). Read through Unity's legacy input,
    /// the same way the Practice Mod and FPS Limit Mod read theirs, so binds mean the same thing in all three.
    /// The last key is the trigger; the others must be held.
    /// </summary>
    public class Bind
    {
        public List<KeyCode> Keys = new List<KeyCode>();

        public static Bind Of(params KeyCode[] keys) => new Bind { Keys = keys.ToList() };

        public bool Empty => Keys == null || Keys.Count == 0;
        public KeyCode Trigger => Empty ? KeyCode.None : Keys[Keys.Count - 1];

        /// <summary>Keys that turn a plain bind into a different chord: a bind only fires if none it doesn't list are held.</summary>
        private static readonly KeyCode[] Modifiers =
        {
            KeyCode.LeftControl, KeyCode.RightControl, KeyCode.LeftShift, KeyCode.RightShift, KeyCode.LeftAlt, KeyCode.RightAlt,
            KeyCode.JoystickButton6,
        };

        public bool Pressed()
        {
            if (Empty || !Pad.Down(Trigger)) return false;
            for (int i = 0; i < Keys.Count - 1; i++) if (!HeldEither(Keys[i])) return false;
            foreach (var m in Modifiers)
                if (Pad.Held(m) && !Keys.Any(k => Same(k, m))) return false;
            return true;
        }

        public bool Held()
        {
            if (Empty) return false;
            foreach (var k in Keys) if (!HeldEither(k)) return false;
            return true;
        }

        private static bool Same(KeyCode a, KeyCode b) => a == b || Twin(a) == b;
        private static bool HeldEither(KeyCode k) => Pad.Held(k) || (Twin(k) != KeyCode.None && Input.GetKey(Twin(k)));
        private static KeyCode Twin(KeyCode k) =>
            k == KeyCode.LeftControl ? KeyCode.RightControl : k == KeyCode.RightControl ? KeyCode.LeftControl :
            k == KeyCode.LeftShift ? KeyCode.RightShift : k == KeyCode.RightShift ? KeyCode.LeftShift :
            k == KeyCode.LeftAlt ? KeyCode.RightAlt : k == KeyCode.RightAlt ? KeyCode.LeftAlt : KeyCode.None;

        public override string ToString() => Empty ? "Unbound" : string.Join(" + ", Keys.Select(Name));

        public bool SameAs(Bind o) => o != null && !Empty && !o.Empty && Keys.Count == o.Keys.Count && Keys.Zip(o.Keys, Same).All(x => x);

        public static bool IsPad(KeyCode k) => SpeedrunTools.Pad.IsPad(k);

        /// <summary>Pad buttons by the connected pad's names (Xbox or PlayStation), keys by a short name.</summary>
        public static string Name(KeyCode k)
        {
            if (IsPad(k)) return SpeedrunTools.Pad.Name(k);
            switch (k)
            {
                case KeyCode.LeftControl: case KeyCode.RightControl: return "Ctrl";
                case KeyCode.LeftShift: case KeyCode.RightShift: return "Shift";
                case KeyCode.LeftAlt: case KeyCode.RightAlt: return "Alt";
                case KeyCode.PageDown: return "PgDn";
                case KeyCode.BackQuote: return "` (tilde key)";
                case KeyCode.PageUp: return "PgUp";
                case KeyCode.Alpha0: case KeyCode.Alpha1: case KeyCode.Alpha2: case KeyCode.Alpha3: case KeyCode.Alpha4:
                case KeyCode.Alpha5: case KeyCode.Alpha6: case KeyCode.Alpha7: case KeyCode.Alpha8: case KeyCode.Alpha9:
                    return ((int)k - (int)KeyCode.Alpha0).ToString();
                default: return k.ToString();
            }
        }
    }

    /// <summary>
    /// Listens for a new bind: hold any modifiers / Select, then press the key or button. Delete clears the bind.
    /// A pad rebind takes any button, B included; Escape cancels it, and after 6 seconds it gives up.
    /// </summary>
    internal static class Capture
    {
        public static Action<Bind> Done;
        public static bool Pad;
        public static bool Active => Done != null;
        public static float Until;
        private static int _startFrame;
        private static bool _selectAlone; // Select went down and nothing else was pressed with it yet

        private static readonly KeyCode[] HoldOnly =
        {
            KeyCode.LeftControl, KeyCode.RightControl, KeyCode.LeftShift, KeyCode.RightShift, KeyCode.LeftAlt, KeyCode.RightAlt, KeyCode.JoystickButton6,
        };

        public static void Start(bool pad, Action<Bind> done)
        {
            Done = done;
            Pad = pad;
            Until = Time.unscaledTime + 6f;
            _startFrame = Time.frameCount;
            _selectAlone = false;
        }

        public static void Cancel() => Done = null;

        public static void Update()
        {
            if (!Active || Time.frameCount <= _startFrame + 1) return;
            if (Time.unscaledTime > Until) { Cancel(); return; }
            // B (Circle) is a bind like any other button; a pad rebind ends by itself after 6 s, or with Esc
            if (Pad && Input.GetKeyDown(KeyCode.Escape)) { Cancel(); return; }
            if (Input.GetKeyDown(KeyCode.Delete)) { Finish(new Bind()); return; } // clears a key or a pad bind

            if (Pad)
            {
                // read per pad and translated, so a PlayStation pad's Cross is stored as A, Create as Select, ...
                // Select on its own is a bind too (the menu's "hold Select"): it counts once it's let go with nothing pressed
                if (SpeedrunTools.Pad.Down(SpeedrunTools.Pad.Select)) _selectAlone = true;
                int l = SpeedrunTools.Pad.AnyDown();
                if (l == SpeedrunTools.Pad.Select) l = -1;
                if (l < 0)
                {
                    if (_selectAlone && !SpeedrunTools.Pad.Held(KeyCode.JoystickButton6)) Finish(Bind.Of(KeyCode.JoystickButton6));
                    return;
                }
                _selectAlone = false;
                var pb = new Bind();
                if (SpeedrunTools.Pad.Held(KeyCode.JoystickButton6)) pb.Keys.Add(KeyCode.JoystickButton6);
                pb.Keys.Add(SpeedrunTools.Pad.Key(l));
                Finish(pb);
                return;
            }
            foreach (KeyCode k in AllKeys)
            {
                if (!Input.GetKeyDown(k) || HoldOnly.Contains(k)) continue;
                if (Bind.IsPad(k)) continue;
                var b = new Bind();
                foreach (var h in HoldOnly) if (Input.GetKey(h) && !Bind.IsPad(h)) b.Keys.Add(h);
                b.Keys.Add(k);
                Finish(b);
                return;
            }
        }

        private static void Finish(Bind b)
        {
            var d = Done;
            Done = null;
            d?.Invoke(b);
        }

        private static readonly KeyCode[] AllKeys = ((KeyCode[])Enum.GetValues(typeof(KeyCode)))
            .Where(k => k != KeyCode.None && k != KeyCode.Escape && k != KeyCode.Delete && !(k >= KeyCode.Mouse0 && k <= KeyCode.Mouse6)).Distinct().ToArray();
    }

    /// <summary>
    /// The other mods runners use alongside this one. Their configs are read so a rebind can warn before it
    /// takes a key they already use (pressing it would trigger both).
    /// </summary>
    internal static class OtherMods
    {
        public class Taken
        {
            public string Mod, Action;
            public KeyCode Key;
        }

        public static readonly List<Taken> Binds = new List<Taken>();
        public static string PracticeVersion;
        public static bool PracticeFound => PracticeVersion != null;
        /// <summary>Practice Mod 4.x (the rewrite), then the original Practice Mod's 3.x and 1.x IDs.</summary>
        public static readonly string[] PracticeGuids = { "com.Dullfin.PracticeMod", "com.palmblom.practicemod", "com.Palmblom.SpeedrunPracticeMod" };

        /// <summary>True while a Practice Mod is actually loaded this session (not just installed), which makes runs leaderboard-invalid.</summary>
        public static bool PracticeLoaded => PracticeGuids.Any(BepInEx.Bootstrap.Chainloader.PluginInfos.ContainsKey);
        public static bool FpsLimitFound;
        public static bool TasFound;
        public static string TasCfg => Path.Combine(Paths.ConfigPath, "com.Dullfin.GTWTas.cfg");

        public static bool LevelEditorFound;
        public static string LevelEditorCfg => Path.Combine(Paths.ConfigPath, "com.Dullfin.GTWLevelEditor.cfg");

        /// <summary>
        /// The Level Editor's keys that work outside its edit mode (in edit mode Speedrun Tools' own binds are off, see
        /// LevelEditorLink). Values are "F8", "F8 + LeftControl" (a BepInEx shortcut) or "T, Shift+Y" (its key lists).
        /// </summary>
        private static readonly Dictionary<string, string> LevelEditorNames = new Dictionary<string, string>
        {
            { "ToggleEditor", "Open / close the editor" }, { "TogglePanel", "Editor panel" }, { "RespawnCheckpoint", "Back to checkpoint (custom levels)" },
        };

        public static string PracticeCfg => Path.Combine(Paths.ConfigPath, "com.Palmblom.SpeedrunPracticeMod.cfg");
        public static string Practice3Cfg => Path.Combine(Paths.ConfigPath, "com.palmblom.practicemod.cfg");
        public static string GtwPracticeSettings => Path.Combine(Paths.ConfigPath, "GTWPracticeMod", "settings.json");

        private static readonly Dictionary<string, string> GtwPracticeNames = new Dictionary<string, string>
        {
            { "menu", "Practice menu" }, { "setCheckpoint", "Set checkpoint" }, { "teleport", "Teleport" }, { "noclip", "Noclip" },
            { "noclipUp", "Noclip up" }, { "noclipDown", "Noclip down" }, { "noclipFast", "Noclip fast" }, { "slowMotion", "Slow motion" },
            { "physics", "Physics mod" }, { "climbHelper", "Climb helper" }, { "linePrediction", "Line prediction" }, { "watch", "Watch on screen" }, { "segmentEnd", "Set segment end" }, { "rewind", "Rewind" }, { "trail", "Trail" },
        };

        private static readonly Dictionary<string, string> Practice3Names = new Dictionary<string, string>
        {
            { "Menu", "Practice menu" }, { "Noclip", "Noclip" }, { "NoclipUp", "Noclip up" }, { "NoclipDown", "Noclip down" },
            { "NoclipFast", "Noclip fast" }, { "Teleport", "Teleport" }, { "TimeScale", "Time scale" }, { "TempCheckpoint", "Set checkpoint" },
            { "PhysicsMod", "Physics mod" },
        };

        private static bool Loaded(string guid, out string version)
        {
            version = null;
            if (!BepInEx.Bootstrap.Chainloader.PluginInfos.TryGetValue(guid, out var info)) return false;
            version = info.Metadata.Version.ToString();
            return true;
        }

        /// <summary>Practice Mod 4.x's binds, from its settings.json: each action has a key, a second key and a pad bind.</summary>
        private static void LoadGtwPractice()
        {
            try
            {
                var root = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(GtwPracticeSettings));
                if (!(root["Binds"] is Newtonsoft.Json.Linq.JObject binds)) return;
                foreach (var prop in binds.Properties())
                {
                    if (!GtwPracticeNames.TryGetValue(prop.Name, out var action)) continue;
                    foreach (var slot in new[] { "Key", "AltKey", "Pad" })
                    {
                        // a chord's last key is the one that fires it; its modifiers alone do nothing
                        var keys = prop.Value[slot]?["Keys"] as Newtonsoft.Json.Linq.JArray;
                        if (keys == null || keys.Count == 0) continue;
                        if (TryKey((string)keys[keys.Count - 1], out var k) && k != KeyCode.None)
                            Binds.Add(new Taken { Mod = "Practice Mod", Action = action, Key = k });
                    }
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning("Couldn't read Practice Mod's binds: " + e.Message); }
        }
        public static string FpsLimitCfg => Path.Combine(Paths.ConfigPath, "com.Palmblom.FpsLimitMod.cfg");

        private static readonly Dictionary<string, string> PracticeNames = new Dictionary<string, string>
        {
            { "MenuKey", "Practice menu" }, { "NoclipKey", "Noclip" }, { "TeleportKey", "Teleport" }, { "TimeScaleKey", "Time scale" },
            { "TempCheckpointKey", "Set checkpoint" }, { "PhysicsModKey", "Physics mod" },
            { "ControllerMenuKey", "Practice menu" }, { "ControllerNoclipKey", "Noclip" }, { "ControllerTeleportKey", "Teleport" },
            { "ControllerTimeScaleKey", "Time scale" }, { "ControllerTempCheckpointKey", "Set checkpoint" }, { "ControllerPhysicsModKey", "Physics mod" },
        };

        public static void Load()
        {
            Binds.Clear();
            PracticeVersion = null;
            if (Loaded(PracticeGuids[0], out var gtwVersion) || (File.Exists(GtwPracticeSettings) && (PluginPath("practice mod") ?? PluginPath("gtwpracticemod")) != null))
            {
                PracticeVersion = gtwVersion ?? "";
                if (File.Exists(GtwPracticeSettings)) LoadGtwPractice();
            }
            else if (Loaded(PracticeGuids[1], out var v3) && File.Exists(Practice3Cfg))
            {
                // 3.x: <Action>Binding1/2 = Key:Tab, JoyBtn:3:Y or JoyAxis:...; only keys are checked
                PracticeVersion = v3;
                foreach (var (key, value, _) in Cfg(Practice3Cfg))
                {
                    if (key == null || !key.Contains("Binding") || !value.StartsWith("Key:")) continue;
                    if (Practice3Names.TryGetValue(key.Substring(0, key.IndexOf("Binding")), out var action) && TryKey(value.Substring(4), out var k) && k != KeyCode.None)
                        Binds.Add(new Taken { Mod = "Practice Mod", Action = action, Key = k });
                }
            }
            else if (File.Exists(PracticeCfg))
            {
                foreach (var (key, value, header) in Cfg(PracticeCfg))
                {
                    if (header != null && header.Contains("SpeedrunPracticeMod v")) PracticeVersion = header.Substring(header.IndexOf(" v") + 2).Trim();
                    if (key != null && PracticeNames.TryGetValue(key, out var action) && TryKey(value, out var k) && k != KeyCode.None)
                        Binds.Add(new Taken { Mod = "Practice Mod", Action = action, Key = k });
                }
                if (PracticeVersion == null) PracticeVersion = "";
            }
            FpsLimitFound = File.Exists(FpsLimitCfg) && FpsLimitPluginPath() != null;

            LevelEditorFound = File.Exists(LevelEditorCfg) && PluginPath("gtwleveleditor") != null;
            if (LevelEditorFound)
                foreach (var (key, value, _) in Cfg(LevelEditorCfg))
                {
                    if (key == null || !LevelEditorNames.TryGetValue(key, out var action)) continue;
                    foreach (var part in value.Split(',', '+'))
                    {
                        var p = part.Trim();
                        if (p.StartsWith("Shift", StringComparison.OrdinalIgnoreCase) && p.Length > 5) p = p.Substring(5).TrimStart('+', ' ');
                        if (p.Length > 0 && !p.Contains("Control") && !p.Contains("Shift") && !p.Contains("Alt") && TryKey(p, out var k) && k != KeyCode.None)
                            Binds.Add(new Taken { Mod = "Level Editor", Action = action, Key = k });
                    }
                }

            // GTW TAS Tools: every [Keys] entry is a plain KeyCode (ToggleTimeline = F8 ...)
            TasFound = File.Exists(TasCfg) && PluginPath("gtwtas") != null;
            if (TasFound)
                foreach (var (key, value, _) in Cfg(TasCfg))
                    if (key != null && value.Length > 0 && !char.IsDigit(value[0]) && value != "None" && TryKey(value, out var k) && Enum.IsDefined(typeof(KeyCode), k))
                        Binds.Add(new Taken { Mod = "TAS Tools", Action = Words(key), Key = k });
        }

        private static string Words(string camel) =>
            System.Text.RegularExpressions.Regex.Replace(camel, "(?<=[a-z])(?=[A-Z])", " ").ToLowerInvariant();

        public static string PluginPath(string contains)
        {
            try
            {
                foreach (var f in Directory.GetFiles(Paths.PluginPath, "*.dll", SearchOption.AllDirectories))
                    if (Path.GetFileName(f).ToLowerInvariant().Contains(contains)) return f;
            }
            catch { }
            return null;
        }

        /// <summary>What a bind would also trigger in another mod, or null.</summary>
        public static Taken ClashFor(Bind b)
        {
            if (b == null || b.Empty) return null;
            foreach (var k in b.Keys)
            {
                var t = Binds.FirstOrDefault(x => x.Key == k);
                if (t != null) return t;
            }
            return null;
        }

        public static string FpsLimitPluginPath()
        {
            try
            {
                foreach (var f in Directory.GetFiles(Paths.PluginPath, "*.dll", SearchOption.AllDirectories))
                {
                    var n = Path.GetFileName(f).ToLowerInvariant();
                    if (n.Contains("fpslimit") || n.Contains("fps_limit") || n.Contains("fpslimiter")) return f;
                }
            }
            catch { }
            return null;
        }

        internal static IEnumerable<(string key, string value, string header)> Cfg(string path)
        {
            foreach (var raw in File.ReadAllLines(path))
            {
                var line = raw.Trim();
                if (line.StartsWith("##")) { yield return (null, null, line); continue; }
                if (line.Length == 0 || line.StartsWith("#") || line.StartsWith("[")) continue;
                int eq = line.IndexOf('=');
                if (eq < 0) continue;
                yield return (line.Substring(0, eq).Trim(), line.Substring(eq + 1).Trim(), null);
            }
        }

        internal static bool TryKey(string s, out KeyCode k) => Enum.TryParse(s, true, out k);
    }
}
