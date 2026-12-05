// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System;
using System.Diagnostics;
using JetBrains.Annotations;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Screens;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.Extensions;
using osu.Game.Online.API;
using osu.Game.Online.Rooms;
using osu.Game.Online.Solo;
using osu.Game.Scoring;
using osu.Game.Screens.Play.Leaderboards;
using osu.Game.Screens.Play.Practice;

namespace osu.Game.Screens.Play
{
    public partial class SoloPlayer : SubmittingPlayer
    {
        [Cached(typeof(IGameplayLeaderboardProvider))]
        private readonly SoloGameplayLeaderboardProvider leaderboardProvider = new SoloGameplayLeaderboardProvider();

        [Resolved]
        private IAPIProvider api { get; set; }

        [Resolved]
        private RealmAccess realm { get; set; }

        public SoloPlayer([CanBeNull] PlayerConfiguration configuration = null)
            : base(configuration)
        {
            Configuration.ShowLeaderboard = true;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            AddInternal(leaderboardProvider);
        }

        protected override PauseOverlay CreatePauseOverlay() => new SoloPauseOverlayWithPractice(this)
        {
            OnResume = Resume,
            Retries = RestartCount,
            OnRetry = () => Restart(),
            OnQuit = () => PerformExitWithConfirmation(),
        };

        private void enterPracticeModeFromCurrentPosition()
        {
            if (!this.IsCurrentScreen() || !LoadedBeatmapSuccessfully || Beatmap.Value is DummyWorkingBeatmap || Beatmap.Value?.Beatmap == null)
                return;

            double currentTime = double.IsFinite(GameplayClockContainer.CurrentTime) ? GameplayClockContainer.CurrentTime : 0;
            var config = PracticeSectionConfig.CreateFromBeatmap(
                Beatmap.Value.Beatmap,
                startTime: Math.Max(0, currentTime - 2000.0),
                isolate: false,
                loop: false,
                osuConfig: Dependencies.Get<osu.Game.Configuration.OsuConfigManager>());

            ValidForResume = false;
            GameplayState.HasQuit = true;
            PauseOverlay.StopAllSamples();
            (GameplayClockContainer as MasterGameplayClockContainer)?.StopUsingBeatmapClock();

            this.Push(new PracticePlayerLoader(config));
        }

        private partial class SoloPauseOverlayWithPractice : PauseOverlay
        {
            private readonly SoloPlayer soloPlayer;
            private PracticeMiniButton practiceButton;

            public SoloPauseOverlayWithPractice(SoloPlayer soloPlayer)
            {
                this.soloPlayer = soloPlayer;
            }

            [BackgroundDependencyLoader]
            private void load()
            {
                FooterContent.Padding = new MarginPadding { Bottom = 28f };
                FooterContent.Child = practiceButton = new PracticeMiniButton(
                    "Practice from here",
                    PracticePalette.AccentStart,
                    height: 30f,
                    fontSize: 12.5f,
                    horizontalPadding: 14f)
                {
                    Anchor = Anchor.BottomCentre,
                    Origin = Anchor.BottomCentre,
                    TooltipText = "Switch to unsubmitted Practice Mode starting at this timestamp (with section isolation and looping)",
                    Action = () =>
                    {
                        Hide();
                        soloPlayer.enterPracticeModeFromCurrentPosition();
                    },
                };
            }

            protected override void PopIn()
            {
                base.PopIn();

                if (practiceButton != null && soloPlayer.LoadedBeatmapSuccessfully)
                {
                    double t = Math.Max(0, soloPlayer.GameplayClockContainer.CurrentTime);
                    practiceButton.Label = $"Practice from here ({PracticeSectionConfig.FormatTime(t)})";
                }
            }
        }

        protected override APIRequest<APIScoreToken> CreateTokenRequest()
        {
            int rulesetId = Ruleset.Value.OnlineID;

            if (!Ruleset.Value.IsLegacyRuleset())
                return null;

            if (Beatmap.Value.BeatmapInfo.Status == BeatmapOnlineStatus.LocallyModified)
                return null;

            if (!BeatmapOnlineInfoRecovery.TryRecover(Beatmap.Value.BeatmapInfo, api, realm))
                return null;

            return new CreateSoloScoreRequest(Beatmap.Value.BeatmapInfo, rulesetId, Game.VersionHash);
        }

        protected override bool ShouldExitOnTokenRetrievalFailure(Exception exception) => false;

        protected override APIRequest<MultiplayerScore> CreateSubmissionRequest(Score score, long token)
        {
            IBeatmapInfo beatmap = score.ScoreInfo.BeatmapInfo!;

            Debug.Assert(beatmap.OnlineID > 0);

            return new SubmitSoloScoreRequest(score.ScoreInfo, token, beatmap.OnlineID);
        }
    }
}
