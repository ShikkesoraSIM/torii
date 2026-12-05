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
using osu.Game.Graphics.Containers;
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
    /// embedding a framed mini playfield preview + interactive strain scrubber + precision fine-tuning in <see cref="GameplayMenuOverlay.FooterContent"/>.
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
        }
    }

    /// <summary>
    /// Precision practice fine-tuning card rendered in the pause overlay footer.
    /// Always reflects the currently active [StartTime..EndTime] selection on the timeline scrubber
    /// and pairs it with a framed 4:3 clickable mini playfield preview right above the scrubber.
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
        private readonly bool initialNoFail;
        private readonly double initialAutoLeadInMs;
        private readonly double initialRate;

        [Resolved]
        private IBindable<WorkingBeatmap> beatmap { get; set; } = null!;

        [Resolved]
        private IBindable<RulesetInfo> ruleset { get; set; } = null!;

        [Resolved]
        private IBindable<IReadOnlyList<Mod>> mods { get; set; } = null!;

        [Resolved(CanBeNull = true)]
        private OsuConfigManager? osuConfig { get; set; }

        private double configuredAutoWarmupMs = PracticeSectionConfig.DEFAULT_AUTO_WARMUP_MS;

        private PracticePlayfieldPreview playfieldPreview = null!;
        private PracticeTimelineScrubber scrubber = null!;
        private OsuSpriteText summaryText = null!;
        private OsuSpriteText startTimeText = null!;
        private OsuSpriteText endTimeText = null!;
        private OsuSpriteText speedValueText = null!;
        private PracticePillToggle isolateToggle = null!;
        private PracticePillToggle loopToggle = null!;
        private PracticePillToggle autoWarmupToggle = null!;
        private PracticePillToggle noFailToggle = null!;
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
            initialNoFail = config.NoFail;
            initialAutoLeadInMs = config.AutoLeadInMs;
            initialRate = config.PlaybackRate;

            Width = 720f;
            AutoSizeAxes = Axes.Y;
            Masking = true;
            CornerRadius = 12f;
            BorderThickness = 1f;
            BorderColour = PracticePalette.AccentStart.Opacity(0.35f);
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
                        // Top 2-column section: framed 4:3 mini playfield preview (left) + left-aligned fine-tune controls (right)
                        new GridContainer
                        {
                            RelativeSizeAxes = Axes.X,
                            AutoSizeAxes = Axes.Y,
                            RowDimensions = new[] { new Dimension(GridSizeMode.AutoSize) },
                            ColumnDimensions = new[]
                            {
                                new Dimension(GridSizeMode.Absolute, 176f),
                                new Dimension(GridSizeMode.Absolute, 14f),
                                new Dimension(),
                            },
                            Content = new[]
                            {
                                new Drawable[]
                                {
                                    // Left: framed 4:3 playfield preview + note steppers
                                    new FillFlowContainer
                                    {
                                        RelativeSizeAxes = Axes.X,
                                        AutoSizeAxes = Axes.Y,
                                        Direction = FillDirection.Vertical,
                                        Spacing = new Vector2(0, 5f),
                                        Children = new Drawable[]
                                        {
                                            playfieldPreview = new PracticePlayfieldPreview
                                            {
                                                Size = new Vector2(176f, 132f),
                                                OnObjectSelected = snapStartToObject,
                                            },
                                            new FillFlowContainer
                                            {
                                                RelativeSizeAxes = Axes.X,
                                                AutoSizeAxes = Axes.Y,
                                                Direction = FillDirection.Horizontal,
                                                Spacing = new Vector2(5f, 0),
                                                Children = new Drawable[]
                                                {
                                                    new PracticeMiniButton("< Prev note", PracticePalette.AccentStart, height: 22f, fontSize: 10.5f, horizontalPadding: 7f)
                                                    {
                                                        TooltipText = "Snap Start to previous hit object",
                                                        Action = () => stepStartObject(-1),
                                                    },
                                                    new PracticeMiniButton("Next note >", PracticePalette.AccentStart, height: 22f, fontSize: 10.5f, horizontalPadding: 7f)
                                                    {
                                                        TooltipText = "Snap Start to next hit object",
                                                        Action = () => stepStartObject(1),
                                                    },
                                                },
                                            },
                                        },
                                    },
                                    Empty(),
                                    // Right: clean left-aligned controls stack
                                    new FillFlowContainer
                                    {
                                        RelativeSizeAxes = Axes.X,
                                        AutoSizeAxes = Axes.Y,
                                        Direction = FillDirection.Vertical,
                                        Spacing = new Vector2(0, 8f),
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
                                            buildTimeControlRow(isStart: true),
                                            buildTimeControlRow(isStart: false),
                                            // Toggles + Speed
                                            new FillFlowContainer
                                            {
                                                RelativeSizeAxes = Axes.X,
                                                AutoSizeAxes = Axes.Y,
                                                Direction = FillDirection.Horizontal,
                                                Spacing = new Vector2(6f, 6f),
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
                                                        TooltipText = "Auto-play the leading warmup (dimmed) with a 3-2-1 countdown. Duration configurable in Settings -> Torii -> Practice.",
                                                        Toggled = v =>
                                                        {
                                                            config.AutoLeadInMs = v ? configuredAutoWarmupMs : 0;
                                                            config.LegacyAutoLeadInCount = 0;
                                                            player.RefreshHudBadge();
                                                            refreshUi();
                                                        },
                                                    },
                                                    noFailToggle = new PracticePillToggle("No Fail", PracticePalette.AccentEnd, config.NoFail)
                                                    {
                                                        TooltipText = "Prevent failing while practicing",
                                                        Toggled = v =>
                                                        {
                                                            config.NoFail = v;
                                                            player.RefreshHudBadge();
                                                            refreshUi();
                                                        },
                                                    },
                                                    buildSpeedStepper(),
                                                },
                                            },
                                            // Action row: Save Replay (Rank P) + Apply & Restart
                                            new Container
                                            {
                                                RelativeSizeAxes = Axes.X,
                                                Height = 28f,
                                                Margin = new MarginPadding { Top = 2f },
                                                Children = new Drawable[]
                                                {
                                                    saveReplayButton = new PracticeMiniButton("Save Replay (P)", PracticePalette.AccentPractice, height: 28f, fontSize: 11.5f, horizontalPadding: 10f)
                                                    {
                                                        Anchor = Anchor.CentreLeft,
                                                        Origin = Anchor.CentreLeft,
                                                        TooltipText = "Save this practice attempt replay locally with Rank P",
                                                        Action = triggerSaveReplay,
                                                    },
                                                    applyRestartButton = new PracticeMiniButton("Apply & Restart", PracticePalette.AccentStart, height: 28f, fontSize: 12f, horizontalPadding: 13f)
                                                    {
                                                        Anchor = Anchor.CentreRight,
                                                        Origin = Anchor.CentreRight,
                                                        TooltipText = "Apply changes and restart from the configured Start time",
                                                        Action = () => onApplyAndRestart(),
                                                    },
                                                },
                                            },
                                        },
                                    },
                                },
                            },
                        },
                        // Bottom full-width interactive strain timeline scrubber (aligned cleanly beneath the preview + controls)
                        scrubber = new PracticeTimelineScrubber
                        {
                            RelativeSizeAxes = Axes.X,
                            Height = 46f,
                            RangeChanged = onScrubberRangeChanged,
                        },
                    },
                },
            };

            // Seed scrubber range immediately during load so LoadComplete renders the exact active selection on frame 1.
            scrubber.SetRange(config.BeatmapStartTime, config.BeatmapEndTime, config.StartTime, config.EndTime, player.CurrentGameplayTime);
            scrubber.LoadStrainGraph(beatmap.Value, ruleset.Value, mods.Value);
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            refreshUi();
        }

        private Drawable buildTimeControlRow(bool isStart)
        {
            Color4 accent = isStart ? PracticePalette.AccentStart : PracticePalette.AccentEnd;
            var timeText = new OsuSpriteText
            {
                Anchor = Anchor.CentreLeft,
                Origin = Anchor.CentreLeft,
                Font = OsuFont.Default.With(size: 12.5f, weight: FontWeight.Bold, fixedWidth: true),
                Colour = accent,
            };

            if (isStart)
                startTimeText = timeText;
            else
                endTimeText = timeText;

            var flow = new FillFlowContainer
            {
                RelativeSizeAxes = Axes.X,
                Height = 24f,
                Direction = FillDirection.Horizontal,
                Spacing = new Vector2(4f, 0),
                Children = new Drawable[]
                {
                    new Container
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        Width = 38f,
                        AutoSizeAxes = Axes.Y,
                        Child = new OsuSpriteText
                        {
                            Text = isStart ? "Start" : "End",
                            Font = OsuFont.Default.With(size: 11.5f, weight: FontWeight.SemiBold),
                            Colour = PracticePalette.TextMuted,
                        },
                    },
                    new Container
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        Width = 60f,
                        AutoSizeAxes = Axes.Y,
                        Child = timeText,
                    },
                    new PracticeMiniButton("-1s", accent, horizontalPadding: 6f)
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        Action = () => nudge(isStart, -1000.0),
                    },
                    new PracticeMiniButton("-.1", accent, horizontalPadding: 5f)
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        Action = () => nudge(isStart, -100.0),
                    },
                    new PracticeMiniButton("+.1", accent, horizontalPadding: 5f)
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        Action = () => nudge(isStart, 100.0),
                    },
                    new PracticeMiniButton("+1s", accent, horizontalPadding: 6f)
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        Action = () => nudge(isStart, 1000.0),
                    },
                    new PracticeMiniButton("Now", accent, horizontalPadding: 7f)
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        TooltipText = isStart ? "Set Start to current paused timestamp" : "Set End to current paused timestamp",
                        Action = () => snapToCurrentTime(isStart),
                    },
                },
            };

            if (!isStart)
            {
                flow.Add(new PracticeMiniButton("Full", accent, horizontalPadding: 7f)
                {
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    TooltipText = "Extend End to the end of the beatmap",
                    Action = () =>
                    {
                        config.EndTime = config.BeatmapEndTime;
                        config.ClampToBounds();
                        refreshUi();
                    },
                });
            }

            return flow;
        }

        private Drawable buildSpeedStepper()
        {
            speedValueText = new OsuSpriteText
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                Font = OsuFont.Default.With(size: 12f, weight: FontWeight.SemiBold, fixedWidth: true),
                Colour = PracticePalette.TextPrimary,
                Margin = new MarginPadding { Horizontal = 4f },
            };

            var resetBtn = new OsuClickableContainer
            {
                Anchor = Anchor.CentreLeft,
                Origin = Anchor.CentreLeft,
                AutoSizeAxes = Axes.X,
                Height = 26f,
                Child = speedValueText,
                Action = () =>
                {
                    config.PlaybackRate = 1.0;
                    refreshUi();
                },
            };

            return new FillFlowContainer
            {
                AutoSizeAxes = Axes.X,
                Height = 26f,
                Direction = FillDirection.Horizontal,
                Spacing = new Vector2(3f, 0),
                Margin = new MarginPadding { Left = 2f },
                Children = new Drawable[]
                {
                    new PracticeMiniButton("-", PracticePalette.AccentStart, height: 26f, horizontalPadding: 7f)
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        TooltipText = "Decrease practice speed by 0.05x",
                        Action = () => adjustSpeed(-PracticeSectionConfig.RATE_STEP),
                    },
                    resetBtn,
                    new PracticeMiniButton("+", PracticePalette.AccentStart, height: 26f, horizontalPadding: 7f)
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        TooltipText = "Increase practice speed by 0.05x",
                        Action = () => adjustSpeed(PracticeSectionConfig.RATE_STEP),
                    },
                },
            };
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

        private void snapStartToObject(double objectTime)
        {
            config.StartTime = objectTime;
            if (config.EndTime < config.StartTime + PracticeSectionConfig.MIN_SECTION_MS)
                config.EndTime = Math.Min(config.BeatmapEndTime, config.StartTime + 5000.0);
            config.ClampToBounds();
            refreshUi();
        }

        private void stepStartObject(int delta)
        {
            double next = PracticeSectionFilter.StepHitObjectTime(beatmap.Value?.Beatmap, config.StartTime, delta);
            snapStartToObject(next);
        }

        private void onScrubberRangeChanged(double newStart, double newEnd)
        {
            config.StartTime = newStart;
            config.EndTime = newEnd;
            config.ClampToBounds();
            refreshUi();
        }

        private void nudge(bool isStart, double deltaMs)
        {
            if (isStart)
                config.StartTime += deltaMs;
            else
                config.EndTime += deltaMs;

            config.ClampToBounds();
            refreshUi();
        }

        private void snapToCurrentTime(bool isStart)
        {
            double now = Math.Clamp(player.CurrentGameplayTime, config.BeatmapStartTime, config.BeatmapEndTime);
            double minGap = Math.Min(PracticeSectionConfig.MIN_SECTION_MS, Math.Max(0, config.BeatmapEndTime - config.BeatmapStartTime));

            if (isStart)
            {
                config.StartTime = now;
                if (config.EndTime < config.StartTime + minGap)
                    config.EndTime = Math.Min(config.BeatmapEndTime, config.StartTime + Math.Max(minGap, 5000.0));
            }
            else
            {
                config.EndTime = now;
                if (config.StartTime > config.EndTime - minGap)
                    config.StartTime = Math.Max(config.BeatmapStartTime, config.EndTime - Math.Max(minGap, 5000.0));
            }

            config.ClampToBounds();
            refreshUi();
        }

        private void adjustSpeed(double delta)
        {
            config.PlaybackRate += delta;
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

            scrubber.SetRange(config.BeatmapStartTime, config.BeatmapEndTime, config.StartTime, config.EndTime, player.CurrentGameplayTime);
            playfieldPreview.UpdatePreview(beatmap.Value?.Beatmap, config.StartTime, config.EndTime, config.IsolateSection, config.AutoLeadInMs);

            startTimeText.Text = PracticeSectionConfig.FormatTime(config.StartTime, showTenths: true);
            endTimeText.Text = PracticeSectionConfig.FormatTime(config.EndTime, showTenths: true);
            speedValueText.Text = $"{config.PlaybackRate:0.00}x";

            isolateToggle.Active = config.IsolateSection;
            loopToggle.Active = config.LoopSection;
            autoWarmupToggle.Active = config.AutoLeadInMs > 0;
            autoWarmupToggle.Label = $"Auto {PracticeSectionConfig.FormatWarmupSeconds(config.AutoLeadInMs > 0 ? config.AutoLeadInMs : configuredAutoWarmupMs)}";
            noFailToggle.Active = config.NoFail;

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
                || config.NoFail != initialNoFail
                || Math.Abs(config.AutoLeadInMs - initialAutoLeadInMs) > 1.0
                || Math.Abs(config.PlaybackRate - initialRate) > 0.001;

            applyRestartButton.Highlighted = needsRestart;
            applyRestartButton.Label = needsRestart ? "Apply & Restart" : "Restart Section";
        }
    }
}
