// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using NUnit.Framework;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Timing;
using osu.Game.Online.Leaderboards;
using osu.Game.Rulesets.Objects;
using osu.Game.Scoring;
using osu.Game.Screens.Play;
using osu.Game.Screens.Play.Practice;

namespace osu.Game.Tests.NonVisual
{
    [TestFixture]
    public class PracticeSectionFilterTest
    {
        private static Beatmap<HitObject> createSampleBeatmap()
        {
            var beatmap = new Beatmap<HitObject>();

            // Notes at 10s, 20s, 30s, 40s, 50s, 60s, 70s, 80s
            for (int i = 1; i <= 8; i++)
                beatmap.HitObjects.Add(new HitObject { StartTime = i * 10_000.0 });

            // Break before section (12s..18s), break inside section (32s..38s), break after section (62s..68s)
            beatmap.Breaks.Add(new BreakPeriod(12_000, 18_000));
            beatmap.Breaks.Add(new BreakPeriod(32_000, 38_000));
            beatmap.Breaks.Add(new BreakPeriod(62_000, 68_000));

            return beatmap;
        }

        [Test]
        public void TestIsolateSectionRemovesNotesBeforeStartAndAfterEnd()
        {
            var beatmap = createSampleBeatmap();
            var config = new PracticeSectionConfig
            {
                BeatmapStartTime = 10_000,
                BeatmapEndTime = 80_000,
                StartTime = 30_000,
                EndTime = 50_000,
                IsolateSection = true,
            };

            Assert.That(PracticeSectionFilter.CountObjectsInRange(beatmap, 30_000, 50_000, isolate: true), Is.EqualTo(3));

            var summary = PracticeSectionFilter.Apply(beatmap, config);

            Assert.That(summary.SnappedToNearestObject, Is.False);
            Assert.That(summary.KeptCount, Is.EqualTo(3));
            Assert.That(beatmap.HitObjects.Select(h => h.StartTime), Is.EqualTo(new[] { 30_000.0, 40_000.0, 50_000.0 }));
            Assert.That(beatmap.Breaks.Count, Is.EqualTo(1));
            Assert.That(beatmap.Breaks[0].StartTime, Is.EqualTo(32_000));
        }

        [Test]
        public void TestStartFromHereKeepsNotesAfterEnd()
        {
            var beatmap = createSampleBeatmap();
            var config = new PracticeSectionConfig
            {
                BeatmapStartTime = 10_000,
                BeatmapEndTime = 80_000,
                StartTime = 40_000,
                EndTime = 60_000,
                IsolateSection = false,
            };

            Assert.That(PracticeSectionFilter.CountObjectsInRange(beatmap, 40_000, 60_000, isolate: false), Is.EqualTo(5));

            var summary = PracticeSectionFilter.Apply(beatmap, config);

            Assert.That(summary.KeptCount, Is.EqualTo(5));
            Assert.That(beatmap.HitObjects.Select(h => h.StartTime), Is.EqualTo(new[] { 40_000.0, 50_000.0, 60_000.0, 70_000.0, 80_000.0 }));
            Assert.That(beatmap.Breaks.Count, Is.EqualTo(1));
            Assert.That(beatmap.Breaks[0].StartTime, Is.EqualTo(62_000));
        }

        [Test]
        public void TestEmptyBreakGapSnapsToNearestObjectSafely()
        {
            var beatmap = createSampleBeatmap();
            var config = new PracticeSectionConfig
            {
                BeatmapStartTime = 10_000,
                BeatmapEndTime = 80_000,
                StartTime = 32_000,
                EndTime = 38_000,
                IsolateSection = true,
            };

            Assert.That(PracticeSectionFilter.CountObjectsInRange(beatmap, 32_000, 38_000, isolate: true), Is.EqualTo(0));

            var summary = PracticeSectionFilter.Apply(beatmap, config);

            Assert.That(summary.SnappedToNearestObject, Is.True);
            Assert.That(summary.KeptCount, Is.EqualTo(1));
            Assert.That(beatmap.HitObjects[0].StartTime, Is.EqualTo(40_000.0));
        }

        [Test]
        public void TestConfigClampingAndFormatting()
        {
            var config = new PracticeSectionConfig
            {
                BeatmapStartTime = 5_000,
                BeatmapEndTime = 60_000,
                StartTime = 59_800,
                EndTime = 59_900,
                PlaybackRate = 2.73,
            };
            config.ClampToBounds();

            Assert.That(config.EndTime - config.StartTime, Is.GreaterThanOrEqualTo(PracticeSectionConfig.MIN_SECTION_MS));
            Assert.That(config.PlaybackRate, Is.EqualTo(PracticeSectionConfig.MAX_RATE).Within(0.0001));
            Assert.That(PracticeSectionConfig.FormatTime(72_450, showTenths: true), Is.EqualTo("01:12.4"));
            Assert.That(PracticeSectionConfig.FormatTime(72_450, showTenths: false), Is.EqualTo("01:12"));
        }

        [Test]
        public void TestPracticePlayerNeverInheritsSubmittingPlayer()
        {
            Assert.That(typeof(PracticePlayer).IsSubclassOf(typeof(Player)), Is.True);
            Assert.That(typeof(PracticePlayer).IsSubclassOf(typeof(SubmittingPlayer)), Is.False);
        }

        [Test]
        public void TestPracticeRankIsBelowFailAndRendersLetterP()
        {
            Assert.That(ScoreRank.P < ScoreRank.F, Is.True);
            Assert.That(DrawableRank.GetRankLetter(ScoreRank.P), Is.EqualTo("P"));
        }

        [Test]
        public void TestPracticeReplayMetadataRoundTrip()
        {
            var cfg = new PracticeSectionConfig
            {
                BeatmapStartTime = 1_000,
                BeatmapEndTime = 120_000,
                StartTime = 35_000,
                EndTime = 52_500,
                IsolateSection = true,
                AutoLeadInMs = 3000,
                PlaybackRate = 0.85,
            };
            var summary = new PracticeSliceSummary(42, 400, 35_100, 52_400, 33_600, 52_400, false);

            byte[] encoded = PracticeReplayMetadata.From(cfg, summary, 33_600).ToBytes();
            var decoded = PracticeReplayMetadata.TryFromBytes(encoded);

            Assert.That(decoded, Is.Not.Null);
            Assert.That(decoded!.StartTime, Is.EqualTo(35_000));
            Assert.That(decoded.EndTime, Is.EqualTo(52_500));
            Assert.That(decoded.IsolateSection, Is.True);
            Assert.That(decoded.AutoLeadInMs, Is.EqualTo(3000));
            Assert.That(decoded.HasEffectiveStartTime, Is.True);
            Assert.That(decoded.EffectiveStartTime, Is.EqualTo(33_600));
            Assert.That(decoded.PlaybackRate, Is.EqualTo(0.85).Within(0.0001));
            Assert.That(decoded.KeptCount, Is.EqualTo(42));
        }

        [Test]
        public void TestStepHitObjectTimeSnapsForwardAndBackward()
        {
            var beatmap = createSampleBeatmap();

            Assert.That(PracticeSectionFilter.StepHitObjectTime(beatmap, 30_000, 1), Is.EqualTo(40_000));
            Assert.That(PracticeSectionFilter.StepHitObjectTime(beatmap, 30_000, -1), Is.EqualTo(20_000));
            Assert.That(PracticeSectionFilter.StepHitObjectTime(beatmap, 10_000, -1), Is.EqualTo(10_000));
            Assert.That(PracticeSectionFilter.StepHitObjectTime(beatmap, 80_000, 1), Is.EqualTo(80_000));

            Assert.That(PracticeSectionFilter.StepEndHitObjectTime(beatmap, 50_000, 1), Is.EqualTo(60_000));
            Assert.That(PracticeSectionFilter.StepEndHitObjectTime(beatmap, 50_000, -1), Is.EqualTo(40_000));
            Assert.That(PracticeSectionFilter.StepEndHitObjectTime(beatmap, 10_000, -1), Is.EqualTo(10_000));
            Assert.That(PracticeSectionFilter.StepEndHitObjectTime(beatmap, 80_000, 1), Is.EqualTo(80_000));
        }
    }
}
