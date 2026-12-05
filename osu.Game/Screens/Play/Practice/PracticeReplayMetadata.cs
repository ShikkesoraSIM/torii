// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Text;
using System.Text.Json;

namespace osu.Game.Screens.Play.Practice
{
    /// <summary>
    /// Serializable metadata stored alongside saved Torii Practice Mode replays via
    /// <see cref="osu.Game.Scoring.ReplayExtrasStore"/> (<see cref="osu.Game.Scoring.ReplayExtrasType.PracticeSession"/>).
    /// Enables seamless replay playback of the exact isolated section and a future Practice-only leaderboard.
    /// </summary>
    public sealed class PracticeReplayMetadata
    {
        public int Version { get; set; } = 2;
        public double BeatmapStartTime { get; set; }
        public double BeatmapEndTime { get; set; }
        public double StartTime { get; set; }
        public double EndTime { get; set; }
        public bool IsolateSection { get; set; }
        public double AutoLeadInMs { get; set; }
        public int AutoLeadInCount { get; set; }
        public double PlaybackRate { get; set; } = 1.0;
        public double LeadInMs { get; set; } = PracticeSectionConfig.DEFAULT_LEAD_IN_MS;
        public double EffectiveStartTime { get; set; }
        public bool HasEffectiveStartTime { get; set; }
        public int KeptCount { get; set; }
        public int TotalCount { get; set; }

        public static PracticeReplayMetadata From(PracticeSectionConfig config, PracticeSliceSummary summary, double effectiveStartTime) => new PracticeReplayMetadata
        {
            Version = 2,
            BeatmapStartTime = config.BeatmapStartTime,
            BeatmapEndTime = config.BeatmapEndTime,
            StartTime = config.StartTime,
            EndTime = config.EndTime,
            IsolateSection = config.IsolateSection,
            AutoLeadInMs = config.AutoLeadInMs,
            AutoLeadInCount = config.LegacyAutoLeadInCount,
            PlaybackRate = config.PlaybackRate,
            LeadInMs = config.LeadInMs,
            EffectiveStartTime = effectiveStartTime,
            HasEffectiveStartTime = double.IsFinite(effectiveStartTime),
            KeptCount = summary.KeptCount,
            TotalCount = summary.TotalCount,
        };

        public PracticeSectionConfig ToSectionConfig()
        {
            var cfg = new PracticeSectionConfig
            {
                BeatmapStartTime = BeatmapStartTime,
                BeatmapEndTime = BeatmapEndTime,
                StartTime = StartTime,
                EndTime = EndTime,
                IsolateSection = IsolateSection,
                LoopSection = false,
                NoFail = true,
                PlaybackRate = PlaybackRate,
                LeadInMs = LeadInMs,
                AutoLeadInMs = AutoLeadInMs,
                LegacyAutoLeadInCount = AutoLeadInMs > 0 ? 0 : AutoLeadInCount,
            };
            cfg.ClampToBounds();
            return cfg;
        }

        public byte[] ToBytes() => Encoding.UTF8.GetBytes(JsonSerializer.Serialize(this));

        public static PracticeReplayMetadata? TryFromBytes(byte[]? data)
        {
            if (data == null || data.Length == 0)
                return null;

            try
            {
                return JsonSerializer.Deserialize<PracticeReplayMetadata>(data);
            }
            catch
            {
                return null;
            }
        }
    }
}
