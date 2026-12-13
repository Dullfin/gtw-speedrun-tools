using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using UnityEngine;

namespace SpeedrunTools
{
    /// <summary>One small text file per value, for OBS text sources ("Read from file"). Only written when a value changes.</summary>
    internal static class StreamFiles
    {
        public static string Folder => Path.Combine(Paths.BepInExRootPath, "SpeedrunTools", "stream");
        private static readonly Dictionary<string, string> _last = new Dictionary<string, string>();
        private static float _next;

        public static IEnumerable<(string, string)> Values()
        {
            int c = Mathf.Max(0, GameHooks.Chapter);
            var pb = RunStats.Pb;
            string pbSplit = pb != null && c < pb.Grabs.Length ? $" (PB {pb.Grabs[c]})" : "";
            yield return ("fps.txt", Fps.Current > 0 ? Mathf.RoundToInt(Fps.Current).ToString() : "--");
            yield return ("fps_low.txt", Fps.Low < float.MaxValue ? Mathf.RoundToInt(Fps.Low).ToString() : "--");
            yield return ("fps_cap.txt", Fps.CapText);
            yield return ("grabs.txt", RunStats.Grabs.ToString());
            yield return ("grabs_split.txt", $"{GameHooks.ChapterShort(c)} {(c < RunStats.SplitGrabs.Length ? RunStats.SplitGrabs[c] : 0)}{pbSplit}");
            bool doinkler = GameHooks.Doinkler; // no podcasts in the Doinkler levels
            yield return ("podcasts.txt", doinkler ? "none" : $"{GameHooks.Podcasts}/{GameHooks.PodcastTotal}");
            var (ph, pt) = Podcasts.InSplit(c);
            yield return ("podcasts_split.txt", doinkler || pt == 0 && ph == 0 ? "none" : $"{GameHooks.ChapterShort(c)} {ph}/{pt} ({System.Math.Max(0, pt - ph)} left)");
            var rec = SplitTimes.Record();
            int sc = Mathf.Clamp(c, 0, rec.Best.Length - 1);
            float st = GameHooks.LevelSeconds(sc);
            // split times aren't kept in custom levels or the Doinkler Portfolio
            bool untracked = LevelEditorLink.CustomLevel || GameHooks.DoinklerPortfolio;
            yield return ("split_time.txt", untracked ? "not tracked" : $"{GameHooks.ChapterShort(sc)} {SplitTimes.Format(st)} (best {SplitTimes.Format(rec.Best[sc])})");
            yield return ("split_attempts.txt", untracked ? "not tracked" : $"{GameHooks.ChapterShort(sc)} {rec.Finished[sc]}/{rec.Started[sc]}");
            yield return ("sum_of_best.txt", untracked ? "not tracked" : SplitTimes.Format(rec.SumOfBest));
            yield return ("attempts.txt", Store.Active.Attempts.ToString());
            yield return ("profile.txt", Store.Active.Name);
        }

        public static void Tick()
        {
            var s = Store.Settings;
            if (!s.StreamFiles || Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 1f / Mathf.Clamp(s.StreamRate, 1f, 10f);
            try
            {
                Directory.CreateDirectory(Folder);
                foreach (var (name, value) in Values())
                {
                    if (_last.TryGetValue(name, out var old) && old == value) continue;
                    _last[name] = value;
                    File.WriteAllText(Path.Combine(Folder, name), value);
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("Stream files: " + e.Message);
                _next = Time.unscaledTime + 5f;
            }
        }
    }
}
