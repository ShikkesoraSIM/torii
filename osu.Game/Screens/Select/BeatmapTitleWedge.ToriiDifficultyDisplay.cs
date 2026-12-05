// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Lines;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Input.Events;
using osu.Framework.Layout;
using osu.Framework.Localisation;
using osu.Framework.Threading;
using osu.Framework.Utils;
using osu.Game.Beatmaps;
using osu.Game.Configuration;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Cursor;
using osu.Game.Graphics.Sprites;
using osu.Game.Overlays;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Difficulty;
using osu.Game.Rulesets.Mods;
using osu.Game.Screens.Play.HUD;
using osu.Game.Screens.Play.Practice;
using osuTK;
using osuTK.Graphics;
using osuTK.Input;

namespace osu.Game.Screens.Select
{
    public partial class BeatmapTitleWedge
    {
        /// <summary>
        /// Compact pill toggle sitting inline on the title wedge's metadata row (opposite Favourite/Length/BPM).
        /// Single-click expands or collapses <see cref="ToriiDifficultyDisplay"/> and automatically persists state.
        /// </summary>
        private partial class StatsToggleButton : OsuClickableContainer, IHasTooltip
        {
            private Box background = null!;
            private Box hoverLayer = null!;
            private OsuSpriteText label = null!;
            private SpriteIcon chevron = null!;
            private bool expanded;

            [Resolved]
            private OverlayColourProvider colourProvider { get; set; } = null!;

            public override LocalisableString TooltipText => expanded ? @"Hide map stats" : @"Show map stats";

            public StatsToggleButton()
            {
                AutoSizeAxes = Axes.X;
                Height = 26f;
            }

            [BackgroundDependencyLoader]
            private void load()
            {
                Masking = true;
                CornerRadius = 5f;
                Shear = OsuGame.SHEAR;

                AddRange(new Drawable[]
                {
                    background = new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = Color4.Black.Opacity(0.2f),
                    },
                    new FillFlowContainer
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        AutoSizeAxes = Axes.Both,
                        Direction = FillDirection.Horizontal,
                        Spacing = new Vector2(5f, 0f),
                        Padding = new MarginPadding { Horizontal = 9f },
                        Shear = -OsuGame.SHEAR,
                        Children = new Drawable[]
                        {
                            label = new OsuSpriteText
                            {
                                Anchor = Anchor.CentreLeft,
                                Origin = Anchor.CentreLeft,
                                Text = @"Stats",
                                Font = OsuFont.Style.Caption1.With(weight: FontWeight.SemiBold),
                            },
                            new Container
                            {
                                Anchor = Anchor.CentreLeft,
                                Origin = Anchor.CentreLeft,
                                Size = new Vector2(10f),
                                Child = chevron = new SpriteIcon
                                {
                                    Anchor = Anchor.Centre,
                                    Origin = Anchor.Centre,
                                    Icon = FontAwesome.Solid.ChevronDown,
                                    Size = new Vector2(8f),
                                },
                            },
                        },
                    },
                    hoverLayer = new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Alpha = 0,
                        Colour = Colour4.White.Opacity(0.1f),
                        Blending = BlendingParameters.Additive,
                    },
                });
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();
                colourProvider.ColoursChanged += updateColours;
                updateColours(0);
            }

            public void SetExpanded(bool isExpanded, bool instant)
            {
                expanded = isExpanded;
                double dur = instant ? 0 : 220;
                chevron.RotateTo(expanded ? 180f : 0f, dur, Easing.OutQuint);
                updateColours(dur);
            }

            protected override bool OnHover(HoverEvent e)
            {
                hoverLayer.FadeIn(120, Easing.OutQuint);
                return base.OnHover(e);
            }

            protected override void OnHoverLost(HoverLostEvent e)
            {
                base.OnHoverLost(e);
                hoverLayer.FadeOut(180, Easing.OutQuint);
            }

            private void updateColours() => updateColours(150);

            private void updateColours(double duration)
            {
                if (!IsLoaded)
                    return;

                Color4 bg = expanded ? colourProvider.Highlight1.Opacity(0.22f) : Color4.Black.Opacity(0.2f);
                Color4 fg = expanded ? colourProvider.Content1 : colourProvider.Content2;

                background.FadeColour(bg, duration, Easing.OutQuint);
                label.FadeColour(fg, duration, Easing.OutQuint);
                chevron.FadeColour(expanded ? colourProvider.Highlight1 : fg, duration, Easing.OutQuint);
            }

            protected override void Dispose(bool isDisposing)
            {
                if (colourProvider != null)
                    colourProvider.ColoursChanged -= updateColours;
                base.Dispose(isDisposing);
            }
        }

        /// <summary>
        /// Seamless single-row collapsible stats drawer attached beneath the title wedge.
        /// Displays compact 2x2 attributes (CS / AR / ACC / HP), a smooth tosu-style difficulty strain graph
        /// over time, and an optional embedded <see cref="PerformanceProjectionDisplay"/> controlled by
        /// <see cref="OsuSetting.SongSelectShowPerformanceProjection"/>.
        /// </summary>
        public partial class ToriiDifficultyDisplay : CompositeDrawable
        {
            private const float drawer_height = 70f;
            private const double drawer_transition_duration = 240;

            [Resolved]
            private IBindable<WorkingBeatmap> beatmap { get; set; } = null!;

            [Resolved]
            private IBindable<RulesetInfo> ruleset { get; set; } = null!;

            [Resolved]
            private IBindable<IReadOnlyList<Mod>> mods { get; set; } = null!;

            [Resolved]
            private BeatmapDifficultyCache difficultyCache { get; set; } = null!;

            [Resolved]
            private OsuColour colours { get; set; } = null!;

            [Resolved]
            private OverlayColourProvider colourProvider { get; set; } = null!;

            private Bindable<bool> showProjectionSetting = null!;
            private IBindable<StarDifficulty>? starDifficultyBindable;

            private ModSettingChangeTracker? settingChangeTracker;
            private CancellationTokenSource? difficultyCancellationSource;

            private Container drawerContainer = null!;
            private GridContainer drawerRowGrid = null!;
            private FillFlowContainer attributesFlow = null!;
            private DifficultyStrainGraph strainGraph = null!;
            private Container projectionContainer = null!;

            private bool expanded;
            private Color4 accentColour = Color4.White;

            internal bool IsExpanded => expanded;

            public ToriiDifficultyDisplay()
            {
                RelativeSizeAxes = Axes.X;
                AutoSizeAxes = Axes.Y;
            }

            [BackgroundDependencyLoader]
            private void load(OsuConfigManager config)
            {
                showProjectionSetting = config.GetBindable<bool>(OsuSetting.SongSelectShowPerformanceProjection);

                Masking = true;
                CornerRadius = 10;
                Shear = OsuGame.SHEAR;

                InternalChild = new ShearAligningWrapper(drawerContainer = new Container
                {
                    Shear = -OsuGame.SHEAR,
                    RelativeSizeAxes = Axes.X,
                    Height = 0,
                    Alpha = 0,
                    Masking = true,
                    Child = new Container
                    {
                        // Fixed inner height anchored to the bottom avoids squishing or re-rasterising
                        // SmoothPath on every frame while drawerContainer slides open/closed.
                        Anchor = Anchor.BottomLeft,
                        Origin = Anchor.BottomLeft,
                        RelativeSizeAxes = Axes.X,
                        Height = drawer_height,
                        Children = new Drawable[]
                        {
                            new Box
                            {
                                RelativeSizeAxes = Axes.Both,
                                Colour = Color4.Black.Opacity(0.14f),
                            },
                            new Box
                            {
                                RelativeSizeAxes = Axes.X,
                                Height = 1f,
                                Colour = Color4.White.Opacity(0.07f),
                            },
                            new Container
                            {
                                RelativeSizeAxes = Axes.Both,
                                Padding = new MarginPadding
                                {
                                    Left = SongSelect.WEDGE_CONTENT_MARGIN,
                                    Right = OsuGame.IsSlanted ? 14f : 9f,
                                    Top = 5f,
                                    Bottom = 5f,
                                },
                                Child = drawerRowGrid = new GridContainer
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    RowDimensions = new[] { new Dimension() },
                                    Content = new[]
                                    {
                                        new Drawable[]
                                        {
                                            attributesFlow = new FillFlowContainer
                                            {
                                                Anchor = Anchor.CentreLeft,
                                                Origin = Anchor.CentreLeft,
                                                RelativeSizeAxes = Axes.X,
                                                AutoSizeAxes = Axes.Y,
                                                Direction = FillDirection.Vertical,
                                                Spacing = new Vector2(0f, 1f),
                                            },
                                            Empty(),
                                            strainGraph = new DifficultyStrainGraph
                                            {
                                                Anchor = Anchor.Centre,
                                                Origin = Anchor.Centre,
                                                RelativeSizeAxes = Axes.Both,
                                            },
                                            Empty(),
                                            projectionContainer = new Container
                                            {
                                                Anchor = Anchor.CentreRight,
                                                Origin = Anchor.CentreRight,
                                                AutoSizeAxes = Axes.Both,
                                                Child = new PerformanceProjectionDisplay
                                                {
                                                    Anchor = Anchor.CentreRight,
                                                    Origin = Anchor.CentreRight,
                                                    ShowVariantBadge = false,
                                                    CompactSongSelectStyle = true,
                                                },
                                            },
                                        },
                                    },
                                },
                            },
                        },
                    },
                });
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();

                showProjectionSetting.BindValueChanged(_ => updateProjectionLayout(), true);

                beatmap.BindValueChanged(_ => Scheduler.AddOnce(updateDisplay));
                ruleset.BindValueChanged(_ => Scheduler.AddOnce(updateDisplay));

                mods.BindValueChanged(m =>
                {
                    settingChangeTracker?.Dispose();

                    updateDifficultyStatistics();
                    scheduleStrainGraphUpdate();

                    if (m.NewValue.Any())
                    {
                        settingChangeTracker = new ModSettingChangeTracker(m.NewValue);
                        settingChangeTracker.SettingChanged += _ =>
                        {
                            updateDifficultyStatistics();
                            scheduleStrainGraphUpdate();
                        };
                    }
                }, true);

                updateDisplay();
            }

            private void updateProjectionLayout()
            {
                bool showProjection = showProjectionSetting.Value;

                projectionContainer.Alpha = showProjection ? 1f : 0f;

                drawerRowGrid.ColumnDimensions = showProjection
                    ? new[]
                    {
                        new Dimension(GridSizeMode.Absolute, 55f),
                        new Dimension(GridSizeMode.Absolute, 12f),
                        new Dimension(),
                        new Dimension(GridSizeMode.Absolute, 14f),
                        new Dimension(GridSizeMode.AutoSize),
                    }
                    : new[]
                    {
                        new Dimension(GridSizeMode.Absolute, 55f),
                        new Dimension(GridSizeMode.Absolute, 12f),
                        new Dimension(),
                        new Dimension(GridSizeMode.Absolute, 0f),
                        new Dimension(GridSizeMode.Absolute, 0f),
                    };
            }

            internal void SetExpanded(bool open, bool instant = false)
            {
                expanded = open;
                double duration = instant ? 0 : drawer_transition_duration;

                if (expanded)
                {
                    drawerContainer.FadeIn(instant ? 0 : 140, Easing.OutQuint);
                    drawerContainer.ResizeHeightTo(drawer_height, duration, Easing.OutQuint);
                    updateDifficultyStatistics();
                    scheduleStrainGraphUpdate(immediate: true);
                }
                else
                {
                    // Fade to alpha 0 so the framework sets IsPresent = false and completely
                    // skips Update/Draw on the graph and children while stats are hidden.
                    strainGraph.CancelPending();
                    drawerContainer.ResizeHeightTo(0f, duration, Easing.OutQuint);
                    drawerContainer.FadeOut(instant ? 0 : duration * 0.85, Easing.OutQuint);
                }
            }

            private void updateDisplay()
            {
                difficultyCancellationSource?.Cancel();
                difficultyCancellationSource = new CancellationTokenSource();

                if (beatmap.IsDefault)
                {
                    accentColour = colourProvider.Highlight1;
                    strainGraph.GraphColour = accentColour;
                }
                else
                {
                    starDifficultyBindable = difficultyCache.GetBindableDifficulty(
                        beatmap.Value.BeatmapInfo,
                        difficultyCancellationSource.Token,
                        SongSelect.DIFFICULTY_CALCULATION_DEBOUNCE);

                    starDifficultyBindable.BindValueChanged(s =>
                    {
                        accentColour = getReadableStarColour(s.NewValue.Stars);
                        strainGraph.GraphColour = accentColour;
                    }, true);
                }

                updateDifficultyStatistics();
                scheduleStrainGraphUpdate();
            }

            private Color4 getReadableStarColour(double stars)
            {
                if (stars <= 0.01 || stars >= 6.5)
                    return colourProvider.Highlight1;

                return colours.ForStarDifficulty(stars);
            }

            private void scheduleStrainGraphUpdate(bool immediate = false)
            {
                if (!expanded)
                    return;

                strainGraph.UpdateBeatmap(beatmap.IsDefault ? null : beatmap.Value, ruleset.Value, mods.Value, immediate);
            }

            private static LocalisableString abbreviateAttributeLabel(LocalisableString label)
            {
                string raw = label.ToString();

                if (raw.Equals(@"Circle Size", StringComparison.OrdinalIgnoreCase))
                    return @"CS";
                if (raw.Equals(@"Approach Rate", StringComparison.OrdinalIgnoreCase))
                    return @"AR";
                if (raw.Equals(@"Accuracy", StringComparison.OrdinalIgnoreCase)
                    || raw.Equals(@"Overall Difficulty", StringComparison.OrdinalIgnoreCase))
                    return @"ACC";
                if (raw.Equals(@"HP Drain", StringComparison.OrdinalIgnoreCase))
                    return @"HP";
                if (raw.Equals(@"Key Count", StringComparison.OrdinalIgnoreCase))
                    return @"KEYS";

                return label;
            }

            private void updateDifficultyStatistics() => Scheduler.AddOnce(() =>
            {
                attributesFlow.Clear();

                if (beatmap.IsDefault || ruleset.Value == null)
                    return;

                Ruleset rulesetInstance = ruleset.Value.CreateInstance();
                var stats = rulesetInstance.GetBeatmapAttributesForDisplay(beatmap.Value.BeatmapInfo, mods.Value).ToList();

                int count = Math.Min(stats.Count, 4);
                for (int i = 0; i < count; i++)
                {
                    if (i > 0)
                    {
                        attributesFlow.Add(new Box
                        {
                            RelativeSizeAxes = Axes.X,
                            Height = 1f,
                            Colour = Color4.White.Opacity(0.06f),
                        });
                    }

                    attributesFlow.Add(new CompactAttributeItem(abbreviateAttributeLabel(stats[i].Label), stats[i]));
                }
            });

            protected override void Dispose(bool isDisposing)
            {
                settingChangeTracker?.Dispose();
                difficultyCancellationSource?.Cancel();
                difficultyCancellationSource?.Dispose();

                base.Dispose(isDisposing);
            }

            /// <summary>
            /// Clean inline attribute pair (e.g. "AR 10.33") with up to 2 decimal places, mod-change colour coding, and full tooltip.
            /// </summary>
            private partial class CompactAttributeItem : CompositeDrawable, IHasTooltip
            {
                private readonly LocalisableString shortLabel;
                private readonly RulesetBeatmapAttribute attribute;

                public LocalisableString TooltipText
                {
                    get
                    {
                        bool changed = Precision.DefinitelyBigger(Math.Abs(attribute.AdjustedValue - attribute.OriginalValue), 0.005f);
                        return changed
                            ? $"{attribute.Label}: {attribute.OriginalValue:0.##} -> {attribute.AdjustedValue:0.##}"
                            : $"{attribute.Label}: {attribute.OriginalValue:0.##}";
                    }
                }

                public CompactAttributeItem(LocalisableString shortLabel, RulesetBeatmapAttribute attribute)
                {
                    this.shortLabel = shortLabel;
                    this.attribute = attribute;
                    RelativeSizeAxes = Axes.X;
                    Height = 12.5f;
                }

                [BackgroundDependencyLoader]
                private void load(OverlayColourProvider colourProvider, OsuColour colours)
                {
                    Color4 valueColour = colourProvider.Content1;

                    if (Precision.DefinitelyBigger(attribute.AdjustedValue, attribute.OriginalValue, 0.005f))
                        valueColour = colours.Red1;
                    else if (Precision.DefinitelyBigger(attribute.OriginalValue, attribute.AdjustedValue, 0.005f))
                        valueColour = colours.Blue0;

                    InternalChildren = new Drawable[]
                    {
                        new OsuSpriteText
                        {
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            Text = shortLabel,
                            Font = OsuFont.Style.Caption2.With(size: 10f, weight: FontWeight.SemiBold),
                            Colour = colourProvider.Content2.Opacity(0.72f),
                        },
                        new OsuSpriteText
                        {
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            X = 24f,
                            Text = $"{attribute.AdjustedValue:0.##}",
                            Font = OsuFont.Style.Caption1.With(size: 11.5f, weight: FontWeight.Bold),
                            Colour = valueColour,
                        },
                    };
                }
            }

            /// <summary>
            /// <summary>
            /// Clean tosu-inspired difficulty strain graph over time with interactive Practice Mode range selection.
            /// Click to start from a point, drag to select a section, or drag either handle to fine-tune, opening the floating practice popover.
            /// </summary>
            private partial class DifficultyStrainGraph : CompositeDrawable, IHasPopover, IRequiresPrecisionCursor
            {
                private const int bucket_count = 64;
                private const float path_radius = 1.15f;
                private const int max_cache_entries = 64;
                private const float handle_grab_px = 11f;

                private enum DragMode
                {
                    None,
                    StartHandle,
                    EndHandle,
                    SweepNewRange,
                }

                private static readonly ConcurrentDictionary<string, DifficultyCalculator.StrainGraphData> strain_cache = new();

                [Resolved(CanBeNull = true)]
                private MusicController? music { get; set; }

                [Resolved(CanBeNull = true)]
                private ISongSelect? songSelect { get; set; }

                [Resolved(CanBeNull = true)]
                private OsuConfigManager? osuConfig { get; set; }

                private readonly LayoutValue pathLayout = new LayoutValue(Invalidation.DrawSize);
                private readonly Box[] areaBars = new Box[bucket_count];
                private SmoothPath curvePath = null!;
                private Box playheadLine = null!;

                // Interactive practice range overlay elements
                private Box leftCurtain = null!;
                private Box rightCurtain = null!;
                private Container selectionBand = null!;
                private Box selectionBandFill = null!;
                private PracticeRangeHandle startHandle = null!;
                private PracticeRangeHandle endHandle = null!;
                private Container reopenPill = null!;
                private Box hoverLine = null!;
                private Container hoverHintPill = null!;
                private OsuSpriteText hoverHintText = null!;

                private CancellationTokenSource? calcCts;
                private ScheduledDelegate? calcDebounce;
                private string? lastRequestKey;
                private Guid? lastBeatmapId;
                private WorkingBeatmap? currentWorking;

                private float[] values = Array.Empty<float>();
                private double startTime;
                private double endTime;
                private Color4 graphColour = Color4.White;

                private PracticeSectionConfig? practiceConfig;
                private PracticePreviewViewMode lastInteractedViewMode = PracticePreviewViewMode.Start;
                private double lastRenderedPracticeStart = double.NaN;
                private double lastRenderedPracticeEnd = double.NaN;
                private bool hasSelection;
                private bool isPopoverOpen;
                private double lastPopoverClosedTime = double.MinValue;
                private ScheduledDelegate? hoverReopenDelegate;
                private DragMode dragMode = DragMode.None;
                private double sweepAnchorTime;
                private bool didDrag;

                public Color4 GraphColour
                {
                    get => graphColour;
                    set
                    {
                        if (graphColour == value)
                            return;

                        graphColour = value;
                        applyGraphColours();
                    }
                }

                public DifficultyStrainGraph()
                {
                    AddLayout(pathLayout);
                    Masking = true;
                    CornerRadius = 6f;
                }

                [BackgroundDependencyLoader]
                private void load()
                {
                    var barsContainer = new Container
                    {
                        RelativeSizeAxes = Axes.Both,
                        Padding = new MarginPadding { Top = path_radius, Bottom = path_radius, Left = path_radius, Right = path_radius },
                    };

                    float barWidth = 1f / bucket_count;

                    for (int i = 0; i < bucket_count; i++)
                    {
                        var bar = new Box
                        {
                            Anchor = Anchor.BottomLeft,
                            Origin = Anchor.BottomLeft,
                            RelativePositionAxes = Axes.X,
                            RelativeSizeAxes = Axes.Both,
                            X = i * barWidth,
                            Width = barWidth,
                            Height = 0f,
                        };
                        areaBars[i] = bar;
                        barsContainer.Add(bar);
                    }

                    InternalChildren = new Drawable[]
                    {
                        barsContainer,
                        curvePath = new SmoothPath
                        {
                            AutoSizeAxes = Axes.None,
                            RelativeSizeAxes = Axes.Both,
                            PathRadius = path_radius,
                            Alpha = 0f,
                        },
                        // Smooth feathered outer vignette curtains (soft fade toward handles instead of a harsh dark block)
                        leftCurtain = new Box
                        {
                            Anchor = Anchor.TopLeft,
                            Origin = Anchor.TopLeft,
                            RelativeSizeAxes = Axes.Both,
                            Width = 0f,
                            Colour = ColourInfo.GradientHorizontal(Color4.Black.Opacity(0.48f), Color4.Black.Opacity(0.14f)),
                            Alpha = 0f,
                        },
                        rightCurtain = new Box
                        {
                            Anchor = Anchor.TopRight,
                            Origin = Anchor.TopRight,
                            RelativeSizeAxes = Axes.Both,
                            Width = 0f,
                            Colour = ColourInfo.GradientHorizontal(Color4.Black.Opacity(0.14f), Color4.Black.Opacity(0.48f)),
                            Alpha = 0f,
                        },
                        selectionBand = new Container
                        {
                            Anchor = Anchor.TopLeft,
                            Origin = Anchor.TopLeft,
                            RelativePositionAxes = Axes.X,
                            RelativeSizeAxes = Axes.Both,
                            Alpha = 0f,
                            Children = new Drawable[]
                            {
                                selectionBandFill = new Box
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    Colour = ColourInfo.GradientVertical(PracticePalette.AccentStart.Opacity(0.19f), PracticePalette.AccentStart.Opacity(0.05f)),
                                },
                                new Box
                                {
                                    Anchor = Anchor.TopLeft,
                                    Origin = Anchor.TopLeft,
                                    RelativeSizeAxes = Axes.X,
                                    Height = 1.5f,
                                    Colour = ColourInfo.GradientHorizontal(PracticePalette.AccentStart.Opacity(0.85f), PracticePalette.AccentEnd.Opacity(0.85f)),
                                },
                                new Box
                                {
                                    Anchor = Anchor.BottomLeft,
                                    Origin = Anchor.BottomLeft,
                                    RelativeSizeAxes = Axes.X,
                                    Height = 1f,
                                    Colour = ColourInfo.GradientHorizontal(PracticePalette.AccentStart.Opacity(0.35f), PracticePalette.AccentEnd.Opacity(0.35f)),
                                },
                            },
                        },
                        startHandle = new PracticeRangeHandle(PracticePalette.AccentStart)
                        {
                            Alpha = 0f,
                        },
                        endHandle = new PracticeRangeHandle(PracticePalette.AccentEnd)
                        {
                            Alpha = 0f,
                        },
                        reopenPill = new Container
                        {
                            Anchor = Anchor.BottomLeft,
                            Origin = Anchor.BottomCentre,
                            RelativePositionAxes = Axes.X,
                            AutoSizeAxes = Axes.Both,
                            Y = -2f,
                            Masking = true,
                            CornerRadius = 4f,
                            BorderThickness = 1f,
                            BorderColour = PracticePalette.AccentStart.Opacity(0.55f),
                            Alpha = 0f,
                            Children = new Drawable[]
                            {
                                new Box
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    Colour = new Color4(12, 15, 24, 215),
                                },
                                new OsuSpriteText
                                {
                                    Text = "Practice",
                                    Font = OsuFont.Default.With(size: 9.5f, weight: FontWeight.Bold),
                                    Colour = PracticePalette.AccentStart.Lighten(0.18f),
                                    Margin = new MarginPadding { Horizontal = 6f, Vertical = 1f },
                                },
                            },
                        },
                        playheadLine = new Box
                        {
                            Anchor = Anchor.TopLeft,
                            Origin = Anchor.TopCentre,
                            RelativePositionAxes = Axes.X,
                            RelativeSizeAxes = Axes.Y,
                            Width = 1f,
                            Colour = Color4.White.Opacity(0.28f),
                            Alpha = 0f,
                        },
                        hoverLine = new Box
                        {
                            Anchor = Anchor.TopLeft,
                            Origin = Anchor.TopCentre,
                            RelativePositionAxes = Axes.X,
                            RelativeSizeAxes = Axes.Y,
                            Width = 1f,
                            Colour = Color4.White.Opacity(0.45f),
                            Alpha = 0f,
                        },
                        hoverHintPill = new Container
                        {
                            Anchor = Anchor.TopLeft,
                            Origin = Anchor.TopCentre,
                            RelativePositionAxes = Axes.X,
                            AutoSizeAxes = Axes.Both,
                            Y = 2f,
                            Masking = true,
                            CornerRadius = 3f,
                            Alpha = 0f,
                            Children = new Drawable[]
                            {
                                new Box
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    Colour = new Color4(10, 12, 18, 220),
                                },
                                hoverHintText = new OsuSpriteText
                                {
                                    Font = OsuFont.Default.With(size: 10f, weight: FontWeight.SemiBold),
                                    Colour = Color4.White.Opacity(0.90f),
                                    Margin = new MarginPadding { Horizontal = 5f, Vertical = 1f },
                                },
                            },
                        },
                    };
                }

                public Popover? GetPopover()
                {
                    if (!hasSelection || practiceConfig == null || songSelect == null || !songSelect.CanPractice)
                        return null;

                    return new PracticeRangePopover(
                        practiceConfig,
                        currentWorking?.Beatmap,
                        cfg => songSelect.StartPractice(cfg),
                        updateSelectionVisuals,
                        ClearSelection,
                        lastInteractedViewMode,
                        onPopoverVisibilityChanged);
                }

                private void onPopoverVisibilityChanged(bool open)
                {
                    isPopoverOpen = open;

                    if (open)
                    {
                        hoverReopenDelegate?.Cancel();
                        hoverReopenDelegate = null;
                    }
                    else
                    {
                        lastPopoverClosedTime = Time.Current;
                    }
                }

                public void ClearSelection()
                {
                    hoverReopenDelegate?.Cancel();
                    hoverReopenDelegate = null;
                    hasSelection = false;
                    isPopoverOpen = false;
                    practiceConfig = null;
                    dragMode = DragMode.None;
                    updateSelectionVisuals();

                    if (IsLoaded && !IsDisposed)
                        this.HidePopover();
                }

                protected override void LoadComplete()
                {
                    base.LoadComplete();
                    applyGraphColours(instant: true);

                    // Gentle idle floating bob on the Practice reopen pill so it feels alive and inviting.
                    reopenPill.MoveToY(-3.5f, 1050, Easing.InOutSine)
                              .Then()
                              .MoveToY(-1.5f, 1050, Easing.InOutSine)
                              .Loop();
                }

                public void CancelPending()
                {
                    calcDebounce?.Cancel();
                    calcCts?.Cancel();
                    ClearSelection();
                }

                public void UpdateBeatmap(WorkingBeatmap? working, RulesetInfo? rulesetInfo, IReadOnlyList<Mod> currentMods, bool immediate = false)
                {
                    calcDebounce?.Cancel();
                    calcCts?.Cancel();

                    currentWorking = working;
                    Guid? nextBeatmapId = working?.BeatmapInfo.ID;
                    if (nextBeatmapId != lastBeatmapId)
                    {
                        lastBeatmapId = nextBeatmapId;
                        ClearSelection();
                    }

                    if (working == null || rulesetInfo == null)
                    {
                        lastRequestKey = null;
                        applyData(new DifficultyCalculator.StrainGraphData(Array.Empty<float>(), 0, 0));
                        return;
                    }

                    string modSig = string.Join(",", currentMods
                        .Where(affectsDifficulty)
                        .OrderBy(m => m.Acronym, StringComparer.Ordinal)
                        .Select(m => $"{m.Acronym}:{getSettingsSignature(m)}"));

                    string key = $"{working.BeatmapInfo.ID}:{rulesetInfo.OnlineID}:{modSig}";

                    if (key == lastRequestKey && values.Length > 0)
                        return;

                    lastRequestKey = key;

                    if (strain_cache.TryGetValue(key, out var cached))
                    {
                        applyData(cached);
                        return;
                    }

                    var cts = calcCts = new CancellationTokenSource();
                    var modsSnapshot = currentMods.Select(m => m.DeepClone()).ToArray();

                    void startWork()
                    {
                        if (cts.IsCancellationRequested)
                            return;

                        Task.Run(() =>
                        {
                            try
                            {
                                var rulesetInstance = rulesetInfo.CreateInstance();
                                var calculator = rulesetInstance.CreateDifficultyCalculator(working);
                                var data = calculator.CalculateStrainGraph(modsSnapshot, bucket_count, cts.Token);

                                if (cts.IsCancellationRequested)
                                    return;

                                if (strain_cache.Count >= max_cache_entries)
                                    strain_cache.Clear();

                                strain_cache[key] = data;

                                Schedule(() =>
                                {
                                    if (!cts.IsCancellationRequested)
                                        applyData(data);
                                });
                            }
                            catch (OperationCanceledException)
                            {
                            }
                            catch
                            {
                                Schedule(() =>
                                {
                                    if (!cts.IsCancellationRequested)
                                        applyData(new DifficultyCalculator.StrainGraphData(Array.Empty<float>(), 0, 0));
                                });
                            }
                        }, cts.Token);
                    }

                    if (immediate)
                        startWork();
                    else
                        calcDebounce = Scheduler.AddDelayed(startWork, 120);
                }

                private void applyData(DifficultyCalculator.StrainGraphData data)
                {
                    values = data.Values;
                    startTime = data.StartTime;
                    endTime = data.EndTime;

                    for (int i = 0; i < bucket_count; i++)
                    {
                        float target = i < values.Length ? values[i] : 0f;
                        areaBars[i].ResizeHeightTo(target, 260, Easing.OutQuint);
                    }

                    pathLayout.Invalidate();
                }

                private void applyGraphColours(bool instant = false)
                {
                    if (!IsLoaded)
                        return;

                    var barGradient = ColourInfo.GradientVertical(graphColour.Opacity(0.38f), graphColour.Opacity(0.0f));
                    for (int i = 0; i < bucket_count; i++)
                        areaBars[i].Colour = barGradient;

                    curvePath.FadeColour(graphColour.Lighten(0.15f), instant ? 0 : 200, Easing.OutQuint);
                }

                protected override void Update()
                {
                    base.Update();

                    if (!pathLayout.IsValid)
                    {
                        rebuildCurvePath();
                        pathLayout.Validate();
                    }

                    updatePlayhead();

                    // Reflect any Start/End fine-tuning performed inside Practice Pause Menu immediately upon returning.
                    if (hasSelection && practiceConfig != null
                        && (Math.Abs(practiceConfig.StartTime - lastRenderedPracticeStart) > 0.5
                            || Math.Abs(practiceConfig.EndTime - lastRenderedPracticeEnd) > 0.5))
                    {
                        updateSelectionVisuals();
                    }
                }

                private void rebuildCurvePath()
                {
                    curvePath.ClearVertices();

                    if (values.Length < 2 || DrawWidth <= path_radius * 2 || DrawHeight <= path_radius * 2)
                    {
                        curvePath.FadeOut(120, Easing.OutQuint);
                        return;
                    }

                    bool hasNonZero = false;
                    for (int i = 0; i < values.Length; i++)
                    {
                        if (values[i] > 0.001f)
                        {
                            hasNonZero = true;
                            break;
                        }
                    }

                    if (!hasNonZero)
                    {
                        curvePath.FadeOut(120, Easing.OutQuint);
                        return;
                    }

                    float innerWidth = DrawWidth - 2f * path_radius;
                    float innerHeight = DrawHeight - 2f * path_radius;

                    for (int i = 0; i < values.Length; i++)
                    {
                        float x = i / (float)(values.Length - 1) * innerWidth;
                        float y = (1f - values[i]) * innerHeight;
                        curvePath.AddVertex(new Vector2(x, y));
                    }

                    curvePath.FadeIn(220, Easing.OutQuint);
                }

                private static bool affectsDifficulty(Mod mod) =>
                    mod is IApplicableToDifficulty || mod is IApplicableToRate || mod is IApplicableToBeatmap || mod is IApplicableToBeatmapConverter || mod is IApplicableToHitObject;

                private static string getSettingsSignature(Mod mod)
                {
                    if (mod is ModRateAdjust rate)
                        return rate.SpeedChange.Value.ToString("0.###");

                    return string.Empty;
                }

                private void updatePlayhead()
                {
                    if (music == null || values.Length == 0 || endTime <= startTime)
                    {
                        playheadLine.Alpha = 0f;
                        return;
                    }

                    var track = music.CurrentTrack;
                    if (track == null || !track.IsLoaded || track.Length <= 0)
                    {
                        playheadLine.Alpha = 0f;
                        return;
                    }

                    double t = track.CurrentTime;
                    if (t < startTime || t > endTime)
                    {
                        playheadLine.Alpha = 0f;
                        return;
                    }

                    float nextX = (float)Math.Clamp((t - startTime) / (endTime - startTime), 0.0, 1.0);
                    if (Math.Abs(nextX - playheadLine.X) > 0.001f)
                        playheadLine.X = nextX;
                    playheadLine.Alpha = 1f;
                }

                private bool hasValidTimeRange => endTime > startTime && DrawWidth > 4f;

                private float timeToFrac(double t) => (float)Math.Clamp((t - startTime) / Math.Max(1.0, endTime - startTime), 0.0, 1.0);

                private double xToTime(float localX)
                {
                    float frac = DrawWidth > 0 ? Math.Clamp(localX / DrawWidth, 0f, 1f) : 0f;
                    return startTime + frac * Math.Max(1.0, endTime - startTime);
                }

                private void ensurePracticeConfig()
                {
                    if (practiceConfig == null)
                    {
                        bool defaultAuto = osuConfig?.Get<bool>(OsuSetting.ToriiPracticeDefaultAutoWarmup) ?? false;
                        double autoSec = osuConfig?.Get<double>(OsuSetting.ToriiPracticeAutoWarmupSeconds) ?? (PracticeSectionConfig.DEFAULT_AUTO_WARMUP_MS / 1000.0);
                        double leadInSec = osuConfig?.Get<double>(OsuSetting.ToriiPracticeLeadInSeconds) ?? (PracticeSectionConfig.DEFAULT_LEAD_IN_MS / 1000.0);

                        practiceConfig = new PracticeSectionConfig
                        {
                            BeatmapStartTime = startTime,
                            BeatmapEndTime = endTime,
                            StartTime = startTime,
                            EndTime = endTime,
                            IsolateSection = true,
                            LoopSection = false,
                            LeadInMs = leadInSec * 1000.0,
                            AutoLeadInMs = defaultAuto ? autoSec * 1000.0 : 0.0,
                        };
                    }
                    else
                    {
                        practiceConfig.BeatmapStartTime = startTime;
                        practiceConfig.BeatmapEndTime = endTime;
                    }
                }

                private void updateSelectionVisuals()
                {
                    if (!IsLoaded)
                        return;

                    if (!hasSelection || practiceConfig == null || !hasValidTimeRange)
                    {
                        leftCurtain.FadeOut(120);
                        rightCurtain.FadeOut(120);
                        selectionBand.FadeOut(120);
                        startHandle.FadeOut(120);
                        endHandle.FadeOut(120);
                        reopenPill.FadeOut(120);
                        startHandle.SetInteractionState(false, false);
                        endHandle.SetInteractionState(false, false);
                        return;
                    }

                    float sFrac = timeToFrac(practiceConfig.StartTime);
                    float eFrac = timeToFrac(practiceConfig.EndTime);
                    lastRenderedPracticeStart = practiceConfig.StartTime;
                    lastRenderedPracticeEnd = practiceConfig.EndTime;

                    leftCurtain.Width = sFrac;
                    rightCurtain.Width = Math.Max(0f, 1f - eFrac);
                    selectionBand.X = sFrac;
                    selectionBand.Width = Math.Max(0.003f, eFrac - sFrac);
                    startHandle.X = sFrac;
                    endHandle.X = eFrac;
                    reopenPill.X = Math.Clamp((sFrac + eFrac) * 0.5f, 0.14f, 0.86f);

                    leftCurtain.FadeIn(100);
                    rightCurtain.FadeIn(100);
                    selectionBand.FadeIn(100);
                    startHandle.FadeIn(100);
                    endHandle.FadeIn(100);
                    reopenPill.FadeTo(dragMode == DragMode.None ? 0.92f : 0f, 100);
                }

                private enum HoverZone
                {
                    None,
                    StartHandle,
                    EndHandle,
                    InsideSelection,
                }

                private HoverZone getHoverZone(float localX)
                {
                    if (!hasSelection || practiceConfig == null || !hasValidTimeRange)
                        return HoverZone.None;

                    float startPx = timeToFrac(practiceConfig.StartTime) * DrawWidth;
                    float endPx = timeToFrac(practiceConfig.EndTime) * DrawWidth;
                    float distStart = Math.Abs(localX - startPx);
                    float distEnd = Math.Abs(localX - endPx);

                    if (distStart <= handle_grab_px && distStart <= distEnd)
                        return HoverZone.StartHandle;

                    if (distEnd <= handle_grab_px)
                        return HoverZone.EndHandle;

                    if (localX >= startPx && localX <= endPx)
                        return HoverZone.InsideSelection;

                    return HoverZone.None;
                }

                private void updateHandleHoverStates(float? localX)
                {
                    if (!hasSelection || practiceConfig == null)
                    {
                        startHandle.SetInteractionState(false, false);
                        endHandle.SetInteractionState(false, false);
                        return;
                    }

                    if (dragMode == DragMode.StartHandle)
                    {
                        startHandle.SetInteractionState(true, true);
                        endHandle.SetInteractionState(false, false);
                        return;
                    }

                    if (dragMode == DragMode.EndHandle)
                    {
                        startHandle.SetInteractionState(false, false);
                        endHandle.SetInteractionState(true, true);
                        return;
                    }

                    HoverZone zone = localX.HasValue ? getHoverZone(localX.Value) : HoverZone.None;
                    startHandle.SetInteractionState(zone == HoverZone.StartHandle, false);
                    endHandle.SetInteractionState(zone == HoverZone.EndHandle, false);

                    selectionBandFill.FadeColour(
                        zone == HoverZone.InsideSelection
                            ? ColourInfo.GradientVertical(PracticePalette.AccentStart.Opacity(0.28f), PracticePalette.AccentStart.Opacity(0.08f))
                            : ColourInfo.GradientVertical(PracticePalette.AccentStart.Opacity(0.19f), PracticePalette.AccentStart.Opacity(0.05f)),
                        140, Easing.OutQuint);

                    reopenPill.ScaleTo(localX.HasValue ? 1.12f : 1.0f, 300, Easing.OutElasticHalf);
                    reopenPill.BorderColour = localX.HasValue
                        ? Color4.White.Opacity(0.90f)
                        : PracticePalette.AccentStart.Opacity(0.55f);

                    // Hovering ANYWHERE over the strain graph smoothly re-opens the Practice popover when a selection exists.
                    if (localX.HasValue && hasSelection && practiceConfig != null && !isPopoverOpen && dragMode == DragMode.None && songSelect?.CanPractice == true)
                    {
                        if (zone == HoverZone.StartHandle)
                            lastInteractedViewMode = PracticePreviewViewMode.Start;
                        else if (zone == HoverZone.EndHandle)
                            lastInteractedViewMode = PracticePreviewViewMode.End;

                        if (hoverReopenDelegate == null && Time.Current - lastPopoverClosedTime > 650.0)
                        {
                            hoverReopenDelegate = Scheduler.AddDelayed(() =>
                            {
                                hoverReopenDelegate = null;

                                if (!IsLoaded || IsDisposed || !IsHovered || !hasSelection || practiceConfig == null || isPopoverOpen || dragMode != DragMode.None)
                                    return;

                                this.ShowPopover();
                            }, 120);
                        }
                    }
                    else if (!localX.HasValue)
                    {
                        hoverReopenDelegate?.Cancel();
                        hoverReopenDelegate = null;
                    }
                }

                private void updateHoverHint(float localX)
                {
                    if (!hasValidTimeRange)
                        return;

                    float frac = Math.Clamp(localX / DrawWidth, 0f, 1f);
                    double t = xToTime(localX);
                    HoverZone zone = getHoverZone(localX);

                    updateHandleHoverStates(localX);

                    hoverLine.X = frac;
                    hoverLine.Alpha = (zone == HoverZone.StartHandle || zone == HoverZone.EndHandle) ? 0f : 1f;

                    string ts = PracticeSectionConfig.FormatTime(t);
                    if (dragMode == DragMode.StartHandle || zone == HoverZone.StartHandle)
                    {
                        hoverHintText.Text = $"Start  {ts}";
                        hoverHintText.Colour = PracticePalette.AccentStart.Lighten(0.18f);
                    }
                    else if (dragMode == DragMode.EndHandle || zone == HoverZone.EndHandle)
                    {
                        hoverHintText.Text = $"End  {ts}";
                        hoverHintText.Colour = PracticePalette.AccentEnd.Lighten(0.18f);
                    }
                    else if (zone == HoverZone.InsideSelection && dragMode == DragMode.None)
                    {
                        hoverHintText.Text = $"Practice  {ts}";
                        hoverHintText.Colour = Color4.White.Opacity(0.94f);
                    }
                    else if (!hasSelection && dragMode == DragMode.None)
                    {
                        hoverHintText.Text = $"{ts}  Drag to practice";
                        hoverHintText.Colour = Color4.White.Opacity(0.90f);
                    }
                    else
                    {
                        hoverHintText.Text = ts;
                        hoverHintText.Colour = Color4.White.Opacity(0.90f);
                    }

                    hoverHintPill.X = Math.Clamp(frac, 0.22f, 0.78f);
                    hoverHintPill.Alpha = 1f;
                }

                protected override bool OnMouseMove(MouseMoveEvent e)
                {
                    updateHoverHint(e.MousePosition.X);
                    return base.OnMouseMove(e);
                }

                protected override void OnHoverLost(HoverLostEvent e)
                {
                    hoverReopenDelegate?.Cancel();
                    hoverReopenDelegate = null;

                    if (dragMode == DragMode.None)
                    {
                        hoverLine.FadeOut(120);
                        hoverHintPill.FadeOut(120);
                        updateHandleHoverStates(null);
                    }

                    base.OnHoverLost(e);
                }

                protected override bool OnMouseDown(MouseDownEvent e)
                {
                    hoverReopenDelegate?.Cancel();
                    hoverReopenDelegate = null;

                    if (!hasValidTimeRange || songSelect == null || !songSelect.CanPractice)
                        return false;

                    if (e.Button == MouseButton.Right)
                    {
                        if (hasSelection)
                            ClearSelection();
                        return true;
                    }

                    if (e.Button != MouseButton.Left)
                        return false;

                    didDrag = false;
                    float mouseX = e.MousePosition.X;

                    if (hasSelection && practiceConfig != null)
                    {
                        float startPx = timeToFrac(practiceConfig.StartTime) * DrawWidth;
                        float endPx = timeToFrac(practiceConfig.EndTime) * DrawWidth;
                        float distStart = Math.Abs(mouseX - startPx);
                        float distEnd = Math.Abs(mouseX - endPx);

                        if (distStart <= handle_grab_px && distStart <= distEnd)
                        {
                            dragMode = DragMode.StartHandle;
                            lastInteractedViewMode = PracticePreviewViewMode.Start;
                            updateHandleHoverStates(mouseX);
                            this.HidePopover();
                            return true;
                        }

                        if (distEnd <= handle_grab_px)
                        {
                            dragMode = DragMode.EndHandle;
                            lastInteractedViewMode = PracticePreviewViewMode.End;
                            updateHandleHoverStates(mouseX);
                            this.HidePopover();
                            return true;
                        }
                    }

                    dragMode = DragMode.SweepNewRange;
                    lastInteractedViewMode = PracticePreviewViewMode.Start;
                    sweepAnchorTime = xToTime(mouseX);
                    this.HidePopover();
                    return true;
                }

                protected override bool OnDragStart(DragStartEvent e) => e.Button == MouseButton.Left && dragMode != DragMode.None && hasValidTimeRange;

                protected override void OnDrag(DragEvent e)
                {
                    if (!hasValidTimeRange || dragMode == DragMode.None)
                        return;

                    didDrag = true;
                    ensurePracticeConfig();
                    double t = xToTime(e.MousePosition.X);
                    double minGap = Math.Min(PracticeSectionConfig.MIN_SECTION_MS, Math.Max(0, endTime - startTime));

                    switch (dragMode)
                    {
                        case DragMode.StartHandle:
                            practiceConfig!.StartTime = Math.Clamp(t, startTime, Math.Max(startTime, practiceConfig.EndTime - minGap));
                            break;

                        case DragMode.EndHandle:
                            practiceConfig!.EndTime = Math.Clamp(t, Math.Min(endTime, practiceConfig.StartTime + minGap), endTime);
                            practiceConfig.IsolateSection = true;
                            break;

                        case DragMode.SweepNewRange:
                            double a = Math.Min(sweepAnchorTime, t);
                            double b = Math.Max(sweepAnchorTime, t);
                            if (b - a < minGap)
                                b = Math.Min(endTime, a + minGap);
                            practiceConfig!.StartTime = a;
                            practiceConfig.EndTime = b;
                            practiceConfig.IsolateSection = true;
                            break;
                    }

                    practiceConfig!.ClampToBounds();
                    hasSelection = true;
                    updateSelectionVisuals();
                    updateHoverHint(e.MousePosition.X);
                    base.OnDrag(e);
                }

                protected override void OnDragEnd(DragEndEvent e)
                {
                    dragMode = DragMode.None;
                    updateSelectionVisuals();
                    updateHandleHoverStates(e.MousePosition.X);

                    if (hasSelection && practiceConfig != null)
                        this.ShowPopover();

                    base.OnDragEnd(e);
                }

                protected override void OnMouseUp(MouseUpEvent e)
                {
                    if (e.Button == MouseButton.Left && dragMode != DragMode.None)
                    {
                        bool wasClick = !didDrag;
                        var prevMode = dragMode;
                        dragMode = DragMode.None;

                        if (wasClick && hasValidTimeRange && songSelect != null)
                        {
                            // Clicking on an existing selection (band or either grab handle) re-opens the Practice popover
                            // while preserving the exact Start/End/Loop/Auto selection intact.
                            if (hasSelection && practiceConfig != null)
                            {
                                HoverZone zone = getHoverZone(e.MousePosition.X);
                                if (prevMode == DragMode.StartHandle || prevMode == DragMode.EndHandle || zone != HoverZone.None)
                                {
                                    updateSelectionVisuals();
                                    updateHandleHoverStates(e.MousePosition.X);
                                    this.ShowPopover();
                                    base.OnMouseUp(e);
                                    return;
                                }
                            }

                            ensurePracticeConfig();
                            double clicked = xToTime(e.MousePosition.X);
                            double minGap = Math.Min(PracticeSectionConfig.MIN_SECTION_MS, Math.Max(0, endTime - startTime));
                            practiceConfig!.StartTime = Math.Clamp(clicked, startTime, Math.Max(startTime, endTime - minGap));
                            practiceConfig.EndTime = endTime;
                            practiceConfig.IsolateSection = false;
                            practiceConfig.ClampToBounds();
                            hasSelection = true;
                            updateSelectionVisuals();
                            updateHandleHoverStates(e.MousePosition.X);
                            this.ShowPopover();
                        }
                        else
                        {
                            updateSelectionVisuals();
                            updateHandleHoverStates(e.MousePosition.X);
                        }
                    }

                    base.OnMouseUp(e);
                }

                protected override void Dispose(bool isDisposing)
                {
                    hoverReopenDelegate?.Cancel();
                    calcDebounce?.Cancel();
                    calcCts?.Cancel();
                    calcCts?.Dispose();
                    base.Dispose(isDisposing);
                }
            }
        }
    }
}
