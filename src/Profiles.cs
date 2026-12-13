using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using Newtonsoft.Json;

namespace SpeedrunTools
{
    /// <summary>One FPS cap with its own keyboard and controller bind. Fps 0 = uncapped.</summary>
    public class FpsPreset
    {
        public int Fps = 60;
        public Bind Key = new Bind();
        public Bind Pad = new Bind();
    }

    /// <summary>Where a widget sits: its top-left corner as a fraction of the screen, and its size.</summary>
    public class WidgetPlace
    {
        public bool On = true;
        public float X, Y;
        public float Scale = 1f;
        public float Opacity = 1f;
        public string Style = "auto"; // widget-specific: input viewer auto/sticks/keys/bars, grabs total/splits
    }

    /// <summary>Everything a player can swap in one go: widgets and where they sit, FPS caps, binds and colours.</summary>
    public class Profile
    {
        public string Name = "Default";
        public Dictionary<string, WidgetPlace> Widgets = new Dictionary<string, WidgetPlace>();
        public List<FpsPreset> Presets = new List<FpsPreset>();
        public bool ToastOnSwitch = true;
        public string Primary = Theme.GamePrimary;
        public string Secondary = Theme.GameSecondary;
        public string Look = "game"; // "game" (Get To Work's own HUD look, the default) or "tools"
        public float HudScale = 1f;
        public float MouseSensitivity = 1f; // how far the input viewer's camera moves for a mouse swipe
        public bool ResetGrabsOnCheckpoint = false;
        public int Attempts;
        public Bind SwapKey = new Bind();
        public Bind SwapPad = new Bind();

        public WidgetPlace W(string id)
        {
            if (!Widgets.TryGetValue(id, out var w)) { w = Defaults.Widget(id); Widgets[id] = w; }
            return w;
        }
    }

    /// <summary>Binds and options that belong to the player, not a profile.</summary>
    public class Settings
    {
        public string ActiveProfile = "Default";
        public bool ImportOffered;
        public bool HideInLevelEditor = true; // no overlays while the GTW Level Editor is in edit mode; they come back on play
        public bool PauseWithMenu = true; // pause the game like Esc does while the tools menu or layout editor is open
        // the tools menu window: top-left as a fraction of the screen (-1: centred), size multiplier, height in board units
        public float MenuX = -1f, MenuY = -1f, MenuZoom = 1f, MenuHeight = 717f;
        public bool MenuSeen; // the "F1: tools menu" hint shows until the menu has been opened once
        public bool StreamFiles;
        public float StreamRate = 4f;
        public bool HideOverlaysWhenStreaming;
        public bool FpsSwitcherOn = true; // off: no caps, no cap binds, the game's own frame-rate setting applies
        public bool ReapplyCapOnLaunch = true;
        public int LastCap = -1; // -1: never set by us
        public Bind MenuKey = Bind.Of(UnityEngine.KeyCode.F1);
        public Bind MenuPad = Bind.Of(UnityEngine.KeyCode.JoystickButton6); // held for a second
        public Bind CycleKey = Bind.Of(UnityEngine.KeyCode.BackQuote);
        public Bind CyclePad = Bind.Of(UnityEngine.KeyCode.JoystickButton6, UnityEngine.KeyCode.JoystickButton9);
        public Bind HideKey = Bind.Of(UnityEngine.KeyCode.LeftControl, UnityEngine.KeyCode.H);
        public Bind HidePad = Bind.Of(UnityEngine.KeyCode.JoystickButton6, UnityEngine.KeyCode.JoystickButton3);
        public Bind ResetKey = Bind.Of(UnityEngine.KeyCode.LeftControl, UnityEngine.KeyCode.R);
        public Bind ResetPad = Bind.Of(UnityEngine.KeyCode.JoystickButton6, UnityEngine.KeyCode.JoystickButton2);
        public Bind RestartKey = new Bind(); // restart the level like the Esc menu's Restart; not set by default
        public Bind RestartPad = new Bind();
        public Bind NextProfileKey = Bind.Of(UnityEngine.KeyCode.LeftControl, UnityEngine.KeyCode.M);
        public Bind NextProfilePad = Bind.Of(UnityEngine.KeyCode.JoystickButton6, UnityEngine.KeyCode.JoystickButton5);
        /// <summary>Best grabs per split, by category key (e.g. "main"), saved when a finished run beats the time.</summary>
        public Dictionary<string, PbRecord> Pbs = new Dictionary<string, PbRecord>();
        /// <summary>Best split times and split attempts, by category key ("main", "doinkler"), saved automatically.</summary>
        public Dictionary<string, SplitRecord> SplitRecords = new Dictionary<string, SplitRecord>();
        public int SessionDay;
    }

    public class PbRecord
    {
        public float Seconds;
        public int[] Grabs = new int[0];
    }

    internal static class Defaults
    {
        public static WidgetPlace Widget(string id)
        {
            switch (id)
            {
                // the right-hand stack and the input viewer sit where the "HUD" board on the design canvas has them
                case Ids.Fps: return new WidgetPlace { X = 0.835f, Y = 0.022f, Style = "simple" };
                case Ids.Grabs: return new WidgetPlace { X = 0.835f, Y = 0.111f, Style = "total" };
                case Ids.Pods: return new WidgetPlace { X = 0.835f, Y = 0.181f, On = false, Style = "bar" };
                case Ids.Attempts: return new WidgetPlace { X = 0.835f, Y = 0.272f, On = false };
                case Ids.Times: return new WidgetPlace { X = 0.0125f, Y = 0.3f, On = false };
                case Ids.Inputs: return new WidgetPlace { X = 0.0125f, Y = 0.694f };
                case Ids.Label: return new WidgetPlace { X = 0.0125f, Y = 0.94f, Style = "full" };
                case Ids.Toast: return new WidgetPlace { X = 0.383f, Y = 0.022f };
                default: return new WidgetPlace();
            }
        }

        public static Profile NewProfile(string name)
        {
            var p = new Profile { Name = name };
            p.Presets.Add(new FpsPreset { Fps = 60, Key = Bind.Of(UnityEngine.KeyCode.Alpha1) });
            p.Presets.Add(new FpsPreset { Fps = 144, Key = Bind.Of(UnityEngine.KeyCode.Alpha2) });
            p.Presets.Add(new FpsPreset { Fps = 240, Key = Bind.Of(UnityEngine.KeyCode.Alpha3) });
            foreach (var id in Ids.All) p.W(id);
            return p;
        }
    }

    internal static class Ids
    {
        public const string Fps = "fps", Grabs = "grabs", Pods = "pods", Attempts = "attempts", Times = "times", Inputs = "inputs", Label = "label", Toast = "toast";
        public static readonly string[] All = { Fps, Inputs, Grabs, Times, Pods, Attempts, Label, Toast };
        public static string Name(string id) =>
            id == Fps ? "FPS display" : id == Inputs ? "Input viewer" : id == Grabs ? "Grab counter" : id == Pods ? "Podcast counter" :
            id == Attempts ? "Attempt counter" : id == Times ? "Split times" : id == Label ? "Verification label" : id == Toast ? "FPS switch message" : id;
    }

    /// <summary>Profiles and settings on disk: BepInEx/config/SpeedrunTools/, one JSON file per profile.</summary>
    internal static class Store
    {
        public static string Root => Path.Combine(Paths.ConfigPath, "SpeedrunTools");
        private static string ProfileDir => Path.Combine(Root, "profiles");
        private static string SettingsFile => Path.Combine(Root, "settings.json");

        public static Settings Settings = new Settings();
        public static List<Profile> Profiles = new List<Profile>();
        public static Profile Active;

        public static event Action Changed;

        private static readonly JsonSerializerSettings Json = new JsonSerializerSettings
        {
            Formatting = Formatting.Indented,
            ObjectCreationHandling = ObjectCreationHandling.Replace,
            NullValueHandling = NullValueHandling.Ignore,
        };

        public static void Load()
        {
            Directory.CreateDirectory(ProfileDir);
            try { if (File.Exists(SettingsFile)) Settings = JsonConvert.DeserializeObject<Settings>(File.ReadAllText(SettingsFile), Json) ?? new Settings(); }
            catch (Exception e) { Plugin.Log.LogError("Could not read settings.json, using defaults: " + e.Message); Settings = new Settings(); }

            Profiles.Clear();
            foreach (var f in Directory.GetFiles(ProfileDir, "*.json").OrderBy(x => x))
            {
                try
                {
                    var p = JsonConvert.DeserializeObject<Profile>(File.ReadAllText(f), Json);
                    if (p == null) continue;
                    if (string.IsNullOrEmpty(p.Name)) p.Name = Path.GetFileNameWithoutExtension(f);
                    foreach (var id in Ids.All) p.W(id);
                    Profiles.Add(p);
                }
                catch (Exception e) { Plugin.Log.LogError($"Could not read profile {Path.GetFileName(f)}: {e.Message}"); }
            }
            if (Profiles.Count == 0) { Profiles.Add(Defaults.NewProfile("Default")); SaveProfile(Profiles[0]); }
            Active = Profiles.FirstOrDefault(p => p.Name == Settings.ActiveProfile) ?? Profiles[0];
            Settings.ActiveProfile = Active.Name;
        }

        public static void Use(Profile p)
        {
            if (p == null || p == Active) return;
            Active = p;
            Settings.ActiveProfile = p.Name;
            SaveSettings();
            Theme.Invalidate();
            Changed?.Invoke();
        }

        public static void Next()
        {
            if (Profiles.Count < 2) return;
            int i = Profiles.IndexOf(Active);
            Use(Profiles[(i + 1) % Profiles.Count]);
        }

        public static Profile Add(Profile p)
        {
            p.Name = UniqueName(p.Name);
            Profiles.Add(p);
            SaveProfile(p);
            return p;
        }

        public static Profile Duplicate(Profile src)
        {
            var copy = JsonConvert.DeserializeObject<Profile>(JsonConvert.SerializeObject(src, Json), Json);
            copy.Name = src.Name + " copy";
            copy.Attempts = 0;
            return Add(copy);
        }

        public static void Rename(Profile p, string name)
        {
            name = (name ?? "").Trim();
            if (name.Length == 0 || name == p.Name) return;
            string old = FileFor(p);
            p.Name = UniqueName(name);
            try { if (File.Exists(old)) File.Delete(old); } catch { }
            SaveProfile(p);
            if (p == Active) { Settings.ActiveProfile = p.Name; SaveSettings(); }
        }

        public static void Delete(Profile p)
        {
            if (Profiles.Count < 2) return;
            Profiles.Remove(p);
            try { File.Delete(FileFor(p)); } catch { }
            if (Active == p) Use(Profiles[0]);
        }

        /// <summary>A profile as one line of text, to paste into Discord and back.</summary>
        public static string ShareCode(Profile p)
        {
            var json = JsonConvert.SerializeObject(p, Formatting.None, Json);
            return "STP1:" + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(json));
        }

        public static Profile FromShareCode(string code)
        {
            code = (code ?? "").Trim();
            if (!code.StartsWith("STP1:")) return null;
            try
            {
                var json = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(code.Substring(5)));
                var p = JsonConvert.DeserializeObject<Profile>(json, Json);
                if (p == null) return null;
                p.Attempts = 0;
                foreach (var id in Ids.All) p.W(id);
                return Add(p);
            }
            catch { return null; }
        }

        private static string UniqueName(string name)
        {
            string n = name; int i = 2;
            while (Profiles.Any(x => x.Name.Equals(n, StringComparison.OrdinalIgnoreCase))) n = $"{name} {i++}";
            return n;
        }

        private static string FileFor(Profile p)
        {
            var safe = new string(p.Name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c).ToArray());
            return Path.Combine(ProfileDir, safe + ".json");
        }

        // Saving is batched: changes mark things dirty and they're written at most twice a second.
        private static bool _dirtyProfile, _dirtySettings;
        private static float _nextWrite;

        public static void MarkProfile() => _dirtyProfile = true;
        public static void MarkSettings() => _dirtySettings = true;

        public static void Tick(float now)
        {
            if (now < _nextWrite || !(_dirtyProfile || _dirtySettings)) return;
            _nextWrite = now + 0.5f;
            if (_dirtyProfile) { _dirtyProfile = false; SaveProfile(Active); }
            if (_dirtySettings) { _dirtySettings = false; SaveSettings(); }
        }

        public static void Flush()
        {
            if (_dirtyProfile) SaveProfile(Active);
            if (_dirtySettings) SaveSettings();
            _dirtyProfile = _dirtySettings = false;
        }

        public static void SaveProfile(Profile p)
        {
            try { Directory.CreateDirectory(ProfileDir); File.WriteAllText(FileFor(p), JsonConvert.SerializeObject(p, Json)); }
            catch (Exception e) { Plugin.Log.LogError("Could not save profile: " + e.Message); }
        }

        public static void SaveSettings()
        {
            try { Directory.CreateDirectory(Root); File.WriteAllText(SettingsFile, JsonConvert.SerializeObject(Settings, Json)); }
            catch (Exception e) { Plugin.Log.LogError("Could not save settings: " + e.Message); }
        }
    }
}
