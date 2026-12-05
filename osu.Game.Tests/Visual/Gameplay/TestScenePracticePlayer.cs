// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Linq;
using NUnit.Framework;
using osu.Framework.Graphics.Containers;
using osu.Framework.Testing;
using osu.Game.Rulesets.Osu;
using osu.Game.Screens.Play.Practice;

namespace osu.Game.Tests.Visual.Gameplay
{
    [TestFixture]
    public partial class TestScenePracticePlayer : ScreenTestScene
    {
        private PracticeSectionConfig activeConfig = null!;
        private PracticePlayerLoader loader = null!;
        private PracticePlayer? practicePlayer => Stack.CurrentScreen as PracticePlayer;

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
                activeConfig.AutoLeadInCount = 4;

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

            AddStep("resume practice player", () => practicePlayer!.Resume());
            AddUntilStep("pause overlay hidden", () =>
                practicePlayer!.ChildrenOfType<PracticePauseOverlay>().FirstOrDefault()?.State.Value == Visibility.Hidden);

            AddStep("exit cleanly", () => Stack.Exit());
        }
    }
}
