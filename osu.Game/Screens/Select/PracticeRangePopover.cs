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
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Screens.Play.Practice;
using osuTK;
using osuTK.Graphics;
using osuTK.Input;

namespace osu.Game.Screens.Select
{
    /// <summary>
    /// Clean, uncluttered floating Practice popover anchored to Song Select's DifficultyStrainGraph.
    /// Pairs an interactive Start/End View mini playfield (with live animated + audio playback) on the left
    /// with clickable Start/End cards and a single clean toggle row on the right.
    /// </summary>
    public partial class PracticeRangePopover : OsuPopover
    {
        private readonly PracticeSectionConfig config;
        private readonly IBeatmap? beatmap;
        private readonly Action<PracticeSectionConfig> onStartPractice;
        private readonly Action onRangeAdjusted;
        private readonly Action onClearSelection;
        private readonly PracticePreviewViewMode initialViewMode;
        private readonly Action<bool>? onVisibilityChanged;

        [Resolved(CanBeNull = true)]
        private OsuConfigManager? osuConfig { get; set; }

        private double configuredAutoWarmupMs = PracticeSectionConfig.DEFAULT_AUTO_WARMUP_MS;
        private PracticePreviewViewMode activeView;
        private bool launchingPractice;
        private FillFlowContainer rightColumn = null!;

        private PracticePlayfieldPreview playfieldPreview = null!;
        private PracticeMiniButton playPreviewButton = null!;
        private PracticeMiniButton prevNoteButton = null!;
        private PracticeMiniButton nextNoteButton = null!;

        private OsuSpriteText summaryText = null!;
        private PracticeEdgeCard startCard = null!;
        private PracticeEdgeCard endCard = null!;
        private PracticeMiniButton fullEndButton = null!;
        private PracticePillToggle isolateToggle = null!;
        private PracticePillToggle loopToggle = null!;
        private PracticePillToggle autoWarmupToggle = null!;
        private PracticeMiniButton startButton = null!;

        public PracticeRangePopover(
            PracticeSectionConfig config,
            IBeatmap? beatmap,
            Action<PracticeSectionConfig> onStartPractice,
            Action onRangeAdjusted,
            Action onClearSelection,
            PracticePreviewViewMode initialViewMode = PracticePreviewViewMode.Start,
            Action<bool>? onVisibilityChanged = null)
            : base(withPadding: false)
        {
            this.config = config;
            this.beatmap = beatmap;
            this.onStartPractice = onStartPractice;
            this.onRangeAdjusted = onRangeAdjusted;
            this.onClearSelection = onClearSelection;
            this.initialViewMode = initialViewMode;
            this.onVisibilityChanged = onVisibilityChanged;
            activeView = initialViewMode;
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
            Body.CornerRadius = 12f;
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
                    // Left column: framed 4:3 Start/End View mini playfield + Play Preview & note steppers
                    new FillFlowContainer
                    {
                        Width = 208f,
                        AutoSizeAxes = Axes.Y,
                        Direction = FillDirection.Vertical,
                        Spacing = new Vector2(0, 6f),
                        Children = new Drawable[]
                        {
                            playfieldPreview = new PracticePlayfieldPreview(allowAudioPreview: true)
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
                                        TooltipText = "Play a live audio & visual preview of this edge",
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
                                                TooltipText = "Step active edge back 1 note (or scroll wheel)",
                                                Action = () => stepActiveEdgeObject(-1),
                                            },
                                            nextNoteButton = new PracticeMiniButton("Next >", PracticePalette.AccentStart, height: 24f, fontSize: 10.5f, horizontalPadding: 7f)
                                            {
                                                TooltipText = "Step active edge forward 1 note (or scroll wheel)",
                                                Action = () => stepActiveEdgeObject(1),
                                            },
                                        },
                                    },
                                },
                            },
                        },
                    },
                    // Right column: uncluttered Apple-clean stack
                    rightColumn = new FillFlowContainer
                    {
                        Width = 248f,
                        AutoSizeAxes = Axes.Y,
                        Direction = FillDirection.Vertical,
                        Spacing = new Vector2(0, 10f),
                        Children = new Drawable[]
                        {
                            // Row 1: Header + summary + Clear
                            new Container
                            {
                                RelativeSizeAxes = Axes.X,
                                Height = 22f,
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
                                                Font = OsuFont.Default.With(size: 13.5f, weight: FontWeight.Bold),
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
                                            playfieldPreview.StopPreviewPlayback(restoreMusic: true);
                                            onClearSelection();
                                            Hide();
                                        },
                                    },
                                },
                            },
                            // Row 2: Side-by-side interactive Start View (Blue) / End View (Orange) cards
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
                                        startCard = new PracticeEdgeCard("START VIEW", PracticePalette.AccentStart, initialViewMode == PracticePreviewViewMode.Start)
                                        {
                                            TooltipText = "Inspect & snap Start note in preview (scroll wheel steps by 1 note)",
                                            Action = () => setActiveView(PracticePreviewViewMode.Start),
                                            OnScrollStep = delta => stepEdge(PracticePreviewViewMode.Start, delta),
                                        },
                                        Empty(),
                                        new Container
                                        {
                                            RelativeSizeAxes = Axes.Both,
                                            Children = new Drawable[]
                                            {
                                                endCard = new PracticeEdgeCard("END VIEW", PracticePalette.AccentEnd, initialViewMode == PracticePreviewViewMode.End)
                                                {
                                                    TooltipText = "Inspect & snap End note in preview (scroll wheel steps by 1 note)",
                                                    Action = () => setActiveView(PracticePreviewViewMode.End),
                                                    OnScrollStep = delta => stepEdge(PracticePreviewViewMode.End, delta),
                                                },
                                                fullEndButton = new PracticeMiniButton("Full", PracticePalette.AccentEnd, height: 17f, fontSize: 9.5f, horizontalPadding: 5f)
                                                {
                                                    Anchor = Anchor.TopRight,
                                                    Origin = Anchor.TopRight,
                                                    Margin = new MarginPadding { Top = 5f, Right = 5f },
                                                    TooltipText = "Play until the end of the beatmap",
                                                    Action = () =>
                                                    {
                                                        config.EndTime = config.BeatmapEndTime;
                                                        config.IsolateSection = false;
                                                        config.ClampToBounds();
                                                        onRangeAdjusted();
                                                        refreshUi();
                                                    },
                                                },
                                            },
                                        },
                                    },
                                },
                            },
                            // Row 3: Single clean row of 3 pills (Isolate, Loop, Auto)
                            new FillFlowContainer
                            {
                                RelativeSizeAxes = Axes.X,
                                AutoSizeAxes = Axes.Y,
                                Direction = FillDirection.Horizontal,
                                Spacing = new Vector2(6f, 0),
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
                                        TooltipText = "Auto-play the leading warmup (dimmed) with a 3-2-1 countdown. Configurable in Settings -> Torii -> Practice.",
                                        Toggled = v =>
                                        {
                                            config.AutoLeadInMs = v ? configuredAutoWarmupMs : 0;
                                            config.LegacyAutoLeadInCount = 0;
                                            refreshUi();
                                        },
                                    },
                                },
                            },
                            // Row 4: Full-width primary Start Practice CTA
                            startButton = new PracticeMiniButton("Start Practice", PracticePalette.AccentStart, height: 32f, fontSize: 12.5f, horizontalPadding: 14f)
                            {
                                AutoSizeAxes = Axes.None,
                                RelativeSizeAxes = Axes.X,
                                Margin = new MarginPadding { Top = 6f },
                                Highlighted = true,
                                TooltipText = "Start Practice (Enter)",
                                Action = launchPractice,
                            },
                        },
                    },
                },
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            playfieldPreview.SetViewMode(activeView);
            refreshUi();
        }

        protected override void PopIn()
        {
            base.PopIn();
            onVisibilityChanged?.Invoke(true);

            // Playful elastic bob + gentle tilt wobble matching Torii's lively motion language.
            Body.MoveToY(9f).MoveToY(0f, 440, Easing.OutElasticHalf);
            Body.RotateTo(-1.1f).RotateTo(0f, 420, Easing.OutElasticHalf);

            int idx = 0;
            foreach (var row in rightColumn)
            {
                double delay = idx * 32.0;
                row.FinishTransforms();
                row.MoveToX(8f).FadeTo(0.25f)
                   .Delay(delay)
                   .MoveToX(0f, 340, Easing.OutBack)
                   .FadeTo(1f, 220, Easing.OutQuint);
                idx++;
            }
        }

        protected override void PopOut()
        {
            playfieldPreview?.StopPreviewPlayback(restoreMusic: !launchingPractice);
            onVisibilityChanged?.Invoke(false);
            base.PopOut();
        }

        protected override void Dispose(bool isDisposing)
        {
            onVisibilityChanged?.Invoke(false);
            base.Dispose(isDisposing);
        }

        private void launchPractice()
        {
            launchingPractice = true;
            playfieldPreview.StopPreviewPlayback(restoreMusic: false);
            config.LoopCount = 0;
            Hide();
            // Pass the shared config instance so fine-tuning made in Pause Menu persists back onto Song Select's graph.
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
            onRangeAdjusted();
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
                ? PracticeSectionFilter.StepHitObjectTime(beatmap, config.StartTime, delta)
                : PracticeSectionFilter.StepEndHitObjectTime(beatmap, config.EndTime, delta);

            snapActiveEdgeToObject(next);
        }

        private void refreshUi()
        {
            if (!IsLoaded)
                return;

            bool isStartView = activeView == PracticePreviewViewMode.Start;
            Color4 viewAccent = isStartView ? PracticePalette.AccentStart : PracticePalette.AccentEnd;

            Body.BorderColour = viewAccent.Opacity(0.48f);
            playPreviewButton.Accent = viewAccent;
            prevNoteButton.Accent = viewAccent;
            nextNoteButton.Accent = viewAccent;
            startCard.Active = isStartView;
            endCard.Active = !isStartView;
            startCard.TimeText = PracticeSectionConfig.FormatTime(config.StartTime, showTenths: true);
            endCard.TimeText = PracticeSectionConfig.FormatTime(config.EndTime, showTenths: true);

            fullEndButton.Alpha = config.IsEndAtBeatmapEnd && !config.IsolateSection ? 0f : 1f;

            isolateToggle.Active = config.IsolateSection;
            loopToggle.Active = config.LoopSection;
            autoWarmupToggle.Active = config.AutoLeadInMs > 0;
            autoWarmupToggle.Label = $"Auto {PracticeSectionConfig.FormatWarmupSeconds(config.AutoLeadInMs > 0 ? config.AutoLeadInMs : configuredAutoWarmupMs)}";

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
