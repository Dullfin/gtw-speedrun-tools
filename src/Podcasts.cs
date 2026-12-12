using UnityEngine;

namespace SpeedrunTools
{
    /// <summary>
    /// Podcasts per split, for the podcast counter's "full" style. Split-agnostic: each split has a number of podcasts
    /// to get (from a full run), and any podcast heard while that split is current counts toward it, whichever one it is.
    /// </summary>
    internal static class Podcasts
    {
        /// <summary>Podcasts to get in each split, in GameHooks.ChapterName order (19 in all).</summary>
        private static readonly int[] Target = { 1, 0, 0, 3, 2, 2, 1, 5, 1, 3, 1 };

        private static readonly int[] _heard = new int[Target.Length];
        private static int _last;          // the game's podcast count at the last look
        private static bool _primed;       // _last is valid for this level
        private static bool _fresh;        // a new run: count from 0, so the Intro counts even if heard before we look

        public static int Splits => Target.Length;
        public static int TargetOf(int split) => split >= 0 && split < Target.Length ? Target[split] : 0;
        public static int HeardIn(int split) => split >= 0 && split < _heard.Length ? _heard[split] : 0;

        /// <summary>Podcasts heard while a split was current, and the split's number to get.</summary>
        public static (int heard, int total) InSplit(int split) => (HeardIn(split), TargetOf(split));

        public static void Init() => GameHooks.NewRun += () =>
        {
            System.Array.Clear(_heard, 0, _heard.Length);
            _fresh = true;
            _primed = false;
        };

        public static void Update()
        {
            if (GameHooks.Loading || GameHooks.OnTitleScreen || LevelEditorLink.CustomLevel) { _primed = false; return; }
            int c = GameHooks.Chapter;
            if (c < 0) return;
            int total = GameHooks.Podcasts;
            if (!_primed)
            {
                // the first look in this level: after a new run everything so far is new (the Intro); after loading a save, nothing is
                _last = _fresh ? 0 : total;
                _fresh = false;
                _primed = true;
            }
            if (total > _last && c < _heard.Length) _heard[c] += total - _last;
            _last = total;
        }
    }
}
