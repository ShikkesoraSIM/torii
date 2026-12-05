// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Allocation;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Input.Events;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Screens.Play.Practice;
using osuTK;
using osuTK.Graphics;
using osuTK.Input;

namespace osu.Game.Screens.Select
{
    /// <summary>
    /// Clean, left-aligned floating practice popover anchored to Song Select's DifficultyStrainGraph.
    /// Pairs a framed 4:3 clickable mini playfield preview on the left with uncluttered range/mode controls on the right.
    /// </summary>
    public partial class PracticeRangePopover : OsuPopover
    {
        private readonly PracticeSectionConfig config;
        private readonly IBeatmap? beatmap;
        private readonly Action<PracticeSectionConfig> onStartPractice;
        private readonly Action onRangeAdjusted;
        private readonly Action onClearSelection;

        [Resolved(CanBeNull = true)]
        private OsuConfigManager? osuConfig { get; set; }

        private double configuredAutoWarmupMs = PracticeSectionConfig.DEFAULT_AUTO_WARMUP_MS;

        private PracticePlayfieldPreview playfieldPreview = null!;
        private OsuSpriteText summaryText = null!;
        private OsuSpriteText startText = null!;
        private OsuSpriteText endText = null!;
        private OsuSpriteText speedText = null!;
        private PracticePillToggle isolateToggle = null!;
        private PracticePillToggle loopToggle = null!;
        private PracticePillToggle autoWarmupToggle = null!;
        private PracticePillToggle noFailToggle = null!;
        private PracticeMiniButton startButton = null!;

        public PracticeRangePopover(
            PracticeSectionConfig config,
            IBeatmap? beatmap,
            Action<PracticeSectionConfig> onStartPractice,
            Action onRangeAdjusted,
            Action onClearSelection)
            : base(withPadding: false)
        {
            this.config = config;
            this.beatmap = beatmap;
            this.onStartPractice = onStartPractice;
            this.onRangeAdjusted = onRangeAdjusted;
            this.onClearSelection = onClearSelection;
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

            Background.Colour = PracticePalette.Surface;
            Body.CornerRadius = 11f;
            Body.BorderThickness = 1f;
            Body.BorderColour = PracticePalette.AccentStart.Opacity(0.45f);

            Child = new FillFlowContainer
            {
                AutoSizeAxes = Axes.Both,
                Direction = FillDirection.Horizontal,
                Spacing = new Vector2(14f, 0),
                Padding = new MarginPadding { Horizontal = 14f, Vertical = 12f },
                Children = new Drawable[]
                {
                    // Left column: framed 4:3 clickable mini playfield + note-step buttons
                    new FillFlowContainer
                    {
                        Width = 172f,
                        AutoSizeAxes = Axes.Y,
                        Direction = FillDirection.Vertical,
                        Spacing = new Vector2(0, 6f),
                        Children = new Drawable[]
                        {
                            playfieldPreview = new PracticePlayfieldPreview
                            {
                                Size = new Vector2(172f, 129f),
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
                                        TooltipText = "Snap start to previous hit object",
                                        Action = () => stepStartObject(-1),
                                    },
                                    new PracticeMiniButton("Next note >", PracticePalette.AccentStart, height: 22f, fontSize: 10.5f, horizontalPadding: 7f)
                                    {
                                        TooltipText = "Snap start to next hit object",
                                        Action = () => stepStartObject(1),
                                    },
                                },
                            },
                        },
                    },
                    // Right column: clean left-aligned vertical stack
                    new FillFlowContainer
                    {
                        Width = 258f,
                        AutoSizeAxes = Axes.Y,
                        Direction = FillDirection.Vertical,
                        Spacing = new Vector2(0, 9f),
                        Children = new Drawable[]
                        {
                            // Header + summary + subtle clear button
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
                                                Text = "Practice",
                                                Font = OsuFont.Default.With(size: 13f, weight: FontWeight.Bold),
                                                Colour = PracticePalette.TextPrimary,
                                            },
                                            summaryText = new OsuSpriteText
                                            {
                                                Anchor = Anchor.CentreLeft,
                                                Origin = Anchor.CentreLeft,
                                                Font = OsuFont.Default.With(size: 11f, weight: FontWeight.Medium),
                                                Colour = PracticePalette.TextMuted,
                                                Margin = new MarginPadding { Left = 2f },
                                            },
                                        },
                                    },
                                    new PracticeMiniButton("Clear", Color4.White.Opacity(0.45f), height: 20f, fontSize: 10.5f, horizontalPadding: 6f)
                                    {
                                        Anchor = Anchor.CentreRight,
                                        Origin = Anchor.CentreRight,
                                        TooltipText = "Clear section selection",
                                        Action = () =>
                                        {
                                            onClearSelection();
                                            Hide();
                                        },
                                    },
                                },
                            },
                            // Left-aligned tight Start / End rows (zero awkward gap)
                            new FillFlowContainer
                            {
                                RelativeSizeAxes = Axes.X,
                                AutoSizeAxes = Axes.Y,
                                Direction = FillDirection.Vertical,
                                Spacing = new Vector2(0, 5f),
                                Children = new Drawable[]
                                {
                                    buildLeftAlignedTimeRow(isStart: true),
                                    buildLeftAlignedTimeRow(isStart: false),
                                },
                            },
                            // Clean left-aligned toggle pills
                            new FillFlowContainer
                            {
                                RelativeSizeAxes = Axes.X,
                                AutoSizeAxes = Axes.Y,
                                Direction = FillDirection.Full,
                                Spacing = new Vector2(5f, 5f),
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
                                        TooltipText = "Automatically loop this section",
                                        Toggled = v =>
                                        {
                                            config.LoopSection = v;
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
                                            refreshUi();
                                        },
                                    },
                                    noFailToggle = new PracticePillToggle("No Fail", PracticePalette.AccentEnd, config.NoFail)
                                    {
                                        TooltipText = "Prevent failing while practicing",
                                        Toggled = v =>
                                        {
                                            config.NoFail = v;
                                            refreshUi();
                                        },
                                    },
                                },
                            },
                            // Speed + Start CTA row
                            new Container
                            {
                                RelativeSizeAxes = Axes.X,
                                Height = 28f,
                                Margin = new MarginPadding { Top = 2f },
                                Children = new Drawable[]
                                {
                                    buildSpeedStepper(),
                                    startButton = new PracticeMiniButton("Start Practice", PracticePalette.AccentStart, height: 28f, fontSize: 12f, horizontalPadding: 14f)
                                    {
                                        Anchor = Anchor.CentreRight,
                                        Origin = Anchor.CentreRight,
                                        Highlighted = true,
                                        Action = launchPractice,
                                    },
                                },
                            },
                        },
                    },
                },
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            refreshUi();
        }

        private void launchPractice()
        {
            config.LoopCount = 0;
            Hide();
            // Pass the shared config instance so fine-tuning made in the Pause Menu persists back onto Song Select's graph.
            onStartPractice(config);
        }

        protected override bool OnKeyDown(KeyDownEvent e)
        {
            if (!e.Repeat && (e.Key == Key.Enter || e.Key == Key.KeypadEnter))
            {
                launchPractice();
                return true;
            }

            return base.OnKeyDown(e);
        }

        private Drawable buildLeftAlignedTimeRow(bool isStart)
        {
            Color4 accent = isStart ? PracticePalette.AccentStart : PracticePalette.AccentEnd;

            var valueText = new OsuSpriteText
            {
                Anchor = Anchor.CentreLeft,
                Origin = Anchor.CentreLeft,
                Font = OsuFont.Default.With(size: 12.5f, weight: FontWeight.Bold, fixedWidth: true),
                Colour = accent,
            };

            if (isStart)
                startText = valueText;
            else
                endText = valueText;

            var row = new FillFlowContainer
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
                        Width = 34f,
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
                        Width = 58f,
                        AutoSizeAxes = Axes.Y,
                        Child = valueText,
                    },
                    new PracticeMiniButton("-1s", accent, height: 22f, fontSize: 10.5f, horizontalPadding: 5f)
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        Action = () => nudge(isStart, -1000.0),
                    },
                    new PracticeMiniButton("-.1", accent, height: 22f, fontSize: 10.5f, horizontalPadding: 4f)
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        Action = () => nudge(isStart, -100.0),
                    },
                    new PracticeMiniButton("+.1", accent, height: 22f, fontSize: 10.5f, horizontalPadding: 4f)
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        Action = () => nudge(isStart, 100.0),
                    },
                    new PracticeMiniButton("+1s", accent, height: 22f, fontSize: 10.5f, horizontalPadding: 5f)
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        Action = () => nudge(isStart, 1000.0),
                    },
                },
            };

            if (!isStart)
            {
                row.Add(new PracticeMiniButton("Full", accent, height: 22f, fontSize: 10.5f, horizontalPadding: 5f)
                {
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    TooltipText = "Play until the end of the map",
                    Action = () =>
                    {
                        config.EndTime = config.BeatmapEndTime;
                        config.IsolateSection = false;
                        config.ClampToBounds();
                        onRangeAdjusted();
                        refreshUi();
                    },
                });
            }

            return row;
        }

        private Drawable buildSpeedStepper()
        {
            speedText = new OsuSpriteText
            {
                Anchor = Anchor.Centre,
                Origin = Anchor.Centre,
                Font = OsuFont.Default.With(size: 11.5f, weight: FontWeight.SemiBold, fixedWidth: true),
                Colour = PracticePalette.TextPrimary,
                Margin = new MarginPadding { Horizontal = 4f },
            };

            return new FillFlowContainer
            {
                Anchor = Anchor.CentreLeft,
                Origin = Anchor.CentreLeft,
                AutoSizeAxes = Axes.X,
                Height = 26f,
                Direction = FillDirection.Horizontal,
                Spacing = new Vector2(3f, 0),
                Children = new Drawable[]
                {
                    new PracticeMiniButton("-", PracticePalette.AccentStart, height: 26f, horizontalPadding: 7f)
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        TooltipText = "Slower (-0.05x)",
                        Action = () => adjustSpeed(-PracticeSectionConfig.RATE_STEP),
                    },
                    new OsuClickableContainer
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        AutoSizeAxes = Axes.X,
                        Height = 26f,
                        Child = speedText,
                        Action = () =>
                        {
                            config.PlaybackRate = 1.0;
                            refreshUi();
                        },
                    },
                    new PracticeMiniButton("+", PracticePalette.AccentStart, height: 26f, horizontalPadding: 7f)
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        TooltipText = "Faster (+0.05x)",
                        Action = () => adjustSpeed(PracticeSectionConfig.RATE_STEP),
                    },
                },
            };
        }

        private void snapStartToObject(double objectTime)
        {
            config.StartTime = objectTime;
            if (config.EndTime < config.StartTime + PracticeSectionConfig.MIN_SECTION_MS)
                config.EndTime = Math.Min(config.BeatmapEndTime, config.StartTime + 5000.0);
            config.ClampToBounds();
            onRangeAdjusted();
            refreshUi();
        }

        private void stepStartObject(int delta)
        {
            double next = PracticeSectionFilter.StepHitObjectTime(beatmap, config.StartTime, delta);
            snapStartToObject(next);
        }

        private void nudge(bool isStart, double deltaMs)
        {
            if (isStart)
                config.StartTime += deltaMs;
            else
                config.EndTime += deltaMs;

            config.ClampToBounds();
            onRangeAdjusted();
            refreshUi();
        }

        private void adjustSpeed(double delta)
        {
            config.PlaybackRate += delta;
            config.ClampToBounds();
            refreshUi();
        }

        private void refreshUi()
        {
            if (!IsLoaded)
                return;

            startText.Text = PracticeSectionConfig.FormatTime(config.StartTime, showTenths: true);
            endText.Text = PracticeSectionConfig.FormatTime(config.EndTime, showTenths: true);
            speedText.Text = $"{config.PlaybackRate:0.00}x";

            isolateToggle.Active = config.IsolateSection;
            loopToggle.Active = config.LoopSection;
            autoWarmupToggle.Active = config.AutoLeadInMs > 0;
            autoWarmupToggle.Label = $"Auto {PracticeSectionConfig.FormatWarmupSeconds(config.AutoLeadInMs > 0 ? config.AutoLeadInMs : configuredAutoWarmupMs)}";
            noFailToggle.Active = config.NoFail;

            playfieldPreview.UpdatePreview(beatmap, config.StartTime, config.EndTime, config.IsolateSection, config.AutoLeadInMs);

            int count = PracticeSectionFilter.CountObjectsInRange(beatmap, config.StartTime, config.EndTime, config.IsolateSection);
            double spanSec = Math.Max(0, (config.EndTime - config.StartTime) / 1000.0);

            if (count == 0)
            {
                summaryText.Text = $"0 obj · {spanSec:0.0}s";
                summaryText.Colour = PracticePalette.AccentWarn;
            }
            else
            {
                summaryText.Text = $"{count} obj · {spanSec:0.0}s";
                summaryText.Colour = PracticePalette.TextMuted;
            }

            startButton.Label = config.LoopSection ? "Start Loop" : "Start Practice";
        }
    }
}
