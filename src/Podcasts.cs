using System.Collections.Generic;
using UnityEngine;

namespace SpeedrunTools
{
    /// <summary>
    /// Podcasts per split, for the podcast counter's "full" style. Each podcast belongs to its own split, wherever
    /// you are when you hear it: hearing a Middle Management podcast early ticks off Middle Management, not the split
    /// you're in. Heard is the game's own record for this playthrough, so loading a save shows what that save has.
    /// </summary>
    internal static class Podcasts
    {
        /// <summary>Each podcast's split, in GameHooks.ChapterName order (from a full run; 19 in all).</summary>
        private static readonly Dictionary<string, int> Home = new Dictionary<string, int>
        {
            { "Podcast_000_Intro", 0 },
            { "Podcast_001_ThreeRules", 3 }, { "Podcast_002_MinimumWage", 3 }, { "Podcast_003_YourCircle", 3 },
            { "Podcast_004_EyeContact", 4 }, { "Podcast_005_RealJob", 4 },
            { "Podcast_006_VisionBoard", 5 }, { "Podcast_007_CompoundInterest", 5 },
            { "Podcast_008_DoubleTriples", 6 },
            { "Podcast_009_CompoundCommercial", 7 }, { "Podcast_010_DeadlyNightShade", 7 }, { "Podcast_011_Doubling", 7 },
            { "Podcast_012_NewSidekick1", 7 }, { "Podcast_013_NewSidekick2", 7 },
            { "Podcast_014_NewYacht", 8 },
            { "Podcast_015_LargeScaleFishing", 9 }, { "Podcast_016_MultiTasking", 9 }, { "Podcast_017_CreditCardFraud", 9 },
            { "Podcast_018_JailHacks", 10 },
        };

        private static readonly int[] Target = new int[GameHooks.ChapterCount];
        private static readonly int[] _heard = new int[GameHooks.ChapterCount];
        private static List<string> _ids = new List<string>();
        private static float _nextLook;

        static Podcasts()
        {
            foreach (var split in Home.Values) Target[split]++;
        }

        public static int Splits => Target.Length;
        public static int TargetOf(int split) => split >= 0 && split < Target.Length ? Target[split] : 0;
        public static int HeardIn(int split) => split >= 0 && split < _heard.Length ? _heard[split] : 0;

        /// <summary>A split's podcasts heard so far, and how many it has.</summary>
        public static (int heard, int total) InSplit(int split) => (HeardIn(split), TargetOf(split));

        public static void Init() => GameHooks.NewRun += () => { System.Array.Clear(_heard, 0, _heard.Length); _ids.Clear(); };

        public static void Update()
        {
            if (GameHooks.Loading || GameHooks.OnTitleScreen || LevelEditorLink.CustomLevel) { _ids.Clear(); return; }
            if (Time.unscaledTime < _nextLook) return;
            _nextLook = Time.unscaledTime + 0.25f;
            if (_ids.Count == 0)
            {
                _ids = GameHooks.PodcastIds();
                foreach (var id in _ids) if (!Home.ContainsKey(id)) Plugin.Log.LogWarning($"Podcast \"{id}\" has no split; it isn't listed by split");
            }
            System.Array.Clear(_heard, 0, _heard.Length);
            foreach (var id in _ids)
                if (Home.TryGetValue(id, out int split) && GameHooks.PodcastHeard(id)) _heard[split]++;
        }
    }
}
