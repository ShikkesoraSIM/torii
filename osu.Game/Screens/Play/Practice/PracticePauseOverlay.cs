// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Localisation;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Mods;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Screens.Play.Practice
{
    /// <summary>
    /// Pause overlay tailored for Torii Practice Mode.
    /// Keeps standard Resume/Retry/Quit button stack and keyboard shortcuts untouched,
    /// embedding a Start/End View interactive mini playfield + strain timeline scrubber in <see cref="GameplayMenuOverlay.FooterContent"/>.
    /// </summary>
    public partial class PracticePauseOverlay : PauseOverlay
    {
        public override LocalisableString Header => "PRACTICE PAUSED";

        private readonly PracticePlayer practicePlayer;
        private readonly PracticeSectionConfig config;
        private readonly PracticeSliceSummary sliceSummary;

        private PracticePausePanel? panel;

        public PracticePauseOverlay(PracticePlayer practicePlayer, PracticeSectionConfig config, PracticeSliceSummary sliceSummary)
        {
            this.practicePlayer = practicePlayer;
            this.config = config;
            this.sliceSummary = sliceSummary;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            FooterContent.Padding = new MarginPadding { Bottom = 20f };
            FooterContent.Child = panel = new PracticePausePanel(practicePlayer, config, sliceSummary, () =>
            {
                Hide();
                config.LoopCount = 0;
                practicePlayer.Restart(quickRestart: true);
            })
            {
                Anchor = Anchor.BottomCentre,
                Origin = Anchor.BottomCentre,
            };
        }

        protected override void PopIn()
        {
            base.PopIn();
            panel?.RefreshFromPlayer();
            if (panel != null)
            {
                panel.MoveToY(16f).MoveToY(0f, 400, Easing.OutBack);
                panel.ScaleTo(0.94f).ScaleTo(1f, 440, Easing.OutElasticHalf);
            }
        }

        protected override void PopOut()
        {
            panel?.StopPreview();
            base.PopOut();
        }
    }

    /// <summary>
    /// Uncluttered Practice fine-tuning card rendered in the pause overlay footer.
    /// Pairs Start/End View mini playfield preview (with live animation & click-to-snap) + clickable Start/End cards
    /// + full-width strain timeline scrubber with Apple-style grab handles.
    /// </summary>
    internal partial class PracticePausePanel : CompositeDrawable
    {
        private readonly PracticePlayer player;
        private readonly PracticeSectionConfig config;
        private readonly PracticeSliceSummary initialSummary;
        private readonly Action onApplyAndRestart;

        private readonly double initialStart;
        private readonly double initialEnd;
        private readonly bool initialIsolate;
        private readonly double initialAutoLeadInMs;

        [Resolved]
        private IBindable<WorkingBeatmap> beatmap { get; set; } = null!;

        [Resolved]
        private IBindable<RulesetInfo> ruleset { get; set; } = null!;

        [Resolved]
        private IBindable<IReadOnlyList<Mod>> mods { get; set; } = null!;

        [Resolved(CanBeNull = true)]
        private OsuConfigManager? osuConfig { get; set; }

        private double configuredAutoWarmupMs = PracticeSectionConfig.DEFAULT_AUTO_WARMUP_MS;
        private PracticePreviewViewMode activeView = PracticePreviewViewMode.Start;

        private PracticePlayfieldPreview playfieldPreview = null!;
        private PracticeMiniButton playPreviewButton = null!;
        private PracticeMiniButton prevNoteButton = null!;
        private PracticeMiniButton nextNoteButton = null!;
        private PracticeTimelineScrubber scrubber = null!;
        private OsuSpriteText summaryText = null!;
        private PracticeEdgeCard startCard = null!;
        private PracticeEdgeCard endCard = null!;
        private PracticeMiniButton fullEndButton = null!;
        private PracticePillToggle isolateToggle = null!;
        private PracticePillToggle loopToggle = null!;
        private PracticePillToggle autoWarmupToggle = null!;
        private PracticeMiniButton saveReplayButton = null!;
        private PracticeMiniButton applyRestartButton = null!;

        public PracticePausePanel(PracticePlayer player, PracticeSectionConfig config, PracticeSliceSummary initialSummary, Action onApplyAndRestart)
        {
            this.player = player;
            this.config = config;
            this.initialSummary = initialSummary;
            this.onApplyAndRestart = onApplyAndRestart;

            initialStart = config.StartTime;
            initialEnd = config.EndTime;
            initialIsolate = config.IsolateSection;
            initialAutoLeadInMs = config.AutoLeadInMs;

            Width = 680f;
            AutoSizeAxes = Axes.Y;
            Masking = true;
            CornerRadius = 12f;
            BorderThickness = 1f;
            BorderColour = PracticePalette.AccentStart.Opacity(0.38f);
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            if (osuConfig != null)
            {
                double sec = osuConfig.Get<double>(OsuSetting.ToriiPracticeAutoWarmupSeconds);
                if (double.IsFinite(sec) && sec > 0)
                    configuredAutoWarmupMs = sec * 1000.0;
            }

            string autoLabel = $"Auto {PracticeSectionConfig.FormatWarmupSeconds(config.AutoLeadInMs > 0 ? config.AutoLeadInMs : configuredAutoWarmupMs)}";

            InternalChildren = new Drawable[]
            {
                new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = PracticePalette.Surface,
                },
                new FillFlowContainer
                {
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                    Direction = FillDirection.Vertical,
                    Spacing = new Vector2(0, 10f),
                    Padding = new MarginPadding { Horizontal = 16f, Vertical = 13f },
                    Children = new Drawable[]
                    {
                        new GridContainer
                        {
                            RelativeSizeAxes = Axes.X,
                            AutoSizeAxes = Axes.Y,
                            RowDimensions = new[] { new Dimension(GridSizeMode.AutoSize) },
                            ColumnDimensions = new[]
                            {
                                new Dimension(GridSizeMode.Absolute, 208f),
                                new Dimension(GridSizeMode.Absolute, 14f),
                                new Dimension(),
                            },
                            Content = new[]
                            {
                                new Drawable[]
                                {
                                    // Left: Start/End View mini playfield + Preview / Prev / Next
                                    new FillFlowContainer
                                    {
                                        RelativeSizeAxes = Axes.X,
                                        AutoSizeAxes = Axes.Y,
                                        Direction = FillDirection.Vertical,
                                        Spacing = new Vector2(0, 6f),
                                        Children = new Drawable[]
                                        {
                                            playfieldPreview = new PracticePlayfieldPreview(allowAudioPreview: false)
                                            {
                                                Size = new Vector2(208f, 156f),
                                                OnObjectSelected = snapActiveEdgeToObject,
                                                OnScrollStep = stepActiveEdgeObject,
                                                OnPreviewPlaybackStateChanged = updatePreviewPlayButton,
                                            },
                                            new Container
                                            {
                                                RelativeSizeAxes = Axes.X,
                                                Height = 24f,
                                                Children = new Drawable[]
                                                {
                                                    playPreviewButton = new PracticeMiniButton("Preview", PracticePalette.AccentStart, height: 24f, fontSize: 10.5f, horizontalPadding: 9f)
                                                    {
                                                        Anchor = Anchor.CentreLeft,
                                                        Origin = Anchor.CentreLeft,
                                                        TooltipText = "Animate a visual preview of this edge",
                                                        Action = () => playfieldPreview.TogglePreviewPlayback(),
                                                    },
                                                    new FillFlowContainer
                                                    {
                                                        Anchor = Anchor.CentreRight,
                                                        Origin = Anchor.CentreRight,
                                                        AutoSizeAxes = Axes.Both,
                                                        Direction = FillDirection.Horizontal,
                                                        Spacing = new Vector2(4f, 0),
                                                        Children = new Drawable[]
                                                        {
                                                            prevNoteButton = new PracticeMiniButton("< Prev", PracticePalette.AccentStart, height: 24f, fontSize: 10.5f, horizontalPadding: 7f)
                                                            {
                                                                TooltipText = "Step active edge back 1 note",
                                                                Action = () => stepActiveEdgeObject(-1),
                                                            },
                                                            nextNoteButton = new PracticeMiniButton("Next >", PracticePalette.AccentStart, height: 24f, fontSize: 10.5f, horizontalPadding: 7f)
                                                            {
                                                                TooltipText = "Step active edge forward 1 note",
                                                                Action = () => stepActiveEdgeObject(1),
                                                            },
                                                        },
                                                    },
                                                },
                                            },
                                        },
                                    },
                                    Empty(),
                                    // Right: Clean controls stack (zero clutter)
                                    new FillFlowContainer
                                    {
                                        RelativeSizeAxes = Axes.X,
                                        AutoSizeAxes = Axes.Y,
                                        Direction = FillDirection.Vertical,
                                        Spacing = new Vector2(0, 10f),
                                        Children = new Drawable[]
                                        {
                                            // Header + live section summary
                                            new Container
                                            {
                                                RelativeSizeAxes = Axes.X,
                                                Height = 20f,
                                                Children = new Drawable[]
                                                {
                                                    new FillFlowContainer
                                                    {
                                                        Anchor = Anchor.CentreLeft,
                                                        Origin = Anchor.CentreLeft,
                                                        AutoSizeAxes = Axes.Both,
                                                        Direction = FillDirection.Horizontal,
                                                        Spacing = new Vector2(6f, 0),
                                                        Children = new Drawable[]
                                                        {
                                                            new Circle
                                                            {
                                                                Anchor = Anchor.CentreLeft,
                                                                Origin = Anchor.CentreLeft,
                                                                Size = new Vector2(6.5f),
                                                                Colour = PracticePalette.AccentStart,
                                                            },
                                                            new OsuSpriteText
                                                            {
                                                                Anchor = Anchor.CentreLeft,
                                                                Origin = Anchor.CentreLeft,
                                                                Text = "PRACTICE SECTION",
                                                                Font = OsuFont.Default.With(size: 12f, weight: FontWeight.Bold),
                                                                Colour = PracticePalette.TextPrimary,
                                                            },
                                                        },
                                                    },
                                                    summaryText = new OsuSpriteText
                                                    {
                                                        Anchor = Anchor.CentreRight,
                                                        Origin = Anchor.CentreRight,
                                                        Font = OsuFont.Default.With(size: 11.5f, weight: FontWeight.SemiBold),
                                                        Colour = PracticePalette.TextMuted,
                                                    },
                                                },
                                            },
                                            // Side-by-side clickable Start (Blue) / End (Orange) cards with quick Now/Full buttons
                                            new GridContainer
                                            {
                                                RelativeSizeAxes = Axes.X,
                                                Height = 46f,
                                                RowDimensions = new[] { new Dimension() },
                                                ColumnDimensions = new[]
                                                {
                                                    new Dimension(),
                                                    new Dimension(GridSizeMode.Absolute, 8f),
                                                    new Dimension(),
                                                },
                                                Content = new[]
                                                {
                                                    new Drawable[]
                                                    {
                                                        new Container
                                                        {
                                                            RelativeSizeAxes = Axes.Both,
                                                            Children = new Drawable[]
                                                            {
                                                                startCard = new PracticeEdgeCard("START VIEW", PracticePalette.AccentStart, true)
                                                                {
                                                                    TooltipText = "Switch preview to Start View (scroll wheel steps by 1 note)",
                                                                    Action = () => setActiveView(PracticePreviewViewMode.Start),
                                                                    OnScrollStep = delta => stepEdge(PracticePreviewViewMode.Start, delta),
                                                                },
                                                                new PracticeMiniButton("Now", PracticePalette.AccentStart, height: 17f, fontSize: 9.5f, horizontalPadding: 5f)
                                                                {
                                                                    Anchor = Anchor.TopRight,
                                                                    Origin = Anchor.TopRight,
                                                                    Margin = new MarginPadding { Top = 5f, Right = 5f },
                                                                    TooltipText = "Set Start to current paused timestamp",
                                                                    Action = () => snapToCurrentTime(isStart: true),
                                                                },
                                                            },
                                                        },
                                                        Empty(),
                                                        new Container
                                                        {
                                                            RelativeSizeAxes = Axes.Both,
                                                            Children = new Drawable[]
                                                            {
                                                                endCard = new PracticeEdgeCard("END VIEW", PracticePalette.AccentEnd, false)
                                                                {
                                                                    TooltipText = "Switch preview to End View (scroll wheel steps by 1 note)",
                                                                    Action = () => setActiveView(PracticePreviewViewMode.End),
                                                                    OnScrollStep = delta => stepEdge(PracticePreviewViewMode.End, delta),
                                                                },
                                                                new FillFlowContainer
                                                                {
                                                                    Anchor = Anchor.TopRight,
                                                                    Origin = Anchor.TopRight,
                                                                    AutoSizeAxes = Axes.Both,
                                                                    Direction = FillDirection.Horizontal,
                                                                    Spacing = new Vector2(3f, 0),
                                                                    Margin = new MarginPadding { Top = 5f, Right = 5f },
                                                                    Children = new Drawable[]
                                                                    {
                                                                        new PracticeMiniButton("Now", PracticePalette.AccentEnd, height: 17f, fontSize: 9.5f, horizontalPadding: 5f)
                                                                        {
                                                                            TooltipText = "Set End to current paused timestamp",
                                                                            Action = () => snapToCurrentTime(isStart: false),
                                                                        },
                                                                        fullEndButton = new PracticeMiniButton("Full", PracticePalette.AccentEnd, height: 17f, fontSize: 9.5f, horizontalPadding: 5f)
                                                                        {
                                                                            TooltipText = "Extend End to the end of the beatmap",
                                                                            Action = () =>
                                                                            {
                                                                                config.EndTime = config.BeatmapEndTime;
                                                                                config.IsolateSection = false;
                                                                                config.ClampToBounds();
                                                                                refreshUi();
                                                                            },
                                                                        },
                                                                    },
                                                                },
                                                            },
                                                        },
                                                    },
                                                },
                                            },
                                            // Single clean toggle row: Isolate, Loop, Auto
                                            new FillFlowContainer
                                            {
                                                RelativeSizeAxes = Axes.X,
                                                AutoSizeAxes = Axes.Y,
                                                Direction = FillDirection.Horizontal,
                                                Spacing = new Vector2(7f, 0),
                                                Children = new Drawable[]
                                                {
                                                    isolateToggle = new PracticePillToggle("Isolate", PracticePalette.AccentStart, config.IsolateSection)
                                                    {
                                                        TooltipText = "Only play notes between Start and End (no notes before or after)",
                                                        Toggled = v =>
                                                        {
                                                            config.IsolateSection = v;
                                                            refreshUi();
                                                        },
                                                    },
                                                    loopToggle = new PracticePillToggle("Loop", PracticePalette.AccentLoop, config.LoopSection)
                                                    {
                                                        TooltipText = "Automatically loop this section when completed",
                                                        Toggled = v =>
                                                        {
                                                            config.LoopSection = v;
                                                            player.RefreshHudBadge();
                                                            refreshUi();
                                                        },
                                                    },
                                                    autoWarmupToggle = new PracticePillToggle(autoLabel, PracticePalette.AccentLoop, config.AutoLeadInMs > 0)
                                                    {
                                                        TooltipText = "Auto-play the leading warmup (dimmed) with a 3-2-1 countdown. Configurable in Settings -> Torii -> Practice.",
                                                        Toggled = v =>
                                                        {
                                                            config.AutoLeadInMs = v ? configuredAutoWarmupMs : 0;
                                                            config.LegacyAutoLeadInCount = 0;
                                                            player.RefreshHudBadge();
                                                            refreshUi();
                                                        },
                                                    },
                                                },
                                            },
                                            // Bottom action row: Save Replay (Rank P) + Apply & Restart
                                            new Container
                                            {
                                                RelativeSizeAxes = Axes.X,
                                                Height = 32f,
                                                Margin = new MarginPadding { Top = 8f },
                                                Children = new Drawable[]
                                                {
                                                    saveReplayButton = new PracticeMiniButton("Save Replay (P)", PracticePalette.AccentPractice, height: 30f, fontSize: 11.5f, horizontalPadding: 11f)
                                                    {
                                                        Anchor = Anchor.CentreLeft,
                                                        Origin = Anchor.CentreLeft,
                                                        TooltipText = "Save this practice attempt replay locally with Rank P",
                                                        Action = triggerSaveReplay,
                                                    },
                                                    applyRestartButton = new PracticeMiniButton("Apply & Restart", PracticePalette.AccentStart, height: 30f, fontSize: 12f, horizontalPadding: 14f)
                                                    {
                                                        Anchor = Anchor.CentreRight,
                                                        Origin = Anchor.CentreRight,
                                                        TooltipText = "Apply changes and restart from the configured Start time",
                                                        Action = () =>
                                                        {
                                                            playfieldPreview.StopPreviewPlayback(restoreMusic: false);
                                                            onApplyAndRestart();
                                                        },
                                                    },
                                                },
                                            },
                                        },
                                    },
                                },
                            },
                        },
                        // Full-width interactive strain timeline scrubber
                        scrubber = new PracticeTimelineScrubber
                        {
                            RelativeSizeAxes = Axes.X,
                            Height = 46f,
                            RangeChanged = onScrubberRangeChanged,
                            ActiveEdgeChanged = setActiveView,
                        },
                    },
                },
            };

            scrubber.SetRange(config.BeatmapStartTime, config.BeatmapEndTime, config.StartTime, config.EndTime, player.CurrentGameplayTime);
            scrubber.LoadStrainGraph(beatmap.Value, ruleset.Value, mods.Value);
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            playfieldPreview.SetViewMode(activeView);
            refreshUi();
        }

        public void StopPreview() => playfieldPreview?.StopPreviewPlayback(restoreMusic: false);

        private void setActiveView(PracticePreviewViewMode mode)
        {
            activeView = mode;
            playfieldPreview.SetViewMode(mode);
            refreshUi();
        }

        private void updatePreviewPlayButton(bool playing)
        {
            if (!IsLoaded)
                return;

            playPreviewButton.Label = playing ? "Stop" : "Preview";
            playPreviewButton.Highlighted = playing;
        }

        private void triggerSaveReplay()
        {
            saveReplayButton.Label = "Saving...";
            player.SavePracticeReplayNowAsync().ContinueWith(t =>
            {
                Schedule(() =>
                {
                    if (IsDisposed)
                        return;

                    if (t.IsCompletedSuccessfully && t.GetResultSafely())
                    {
                        saveReplayButton.Label = "Replay Saved (P)";
                        saveReplayButton.Highlighted = true;
                    }
                    else
                    {
                        saveReplayButton.Label = "Save Replay (P)";
                    }
                });
            });
        }

        private void snapActiveEdgeToObject(double objectTime)
        {
            if (activeView == PracticePreviewViewMode.Start)
            {
                config.StartTime = objectTime;
                if (config.EndTime < config.StartTime + PracticeSectionConfig.MIN_SECTION_MS)
                    config.EndTime = Math.Min(config.BeatmapEndTime, config.StartTime + 5000.0);
            }
            else
            {
                config.EndTime = objectTime;
                config.IsolateSection = true;
                if (config.StartTime > config.EndTime - PracticeSectionConfig.MIN_SECTION_MS)
                    config.StartTime = Math.Max(config.BeatmapStartTime, config.EndTime - 5000.0);
            }

            config.ClampToBounds();
            refreshUi();
        }

        private void stepActiveEdgeObject(int delta) => stepEdge(activeView, delta);

        private void stepEdge(PracticePreviewViewMode edge, int delta)
        {
            if (activeView != edge)
            {
                activeView = edge;
                playfieldPreview.SetViewMode(edge);
            }

            double next = edge == PracticePreviewViewMode.Start
                ? PracticeSectionFilter.StepHitObjectTime(beatmap.Value?.Beatmap, config.StartTime, delta)
                : PracticeSectionFilter.StepEndHitObjectTime(beatmap.Value?.Beatmap, config.EndTime, delta);

            snapActiveEdgeToObject(next);
        }

        private void onScrubberRangeChanged(double newStart, double newEnd)
        {
            config.StartTime = newStart;
            config.EndTime = newEnd;
            config.ClampToBounds();
            refreshUi();
        }

        private void snapToCurrentTime(bool isStart)
        {
            double now = Math.Clamp(player.CurrentGameplayTime, config.BeatmapStartTime, config.BeatmapEndTime);
            double minGap = Math.Min(PracticeSectionConfig.MIN_SECTION_MS, Math.Max(0, config.BeatmapEndTime - config.BeatmapStartTime));

            if (isStart)
            {
                activeView = PracticePreviewViewMode.Start;
                playfieldPreview.SetViewMode(activeView);
                config.StartTime = now;
                if (config.EndTime < config.StartTime + minGap)
                    config.EndTime = Math.Min(config.BeatmapEndTime, config.StartTime + Math.Max(minGap, 5000.0));
            }
            else
            {
                activeView = PracticePreviewViewMode.End;
                playfieldPreview.SetViewMode(activeView);
                config.EndTime = now;
                config.IsolateSection = true;
                if (config.StartTime > config.EndTime - minGap)
                    config.StartTime = Math.Max(config.BeatmapStartTime, config.EndTime - Math.Max(minGap, 5000.0));
            }

            config.ClampToBounds();
            refreshUi();
        }

        public void RefreshFromPlayer()
        {
            if (!IsLoaded)
            {
                Schedule(refreshUi);
                return;
            }

            refreshUi();
        }

        private void refreshUi()
        {
            if (!IsLoaded || IsDisposed)
                return;

            bool isStartView = activeView == PracticePreviewViewMode.Start;
            Color4 viewAccent = isStartView ? PracticePalette.AccentStart : PracticePalette.AccentEnd;
            BorderColour = viewAccent.Opacity(0.45f);
            playPreviewButton.Accent = viewAccent;
            prevNoteButton.Accent = viewAccent;
            nextNoteButton.Accent = viewAccent;

            scrubber.SetRange(config.BeatmapStartTime, config.BeatmapEndTime, config.StartTime, config.EndTime, player.CurrentGameplayTime);
            playfieldPreview.UpdatePreview(beatmap.Value?.Beatmap, config.StartTime, config.EndTime, config.IsolateSection, config.AutoLeadInMs);

            startCard.Active = isStartView;
            endCard.Active = !isStartView;
            startCard.TimeText = PracticeSectionConfig.FormatTime(config.StartTime, showTenths: true);
            endCard.TimeText = PracticeSectionConfig.FormatTime(config.EndTime, showTenths: true);
            fullEndButton.Alpha = config.IsEndAtBeatmapEnd && !config.IsolateSection ? 0f : 1f;

            isolateToggle.Active = config.IsolateSection;
            loopToggle.Active = config.LoopSection;
            autoWarmupToggle.Active = config.AutoLeadInMs > 0;
            autoWarmupToggle.Label = $"Auto {PracticeSectionConfig.FormatWarmupSeconds(config.AutoLeadInMs > 0 ? config.AutoLeadInMs : configuredAutoWarmupMs)}";

            int objCount = PracticeSectionFilter.CountObjectsInRange(beatmap.Value?.Beatmap, config.StartTime, config.EndTime, config.IsolateSection);
            double spanSec = Math.Max(0, (config.EndTime - config.StartTime) / 1000.0);
            string modeTag = config.IsolateSection ? "Isolated" : "From Start";

            if (objCount == 0)
            {
                summaryText.Text = $"0 obj (will snap) · {spanSec:0.0}s";
                summaryText.Colour = PracticePalette.AccentWarn;
            }
            else
            {
                summaryText.Text = $"{objCount} obj · {spanSec:0.0}s · {modeTag}";
                summaryText.Colour = PracticePalette.TextMuted;
            }

            bool needsRestart = Math.Abs(config.StartTime - initialStart) > 1.0
                || Math.Abs(config.EndTime - initialEnd) > 1.0
                || config.IsolateSection != initialIsolate
                || Math.Abs(config.AutoLeadInMs - initialAutoLeadInMs) > 1.0;

            applyRestartButton.Highlighted = needsRestart;
            applyRestartButton.Label = needsRestart ? "Apply & Restart" : "Restart Section";
        }
    }
}
