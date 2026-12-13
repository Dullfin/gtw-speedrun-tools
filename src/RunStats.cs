using System;
using System.Linq;
using UnityEngine;

namespace SpeedrunTools
{
    /// <summary>Grabs (total and per split), PB grabs, attempts and today's runs.</summary>
    internal static class RunStats
    {
        public static int Grabs;
        public static int[] SplitGrabs = new int[GameHooks.MaxSplits]; // room for every mode's splits
        public static int Today, Finished;
        private static bool _endCounted;

        // each mode keeps its own PB: Doinkler runs never overwrite the main game's
        public static string PbKey => GameHooks.DoinklerSpecial ? "doinkler" : GameHooks.DoinklerPortfolio ? "portfolio" : "main";
        public static PbRecord Pb => Store.Settings.Pbs.TryGetValue(PbKey, out var r) ? r : null;

        public static void Init()
        {
            GameHooks.Grabbed += OnGrab;
            GameHooks.NewRun += OnNewRun;
            GameHooks.StageRestart += OnStageRestart;
            int day = DateTime.Now.DayOfYear + DateTime.Now.Year * 1000;
            if (Store.Settings.SessionDay != day) { Store.Settings.SessionDay = day; Store.MarkSettings(); }
        }

        private static void OnGrab()
        {
            Grabs++;
            if (LevelEditorLink.CustomLevel) return; // a custom level has no splits
            int c = Mathf.Clamp(GameHooks.Chapter, 0, SplitGrabs.Length - 1);
            SplitGrabs[c]++;
        }

        private static void OnNewRun()
        {
            ResetRun();
            if (LevelEditorLink.CustomLevel) { Plugin.Log.LogInfo("Custom level started: grabs reset, not counted as an attempt"); return; }
            Store.Active.Attempts++;
            Today++;
            Store.MarkProfile();
            Plugin.Log.LogInfo($"New run: attempt {Store.Active.Attempts}");
        }

        /// <summary>A Doinkler Portfolio level started over in place: a new attempt, with the grabs reset.</summary>
        private static void OnStageRestart()
        {
            ResetRun();
            Store.Active.Attempts++;
            Today++;
            Store.MarkProfile();
            Plugin.Log.LogInfo($"Doinkler restart: attempt {Store.Active.Attempts}");
        }

        public static void ResetRun()
        {
            Grabs = 0;
            Array.Clear(SplitGrabs, 0, SplitGrabs.Length);
            _endCounted = false;
            Fps.ResetLow();
        }

        /// <summary>Called by the Practice Mod side: loading a checkpoint can reset the grab count (profile option).</summary>
        public static void OnCheckpointLoad()
        {
            if (!Store.Active.ResetGrabsOnCheckpoint) return;
            Grabs = 0;
            Array.Clear(SplitGrabs, 0, SplitGrabs.Length);
        }

        public static void Update()
        {
            if (_endCounted || !GameHooks.GameEnded || LevelEditorLink.CustomLevel) return;
            _endCounted = true;
            Finished++;
            float t = GameHooks.RunSeconds;
            var pb = Pb;
            if (t > 0f && (pb == null || t < pb.Seconds))
            {
                Store.Settings.Pbs[PbKey] = new PbRecord { Seconds = t, Grabs = SplitGrabs.Take(GameHooks.SplitCount).ToArray() };
                Store.MarkSettings();
                Plugin.Log.LogInfo($"New PB grabs saved ({t:0.00}s, {Grabs} grabs).");
            }
        }
    }
}
