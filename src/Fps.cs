using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SpeedrunTools
{
    /// <summary>
    /// The FPS switcher (sets Application.targetFrameRate, VSync off while a cap is set) and the FPS display's
    /// numbers. Everything is measured in real time, so the Practice Mod's slow motion doesn't skew it.
    /// </summary>
    internal static class Fps
    {
        /// <summary>The cap we set: -1 none (the game's own), 0 uncapped, else frames a second.</summary>
        public static int Cap = -1;
        public static int PresetIndex = -1;
        public static int PrevCap = -1;      // the cap before the last change, for the short verification label
        public static float ChangedAt = -1f; // run time of that change
        private static int _savedVSync = -1;

        public static string CapText => Cap < 0 ? "game" : Cap == 0 ? "off" : Cap.ToString();

        public static void Init()
        {
            var s = Store.Settings;
            if (s.FpsSwitcherOn && s.ReapplyCapOnLaunch && s.LastCap >= 0) Set(s.LastCap, -1, false);
        }

        public static void Set(int fps, int presetIndex, bool announce = true)
        {
            if (!Store.Settings.FpsSwitcherOn) return;
            if (_savedVSync < 0) _savedVSync = QualitySettings.vSyncCount;
            if (Mathf.Max(0, fps) != Cap) { PrevCap = Cap; ChangedAt = GameHooks.RunSeconds; }
            Cap = Mathf.Max(0, fps);
            PresetIndex = presetIndex;
            Apply();
            ResetLow(); // the low is judged against the cap, so it starts over with a new one
            Store.Settings.LastCap = Cap;
            Store.MarkSettings();
            if (announce) Toast.Show($"FPS CAP: {(Cap == 0 ? "UNCAPPED" : Cap.ToString())}", presetIndex >= 0 ? $"Preset {presetIndex + 1}" : "");
        }

        /// <summary>Switches the whole FPS switcher on or off; off hands the frame rate back to the game.</summary>
        public static void SetSwitcher(bool on)
        {
            var s = Store.Settings;
            if (s.FpsSwitcherOn == on) return;
            if (!on && Cap >= 0) Release(false);
            s.FpsSwitcherOn = on;
            Store.MarkSettings();
            Toast.Show(on ? "FPS SWITCHER ON" : "FPS SWITCHER OFF", on ? "" : "Using the game's own setting");
        }

        /// <summary>Back to whatever the game had.</summary>
        public static void Release(bool announce = true)
        {
            Cap = -1;
            PresetIndex = -1;
            Application.targetFrameRate = -1;
            if (_savedVSync >= 0) QualitySettings.vSyncCount = _savedVSync;
            Store.Settings.LastCap = -1;
            Store.MarkSettings();
            if (announce) Toast.Show("FPS CAP: GAME SETTING", "");
        }

        public static void Cycle()
        {
            if (!Store.Settings.FpsSwitcherOn) return;
            var list = Store.Active.Presets;
            if (list.Count == 0) return;
            int next = (PresetIndex + 1) % list.Count;
            Set(list[next].Fps, next);
        }

        private static void Apply()
        {
            if (Cap < 0) return;
            int want = Cap == 0 ? -1 : Cap;
            if (Application.targetFrameRate != want) Application.targetFrameRate = want;
            if (QualitySettings.vSyncCount != 0) QualitySettings.vSyncCount = 0;
        }

        /// <summary>Every frame: binds, and keep the cap if the game's settings menu changed it.</summary>
        public static void Update()
        {
            Apply();
            Measure();
        }

        public static void CheckBinds()
        {
            if (!Store.Settings.FpsSwitcherOn) return;
            var list = Store.Active.Presets;
            for (int i = 0; i < list.Count; i++)
                if (list[i].Key.Pressed() || list[i].Pad.Pressed()) { Set(list[i].Fps, i); return; }
        }

        // ---------- the numbers ----------

        public static float Current;        // averaged over a quarter second
        public static float Low = float.MaxValue; // lowest quarter-second average since reset
        public static float OnePercentLow;  // over the last ~1000 frames
        public static float FrameMs;
        public static readonly float[] Graph = new float[120]; // frame times in ms, oldest first
        private static int _graphHead;
        private static readonly Queue<float> _recent = new Queue<float>();
        private static float _sampleTime;
        private static int _sampleFrames;
        private static float _ignoreUntil;
        private static bool _hitch, _wasLoading;
        private const float Hitch = 0.25f; // a single frame this long is a load or alt-tab, not gameplay

        public static void ResetLow()
        {
            Low = float.MaxValue;
            _recent.Clear();
            _ignoreUntil = Time.unscaledTime + 1f;
        }

        private static void Measure()
        {
            float dt = Time.unscaledDeltaTime;
            if (dt <= 0f) return;
            FrameMs = dt * 1000f;
            Graph[_graphHead] = FrameMs;
            _graphHead = (_graphHead + 1) % Graph.Length;

            bool loading = GameHooks.Loading;
            if (_wasLoading && !loading) _ignoreUntil = Time.unscaledTime + 1f; // the first second after a load stutters
            _wasLoading = loading;
            if (dt > Hitch) _hitch = true;

            _sampleTime += dt;
            _sampleFrames++;
            if (_sampleTime >= 0.25f)
            {
                Current = _sampleFrames / _sampleTime;
                bool skip = loading || _hitch || !Application.isFocused || Time.unscaledTime < _ignoreUntil;
                if (!skip && Current < Low) Low = Current;
                _sampleTime = 0f;
                _sampleFrames = 0;
                _hitch = false;
            }

            if (loading || dt > Hitch || !Application.isFocused) return;
            _recent.Enqueue(dt);
            while (_recent.Count > 1000) _recent.Dequeue();
            if (Time.frameCount % 15 == 0 && _recent.Count >= 100)
            {
                var sorted = _recent.OrderByDescending(x => x).ToArray();
                int n = Mathf.Max(1, sorted.Length / 100);
                float worst = 0f;
                for (int i = 0; i < n; i++) worst += sorted[i];
                OnePercentLow = n / worst;
            }
        }

        /// <summary>Graph values in time order.</summary>
        public static IEnumerable<float> GraphOrdered()
        {
            for (int i = 0; i < Graph.Length; i++) yield return Graph[(_graphHead + i) % Graph.Length];
        }
    }

    /// <summary>The short message shown when the cap changes or a profile is swapped.</summary>
    internal static class Toast
    {
        public static string Title = "", Detail = "";
        public static float Until;
        public static bool Visible => Time.unscaledTime < Until;

        public static void Show(string title, string detail)
        {
            Title = title;
            Detail = detail;
            Until = Time.unscaledTime + 1.6f;
        }
    }
}
