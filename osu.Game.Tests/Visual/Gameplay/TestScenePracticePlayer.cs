// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Graphics.Containers;
using osu.Framework.Testing;
using osu.Game.Replays;
using osu.Game.Rulesets.Osu;
using osu.Game.Rulesets.Osu.Replays;
using osu.Game.Scoring;
using osu.Game.Screens.Play;
using osu.Game.Screens.Play.Practice;
using osu.Game.Screens.Select;
using osuTK;

namespace osu.Game.Tests.Visual.Gameplay
{
    [TestFixture]
    public partial class TestScenePracticePlayer : ScreenTestScene
    {
        [Resolved]
        private ReplayExtrasStore replayExtrasStore { get; set; } = null!;

        private PracticeSectionConfig activeConfig = null!;
        private PracticePlayerLoader loader = null!;
        private PracticePlayer? practicePlayer => Stack.CurrentScreen as PracticePlayer;
        private ReplayPlayer? replayPlayer => Stack.CurrentScreen as ReplayPlayer;

        [Test]
        public void TestPracticePlayerLoadsPausesAndIsolatesSection()
        {
            AddStep("load beatmap and push practice loader", () =>
            {
                Ruleset.Value = new OsuRuleset().RulesetInfo;
                Beatmap.Value = CreateWorkingBeatmap(Ruleset.Value);
                activeConfig = PracticeSectionConfig.CreateFromBeatmap(
                    Beatmap.Value.Beatmap,
                    startTime: 4000,
                    endTime: 12000,
                    isolate: true,
                    loop: true);
                activeConfig.PlaybackRate = 0.85;
                activeConfig.AutoLeadInMs = PracticeSectionConfig.DEFAULT_AUTO_WARMUP_MS;

                LoadScreen(loader = new PracticePlayerLoader(activeConfig));
            });

            AddUntilStep("practice player entered and running", () =>
                practicePlayer != null
                && practicePlayer.LoadedBeatmapSuccessfully
                && practicePlayer.ChildrenOfType<osu.Game.Screens.Play.GameplayClockContainer>().FirstOrDefault()?.IsRunning == true);

            AddAssert("countdown overlay loaded", () =>
                practicePlayer!.ChildrenOfType<PracticeCountdownOverlay>().Any(c => c.IsLoaded));

            AddAssert("all playable objects fall inside isolated range", () =>
            {
                var objects = practicePlayer!.GameplayState.Beatmap.HitObjects;
                return objects.Count > 0
                    && objects.All(h => h.StartTime >= activeConfig.StartTime && h.StartTime <= activeConfig.EndTime);
            });

            AddStep("pause practice player", () => practicePlayer!.Pause());
            AddUntilStep("practice pause overlay visible", () =>
                practicePlayer!.ChildrenOfType<PracticePauseOverlay>().FirstOrDefault()?.State.Value == Visibility.Visible);

            AddAssert("practice timeline scrubber and playfield preview loaded", () =>
                practicePlayer!.ChildrenOfType<PracticeTimelineScrubber>().Any(s => s.IsLoaded)
                && practicePlayer!.ChildrenOfType<PracticePlayfieldPreview>().Any(p => p.IsLoaded));

            AddStep("switch preview to End View and toggle live animated preview", () =>
            {
                var preview = practicePlayer!.ChildrenOfType<PracticePlayfieldPreview>().First();
                preview.SetViewMode(PracticePreviewViewMode.End);
                preview.TogglePreviewPlayback();
            });

            AddAssert("preview is in End View and playing animation", () =>
            {
                var preview = practicePlayer!.ChildrenOfType<PracticePlayfieldPreview>().First();
                return preview.ViewMode == PracticePreviewViewMode.End && preview.IsPlayingPreview;
            });

            AddStep("stop preview and resume practice player", () =>
            {
                practicePlayer!.ChildrenOfType<PracticePlayfieldPreview>().First().StopPreviewPlayback();
                practicePlayer!.Resume();
            });
            AddUntilStep("pause overlay hidden", () =>
                practicePlayer!.ChildrenOfType<PracticePauseOverlay>().FirstOrDefault()?.State.Value == Visibility.Hidden);

            AddStep("exit cleanly", () => Stack.Exit());
        }

        [Test]
        public void TestPracticeReplayIsolatesSectionAndStartsAtSavedTimestamp()
        {
            const string testHash = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
            PracticeSectionConfig replayCfg = null!;

            AddStep("prepare practice replay metadata and push ReplayPlayer", () =>
            {
                Ruleset.Value = new OsuRuleset().RulesetInfo;
                Beatmap.Value = CreateWorkingBeatmap(Ruleset.Value);

                replayCfg = PracticeSectionConfig.CreateFromBeatmap(
                    Beatmap.Value.Beatmap,
                    startTime: 6000,
                    endTime: 14000,
                    isolate: true,
                    loop: false);
                replayCfg.AutoLeadInMs = PracticeSectionConfig.DEFAULT_AUTO_WARMUP_MS;

                var previewBeatmap = Beatmap.Value.GetPlayableBeatmap(Ruleset.Value);
                var slice = PracticeSectionFilter.Apply(previewBeatmap, replayCfg);
                double effectiveStart = slice.FirstObjectTime - replayCfg.LeadInMs;

                replayExtrasStore.Write(
                    testHash,
                    ReplayExtrasType.PracticeSession,
                    PracticeReplayMetadata.From(replayCfg, slice, effectiveStart).ToBytes());

                var score = new Score
                {
                    ScoreInfo = new ScoreInfo(Beatmap.Value.BeatmapInfo, Ruleset.Value)
                    {
                        Hash = testHash,
                        // Simulate shared client.realm persistence (upstream-safe Rank=F / Passed=false; Practice identity via ReplayExtrasStore).
                        Rank = ScoreRank.F,
                        Passed = false,
                    },
                    Replay = new Replay
                    {
                        Frames =
                        {
                            new OsuReplayFrame(effectiveStart, new Vector2(256, 192)),
                            new OsuReplayFrame(14000, new Vector2(256, 192)),
                        },
                    },
                };

                Assert.That(replayExtrasStore.HasPracticeSession(testHash), Is.True);
                Assert.That(PracticeSectionConfig.FormatTime(3_600_000, showTenths: true), Is.EqualTo("1:00:00.0"));

                LoadScreen(new ReplayPlayer(score));
            });

            AddUntilStep("replay player entered and running", () =>
                replayPlayer != null
                && replayPlayer.LoadedBeatmapSuccessfully
                && replayPlayer.ChildrenOfType<GameplayClockContainer>().FirstOrDefault()?.IsRunning == true);

            AddAssert("replay beatmap is strictly isolated to practiced section", () =>
            {
                var objects = replayPlayer!.GameplayState.Beatmap.HitObjects;
                return objects.Count > 0
                    && objects.All(h => h.StartTime >= replayCfg.StartTime && h.StartTime <= replayCfg.EndTime);
            });

            AddAssert("replay clock jumped directly to saved practice start timestamp", () =>
            {
                var clock = replayPlayer!.ChildrenOfType<GameplayClockContainer>().First();
                return clock.CurrentTime >= replayCfg.StartTime - replayCfg.LeadInMs - 500;
            });

            AddAssert("practice replay HUD badge and countdown overlay loaded", () =>
                replayPlayer!.ChildrenOfType<PracticeCountdownOverlay>().Any(c => c.IsLoaded));

            AddStep("exit cleanly", () => Stack.Exit());
        }

        [Test]
        public void TestPracticeRangePopoverLoadsAndSwitchesViews()
        {
            PracticeRangePopover popover = null!;

            AddStep("load beatmap and mount PracticeRangePopover", () =>
            {
                Ruleset.Value = new OsuRuleset().RulesetInfo;
                Beatmap.Value = CreateWorkingBeatmap(Ruleset.Value);
                var cfg = PracticeSectionConfig.CreateFromBeatmap(Beatmap.Value.Beatmap, startTime: 4000, endTime: 12000, isolate: true, loop: false);

                Add(popover = new PracticeRangePopover(
                    cfg,
                    Beatmap.Value.Beatmap,
                    _ => { },
                    () => { },
                    () => { },
                    PracticePreviewViewMode.Start));
                popover.Show();
            });

            AddUntilStep("popover and preview loaded cleanly", () =>
                popover.IsLoaded && popover.ChildrenOfType<PracticePlayfieldPreview>().Any(p => p.IsLoaded));

            AddStep("switch popover preview to End View and toggle playback", () =>
            {
                var preview = popover.ChildrenOfType<PracticePlayfieldPreview>().First();
                preview.SetViewMode(PracticePreviewViewMode.End);
                preview.TogglePreviewPlayback();
            });

            AddAssert("popover preview is playing in End View", () =>
            {
                var preview = popover.ChildrenOfType<PracticePlayfieldPreview>().First();
                return preview.ViewMode == PracticePreviewViewMode.End && preview.IsPlayingPreview;
            });

            AddStep("hide and remove popover cleanly", () =>
            {
                popover.Hide();
                Remove(popover, true);
            });
        }
    }
}
