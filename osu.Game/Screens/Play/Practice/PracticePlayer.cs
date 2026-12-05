// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Logging;
using osu.Framework.Screens;
using osu.Framework.Threading;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Timing;
using osu.Game.Configuration;
using osu.Game.Rulesets.Mods;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Drawables;
using osu.Game.Scoring;
using osu.Game.Screens.Play.Leaderboards;
using osu.Game.Screens.Ranking;
using osuTK.Graphics;

namespace osu.Game.Screens.Play.Practice
{
    /// <summary>
    /// Shared helper for time-based Auto 3s warmup dimming + auto-hitting in both live <see cref="PracticePlayer"/>
    /// and saved Practice replays inside <see cref="ReplayPlayer"/>.
    /// </summary>
    internal static class PracticeWarmupHelper
    {
        /// <summary>
        /// Builds the dimmed translucent tint applied to Auto warmup notes while manual playable notes stay full brightness (Color4.White).
        /// Uses <see cref="Drawable.Colour"/> (which multiplies RGBA independently of FadeIn/FadeOut Alpha transforms).
        /// </summary>
        public static Color4 GetWarmupDimColour(float opacity) => new Color4(0.56f, 0.60f, 0.72f, Math.Clamp(opacity, 0.15f, 0.90f));

        public static HashSet<HitObject> CollectWarmupObjects(
            IBeatmap beatmap,
            double autoLeadInMs,
            int legacyAutoLeadInCount,
            out double manualStartTime,
            out int actualAutoCount)
        {
            var set = new HashSet<HitObject>();

            if (beatmap.HitObjects.Count == 0)
            {
                manualStartTime = 0;
                actualAutoCount = 0;
                return set;
            }

            if (beatmap.HitObjects.Count <= 1 || (autoLeadInMs <= 0 && legacyAutoLeadInCount <= 0))
            {
                manualStartTime = beatmap.HitObjects[0].StartTime;
                actualAutoCount = 0;
                return set;
            }

            if (autoLeadInMs > 0)
            {
                double cutoffTime = beatmap.HitObjects[0].StartTime + autoLeadInMs;
                int count = 0;

                // Always leave at least the final hit object for manual play.
                for (int i = 0; i < beatmap.HitObjects.Count - 1; i++)
                {
                    if (beatmap.HitObjects[i].StartTime < cutoffTime)
                    {
                        collectRecursive(beatmap.HitObjects[i], set);
                        count++;
                    }
                    else
                    {
                        break;
                    }
                }

                actualAutoCount = count;
                manualStartTime = beatmap.HitObjects[actualAutoCount].StartTime;
                return set;
            }

            // Backwards compatibility for v1 saved practice replays that stored note count.
            actualAutoCount = Math.Min(legacyAutoLeadInCount, beatmap.HitObjects.Count - 1);
            manualStartTime = beatmap.HitObjects[actualAutoCount].StartTime;

            for (int i = 0; i < actualAutoCount; i++)
                collectRecursive(beatmap.HitObjects[i], set);

            return set;
        }

        private static void collectRecursive(HitObject obj, HashSet<HitObject> set)
        {
            set.Add(obj);

            foreach (var nested in obj.NestedHitObjects)
                collectRecursive(nested, set);
        }

        public static void ApplyWarmupVisualsAndAutoHits(
            IEnumerable<DrawableHitObject> aliveObjects,
            HashSet<HitObject> warmupObjects,
            HashSet<DrawableHitObject> dimmedDrawables,
            double currentTime,
            bool applyAutoHits,
            float warmupOpacity = PracticeSectionConfig.DEFAULT_WARMUP_NOTE_OPACITY)
        {
            if (warmupObjects.Count == 0 && dimmedDrawables.Count == 0)
                return;

            Color4 dimColour = GetWarmupDimColour(warmupOpacity);

            foreach (var dho in aliveObjects)
                processDrawable(dho, warmupObjects, dimmedDrawables, currentTime, applyAutoHits, dimColour);
        }

        private static void processDrawable(
            DrawableHitObject dho,
            HashSet<HitObject> warmupObjects,
            HashSet<DrawableHitObject> dimmedDrawables,
            double currentTime,
            bool applyAutoHits,
            Color4 dimColour)
        {
            bool isWarmup = warmupObjects.Contains(dho.HitObject);

            if (isWarmup)
            {
                // Dim warmup notes visually so the player immediately sees which notes are auto-played vs manual.
                dho.Colour = dimColour;
                dimmedDrawables.Add(dho);
            }
            else if (dimmedDrawables.Remove(dho))
            {
                // Restore full brightness when a pooled DrawableHitObject is recycled for a manual note.
                dho.Colour = Color4.White;
            }

            foreach (var nested in dho.NestedHitObjects)
                processDrawable(nested, warmupObjects, dimmedDrawables, currentTime, applyAutoHits, dimColour);

            if (isWarmup && applyAutoHits && !dho.Judged && currentTime >= dho.HitObject.GetEndTime() - 1.0)
                dho.ForceMaxResult();
        }
    }

    /// <summary>
    /// Dedicated Practice Mode player inheriting directly from <see cref="Player"/> (never <see cref="SubmittingPlayer"/>).
    /// Guarantees zero online score submission and zero spectator broadcast, while supporting exact beatmap section isolation,
    /// automatic looping, optional 3-second dimmed auto-hit warmup with 3-2-1 countdown, playback speed scaling,
    /// and local Rank P practice replay saving via <see cref="ReplayExtrasType.PracticeSession"/>.
    /// </summary>
    public partial class PracticePlayer : Player
    {
        private const double loop_breath_delay_ms = 380.0;

        // Required by HUD components such as DrawableGameplayLeaderboard even when ShowLeaderboard is false.
        [Cached(typeof(IGameplayLeaderboardProvider))]
        private readonly EmptyGameplayLeaderboardProvider leaderboardProvider = new EmptyGameplayLeaderboardProvider();

        [Resolved(CanBeNull = true)]
        private OsuConfigManager? osuConfig { get; set; }

        public PracticeSectionConfig Config { get; }

        private PracticeSliceSummary sliceSummary;
        private BindableDouble? practiceTempoAdjustment;
        private ScheduledDelegate? loopRestartDelegate;
        private bool loopTriggered;

        private HashSet<HitObject> autoLeadInObjects = new HashSet<HitObject>();
        private readonly HashSet<DrawableHitObject> dimmedWarmupDrawables = new HashSet<DrawableHitObject>();
        private double manualPlayStartTime;
        private int actualAutoLeadInCount;
        private Bindable<double>? warmupNoteOpacity;
        private Bindable<bool>? showCountdownOverlay;

        private PracticeHudBadge? hudBadge;
        private PracticeCountdownOverlay? countdownOverlay;
        private bool manualReplaySaved;

        public PracticePlayer(PracticeSectionConfig config)
            : base(new PlayerConfiguration
            {
                AllowPause = true,
                AllowRestart = true,
                AllowUserInteraction = true,
                AllowSkipping = false,
                AutomaticallySkipIntro = false,
                ShowResults = true,
                ShowLeaderboard = false,
                ShowFailingOverlay = true,
            })
        {
            Config = config ?? throw new ArgumentNullException(nameof(config));
        }

        /// <summary>
        /// Always tag practice runs with the dedicated Practice grade (<see cref="ScoreRank.P"/>).
        /// </summary>
        protected override Task PrepareScoreForResultsAsync(Score score)
        {
            score.ScoreInfo.Rank = ScoreRank.P;
            score.ScoreInfo.Passed = true;
            return Task.CompletedTask;
        }

        /// <summary>
        /// Persist Practice replays locally using upstream-compatible Realm fields (<see cref="ScoreRank.F"/>, <c>Passed = false</c>)
        /// so a shared <c>client.realm</c> database never breaks or displays unknown rank integers in other installs.
        /// Practice identity and section metadata are stored in the Torii sidecar (<see cref="ReplayExtrasType.PracticeSession"/>),
        /// and the in-memory <see cref="ScoreInfo"/> is tagged with <see cref="ScoreRank.P"/> for immediate display.
        /// Never submits online (PracticePlayer does not inherit SubmittingPlayer).
        /// </summary>
        protected override async Task ImportScore(Score score)
        {
            // Persist upstream-safe values to client.realm and the .osr replay header.
            score.ScoreInfo.Rank = ScoreRank.F;
            score.ScoreInfo.Passed = false;

            await base.ImportScore(score).ConfigureAwait(false);

            if (ReplayExtrasStore != null && !string.IsNullOrEmpty(score.ScoreInfo.Hash))
            {
                try
                {
                    ReplayExtrasStore.Write(
                        score.ScoreInfo.Hash,
                        ReplayExtrasType.PracticeSession,
                        PracticeReplayMetadata.From(Config, sliceSummary, computeEffectiveStartTime()).ToBytes());
                }
                catch (Exception ex)
                {
                    Logger.Error(ex, "Failed to save Practice replay metadata sidecar.");
                }
            }

            // Restore in-memory Practice grade for the immediate Results screen (detached from Realm).
            score.ScoreInfo.Rank = ScoreRank.P;
            score.ScoreInfo.Passed = true;
        }

        /// <summary>
        /// Saves the current practice attempt replay immediately (callable from the Pause Menu even mid-loop).
        /// </summary>
        public async Task<bool> SavePracticeReplayNowAsync()
        {
            if (!LoadedBeatmapSuccessfully || manualReplaySaved || Score == null)
                return false;

            manualReplaySaved = true;

            try
            {
                var snapshot = Score.DeepClone();
                ScoreProcessor.PopulateScore(snapshot.ScoreInfo);
                snapshot.ScoreInfo.Rank = ScoreRank.P;
                snapshot.ScoreInfo.Passed = true;

                await ImportScore(snapshot).ConfigureAwait(false);
                return !string.IsNullOrEmpty(snapshot.ScoreInfo.Hash);
            }
            catch (Exception ex)
            {
                manualReplaySaved = false;
                Logger.Error(ex, "Failed to save manual Practice replay.");
                return false;
            }
        }

        protected override ResultsScreen CreateResults(ScoreInfo score) => new SoloResultsScreen(score)
        {
            AllowRetry = true,
            AllowWatchingReplay = true,
        };

        /// <summary>
        /// Suppress results screen when auto-looping so the section repeats seamlessly.
        /// When looping is off, show the unsubmitted Practice (P) results summary with Watch Replay enabled.
        /// </summary>
        protected override bool DisplayResultsScreenOnCompletion => !Config.LoopSection;

        protected override IReadOnlyList<BreakPeriod> GetGameplayBreaks(IBeatmap playableBeatmap) => playableBeatmap.Breaks;

        protected override IBeatmap? LoadPlayableBeatmap(Mod[] gameplayMods, CancellationToken cancellationToken)
        {
            var playable = base.LoadPlayableBeatmap(gameplayMods, cancellationToken);
            if (playable == null)
                return null;

            sliceSummary = PracticeSectionFilter.Apply(playable, Config);
            return playable;
        }

        protected override PauseOverlay CreatePauseOverlay() => new PracticePauseOverlay(this, Config, sliceSummary)
        {
            OnResume = Resume,
            Retries = RestartCount,
            OnRetry = () => Restart(quickRestart: true),
            OnQuit = () => PerformExitWithConfirmation(),
        };

        protected override void LoadComplete()
        {
            base.LoadComplete();

            if (!LoadedBeatmapSuccessfully)
                return;

            warmupNoteOpacity = osuConfig?.GetBindable<double>(OsuSetting.ToriiPracticeWarmupNoteOpacity);
            showCountdownOverlay = osuConfig?.GetBindable<bool>(OsuSetting.ToriiPracticeShowCountdown);

            autoLeadInObjects = PracticeWarmupHelper.CollectWarmupObjects(
                GameplayState.Beatmap,
                Config.AutoLeadInMs,
                Config.LegacyAutoLeadInCount,
                out manualPlayStartTime,
                out actualAutoLeadInCount);

            // Subtle non-intrusive practice badge inside gameplay HUD.
            HUDOverlay.Add(hudBadge = new PracticeHudBadge(Config, sliceSummary, isReplay: false)
            {
                Anchor = Anchor.TopCentre,
                Origin = Anchor.TopCentre,
                Margin = new MarginPadding { Top = 14f },
                Depth = -100,
            });

            // 3 -> 2 -> 1 -> GO! countdown overlay + handoff bar leading into manual control.
            double warmupStart = GameplayState.Beatmap.HitObjects.Count > 0
                ? GameplayState.Beatmap.HitObjects[0].StartTime
                : sliceSummary.FirstObjectTime;
            double beatLength = GameplayState.Beatmap.ControlPointInfo.TimingPointAt(manualPlayStartTime).BeatLength;
            HUDOverlay.Add(countdownOverlay = new PracticeCountdownOverlay(
                warmupStart,
                manualPlayStartTime,
                beatLength,
                Config.AutoLeadInMs,
                actualAutoLeadInCount,
                showOverlay: showCountdownOverlay?.Value ?? true)
            {
                Depth = -95,
            });

            ScoreProcessor.HasCompleted.BindValueChanged(completed =>
            {
                if (completed.NewValue && Config.LoopSection && !GameplayState.HasFailed && !loopTriggered)
                    scheduleLoopRestart();
            });
        }

        private double computeEffectiveStartTime()
        {
            double rulesetLeadIn = DrawableRuleset != null
                ? Math.Max(0, sliceSummary.FirstObjectTime - DrawableRuleset.GameplayStartTime)
                : Config.LeadInMs;
            double leadIn = Math.Max(Config.LeadInMs, rulesetLeadIn > 2000 ? rulesetLeadIn : Config.LeadInMs);
            return sliceSummary.FirstObjectTime - leadIn;
        }

        protected override GameplayClockContainer CreateGameplayClockContainer(WorkingBeatmap beatmap, double gameplayStartTime)
        {
            var clock = new MasterGameplayClockContainer(beatmap, gameplayStartTime);
            clock.Reset(computeEffectiveStartTime());
            return clock;
        }

        protected override void StartGameplay()
        {
            double targetStart = computeEffectiveStartTime();
            SetGameplayStartTime(targetStart);
            GameplayClockContainer.Start();
        }

        protected override void Update()
        {
            base.Update();

            if (!LoadedBeatmapSuccessfully)
                return;

            double currentTime = GameplayClockContainer.CurrentTime;

            // Update 3-2-1-GO countdown overlay.
            countdownOverlay?.UpdateCountdown(currentTime);

            // Apply dimmed visuals to Auto warmup notes (and restore full brightness on pooled manual notes),
            // auto-hitting warmup notes cleanly on beat while gameplay is running.
            if (autoLeadInObjects.Count > 0 || dimmedWarmupDrawables.Count > 0)
            {
                float opacity = (float)(warmupNoteOpacity?.Value ?? PracticeSectionConfig.DEFAULT_WARMUP_NOTE_OPACITY);
                PracticeWarmupHelper.ApplyWarmupVisualsAndAutoHits(
                    DrawableRuleset.Playfield.HitObjectContainer.AliveObjects,
                    autoLeadInObjects,
                    dimmedWarmupDrawables,
                    currentTime,
                    applyAutoHits: GameplayClockContainer.IsRunning && currentTime <= manualPlayStartTime + 350.0,
                    warmupOpacity: opacity);
            }

            // Dim HUD pill gently during active play so it stays out of the way.
            if (hudBadge != null)
            {
                float targetAlpha = GameplayClockContainer.IsPaused.Value || !GameplayClockContainer.IsRunning ? 0.96f : 0.42f;
                if (Math.Abs(hudBadge.Alpha - targetAlpha) > 0.02f)
                    hudBadge.FadeTo(targetAlpha, 180, Easing.OutQuint);
            }

            // When LoopSection is active without IsolateSection (notes continue past EndTime),
            // trigger the loop once the clock reaches EffectiveLoopEndTime.
            if (Config.LoopSection && !Config.IsolateSection && !loopTriggered
                && !GameplayClockContainer.IsPaused.Value && !GameplayState.HasFailed && this.IsCurrentScreen())
            {
                if (currentTime >= sliceSummary.EffectiveLoopEndTime)
                    scheduleLoopRestart();
            }
        }

        public void RefreshHudBadge() => hudBadge?.Refresh();

        public double CurrentGameplayTime => LoadedBeatmapSuccessfully ? GameplayClockContainer.CurrentTime : Config.StartTime;

        private void scheduleLoopRestart()
        {
            if (loopTriggered || !this.IsCurrentScreen())
                return;

            loopTriggered = true;
            loopRestartDelegate?.Cancel();
            loopRestartDelegate = Scheduler.AddDelayed(() =>
            {
                if (!this.IsCurrentScreen() || GameplayClockContainer.IsPaused.Value || GameplayState.HasFailed || !Config.LoopSection)
                {
                    loopTriggered = false;
                    return;
                }

                Config.LoopCount++;
                Restart(quickRestart: true);
            }, loop_breath_delay_ms);
        }

        public override bool OnExiting(ScreenExitEvent e)
        {
            loopRestartDelegate?.Cancel();
            removeTempoAdjustment();
            return base.OnExiting(e);
        }

        protected override void Dispose(bool isDisposing)
        {
            loopRestartDelegate?.Cancel();
            removeTempoAdjustment();
            base.Dispose(isDisposing);
        }

        private void removeTempoAdjustment()
        {
            if (practiceTempoAdjustment != null && GameplayClockContainer != null)
            {
                GameplayClockContainer.AdjustmentsFromMods.RemoveAdjustment(AdjustableProperty.Tempo, practiceTempoAdjustment);
                practiceTempoAdjustment = null;
            }
        }
    }
}
