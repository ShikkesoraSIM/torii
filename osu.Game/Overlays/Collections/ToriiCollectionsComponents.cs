// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Game.Collections;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Online.API.Requests;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Overlays.Collections
{
    internal static class ToriiCollectionsPalette
    {
        public static readonly Color4 SurfaceBackdrop = new Color4(11, 13, 19, 246);
        public static readonly Color4 SurfacePanel = new Color4(18, 21, 30, 255);
        public static readonly Color4 SurfaceCard = new Color4(23, 27, 38, 255);
        public static readonly Color4 SurfaceCardHover = new Color4(31, 36, 52, 255);
        public static readonly Color4 SurfaceInput = new Color4(14, 16, 24, 255);
        public static readonly Color4 BorderSubtle = Color4.White.Opacity(0.10f);
        public static readonly Color4 BorderLight = Color4.White.Opacity(0.18f);

        public static readonly Color4 AccentPrimary = Color4Extensions.FromHex("#38BDF8");
        public static readonly Color4 AccentSuccess = Color4Extensions.FromHex("#34D399");
        public static readonly Color4 AccentPink = Color4Extensions.FromHex("#F472B6");
        public static readonly Color4 AccentAmber = Color4Extensions.FromHex("#FB923C");
        public static readonly Color4 AccentViolet = Color4Extensions.FromHex("#8B5CF6");
        public static readonly Color4 AccentDanger = Color4Extensions.FromHex("#F87171");

        public static readonly Color4 TextPrimary = Color4.White.Opacity(0.95f);
        public static readonly Color4 TextSecondary = Color4.White.Opacity(0.72f);
        public static readonly Color4 TextMuted = Color4.White.Opacity(0.50f);

        public static string FormatRulesetDisplayName(string? ruleset) => ruleset?.ToLowerInvariant() switch
        {
            "osu" => "torii",
            "taiko" => "torii drums",
            "fruits" => "torii fruits",
            "mania" => "torii keys",
            "mixed" => "mixed",
            _ => "torii",
        };

        public static Color4 GetRulesetAccent(string? ruleset) => ruleset?.ToLowerInvariant() switch
        {
            "taiko" => AccentAmber,
            "fruits" => AccentSuccess,
            "mania" => AccentViolet,
            "mixed" => AccentPink,
            _ => AccentPrimary,
        };
    }

    /// <summary>
    /// Crisp rounded button with optional FontAwesome icon and bouncy Torii hover/press physics.
    /// </summary>
    internal partial class ToriiCollectionButton : OsuClickableContainer, IHasTooltip
    {
        public LocalisableString TooltipText { get; set; }

        private Box bg = null!;
        private OsuSpriteText labelText = null!;
        private SpriteIcon? iconSprite;

        private string label;
        private Color4 accent;
        private bool primary;
        private IconUsage? icon;
        private readonly float fontSize;
        private readonly float horizontalPadding;

        public string Label
        {
            get => label;
            set
            {
                label = value;
                if (labelText != null!)
                    labelText.Text = value;
            }
        }

        public Color4 Accent
        {
            get => accent;
            set
            {
                accent = value;
                updateVisuals();
            }
        }

        public bool Primary
        {
            get => primary;
            set
            {
                primary = value;
                updateVisuals();
            }
        }

        public IconUsage? Icon
        {
            get => icon;
            set
            {
                icon = value;
                if (iconSprite != null && value.HasValue)
                    iconSprite.Icon = value.Value;
            }
        }

        public ToriiCollectionButton(
            string label,
            Color4? accent = null,
            bool primary = false,
            IconUsage? icon = null,
            float height = 30f,
            float fontSize = 12f,
            float horizontalPadding = 12f)
        {
            this.label = label;
            this.accent = accent ?? ToriiCollectionsPalette.AccentPrimary;
            this.primary = primary;
            this.icon = icon;
            this.fontSize = fontSize;
            this.horizontalPadding = horizontalPadding;

            AutoSizeAxes = Axes.X;
            Height = height;
            Masking = true;
            CornerRadius = 7f;
            BorderThickness = 1f;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            if (icon.HasValue)
            {
                Children = new Drawable[]
                {
                    bg = new Box { RelativeSizeAxes = Axes.Both },
                    new FillFlowContainer
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        AutoSizeAxes = Axes.Both,
                        Direction = FillDirection.Horizontal,
                        Spacing = new Vector2(6f, 0),
                        Margin = new MarginPadding { Horizontal = horizontalPadding },
                        Children = new Drawable[]
                        {
                            iconSprite = new SpriteIcon
                            {
                                Anchor = Anchor.CentreLeft,
                                Origin = Anchor.CentreLeft,
                                Size = new Vector2(fontSize - 1f),
                                Icon = icon.Value,
                            },
                            labelText = new OsuSpriteText
                            {
                                Anchor = Anchor.CentreLeft,
                                Origin = Anchor.CentreLeft,
                                Text = label,
                                Font = OsuFont.Default.With(size: fontSize, weight: FontWeight.SemiBold),
                            },
                        },
                    },
                };
            }
            else
            {
                Children = new Drawable[]
                {
                    bg = new Box { RelativeSizeAxes = Axes.Both },
                    labelText = new OsuSpriteText
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Text = label,
                        Font = OsuFont.Default.With(size: fontSize, weight: FontWeight.SemiBold),
                        Margin = new MarginPadding { Horizontal = horizontalPadding },
                    },
                };
            }
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            updateVisuals(instant: true);
        }

        protected override bool OnHover(HoverEvent e)
        {
            this.ScaleTo(1.035f, 220, Easing.OutBack);
            updateVisuals();
            return base.OnHover(e);
        }

        protected override void OnHoverLost(HoverLostEvent e)
        {
            this.ScaleTo(1f, 260, Easing.OutElasticHalf);
            updateVisuals();
            return;
        }

        protected override bool OnMouseDown(MouseDownEvent e)
        {
            this.ScaleTo(0.94f, 60, Easing.OutQuint);
            return base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseUpEvent e)
        {
            this.ScaleTo(IsHovered ? 1.035f : 1f, 300, Easing.OutElasticHalf);
            base.OnMouseUp(e);
        }

        private void updateVisuals(bool instant = false)
        {
            if (!IsLoaded)
                return;

            double dur = instant ? 0 : 120;

            if (!Enabled.Value)
            {
                BorderColour = ToriiCollectionsPalette.BorderSubtle;
                bg.FadeColour(ToriiCollectionsPalette.SurfacePanel, dur, Easing.OutQuint);
                labelText.FadeColour(ToriiCollectionsPalette.TextMuted, dur, Easing.OutQuint);
                iconSprite?.FadeColour(ToriiCollectionsPalette.TextMuted, dur, Easing.OutQuint);
                return;
            }

            if (primary)
            {
                BorderColour = accent.Lighten(0.16f);
                bg.FadeColour(IsHovered ? accent.Lighten(0.10f) : accent.Opacity(0.92f), dur, Easing.OutQuint);
                labelText.FadeColour(new Color4(10, 12, 18, 255), dur, Easing.OutQuint);
                iconSprite?.FadeColour(new Color4(10, 12, 18, 255), dur, Easing.OutQuint);
            }
            else
            {
                BorderColour = IsHovered ? accent.Opacity(0.60f) : ToriiCollectionsPalette.BorderSubtle;
                bg.FadeColour(IsHovered ? ToriiCollectionsPalette.SurfaceCardHover : ToriiCollectionsPalette.SurfaceCard, dur, Easing.OutQuint);
                labelText.FadeColour(IsHovered ? Color4.White : ToriiCollectionsPalette.TextPrimary, dur, Easing.OutQuint);
                iconSprite?.FadeColour(IsHovered ? accent.Lighten(0.12f) : accent, dur, Easing.OutQuint);
            }
        }
    }

    /// <summary>
    /// Compact selectable filter/tag chip.
    /// </summary>
    internal partial class ToriiCollectionChip : OsuClickableContainer
    {
        private Box bg = null!;
        private OsuSpriteText text = null!;
        private readonly string label;
        private readonly Color4 accent;
        private readonly float fontSize;
        private bool active;

        public bool Active
        {
            get => active;
            set
            {
                if (active == value)
                    return;
                active = value;
                updateVisuals();
            }
        }

        public ToriiCollectionChip(string label, Color4? accent = null, bool initialActive = false, float height = 24f, float fontSize = 11f)
        {
            this.label = label;
            this.accent = accent ?? ToriiCollectionsPalette.AccentPrimary;
            this.fontSize = fontSize;
            active = initialActive;

            AutoSizeAxes = Axes.X;
            Height = height;
            Masking = true;
            CornerRadius = height * 0.5f;
            BorderThickness = 1f;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            Children = new Drawable[]
            {
                bg = new Box { RelativeSizeAxes = Axes.Both },
                text = new OsuSpriteText
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Text = label,
                    Font = OsuFont.Default.With(size: fontSize, weight: FontWeight.SemiBold),
                    Margin = new MarginPadding { Horizontal = 10f },
                },
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            updateVisuals(instant: true);
        }

        protected override bool OnHover(HoverEvent e)
        {
            this.ScaleTo(1.04f, 200, Easing.OutBack);
            updateVisuals();
            return base.OnHover(e);
        }

        protected override void OnHoverLost(HoverLostEvent e)
        {
            this.ScaleTo(1f, 240, Easing.OutElasticHalf);
            updateVisuals();
            base.OnHoverLost(e);
        }

        private void updateVisuals(bool instant = false)
        {
            if (!IsLoaded)
                return;

            double dur = instant ? 0 : 120;
            BorderColour = active ? accent.Opacity(0.80f) : (IsHovered ? accent.Opacity(0.40f) : ToriiCollectionsPalette.BorderSubtle);
            bg.FadeColour(active ? accent.Opacity(IsHovered ? 0.28f : 0.20f) : (IsHovered ? ToriiCollectionsPalette.SurfaceCardHover : ToriiCollectionsPalette.SurfacePanel), dur, Easing.OutQuint);
            text.FadeColour(active ? Color4.White : (IsHovered ? ToriiCollectionsPalette.TextPrimary : ToriiCollectionsPalette.TextMuted), dur, Easing.OutQuint);
        }
    }

    /// <summary>
    /// 10-bucket Star Rating distribution histogram coloured by difficulty spectrum.
    /// </summary>
    internal partial class StarRatingHistogram : CompositeDrawable
    {
        private readonly int[] buckets;

        [Resolved]
        private OsuColour colours { get; set; } = null!;

        public StarRatingHistogram(int[]? histogram)
        {
            buckets = histogram != null && histogram.Length == 10 ? histogram : new int[10];
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            int max = buckets.Length > 0 ? Math.Max(1, buckets.Max()) : 1;

            var grid = new GridContainer
            {
                RelativeSizeAxes = Axes.Both,
                RowDimensions = new[] { new Dimension() },
                ColumnDimensions = Enumerable.Repeat(new Dimension(), 10).ToArray(),
            };

            var bars = new Drawable[10];
            for (int i = 0; i < 10; i++)
            {
                int count = buckets[i];
                float ratio = count > 0 ? Math.Clamp((float)count / max, 0.16f, 1f) : 0.08f;
                double sampleSr = i == 9 ? 9.5 : i + 0.5;
                Color4 barColour = count > 0 ? colours.ForStarDifficulty(sampleSr) : Color4.White.Opacity(0.08f);
                string tooltip = i == 9 ? $"9*+ : {count} maps" : $"{i}* - {i + 1}* : {count} maps";

                bars[i] = new HistogramBar(ratio, barColour, tooltip);
            }

            grid.Content = new[] { bars };
            InternalChild = grid;
        }

        private partial class HistogramBar : CompositeDrawable, IHasTooltip
        {
            public LocalisableString TooltipText { get; }

            public HistogramBar(float ratio, Color4 colour, string tooltip)
            {
                TooltipText = tooltip;
                RelativeSizeAxes = Axes.Both;
                Padding = new MarginPadding { Horizontal = 1f };

                InternalChild = new Container
                {
                    Anchor = Anchor.BottomCentre,
                    Origin = Anchor.BottomCentre,
                    RelativeSizeAxes = Axes.Both,
                    Height = ratio,
                    Masking = true,
                    CornerRadius = 2f,
                    Child = new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = colour,
                    },
                };
            }
        }
    }

    /// <summary>
    /// Sleek Explore grid card for a Torii Collection.
    /// </summary>
    internal partial class ToriiCollectionCard : OsuClickableContainer
    {
        public readonly APIToriiCollection Collection;

        private Box cardBg = null!;
        private Box accentStripe = null!;

        public ToriiCollectionCard(APIToriiCollection collection, Action<APIToriiCollection> onOpen)
        {
            Collection = collection;
            RelativeSizeAxes = Axes.X;
            Height = 148f;
            Masking = true;
            CornerRadius = 10f;
            BorderThickness = 1f;
            BorderColour = ToriiCollectionsPalette.BorderSubtle;
            Action = () => onOpen(collection);
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            Color4 accent = ToriiCollectionsPalette.GetRulesetAccent(Collection.Ruleset);
            string srRange = Collection.MaxStars > 0
                ? $"{Collection.MinStars:0.0}* - {Collection.MaxStars:0.0}*"
                : "Unrated";
            string bpmRange = Collection.MaxBpm > 0
                ? $"{Collection.MinBpm:0}-{Collection.MaxBpm:0} BPM"
                : string.Empty;

            var tagsFlow = new FillFlowContainer
            {
                RelativeSizeAxes = Axes.X,
                Height = 18f,
                Direction = FillDirection.Horizontal,
                Spacing = new Vector2(4f, 0),
                Masking = true,
            };

            foreach (string tag in Collection.Tags.Take(4))
            {
                tagsFlow.Add(new Container
                {
                    AutoSizeAxes = Axes.Both,
                    Masking = true,
                    CornerRadius = 4f,
                    Children = new Drawable[]
                    {
                        new Box { RelativeSizeAxes = Axes.Both, Colour = Color4.White.Opacity(0.07f) },
                        new OsuSpriteText
                        {
                            Text = $"#{tag}",
                            Font = OsuFont.Default.With(size: 10f, weight: FontWeight.SemiBold),
                            Colour = ToriiCollectionsPalette.TextSecondary,
                            Margin = new MarginPadding { Horizontal = 5f, Vertical = 2f },
                        },
                    },
                });
            }

            Children = new Drawable[]
            {
                cardBg = new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = ToriiCollectionsPalette.SurfaceCard,
                },
                accentStripe = new Box
                {
                    RelativeSizeAxes = Axes.X,
                    Height = 2.5f,
                    Colour = accent.Opacity(0.75f),
                },
                new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Padding = new MarginPadding { Horizontal = 13f, Top = 11f, Bottom = 10f },
                    Children = new Drawable[]
                    {
                        new FillFlowContainer
                        {
                            RelativeSizeAxes = Axes.X,
                            AutoSizeAxes = Axes.Y,
                            Direction = FillDirection.Vertical,
                            Spacing = new Vector2(0, 5f),
                            Children = new Drawable[]
                            {
                                // Top row: Title + Ruleset badge
                                new Container
                                {
                                    RelativeSizeAxes = Axes.X,
                                    Height = 20f,
                                    Children = new Drawable[]
                                    {
                                        new TruncatingSpriteText
                                        {
                                            Anchor = Anchor.CentreLeft,
                                            Origin = Anchor.CentreLeft,
                                            Text = Collection.Name,
                                            Font = OsuFont.Default.With(size: 15f, weight: FontWeight.Bold),
                                            Colour = ToriiCollectionsPalette.TextPrimary,
                                            MaxWidth = 240f,
                                        },
                                        new Container
                                        {
                                            Anchor = Anchor.CentreRight,
                                            Origin = Anchor.CentreRight,
                                            AutoSizeAxes = Axes.Both,
                                            Masking = true,
                                            CornerRadius = 4f,
                                            Children = new Drawable[]
                                            {
                                                new Box { RelativeSizeAxes = Axes.Both, Colour = accent.Opacity(0.20f) },
                                                new OsuSpriteText
                                                {
                                                    Text = ToriiCollectionsPalette.FormatRulesetDisplayName(Collection.Ruleset),
                                                    Font = OsuFont.Default.With(size: 10f, weight: FontWeight.Bold),
                                                    Colour = accent.Lighten(0.15f),
                                                    Margin = new MarginPadding { Horizontal = 6f, Vertical = 2f },
                                                },
                                            },
                                        },
                                    },
                                },
                                // Author + SR + BPM summary
                                new TruncatingSpriteText
                                {
                                    Text = string.IsNullOrEmpty(bpmRange)
                                        ? $"by {Collection.AuthorUsername}   {srRange}"
                                        : $"by {Collection.AuthorUsername}   {srRange}   {bpmRange}",
                                    Font = OsuFont.Default.With(size: 11f, weight: FontWeight.Medium),
                                    Colour = ToriiCollectionsPalette.TextMuted,
                                    MaxWidth = 310f,
                                },
                                // Description snippet
                                new TruncatingSpriteText
                                {
                                    Text = string.IsNullOrWhiteSpace(Collection.Description)
                                        ? $"{Collection.BeatmapCount} beatmaps across {Math.Max(1, Collection.BeatmapSetCount)} sets"
                                        : Collection.Description,
                                    Font = OsuFont.Default.With(size: 11.5f),
                                    Colour = ToriiCollectionsPalette.TextSecondary,
                                    MaxWidth = 320f,
                                },
                                // SR Histogram
                                new StarRatingHistogram(Collection.StarHistogram)
                                {
                                    RelativeSizeAxes = Axes.X,
                                    Height = 20f,
                                    Margin = new MarginPadding { Top = 2f },
                                },
                                tagsFlow,
                            },
                        },
                        // Bottom metrics row
                        new Container
                        {
                            Anchor = Anchor.BottomLeft,
                            Origin = Anchor.BottomLeft,
                            RelativeSizeAxes = Axes.X,
                            Height = 18f,
                            Children = new Drawable[]
                            {
                                new OsuSpriteText
                                {
                                    Anchor = Anchor.CentreLeft,
                                    Origin = Anchor.CentreLeft,
                                    Text = $"{Collection.BeatmapCount} maps  ({Math.Max(1, Collection.BeatmapSetCount)} sets)",
                                    Font = OsuFont.Default.With(size: 11f, weight: FontWeight.SemiBold),
                                    Colour = ToriiCollectionsPalette.TextPrimary.Opacity(0.85f),
                                },
                                new FillFlowContainer
                                {
                                    Anchor = Anchor.CentreRight,
                                    Origin = Anchor.CentreRight,
                                    AutoSizeAxes = Axes.Both,
                                    Direction = FillDirection.Horizontal,
                                    Spacing = new Vector2(10f, 0),
                                    Children = new Drawable[]
                                    {
                                        createStatBadge(FontAwesome.Solid.Heart, Collection.LikesCount.ToString(), Collection.LikedByMe ? ToriiCollectionsPalette.AccentPink : ToriiCollectionsPalette.TextMuted),
                                        createStatBadge(FontAwesome.Solid.Download, Collection.Downloads.ToString(), ToriiCollectionsPalette.AccentPrimary),
                                    },
                                },
                            },
                        },
                    },
                },
            };
        }

        private static Drawable createStatBadge(IconUsage icon, string value, Color4 colour) => new FillFlowContainer
        {
            AutoSizeAxes = Axes.Both,
            Direction = FillDirection.Horizontal,
            Spacing = new Vector2(4f, 0),
            Children = new Drawable[]
            {
                new SpriteIcon
                {
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    Size = new Vector2(10f),
                    Icon = icon,
                    Colour = colour,
                },
                new OsuSpriteText
                {
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    Text = value,
                    Font = OsuFont.Default.With(size: 11f, weight: FontWeight.SemiBold),
                    Colour = colour,
                },
            },
        };

        protected override bool OnHover(HoverEvent e)
        {
            cardBg.FadeColour(ToriiCollectionsPalette.SurfaceCardHover, 140, Easing.OutQuint);
            BorderColour = ToriiCollectionsPalette.GetRulesetAccent(Collection.Ruleset).Opacity(0.65f);
            accentStripe.FadeColour(ToriiCollectionsPalette.GetRulesetAccent(Collection.Ruleset).Lighten(0.15f), 140, Easing.OutQuint);
            this.ScaleTo(1.015f, 220, Easing.OutBack);
            return base.OnHover(e);
        }

        protected override void OnHoverLost(HoverLostEvent e)
        {
            cardBg.FadeColour(ToriiCollectionsPalette.SurfaceCard, 180, Easing.OutQuint);
            BorderColour = ToriiCollectionsPalette.BorderSubtle;
            accentStripe.FadeColour(ToriiCollectionsPalette.GetRulesetAccent(Collection.Ruleset).Opacity(0.75f), 180, Easing.OutQuint);
            this.ScaleTo(1f, 260, Easing.OutElasticHalf);
            base.OnHoverLost(e);
        }
    }

    /// <summary>
    /// Live bottom queue bar displayed while downloading missing beatmapsets for a collection.
    /// </summary>
    internal partial class ToriiCollectionDownloadBar : CompositeDrawable
    {
        [Resolved]
        private ToriiCollectionDownloadManager downloadManager { get; set; } = null!;

        private OsuSpriteText titleText = null!;
        private OsuSpriteText statusText = null!;
        private Box progressFill = null!;
        private ToriiCollectionButton pauseButton = null!;
        private ToriiCollectionButton retryButton = null!;
        private ToriiCollectionButton cancelButton = null!;

        public ToriiCollectionDownloadBar()
        {
            RelativeSizeAxes = Axes.X;
            Height = 56f;
            Masking = true;
            CornerRadius = 9f;
            BorderThickness = 1f;
            BorderColour = ToriiCollectionsPalette.AccentPrimary.Opacity(0.45f);
            Alpha = 0f;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            InternalChildren = new Drawable[]
            {
                new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = new Color4(16, 20, 30, 250),
                },
                new Container
                {
                    Anchor = Anchor.BottomLeft,
                    Origin = Anchor.BottomLeft,
                    RelativeSizeAxes = Axes.X,
                    Height = 3f,
                    Children = new Drawable[]
                    {
                        new Box { RelativeSizeAxes = Axes.Both, Colour = Color4.White.Opacity(0.08f) },
                        progressFill = new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Width = 0f,
                            Colour = ToriiCollectionsPalette.AccentPrimary,
                        },
                    },
                },
                new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Padding = new MarginPadding { Horizontal = 14f, Vertical = 8f },
                    Children = new Drawable[]
                    {
                        new FillFlowContainer
                        {
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            AutoSizeAxes = Axes.Both,
                            Direction = FillDirection.Vertical,
                            Spacing = new Vector2(0, 2f),
                            Children = new Drawable[]
                            {
                                titleText = new OsuSpriteText
                                {
                                    Font = OsuFont.Default.With(size: 13f, weight: FontWeight.Bold),
                                    Colour = ToriiCollectionsPalette.TextPrimary,
                                },
                                statusText = new TruncatingSpriteText
                                {
                                    Font = OsuFont.Default.With(size: 11f, weight: FontWeight.Medium),
                                    Colour = ToriiCollectionsPalette.TextMuted,
                                    MaxWidth = 460f,
                                },
                            },
                        },
                        new FillFlowContainer
                        {
                            Anchor = Anchor.CentreRight,
                            Origin = Anchor.CentreRight,
                            AutoSizeAxes = Axes.Both,
                            Direction = FillDirection.Horizontal,
                            Spacing = new Vector2(6f, 0),
                            Children = new Drawable[]
                            {
                                retryButton = new ToriiCollectionButton("Retry Failed", ToriiCollectionsPalette.AccentAmber, primary: false, icon: FontAwesome.Solid.Redo, height: 26f, fontSize: 11f, horizontalPadding: 9f)
                                {
                                    Alpha = 0f,
                                    Action = () => downloadManager.RetryFailed(),
                                },
                                pauseButton = new ToriiCollectionButton("Pause", ToriiCollectionsPalette.AccentPrimary, primary: false, icon: FontAwesome.Solid.Pause, height: 26f, fontSize: 11f, horizontalPadding: 9f)
                                {
                                    Action = () => downloadManager.TogglePause(),
                                },
                                cancelButton = new ToriiCollectionButton("Cancel", ToriiCollectionsPalette.AccentDanger, primary: false, icon: FontAwesome.Solid.Times, height: 26f, fontSize: 11f, horizontalPadding: 9f)
                                {
                                    Action = () => downloadManager.CancelQueue(),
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
            downloadManager.StateChanged += refresh;
            refresh();
        }

        private void refresh()
        {
            if (!IsLoaded)
                return;

            bool show = downloadManager.IsActive || downloadManager.HasFailedSets;
            this.FadeTo(show ? 1f : 0f, 180, Easing.OutQuint);

            if (!show)
                return;

            string noVidTag = downloadManager.NoVideo ? "  [No Video]" : string.Empty;
            titleText.Text = $"{downloadManager.ActiveCollectionName}  ({downloadManager.CompletedSets}/{downloadManager.TotalSets} sets){noVidTag}";
            statusText.Text = downloadManager.FailedSets > 0
                ? $"{downloadManager.CurrentStatusText}  ({downloadManager.FailedSets} failed)"
                : downloadManager.CurrentStatusText;

            progressFill.ResizeWidthTo(downloadManager.Progress, 200, Easing.OutQuint);
            progressFill.FadeColour(downloadManager.IsPaused ? ToriiCollectionsPalette.AccentAmber : ToriiCollectionsPalette.AccentPrimary, 150);

            pauseButton.Alpha = downloadManager.IsActive ? 1f : 0f;
            pauseButton.Label = downloadManager.IsPaused ? "Resume" : "Pause";
            pauseButton.Icon = downloadManager.IsPaused ? FontAwesome.Solid.Play : FontAwesome.Solid.Pause;

            cancelButton.Alpha = downloadManager.IsActive ? 1f : 0f;
            retryButton.Alpha = !downloadManager.IsActive && downloadManager.HasFailedSets ? 1f : 0f;
        }

        protected override void Dispose(bool isDisposing)
        {
            if (downloadManager != null)
                downloadManager.StateChanged -= refresh;
            base.Dispose(isDisposing);
        }
    }

    /// <summary>
    /// Built-in file picker modal for selecting .osdb or collection.db files without leaving Torii.
    /// </summary>
    internal partial class ToriiCollectionFilePickerModal : CompositeDrawable
    {
        private readonly Action<string> onFileSelected;
        private readonly Action onClose;

        public ToriiCollectionFilePickerModal(Action<string> onFileSelected, Action onClose)
        {
            this.onFileSelected = onFileSelected;
            this.onClose = onClose;

            RelativeSizeAxes = Axes.Both;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            OsuFileSelector selector;

            InternalChildren = new Drawable[]
            {
                new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = Color4.Black.Opacity(0.72f),
                },
                new Container
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    RelativeSizeAxes = Axes.Both,
                    Size = new Vector2(0.84f, 0.82f),
                    Masking = true,
                    CornerRadius = 12f,
                    BorderThickness = 1f,
                    BorderColour = ToriiCollectionsPalette.AccentPrimary.Opacity(0.45f),
                    Children = new Drawable[]
                    {
                        new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = ToriiCollectionsPalette.SurfacePanel,
                        },
                        new GridContainer
                        {
                            RelativeSizeAxes = Axes.Both,
                            RowDimensions = new[]
                            {
                                new Dimension(GridSizeMode.Absolute, 48f),
                                new Dimension(),
                            },
                            Content = new[]
                            {
                                new Drawable[]
                                {
                                    new Container
                                    {
                                        RelativeSizeAxes = Axes.Both,
                                        Padding = new MarginPadding { Horizontal = 16f },
                                        Children = new Drawable[]
                                        {
                                            new OsuSpriteText
                                            {
                                                Anchor = Anchor.CentreLeft,
                                                Origin = Anchor.CentreLeft,
                                                Text = "Select a .osdb or collection.db file (or drag & drop onto Torii)",
                                                Font = OsuFont.Default.With(size: 14f, weight: FontWeight.Bold),
                                                Colour = ToriiCollectionsPalette.TextPrimary,
                                            },
                                            new ToriiCollectionButton("Close", ToriiCollectionsPalette.TextMuted, icon: FontAwesome.Solid.Times, height: 26f, fontSize: 11f, horizontalPadding: 10f)
                                            {
                                                Anchor = Anchor.CentreRight,
                                                Origin = Anchor.CentreRight,
                                                Action = onClose,
                                            },
                                        },
                                    },
                                },
                                new Drawable[]
                                {
                                    selector = new OsuFileSelector(validFileExtensions: new[] { ".osdb", ".db" })
                                    {
                                        RelativeSizeAxes = Axes.Both,
                                    },
                                },
                            },
                        },
                    },
                },
            };

            selector.CurrentFile.BindValueChanged(file =>
            {
                if (file.NewValue != null && File.Exists(file.NewValue.FullName))
                {
                    onFileSelected(file.NewValue.FullName);
                    onClose();
                }
            });
        }
    }
}
