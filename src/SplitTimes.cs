using UnityEngine;

namespace SpeedrunTools
{
    /// <summary>Best time and attempt counts per split, for one category (main game or Doinkler Special).</summary>
    public class SplitRecord
    {
        public float[] Best = new float[GameHooks.ChapterCount];   // seconds; 0 = none yet
        public int[] Started = new int[GameHooks.ChapterCount];
        public int[] Finished = new int[GameHooks.ChapterCount];

        public void Fit()
        {
            int n = GameHooks.ChapterCount;
            if (Best == null || Best.Length < n) System.Array.Resize(ref Best, n);
            if (Started == null || Started.Length < n) System.Array.Resize(ref Started, n);
            if (Finished == null || Finished.Length < n) System.Array.Resize(ref Finished, n);
        }

        public float SumOfBest
        {
            get { float s = 0f; foreach (var b in Best) s += b; return s; }
        }

        /// <summary>How many splits have a best yet: the sum of best only covers those.</summary>
        public int WithBest
        {
            get { int n = 0; foreach (var b in Best) if (b > 0f) n++; return n; }
        }

        public bool Complete
        {
            get { foreach (var b in Best) if (b <= 0f) return false; return true; }
        }
    }

    /// <summary>
    /// Saves your best time for every split automatically, no "Save splits" needed, and counts how often each split
    /// was started and finished. Times come from the game's own speedrun timer (GTWProgressProvider's time per split),
    /// so they match what the in-game timer shows. The game's split index only ever moves forward, so a split is
    /// finished the moment the index passes it (skipped splits are neither started nor finished).
    ///
    /// A split's time isn't eligible for a best if the Practice Mod teleported you during it or game speed wasn't
    /// normal (slow motion makes the game's timer run slow). It still counts as an attempt. Custom levels and the
    /// Doinkler Portfolio are left out.
    /// </summary>
    internal static class SplitTimes
    {
        private static int _split = -1;      // the split being run, -1 until seen in this level
        private static bool _fresh;          // a new run started: the first split seen is a real start
        private static bool _dirty;          // this split can't set a best (teleport, game speed, loaded mid-split)
        private static bool _ended;
        private static string _key;

        /// <summary>Splits that set a new best in this run (for the widget's gold colour).</summary>
        public static readonly bool[] GoldThisRun = new bool[GameHooks.ChapterCount];
        public static float LastGoldAt = -10f;

        public static int Current => _split;
        public static bool CurrentClean => !_dirty;

        public static string Key => RunStats.PbKey;

        public static SplitRecord Record(string key = null)
        {
            key = key ?? Key;
            var all = Store.Settings.SplitRecords;
            if (!all.TryGetValue(key, out var r)) { r = new SplitRecord(); all[key] = r; }
            r.Fit();
            return r;
        }

        public static void Init()
        {
            GameHooks.NewRun += () =>
            {
                _split = -1; _fresh = true; _dirty = false; _ended = false;
                System.Array.Clear(GoldThisRun, 0, GoldThisRun.Length);
            };
            GameHooks.Teleported += () => { if (OtherMods.PracticeLoaded) _dirty = true; };
        }

        private static bool Tracking =>
            !GameHooks.Loading && !GameHooks.OnTitleScreen && !LevelEditorLink.CustomLevel && !GameHooks.DoinklerPortfolio;

        public static void Update()
        {
            if (!Tracking) { if (GameHooks.OnTitleScreen) _split = -1; return; }
            int c = GameHooks.Chapter;
            if (c < 0 || c >= GameHooks.ChapterCount) return;
            _key = Key;

            // slow motion (or anything else changing game speed) also slows the game's own timer
            if (Time.timeScale > 0f && Mathf.Abs(Time.timeScale - 1f) > 0.001f) _dirty = true;

            if (_split < 0)
            {
                // the first look in this level: a new run's first split is a real start; a loaded save starts mid-split
                if (_fresh) { Start(c); }
                else { _split = c; _dirty = true; }
                _fresh = false;
                return;
            }

            if (c > _split)
            {
                Finish(_split);
                Start(c);
            }

            if (!_ended && GameHooks.GameEnded)
            {
                _ended = true;
                Finish(_split);
            }
        }

        private static void Start(int c)
        {
            _split = c;
            _dirty = false;
            var r = Record(_key);
            r.Started[c]++;
            Store.MarkSettings();
        }

        private static void Finish(int c)
        {
            var r = Record(_key);
            r.Finished[c]++;
            float t = GameHooks.LevelSeconds(c);
            if (!_dirty && t > 0.5f && (r.Best[c] <= 0f || t < r.Best[c]))
            {
                r.Best[c] = t;
                GoldThisRun[c] = true;
                LastGoldAt = Time.unscaledTime;
                Plugin.Log.LogInfo($"New best split: {GameHooks.ChapterName(c)} {Format(t)}");
            }
            Store.MarkSettings();
        }

        /// <summary>1:05.3, or 1:02:05.3 past an hour.</summary>
        public static string Format(float s)
        {
            if (s <= 0f) return "-";
            int h = (int)(s / 3600f), m = (int)(s / 60f) % 60;
            float sec = s % 60f;
            return h > 0 ? $"{h}:{m:00}:{sec:00.0}" : $"{m}:{sec:00.0}";
        }

        public static string Delta(float d) => (d >= 0f ? "+" : "-") + (Mathf.Abs(d) >= 60f ? Format(Mathf.Abs(d)) : Mathf.Abs(d).ToString("0.0"));
    }
}
