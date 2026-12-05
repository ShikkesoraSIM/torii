// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Input.Bindings;
using osu.Framework.Input.Events;
using osu.Framework.Screens;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Timing;
using osu.Game.Configuration;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserEffects;
using osu.Game.Input.Bindings;
using osu.Game.Online;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Drawables;
using osu.Game.Scoring;
using osu.Game.Screens.Play.HUD;
using osu.Game.Screens.Play.Leaderboards;
using osu.Game.Screens.Play.PlayerSettings;
using osu.Game.Screens.Play.Practice;
using osu.Game.Screens.Ranking;
using osu.Game.Screens.Ranking.Expanded;
using osu.Game.Skinning;
using osu.Game.Users;

namespace osu.Game.Screens.Play
{
    [Cached]
    public partial class ReplayPlayer : Player, IKeyBindingHandler<GlobalAction>
    {
        public const double BASE_SEEK_AMOUNT = 1000;

        private readonly Func<IBeatmap, IReadOnlyList<Mod>, Score> createScore;
        private readonly Score? initialReplayScore;

        private PracticeReplayMetadata? practiceReplayMeta;
        private PracticeSectionConfig? practiceReplayConfig;
        private PracticeSliceSummary practiceReplaySlice;
        private BindableDouble? practiceTempoAdjustment;
        private HashSet<HitObject> practiceWarmupObjects = new HashSet<HitObject>();
        private readonly HashSet<DrawableHitObject> practiceDimmedWarmupDrawables = new HashSet<DrawableHitObject>();
        private double practiceManualStartTime;
        private PracticeCountdownOverlay? practiceCountdownOverlay;
        private Bindable<double>? practiceWarmupOpacity;

        [Cached(typeof(IGameplayLeaderboardProvider))]
        private readonly SoloGameplayLeaderboardProvider leaderboardProvider = new SoloGameplayLeaderboardProvider();

        protected override UserActivity? InitialActivity =>
            // score may be null if LoadedBeatmapSuccessfully is false.
            Score == null ? null : new UserActivity.WatchingReplay(Score.ScoreInfo);

        private bool isAutoplayPlayback => GameplayState.Mods.OfType<ModAutoplay>().Any();

        private double? lastFrameTime;

        private double userPlaybackRateBeforeFastForward;
        private bool fastForwarding;

        private ReplayFailIndicator? failIndicator;
        private PlaybackSettings? playbackSettings;

        public ReplayOverlay ReplayOverlay { get; private set; } = null!;

        protected override bool CheckModsAllowFailure()
        {
            if (practiceReplayConfig?.NoFail == true)
                return false;

            // autoplay should be able to fail if the beatmap is not humanly beatable
            if (isAutoplayPlayback)
                return base.CheckModsAllowFailure();

            // non-autoplay replays should be able to fail, but only after they've exhausted their frames.
            // note that the rank isn't checked here - that's because it is generally unreliable.
            // stable replays, as well as lazer replays recorded prior to https://github.com/ppy/osu/pull/28058,
            // do not even *contain* the user's rank.
            // not to mention possible gameplay mechanics changes that could make a replay fail sooner than it really should.
            if (GameplayClockContainer.CurrentTime >= lastFrameTime)
                return base.CheckModsAllowFailure();

            return false;
        }

        public ReplayPlayer(Score score, PlayerConfiguration? configuration = null)
            : this((_, _) => score, configuration)
        {
            initialReplayScore = score;
        }

        public ReplayPlayer(Func<IBeatmap, IReadOnlyList<Mod>, Score> createScore, PlayerConfiguration? configuration = null)
            : base(configuration)
        {
            this.createScore = createScore;
            Configuration.ShowLeaderboard = true;
        }

        /// <summary>
        /// Torii: gives its content the gameplay clock, as if it were inside the <see cref="GameplayClockContainer"/>.
        /// </summary>
        private partial class GameplayClockDependencies : Container
        {
            private readonly GameplayClockContainer gameplayClockContainer;

            public GameplayClockDependencies(GameplayClockContainer gameplayClockContainer)
            {
                this.gameplayClockContainer = gameplayClockContainer;
                RelativeSizeAxes = Axes.Both;
            }

            protected override IReadOnlyDependencyContainer CreateChildDependencies(IReadOnlyDependencyContainer parent)
            {
                var dependencies = new DependencyContainer(base.CreateChildDependencies(parent));
                dependencies.CacheAs(gameplayClockContainer);
                dependencies.CacheAs<IGameplayClock>(gameplayClockContainer);
                return dependencies;
            }
        }

        /// <summary>
        /// Add a settings group to the HUD overlay. Intended to be used by rulesets to add replay-specific settings.
        /// </summary>
        /// <param name="settings">The settings group to be shown.</param>
        public void AddSettings(PlayerSettingsGroup settings) => Schedule(() => ReplayOverlay.Settings.Add(settings));

        [BackgroundDependencyLoader]
        private void load(OsuConfigManager config)
        {
            if (!LoadedBeatmapSuccessfully)
                return;

            AddInternal(leaderboardProvider);

            ReplayOverlay = new ReplayOverlay();

            // Torii: shown as a scene, the replay takes no input from the mouse: its settings stay flat in front of it.
            if (VRReplayScene != null)
            {
                // (With what they'd have found where they usually are.)
                var overlay = new GameplayClockDependencies(GameplayClockContainer) { Child = ReplayOverlay };

                LoadComponent(overlay);
                VRReplayScene.Overlay.Add(overlay);
                ReplayOverlay.Settings.Add(VRReplayScene.CreateSettings());
            }
            else
                GameplayClockContainer.Add(ReplayOverlay);

            playbackSettings = new PlaybackSettings
            {
                Depth = float.MaxValue,
                Expanded = { BindTarget = config.GetBindable<bool>(OsuSetting.ReplayPlaybackControlsExpanded) }
            };

            if (GameplayClockContainer is MasterGameplayClockContainer master)
                playbackSettings.UserPlaybackRate.BindTo(master.UserPlaybackRate);

            ReplayOverlay.Settings.AddAtStart(playbackSettings);

            OsuTextFlowContainer message = new OsuTextFlowContainer(cp => cp.Font = OsuFont.Style.Body) { AutoSizeAxes = Axes.Both };
            message.AddText(practiceReplayConfig != null ? "Watching Practice Replay of " : "Watching ");
            message.AddArbitraryDrawable(UserAuraContainer.Wrap(Score.ScoreInfo.User, new OsuSpriteText
            {
                Text = Score.ScoreInfo.User.Username,
                Font = OsuFont.Style.Body.With(weight: FontWeight.SemiBold),
                Colour = ToriiColourHelper.GetTopColour(Score.ScoreInfo.User) ?? Colour4.White,
            }));
            message.AddText(" play ");
            message.AddText(Beatmap.Value.BeatmapInfo.GetDisplayTitleRomanisable(), s => s.Font = s.Font.With(weight: FontWeight.SemiBold));
            message.AddText(" on ");
            message.AddArbitraryDrawable(new PlayedOnText(Score.ScoreInfo.Date, false)
            {
                Font = OsuFont.Style.Body.With(weight: FontWeight.SemiBold),
            });

            ReplayOverlay.SetMessage(new ScrollingMessage(message)
            {
                Y = 96,
                Anchor = Anchor.TopCentre,
                Origin = Anchor.TopCentre,
            });

            if (practiceReplayConfig != null)
            {
                practiceWarmupOpacity = config.GetBindable<double>(OsuSetting.ToriiPracticeWarmupNoteOpacity);
                bool showCountdown = config.Get<bool>(OsuSetting.ToriiPracticeShowCountdown);

                practiceWarmupObjects = PracticeWarmupHelper.CollectWarmupObjects(
                    GameplayState.Beatmap,
                    practiceReplayConfig.AutoLeadInMs,
                    practiceReplayConfig.LegacyAutoLeadInCount,
                    out practiceManualStartTime,
                    out int actualAutoCount);

                HUDOverlay.Add(new PracticeHudBadge(practiceReplayConfig, practiceReplaySlice, isReplay: true)
                {
                    Anchor = Anchor.TopCentre,
                    Origin = Anchor.TopCentre,
                    Margin = new MarginPadding { Top = 14f },
                    Depth = -100,
                });

                double warmupStart = GameplayState.Beatmap.HitObjects.Count > 0
                    ? GameplayState.Beatmap.HitObjects[0].StartTime
                    : practiceReplaySlice.FirstObjectTime;
                double beatLength = GameplayState.Beatmap.ControlPointInfo.TimingPointAt(practiceManualStartTime).BeatLength;
                HUDOverlay.Add(practiceCountdownOverlay = new PracticeCountdownOverlay(
                    warmupStart,
                    practiceManualStartTime,
                    beatLength,
                    practiceReplayConfig.AutoLeadInMs,
                    actualAutoCount,
                    showOverlay: showCountdown)
                {
                    Depth = -95,
                });
            }

            RulesetSkinProvidingContainer rulesetSkinProvider;
            AddInternal(rulesetSkinProvider = new RulesetSkinProvidingContainer(GameplayState.Ruleset, GameplayState.Beatmap, Beatmap.Value.Skin)
            {
                Child = failIndicator = new ReplayFailIndicator(GameplayClockContainer)
                {
                    GoToResults = () =>
                    {
                        if (!this.IsCurrentScreen())
                            return;

                        ValidForResume = false;
                        this.Push(new SoloResultsScreen(Score.ScoreInfo));
                    }
                }
            });
            config.BindWith(OsuSetting.BeatmapSkins, rulesetSkinProvider.BeatmapSkins);
            config.BindWith(OsuSetting.BeatmapColours, rulesetSkinProvider.BeatmapColours);
            config.BindWith(OsuSetting.BeatmapHitsounds, rulesetSkinProvider.BeatmapHitsounds);
        }

        protected override IReadOnlyList<BreakPeriod> GetGameplayBreaks(IBeatmap playableBeatmap) =>
            practiceReplayConfig != null ? playableBeatmap.Breaks : base.GetGameplayBreaks(playableBeatmap);

        protected override IBeatmap? LoadPlayableBeatmap(Mod[] gameplayMods, CancellationToken cancellationToken)
        {
            var playable = base.LoadPlayableBeatmap(gameplayMods, cancellationToken);
            if (playable == null)
                return null;

            string? hash = initialReplayScore?.ScoreInfo.Hash;
            if (!string.IsNullOrEmpty(hash) && ReplayExtrasStore != null)
            {
                var meta = PracticeReplayMetadata.TryFromBytes(ReplayExtrasStore.Read(hash, ReplayExtrasType.PracticeSession));
                if (meta != null)
                {
                    practiceReplayMeta = meta;
                    practiceReplayConfig = meta.ToSectionConfig();
                    practiceReplaySlice = PracticeSectionFilter.Apply(playable, practiceReplayConfig);
                }
            }

            // Fallback for older Rank P practice replays saved without a sidecar: infer section from replay frame span.
            if (practiceReplayConfig == null && initialReplayScore?.ScoreInfo.Rank == ScoreRank.P && initialReplayScore.Replay?.Frames.Count > 0)
            {
                double firstFrame = initialReplayScore.Replay.Frames[0].Time;
                double lastFrame = initialReplayScore.Replay.Frames[^1].Time;
                practiceReplayConfig = PracticeSectionConfig.CreateFromBeatmap(
                    playable,
                    startTime: Math.Max(0, firstFrame),
                    endTime: Math.Max(firstFrame + PracticeSectionConfig.MIN_SECTION_MS, lastFrame + 500.0),
                    isolate: true,
                    loop: false);
                practiceReplaySlice = PracticeSectionFilter.Apply(playable, practiceReplayConfig);
            }

            return playable;
        }

        private double computePracticeReplayStartTime()
        {
            if (practiceReplayConfig == null)
                return 0;

            if (practiceReplayMeta?.HasEffectiveStartTime == true && double.IsFinite(practiceReplayMeta.EffectiveStartTime))
                return practiceReplayMeta.EffectiveStartTime;

            double rulesetLeadIn = DrawableRuleset != null
                ? Math.Max(0, practiceReplaySlice.FirstObjectTime - DrawableRuleset.GameplayStartTime)
                : practiceReplayConfig.LeadInMs;
            double leadIn = Math.Max(practiceReplayConfig.LeadInMs, rulesetLeadIn > 2000 ? rulesetLeadIn : practiceReplayConfig.LeadInMs);
            return practiceReplaySlice.FirstObjectTime - leadIn;
        }

        protected override GameplayClockContainer CreateGameplayClockContainer(WorkingBeatmap beatmap, double gameplayStartTime)
        {
            var clock = base.CreateGameplayClockContainer(beatmap, gameplayStartTime);

            if (practiceReplayConfig != null)
                clock.Reset(computePracticeReplayStartTime());

            return clock;
        }

        protected override void StartGameplay()
        {
            if (practiceReplayConfig != null)
            {
                if (Math.Abs(practiceReplayConfig.PlaybackRate - 1.0) > 0.001)
                {
                    practiceTempoAdjustment = new BindableDouble(practiceReplayConfig.PlaybackRate);
                    GameplayClockContainer.AdjustmentsFromMods.AddAdjustment(AdjustableProperty.Tempo, practiceTempoAdjustment);
                }

                double targetStart = computePracticeReplayStartTime();
                SetGameplayStartTime(targetStart);
                GameplayClockContainer.Start();
                return;
            }

            base.StartGameplay();
        }

        protected override void Update()
        {
            base.Update();

            if (!LoadedBeatmapSuccessfully || practiceReplayConfig == null)
                return;

            double currentTime = GameplayClockContainer.CurrentTime;
            practiceCountdownOverlay?.UpdateCountdown(currentTime);

            if (practiceWarmupObjects.Count > 0 || practiceDimmedWarmupDrawables.Count > 0)
            {
                float opacity = (float)(practiceWarmupOpacity?.Value ?? PracticeSectionConfig.DEFAULT_WARMUP_NOTE_OPACITY);
                PracticeWarmupHelper.ApplyWarmupVisualsAndAutoHits(
                    DrawableRuleset.Playfield.HitObjectContainer.AliveObjects,
                    practiceWarmupObjects,
                    practiceDimmedWarmupDrawables,
                    currentTime,
                    applyAutoHits: GameplayClockContainer.IsRunning && currentTime <= practiceManualStartTime + 350.0,
                    warmupOpacity: opacity);
            }
        }

        protected override void PrepareReplay()
        {
            DrawableRuleset?.SetReplayScore(Score);
            lastFrameTime = Score.Replay.Frames.LastOrDefault()?.Time;
        }

        protected override Score CreateScore(IBeatmap beatmap) => createScore(beatmap, Mods.Value);

        // Don't re-import replay scores as they're already present in the database.
        protected override Task ImportScore(Score score) => Task.CompletedTask;

        protected override ResultsScreen CreateResults(ScoreInfo score) => new SoloResultsScreen(score)
        {
            // Only show the relevant button otherwise things look silly.
            AllowWatchingReplay = !isAutoplayPlayback,
            AllowRetry = isAutoplayPlayback,
        };

        public bool OnPressed(KeyBindingPressEvent<GlobalAction> e)
        {
            if (!LoadedBeatmapSuccessfully)
                return false;

            // Torii: the keys the camera of the scene is flown with aren't the replay's while it is.
            if (VRReplayScene?.FlyingCamera == true)
                return true;

            switch (e.Action)
            {
                case GlobalAction.StepReplayBackward:
                    StepFrame(-1);
                    return true;

                case GlobalAction.StepReplayForward:
                    StepFrame(1);
                    return true;

                case GlobalAction.SeekReplayBackward:
                    SeekInDirection(-5 * (float)playbackSettings!.UserPlaybackRate.Value);
                    return true;

                case GlobalAction.SeekReplayForward:
                    SeekInDirection(5 * (float)playbackSettings!.UserPlaybackRate.Value);
                    return true;

                case GlobalAction.TogglePauseReplay:
                    if (GameplayClockContainer.IsPaused.Value)
                        GameplayClockContainer.Start();
                    else
                        GameplayClockContainer.Stop();
                    return true;

                case GlobalAction.FastForwardReplay:
                    if (e.Repeat) return false;

                    // Torii: shift means nothing for a replay of a VR play (it flies the scene's camera down).
                    if (VRReplayScene != null) return true;

                    fastForwarding = true;
                    userPlaybackRateBeforeFastForward = playbackSettings!.UserPlaybackRate.Value;
                    playbackSettings!.UserPlaybackRate.Value *= 2;
                    return true;
            }

            return false;
        }

        public void StepFrame(int direction)
        {
            GameplayClockContainer.Stop();

            var frames = GameplayState.Score.Replay.Frames;

            if (frames.Count == 0)
                return;

            GameplayClockContainer.Seek(direction < 0
                ? (frames.LastOrDefault(f => f.Time < GameplayClockContainer.CurrentTime) ?? frames.First()).Time
                : (frames.FirstOrDefault(f => f.Time > GameplayClockContainer.CurrentTime) ?? frames.Last()).Time
            );
        }

        public void SeekInDirection(float amount)
        {
            double target = Math.Clamp(GameplayClockContainer.CurrentTime + amount * BASE_SEEK_AMOUNT, 0, GameplayState.Beatmap.GetLastObjectTime());

            Seek(target);
        }

        public void OnReleased(KeyBindingReleaseEvent<GlobalAction> e)
        {
            switch (e.Action)
            {
                case GlobalAction.FastForwardReplay:
                    if (!fastForwarding) return;

                    fastForwarding = false;
                    playbackSettings!.UserPlaybackRate.Value = userPlaybackRateBeforeFastForward;
                    return;
            }
        }

        protected override void PerformFail()
        {
            // base logic intentionally suppressed - we have our own custom fail interaction
            ScoreProcessor.FailScore(Score.ScoreInfo);
            failIndicator!.Display();
        }

        public override void OnSuspending(ScreenTransitionEvent e)
        {
            stopAllAudioEffects();
            base.OnSuspending(e);
        }

        public override bool OnExiting(ScreenExitEvent e)
        {
            // safety against filters or samples from the indicator playing long after the screen is exited
            failIndicator?.RemoveAndDisposeImmediately();
            removePracticeTempoAdjustment();
            return base.OnExiting(e);
        }

        protected override void Dispose(bool isDisposing)
        {
            removePracticeTempoAdjustment();
            base.Dispose(isDisposing);
        }

        private void removePracticeTempoAdjustment()
        {
            if (practiceTempoAdjustment != null && GameplayClockContainer != null)
            {
                GameplayClockContainer.AdjustmentsFromMods.RemoveAdjustment(AdjustableProperty.Tempo, practiceTempoAdjustment);
                practiceTempoAdjustment = null;
            }
        }

        private void stopAllAudioEffects()
        {
            // safety against filters or samples from the indicator playing long after the screen is exited
            failIndicator?.RemoveAndDisposeImmediately();

            if (GameplayClockContainer is MasterGameplayClockContainer master)
            {
                playbackSettings?.UserPlaybackRate.UnbindFrom(master.UserPlaybackRate);
                master.UserPlaybackRate.SetDefault();
            }
        }
    }
}
