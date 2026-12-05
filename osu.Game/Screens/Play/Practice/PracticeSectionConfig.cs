// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections;
using System.Collections.Generic;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Timing;
using osu.Game.Configuration;
using osu.Game.Rulesets.Objects;

namespace osu.Game.Screens.Play.Practice
{
    /// <summary>
    /// Shared configuration for a Torii Practice Mode session.
    /// Held by <see cref="PracticePlayerLoader"/> so adjustments made in the pause menu persist across restarts and loops.
    /// </summary>
    public sealed class PracticeSectionConfig
    {
        public const double MIN_SECTION_MS = 1000.0;
        public const double MIN_RATE = 0.50;
        public const double MAX_RATE = 2.00;
        public const double RATE_STEP = 0.05;
        public const double DEFAULT_LEAD_IN_MS = 1500.0;
        public const double DEFAULT_AUTO_WARMUP_MS = 1500.0;
        public const float DEFAULT_WARMUP_NOTE_OPACITY = 0.40f;

        /// <summary>
        /// Earliest hit object time of the full beatmap (ms).
        /// </summary>
        public double BeatmapStartTime { get; set; }

        /// <summary>
        /// Latest hit object end time of the full beatmap (ms).
        /// </summary>
        public double BeatmapEndTime { get; set; }

        /// <summary>
        /// Practice section start time in beatmap milliseconds.
        /// </summary>
        public double StartTime { get; set; }

        /// <summary>
        /// Practice section end time in beatmap milliseconds.
        /// </summary>
        public double EndTime { get; set; }

        /// <summary>
        /// When true, hit objects before <see cref="StartTime"/> AND after <see cref="EndTime"/> are removed from the playable beatmap.
        /// When false, hit objects before <see cref="StartTime"/> are removed, while notes after <see cref="EndTime"/> remain playable.
        /// </summary>
        public bool IsolateSection { get; set; } = true;

        /// <summary>
        /// When true, reaching the end of the section automatically loops back to <see cref="StartTime"/>.
        /// </summary>
        public bool LoopSection { get; set; }

        /// <summary>
        /// When true, health reaching zero does not fail the practice attempt.
        /// </summary>
        public bool NoFail { get; set; } = true;

        /// <summary>
        /// Additional practice playback speed multiplier applied on top of selected mods (0.50x to 2.00x).
        /// </summary>
        public double PlaybackRate { get; set; } = 1.0;

        /// <summary>
        /// Lead-in buffer before the first practiced note (ms).
        /// </summary>
        public double LeadInMs { get; set; } = DEFAULT_LEAD_IN_MS;

        /// <summary>
        /// Duration (in beatmap milliseconds) of leading auto-played warmup before manual control begins (0 or 3000ms for Auto 3s).
        /// Warmup notes render dimmed in gameplay and replays, while manual notes render at full brightness.
        /// </summary>
        public double AutoLeadInMs { get; set; }

        /// <summary>
        /// Legacy note-count fallback for older v1 practice replays only.
        /// </summary>
        public int LegacyAutoLeadInCount { get; set; }

        public bool HasAutoWarmup => AutoLeadInMs > 0 || LegacyAutoLeadInCount > 0;

        /// <summary>
        /// Number of completed loop iterations in the current session.
        /// </summary>
        public int LoopCount { get; set; }

        public bool IsEndAtBeatmapEnd => BeatmapEndTime > BeatmapStartTime && EndTime >= BeatmapEndTime - 50.0;

        public void ClampToBounds()
        {
            if (!double.IsFinite(BeatmapStartTime)) BeatmapStartTime = 0;
            if (!double.IsFinite(BeatmapEndTime) || BeatmapEndTime < BeatmapStartTime) BeatmapEndTime = BeatmapStartTime;
            if (!double.IsFinite(StartTime)) StartTime = BeatmapStartTime;
            if (!double.IsFinite(EndTime)) EndTime = BeatmapEndTime;
            if (!double.IsFinite(PlaybackRate)) PlaybackRate = 1.0;
            if (!double.IsFinite(LeadInMs)) LeadInMs = DEFAULT_LEAD_IN_MS;

            double span = BeatmapEndTime - BeatmapStartTime;
            double minGap = Math.Min(MIN_SECTION_MS, span);

            StartTime = Math.Clamp(StartTime, BeatmapStartTime, Math.Max(BeatmapStartTime, BeatmapEndTime - minGap));
            EndTime = Math.Clamp(EndTime, Math.Min(BeatmapEndTime, StartTime + minGap), BeatmapEndTime);

            PlaybackRate = Math.Clamp(Math.Round(PlaybackRate / RATE_STEP) * RATE_STEP, MIN_RATE, MAX_RATE);
            LeadInMs = Math.Clamp(LeadInMs, 500.0, 4000.0);
            if (!double.IsFinite(AutoLeadInMs)) AutoLeadInMs = 0;
            AutoLeadInMs = Math.Clamp(AutoLeadInMs, 0.0, 10000.0);
            LegacyAutoLeadInCount = Math.Clamp(LegacyAutoLeadInCount, 0, 8);
        }

        public PracticeSectionConfig Clone() => new PracticeSectionConfig
        {
            BeatmapStartTime = BeatmapStartTime,
            BeatmapEndTime = BeatmapEndTime,
            StartTime = StartTime,
            EndTime = EndTime,
            IsolateSection = IsolateSection,
            LoopSection = LoopSection,
            NoFail = NoFail,
            PlaybackRate = PlaybackRate,
            LeadInMs = LeadInMs,
            AutoLeadInMs = AutoLeadInMs,
            LegacyAutoLeadInCount = LegacyAutoLeadInCount,
            LoopCount = LoopCount,
        };

        public static PracticeSectionConfig CreateFromBeatmap(
            IBeatmap? beatmap,
            double? startTime = null,
            double? endTime = null,
            bool isolate = false,
            bool loop = false,
            OsuConfigManager? osuConfig = null)
        {
            double bmStart = 0;
            double bmEnd = 60000;

            if (beatmap != null && beatmap.HitObjects.Count > 0)
            {
                bmStart = double.MaxValue;
                bmEnd = double.MinValue;

                foreach (var h in beatmap.HitObjects)
                {
                    if (h.StartTime < bmStart)
                        bmStart = h.StartTime;

                    double end = h.GetEndTime();
                    if (end > bmEnd)
                        bmEnd = end;
                }

                if (bmEnd < bmStart)
                    bmEnd = bmStart;
            }

            bool defaultAuto = osuConfig?.Get<bool>(OsuSetting.ToriiPracticeDefaultAutoWarmup) ?? false;
            double autoSec = osuConfig?.Get<double>(OsuSetting.ToriiPracticeAutoWarmupSeconds) ?? (DEFAULT_AUTO_WARMUP_MS / 1000.0);
            double leadInSec = osuConfig?.Get<double>(OsuSetting.ToriiPracticeLeadInSeconds) ?? (DEFAULT_LEAD_IN_MS / 1000.0);

            var config = new PracticeSectionConfig
            {
                BeatmapStartTime = bmStart,
                BeatmapEndTime = bmEnd,
                StartTime = startTime ?? bmStart,
                EndTime = endTime ?? bmEnd,
                IsolateSection = isolate,
                LoopSection = loop,
                LeadInMs = leadInSec * 1000.0,
                AutoLeadInMs = defaultAuto ? autoSec * 1000.0 : 0.0,
            };
            config.ClampToBounds();
            return config;
        }

        public static string FormatTime(double ms, bool showTenths = false)
        {
            if (double.IsNaN(ms) || double.IsInfinity(ms))
                return showTenths ? "00:00.0" : "00:00";

            double clamped = Math.Max(0, ms);
            var ts = TimeSpan.FromMilliseconds(clamped);
            int hours = (int)ts.TotalHours;

            if (hours > 0)
            {
                if (showTenths)
                    return $"{hours}:{ts.Minutes:00}:{ts.Seconds:00}.{ts.Milliseconds / 100}";

                return $"{hours}:{ts.Minutes:00}:{ts.Seconds:00}";
            }

            int totalMinutes = (int)ts.TotalMinutes;

            if (showTenths)
                return $"{totalMinutes:00}:{ts.Seconds:00}.{ts.Milliseconds / 100}";

            return $"{totalMinutes:00}:{ts.Seconds:00}";
        }

        public static string FormatWarmupSeconds(double ms)
        {
            double sec = Math.Max(0, ms) / 1000.0;
            return $"{sec:0.#}s";
        }
    }

    public readonly record struct PracticeSliceSummary(
        int KeptCount,
        int TotalCount,
        double FirstObjectTime,
        double LastObjectEndTime,
        double EffectiveLeadInStartTime,
        double EffectiveLoopEndTime,
        bool SnappedToNearestObject
    );

    /// <summary>
    /// Pure, deterministic beatmap section slicer for Torii Practice Mode.
    /// Runs after <see cref="WorkingBeatmap.GetPlayableBeatmap"/> so original combo numbers,
    /// combo colours, timing points, and object stacking are preserved verbatim.
    /// </summary>
    public static class PracticeSectionFilter
    {
        /// <summary>
        /// Steps backward (-1) or forward (+1) by one hit object relative to <paramref name="currentStartTime"/>.
        /// Returns the snapped object's StartTime, or <paramref name="currentStartTime"/> if the beatmap has no objects.
        /// </summary>
        public static double StepHitObjectTime(IBeatmap? beatmap, double currentStartTime, int delta)
        {
            if (beatmap == null || beatmap.HitObjects.Count == 0)
                return currentStartTime;

            var objects = beatmap.HitObjects;
            int idx = objects.Count - 1;

            for (int i = 0; i < objects.Count; i++)
            {
                if (objects[i].StartTime >= currentStartTime - 1.0)
                {
                    idx = i;
                    break;
                }
            }

            int nextIdx = Math.Clamp(idx + delta, 0, objects.Count - 1);
            return objects[nextIdx].StartTime;
        }

        /// <summary>
        /// Steps backward (-1) or forward (+1) by one hit object relative to <paramref name="currentEndTime"/>
        /// for End View fine-tuning. Returns the snapped object's StartTime.
        /// </summary>
        public static double StepEndHitObjectTime(IBeatmap? beatmap, double currentEndTime, int delta)
        {
            if (beatmap == null || beatmap.HitObjects.Count == 0)
                return currentEndTime;

            var objects = beatmap.HitObjects;
            int idx = 0;

            for (int i = objects.Count - 1; i >= 0; i--)
            {
                if (objects[i].StartTime <= currentEndTime + 1.0)
                {
                    idx = i;
                    break;
                }
            }

            int nextIdx = Math.Clamp(idx + delta, 0, objects.Count - 1);
            return objects[nextIdx].StartTime;
        }

        /// <summary>
        /// Counts how many hit objects fall inside the configured practice section without mutating the beatmap.
        /// </summary>
        public static int CountObjectsInRange(IBeatmap? beatmap, double startTime, double endTime, bool isolate)
        {
            if (beatmap == null || beatmap.HitObjects.Count == 0)
                return 0;

            int count = 0;

            foreach (var h in beatmap.HitObjects)
            {
                if (h.StartTime < startTime)
                    continue;

                if (isolate && h.StartTime > endTime)
                    continue;

                count++;
            }

            return count;
        }

        /// <summary>
        /// Filters <paramref name="playable"/> hit objects and break periods in place according to <paramref name="config"/>.
        /// Always guarantees at least one hit object remains so gameplay can never abort with an empty beatmap.
        /// </summary>
        public static PracticeSliceSummary Apply(IBeatmap playable, PracticeSectionConfig config)
        {
            ArgumentNullException.ThrowIfNull(playable);
            ArgumentNullException.ThrowIfNull(config);

            int totalCount = playable.HitObjects.Count;
            if (totalCount == 0)
                return new PracticeSliceSummary(0, 0, 0, 0, 0, 0, false);

            // Refresh actual beatmap bounds from the playable objects.
            double bmStart = double.MaxValue;
            double bmEnd = double.MinValue;

            foreach (var h in playable.HitObjects)
            {
                if (h.StartTime < bmStart)
                    bmStart = h.StartTime;
                double end = h.GetEndTime();
                if (end > bmEnd)
                    bmEnd = end;
            }

            config.BeatmapStartTime = bmStart;
            config.BeatmapEndTime = bmEnd;
            config.ClampToBounds();

            double start = config.StartTime;
            double endLimit = config.EndTime;
            bool isolate = config.IsolateSection;

            // Determine which hit objects belong to the slice.
            var keepIndices = new HashSet<int>();

            for (int i = 0; i < totalCount; i++)
            {
                var h = playable.HitObjects[i];
                if (h.StartTime < start)
                    continue;

                if (isolate && h.StartTime > endLimit)
                    continue;

                keepIndices.Add(i);
            }

            bool snapped = false;

            // Safety fallback: if the user selected a pure break gap with 0 notes, snap to the nearest
            // hit object at or after StartTime (or the last object of the map if StartTime is past all notes).
            if (keepIndices.Count == 0)
            {
                snapped = true;
                int bestIndex = -1;
                double bestDistance = double.MaxValue;

                for (int i = 0; i < totalCount; i++)
                {
                    double t = playable.HitObjects[i].StartTime;
                    if (t >= start)
                    {
                        bestIndex = i;
                        break;
                    }

                    double dist = Math.Abs(t - start);
                    if (dist < bestDistance)
                    {
                        bestDistance = dist;
                        bestIndex = i;
                    }
                }

                if (bestIndex < 0)
                    bestIndex = totalCount - 1;

                keepIndices.Add(bestIndex);
            }

            // Mutate underlying List<TObject> in place (preserving Beatmap<TObject> concrete type).
            if (keepIndices.Count < totalCount && playable.HitObjects is IList mutableHitObjects)
            {
                for (int i = totalCount - 1; i >= 0; i--)
                {
                    if (!keepIndices.Contains(i))
                        mutableHitObjects.RemoveAt(i);
                }
            }

            double firstTime = playable.HitObjects[0].StartTime;
            double lastEnd = playable.HitObjects[0].GetEndTime();

            for (int i = 1; i < playable.HitObjects.Count; i++)
            {
                double t = playable.HitObjects[i].StartTime;
                double e = playable.HitObjects[i].GetEndTime();
                if (t < firstTime) firstTime = t;
                if (e > lastEnd) lastEnd = e;
            }

            // Filter breaks strictly inside the practiced range so break overlays and HP drain stay accurate.
            if (playable.Breaks.Count > 0)
            {
                for (int i = playable.Breaks.Count - 1; i >= 0; i--)
                {
                    BreakPeriod b = playable.Breaks[i];
                    if (b.StartTime < firstTime || b.EndTime > lastEnd)
                        playable.Breaks.RemoveAt(i);
                }
            }

            double leadIn = Math.Max(config.LeadInMs, 1200.0);
            double effectiveLeadInStart = firstTime - leadIn;
            double effectiveLoopEnd = isolate ? lastEnd : Math.Max(config.EndTime, firstTime + 500.0);

            return new PracticeSliceSummary(
                KeptCount: playable.HitObjects.Count,
                TotalCount: totalCount,
                FirstObjectTime: firstTime,
                LastObjectEndTime: lastEnd,
                EffectiveLeadInStartTime: effectiveLeadInStart,
                EffectiveLoopEndTime: effectiveLoopEnd,
                SnappedToNearestObject: snapped
            );
        }
    }
}
