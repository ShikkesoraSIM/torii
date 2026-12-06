// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Effects;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Game.Collections;
using osu.Game.Graphics;
using osu.Game.Graphics.Backdrops;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Online.API.Requests;
using osu.Game.Overlays.ToriiBriefing;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Overlays.Collections
{
    internal static class ToriiCollectionsPalette
    {
        // Matches PointsEarnedCard dark frosted glass material.
        public static readonly Color4 GlassTint = new Color4(12, 14, 22, 210);
        public static readonly Color4 ModalGlassTint = new Color4(10, 12, 20, 228);
        public const float GlassBlurSigma = 3.5f;
        public const float CornerPanel = 16f;
        public const float CornerCard = 12f;
        public const float CornerControl = 8f;

        // Translucent frosted layers stacked on top of GlassBackdrop.
        public static readonly Color4 SurfacePanel = Color4.White.Opacity(0.035f);
        public static readonly Color4 SurfaceCard = Color4.White.Opacity(0.055f);
        public static readonly Color4 SurfaceCardHover = Color4.White.Opacity(0.10f);
        public static readonly Color4 SurfacePillWell = Color4.Black.Opacity(0.28f);
        public static readonly Color4 SurfaceInput = Color4.Black.Opacity(0.32f);
        public static readonly Color4 SurfaceInputFocused = Color4.Black.Opacity(0.46f);

        public static readonly Color4 BorderGlass = Color4.White.Opacity(0.14f);
        public static readonly Color4 BorderSubtle = Color4.White.Opacity(0.09f);
        public static readonly Color4 BorderLight = Color4.White.Opacity(0.18f);
        public static readonly Color4 DividerLine = Color4.White.Opacity(0.08f);

        // Luminous accents harmonized with BriefingTheme and PointsEarnedCard.
        public static readonly Color4 AccentPrimary = BriefingTheme.AccentCyan;
        public static readonly Color4 AccentSuccess = BriefingTheme.AccentGain;
        public static readonly Color4 AccentPink = BriefingTheme.AccentPink;
        public static readonly Color4 AccentAmber = BriefingTheme.AccentAmber;
        public static readonly Color4 AccentViolet = Color4Extensions.FromHex("#a78bfa");
        public static readonly Color4 AccentDanger = BriefingTheme.AccentLoss;

        public static readonly Color4 TextPrimary = Color4.White.Opacity(0.96f);
        public static readonly Color4 TextSecondary = Color4.White.Opacity(0.68f);
        public static readonly Color4 TextMuted = Color4.White.Opacity(0.46f);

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
    /// Dark glass styled input box matching the PointsEarnedCard frosted aesthetic.
    /// Explicitly pins single-line pixel height so RelativeSizeAxes.Both can never stretch it vertically.
    /// </summary>
    internal partial class ToriiGlassTextBox : OsuTextBox
    {
        public ToriiGlassTextBox()
        {
            RelativeSizeAxes = Axes.X;
            Height = 36f;
            Masking = true;
            CornerRadius = ToriiCollectionsPalette.CornerControl;
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            BackgroundUnfocused = ToriiCollectionsPalette.SurfaceInput;
            BackgroundFocused = ToriiCollectionsPalette.SurfaceInputFocused;
            BackgroundCommit = ToriiCollectionsPalette.AccentPrimary.Opacity(0.35f);
            BorderColour = ToriiCollectionsPalette.AccentPrimary.Opacity(0.65f);
            Placeholder.Colour = ToriiCollectionsPalette.TextMuted;
        }
    }

    /// <summary>
    /// Crisp dark-glass rounded button with optional FontAwesome icon and smooth hover physics.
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
            CornerRadius = ToriiCollectionsPalette.CornerControl;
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
                                Font = OsuFont.Torus.With(size: fontSize, weight: FontWeight.SemiBold),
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
                        Font = OsuFont.Torus.With(size: fontSize, weight: FontWeight.SemiBold),
                        Margin = new MarginPadding { Horizontal = horizontalPadding },
                    },
                };
            }
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            Enabled.BindValueChanged(_ => updateVisuals());
            updateVisuals(instant: true);
        }

        protected override bool OnHover(HoverEvent e)
        {
            this.ScaleTo(1.025f, 180, Easing.OutQuint);
            updateVisuals();
            return base.OnHover(e);
        }

        protected override void OnHoverLost(HoverLostEvent e)
        {
            this.ScaleTo(1f, 200, Easing.OutQuint);
            updateVisuals();
            base.OnHoverLost(e);
        }

        protected override bool OnMouseDown(MouseDownEvent e)
        {
            this.ScaleTo(0.96f, 60, Easing.OutQuint);
            return base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseUpEvent e)
        {
            this.ScaleTo(IsHovered ? 1.025f : 1f, 200, Easing.OutQuint);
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
                BorderColour = accent.Lighten(0.14f).Opacity(0.85f);
                bg.FadeColour(IsHovered ? accent.Lighten(0.08f) : accent.Opacity(0.90f), dur, Easing.OutQuint);
                labelText.FadeColour(new Color4(10, 12, 20, 255), dur, Easing.OutQuint);
                iconSprite?.FadeColour(new Color4(10, 12, 20, 255), dur, Easing.OutQuint);
            }
            else
            {
                BorderColour = IsHovered ? accent.Opacity(0.55f) : ToriiCollectionsPalette.BorderSubtle;
                bg.FadeColour(IsHovered ? ToriiCollectionsPalette.SurfaceCardHover : ToriiCollectionsPalette.SurfaceCard, dur, Easing.OutQuint);
                labelText.FadeColour(IsHovered ? Color4.White : ToriiCollectionsPalette.TextPrimary, dur, Easing.OutQuint);
                iconSprite?.FadeColour(IsHovered ? accent.Lighten(0.10f) : accent, dur, Easing.OutQuint);
            }
        }
    }

    /// <summary>
    /// Compact frosted selectable filter/tag chip.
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
                    Font = OsuFont.Torus.With(size: fontSize, weight: FontWeight.SemiBold),
                    Margin = new MarginPadding { Horizontal = 11f },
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
            this.ScaleTo(1.03f, 180, Easing.OutQuint);
            updateVisuals();
            return base.OnHover(e);
        }

        protected override void OnHoverLost(HoverLostEvent e)
        {
            this.ScaleTo(1f, 200, Easing.OutQuint);
            updateVisuals();
            base.OnHoverLost(e);
        }

        private void updateVisuals(bool instant = false)
        {
            if (!IsLoaded)
                return;

            double dur = instant ? 0 : 120;
            BorderColour = active ? accent.Opacity(0.75f) : (IsHovered ? accent.Opacity(0.38f) : ToriiCollectionsPalette.BorderSubtle);
            bg.FadeColour(active ? accent.Opacity(IsHovered ? 0.24f : 0.16f) : (IsHovered ? ToriiCollectionsPalette.SurfaceCardHover : ToriiCollectionsPalette.SurfaceCard), dur, Easing.OutQuint);
            text.FadeColour(active ? Color4.White : (IsHovered ? ToriiCollectionsPalette.TextPrimary : ToriiCollectionsPalette.TextSecondary), dur, Easing.OutQuint);
        }
    }

    /// <summary>
    /// Lazy-loaded, disk-cached beatmapset cover thumbnail with dark frosted fallback icon.
    /// Off-screen instances unload automatically via DelayedLoadUnloadWrapper so 400+ row lists stay lightweight.
    /// </summary>
    internal partial class ToriiBeatmapCoverThumbnail : Container
    {
        public ToriiBeatmapCoverThumbnail(int beatmapSetId, Vector2 size, float cornerRadius = 6f)
        {
            Size = size;
            Masking = true;
            CornerRadius = cornerRadius;
            BorderThickness = 1f;
            BorderColour = Color4.White.Opacity(beatmapSetId > 0 ? 0.11f : 0.08f);

            var children = new System.Collections.Generic.List<Drawable>
            {
                new Box { RelativeSizeAxes = Axes.Both, Colour = Color4.White.Opacity(beatmapSetId > 0 ? 0.055f : 0.042f) },
                new SpriteIcon
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Size = new Vector2(Math.Clamp(size.Y * 0.40f, 9f, 14f)),
                    Icon = FontAwesome.Solid.Music,
                    Colour = Color4.White.Opacity(0.26f),
                },
            };

            if (beatmapSetId > 0)
            {
                children.Add(new DelayedLoadUnloadWrapper(() => new CachedCoverSprite(beatmapSetId), timeBeforeLoad: 45, timeBeforeUnload: 2500)
                {
                    RelativeSizeAxes = Axes.Both,
                });
            }

            Children = children.ToArray();
        }

        [LongRunningLoad]
        private partial class CachedCoverSprite : Sprite
        {
            private readonly int beatmapSetId;

            public CachedCoverSprite(int beatmapSetId)
            {
                this.beatmapSetId = beatmapSetId;
                RelativeSizeAxes = Axes.Both;
                Anchor = Anchor.Centre;
                Origin = Anchor.Centre;
                FillMode = FillMode.Fill;
                Alpha = 0f;
            }

            [BackgroundDependencyLoader]
            private void load(ToriiCollectionDownloadManager downloadManager)
            {
                Texture = downloadManager.GetCachedCoverTexture(beatmapSetId);
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();
                if (Texture != null)
                    this.FadeIn(160, Easing.OutQuint);
            }
        }
    }

    /// <summary>
    /// Compact horizontal mini cover strip (1-3 beatmapset thumbnails) for Explore cards and My Collections rows.
    /// </summary>
    internal partial class ToriiCollectionCoverStrip : FillFlowContainer
    {
        public ToriiCollectionCoverStrip(int[]? coverSetIds, Vector2 thumbSize, int maxCovers = 3, float cornerRadius = 5f)
        {
            AutoSizeAxes = Axes.Both;
            Direction = FillDirection.Horizontal;
            Spacing = new Vector2(4f, 0);

            if (coverSetIds == null || coverSetIds.Length == 0)
                return;

            foreach (int setId in coverSetIds.Where(id => id > 0).Distinct().Take(maxCovers))
            {
                Add(new ToriiBeatmapCoverThumbnail(setId, thumbSize, cornerRadius)
                {
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                });
            }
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
                float ratio = count > 0 ? Math.Clamp((float)count / max, 0.18f, 1f) : 0.08f;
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
                Padding = new MarginPadding { Horizontal = 1.5f };

                InternalChild = new Container
                {
                    Anchor = Anchor.BottomCentre,
                    Origin = Anchor.BottomCentre,
                    RelativeSizeAxes = Axes.Both,
                    Height = ratio,
                    Masking = true,
                    CornerRadius = 2.5f,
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
    /// Frosted dark-glass Explore grid card for a Torii Collection.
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
            Height = 166f;
            Masking = true;
            CornerRadius = ToriiCollectionsPalette.CornerCard;
            CornerExponent = BriefingTheme.SquircleExponent;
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
                Spacing = new Vector2(5f, 0),
                Masking = true,
            };

            foreach (string tag in Collection.Tags.Take(4))
            {
                tagsFlow.Add(new Container
                {
                    AutoSizeAxes = Axes.Both,
                    Masking = true,
                    CornerRadius = 5f,
                    Children = new Drawable[]
                    {
                        new Box { RelativeSizeAxes = Axes.Both, Colour = Color4.White.Opacity(0.07f) },
                        new OsuSpriteText
                        {
                            Text = $"#{tag}",
                            Font = OsuFont.Torus.With(size: 10f, weight: FontWeight.SemiBold),
                            Colour = ToriiCollectionsPalette.TextSecondary,
                            Margin = new MarginPadding { Horizontal = 6f, Vertical = 2f },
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
                    Height = 2f,
                    Colour = ColourInfo.GradientHorizontal(accent.Opacity(0.75f), accent.Opacity(0.15f)),
                },
                new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Padding = new MarginPadding { Horizontal = 14f, Top = 12f, Bottom = 10f },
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
                                            Font = OsuFont.Torus.With(size: 15.5f, weight: FontWeight.Bold),
                                            Colour = ToriiCollectionsPalette.TextPrimary,
                                            MaxWidth = 240f,
                                        },
                                        new Container
                                        {
                                            Anchor = Anchor.CentreRight,
                                            Origin = Anchor.CentreRight,
                                            AutoSizeAxes = Axes.Both,
                                            Masking = true,
                                            CornerRadius = 5f,
                                            Children = new Drawable[]
                                            {
                                                new Box { RelativeSizeAxes = Axes.Both, Colour = accent.Opacity(0.16f) },
                                                new OsuSpriteText
                                                {
                                                    Text = ToriiCollectionsPalette.FormatRulesetDisplayName(Collection.Ruleset),
                                                    Font = OsuFont.Torus.With(size: 10f, weight: FontWeight.Bold),
                                                    Colour = accent,
                                                    Margin = new MarginPadding { Horizontal = 7f, Vertical = 2f },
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
                                    Font = OsuFont.Torus.With(size: 11f, weight: FontWeight.Medium),
                                    Colour = ToriiCollectionsPalette.TextMuted,
                                    MaxWidth = 310f,
                                },
                                // Description snippet
                                new TruncatingSpriteText
                                {
                                    Text = string.IsNullOrWhiteSpace(Collection.Description)
                                        ? $"{Collection.BeatmapCount} beatmaps across {Math.Max(1, Collection.BeatmapSetCount)} sets"
                                        : Collection.Description,
                                    Font = OsuFont.Torus.With(size: 12f),
                                    Colour = ToriiCollectionsPalette.TextSecondary,
                                    MaxWidth = 320f,
                                },
                                // SR Histogram
                                new StarRatingHistogram(Collection.StarHistogram)
                                {
                                    RelativeSizeAxes = Axes.X,
                                    Height = 18f,
                                    Margin = new MarginPadding { Top = 2f },
                                },
                                tagsFlow,
                            },
                        },
                        // Bottom metrics row with hairline separator + mini cover preview strip
                        new Container
                        {
                            Anchor = Anchor.BottomLeft,
                            Origin = Anchor.BottomLeft,
                            RelativeSizeAxes = Axes.X,
                            Height = 28f,
                            Children = new Drawable[]
                            {
                                new Box
                                {
                                    RelativeSizeAxes = Axes.X,
                                    Height = 1f,
                                    Colour = ToriiCollectionsPalette.DividerLine,
                                },
                                new FillFlowContainer
                                {
                                    Anchor = Anchor.BottomLeft,
                                    Origin = Anchor.BottomLeft,
                                    AutoSizeAxes = Axes.Both,
                                    Direction = FillDirection.Horizontal,
                                    Spacing = new Vector2(8f, 0),
                                    Children = new Drawable[]
                                    {
                                        new ToriiCollectionCoverStrip(Collection.CoverSetIds, new Vector2(30f, 18f), maxCovers: 3, cornerRadius: 4f)
                                        {
                                            Anchor = Anchor.CentreLeft,
                                            Origin = Anchor.CentreLeft,
                                        },
                                        new OsuSpriteText
                                        {
                                            Anchor = Anchor.CentreLeft,
                                            Origin = Anchor.CentreLeft,
                                            Text = $"{Collection.BeatmapCount} maps  ({Math.Max(1, Collection.BeatmapSetCount)} sets)",
                                            Font = OsuFont.Torus.With(size: 11f, weight: FontWeight.SemiBold),
                                            Colour = ToriiCollectionsPalette.TextSecondary,
                                        },
                                    },
                                },
                                new FillFlowContainer
                                {
                                    Anchor = Anchor.BottomRight,
                                    Origin = Anchor.BottomRight,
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
                    Font = OsuFont.Torus.With(size: 11f, weight: FontWeight.SemiBold),
                    Colour = colour,
                },
            },
        };

        protected override bool OnHover(HoverEvent e)
        {
            Color4 accent = ToriiCollectionsPalette.GetRulesetAccent(Collection.Ruleset);
            cardBg.FadeColour(ToriiCollectionsPalette.SurfaceCardHover, 140, Easing.OutQuint);
            BorderColour = accent.Opacity(0.55f);
            accentStripe.FadeColour(ColourInfo.GradientHorizontal(accent, accent.Opacity(0.35f)), 140, Easing.OutQuint);
            this.ScaleTo(1.012f, 180, Easing.OutQuint);
            return base.OnHover(e);
        }

        protected override void OnHoverLost(HoverLostEvent e)
        {
            Color4 accent = ToriiCollectionsPalette.GetRulesetAccent(Collection.Ruleset);
            cardBg.FadeColour(ToriiCollectionsPalette.SurfaceCard, 180, Easing.OutQuint);
            BorderColour = ToriiCollectionsPalette.BorderSubtle;
            accentStripe.FadeColour(ColourInfo.GradientHorizontal(accent.Opacity(0.75f), accent.Opacity(0.15f)), 180, Easing.OutQuint);
            this.ScaleTo(1f, 200, Easing.OutQuint);
            base.OnHoverLost(e);
        }
    }

    /// <summary>
    /// Live dark-glass bottom queue bar displayed while downloading missing beatmapsets for a collection.
    /// </summary>
    internal partial class ToriiCollectionDownloadBar : CompositeDrawable
    {
        [Resolved]
        private ToriiCollectionDownloadManager downloadManager { get; set; } = null!;

        private OsuSpriteText titleText = null!;
        private OsuSpriteText statusText = null!;
        private Box progressFill = null!;
        private ToriiCollectionButton openReportButton = null!;
        private ToriiCollectionButton pauseButton = null!;
        private ToriiCollectionButton retryButton = null!;
        private ToriiCollectionButton cancelButton = null!;
        private IconButton dismissButton = null!;

        public ToriiCollectionDownloadBar()
        {
            RelativeSizeAxes = Axes.X;
            Height = 56f;
            Masking = true;
            CornerRadius = ToriiCollectionsPalette.CornerCard;
            BorderThickness = 1f;
            BorderColour = ToriiCollectionsPalette.AccentPrimary.Opacity(0.35f);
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
                    Colour = Color4.Black.Opacity(0.38f),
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
                                    Font = OsuFont.Torus.With(size: 13f, weight: FontWeight.Bold),
                                    Colour = ToriiCollectionsPalette.TextPrimary,
                                },
                                statusText = new TruncatingSpriteText
                                {
                                    Font = OsuFont.Torus.With(size: 11f, weight: FontWeight.Medium),
                                    Colour = ToriiCollectionsPalette.TextSecondary,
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
                                openReportButton = new ToriiCollectionButton("Open Failed List", ToriiCollectionsPalette.AccentPrimary, primary: false, icon: FontAwesome.Solid.FileAlt, height: 26f, fontSize: 11f, horizontalPadding: 9f)
                                {
                                    Anchor = Anchor.CentreLeft,
                                    Origin = Anchor.CentreLeft,
                                    Alpha = 0f,
                                    TooltipText = "Open the saved text list of unavailable beatmaps",
                                    Action = () => downloadManager.OpenLastFailedReport(),
                                },
                                retryButton = new ToriiCollectionButton("Retry Failed", ToriiCollectionsPalette.AccentAmber, primary: false, icon: FontAwesome.Solid.Redo, height: 26f, fontSize: 11f, horizontalPadding: 9f)
                                {
                                    Anchor = Anchor.CentreLeft,
                                    Origin = Anchor.CentreLeft,
                                    Alpha = 0f,
                                    Action = () => downloadManager.RetryFailed(),
                                },
                                pauseButton = new ToriiCollectionButton("Pause", ToriiCollectionsPalette.AccentPrimary, primary: false, icon: FontAwesome.Solid.Pause, height: 26f, fontSize: 11f, horizontalPadding: 9f)
                                {
                                    Anchor = Anchor.CentreLeft,
                                    Origin = Anchor.CentreLeft,
                                    Action = () => downloadManager.TogglePause(),
                                },
                                cancelButton = new ToriiCollectionButton("Cancel", ToriiCollectionsPalette.AccentDanger, primary: false, icon: FontAwesome.Solid.Times, height: 26f, fontSize: 11f, horizontalPadding: 9f)
                                {
                                    Anchor = Anchor.CentreLeft,
                                    Origin = Anchor.CentreLeft,
                                    Action = () => downloadManager.CancelQueue(),
                                },
                                dismissButton = new IconButton
                                {
                                    Anchor = Anchor.CentreLeft,
                                    Origin = Anchor.CentreLeft,
                                    Size = new Vector2(26f),
                                    Icon = FontAwesome.Solid.Times,
                                    IconScale = new Vector2(0.65f),
                                    IconColour = Color4.White.Opacity(0.55f),
                                    IconHoverColour = Color4.White,
                                    TooltipText = "Dismiss",
                                    Alpha = 0f,
                                    Action = () => downloadManager.DismissFinishedBanner(),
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

            if (downloadManager.IsActive)
            {
                statusText.Text = downloadManager.FailedSets > 0
                    ? $"{downloadManager.CurrentStatusText}  ({downloadManager.FailedSets} unavailable)"
                    : downloadManager.CurrentStatusText;
            }
            else if (!string.IsNullOrEmpty(downloadManager.LastFailedReportRelativePath))
            {
                statusText.Text = $"{downloadManager.CurrentStatusText}  -  saved to {downloadManager.LastFailedReportRelativePath}";
            }
            else
            {
                statusText.Text = downloadManager.CurrentStatusText;
            }

            progressFill.ResizeWidthTo(downloadManager.Progress, 200, Easing.OutQuint);
            progressFill.FadeColour(
                !downloadManager.IsActive && downloadManager.HasFailedSets
                    ? ToriiCollectionsPalette.AccentAmber
                    : (downloadManager.IsPaused ? ToriiCollectionsPalette.AccentAmber : ToriiCollectionsPalette.AccentPrimary),
                150);

            bool finishedWithFailures = !downloadManager.IsActive && downloadManager.HasFailedSets;
            pauseButton.Alpha = downloadManager.IsActive ? 1f : 0f;
            pauseButton.Label = downloadManager.IsPaused ? "Resume" : "Pause";
            pauseButton.Icon = downloadManager.IsPaused ? FontAwesome.Solid.Play : FontAwesome.Solid.Pause;

            cancelButton.Alpha = downloadManager.IsActive ? 1f : 0f;
            openReportButton.Alpha = finishedWithFailures && !string.IsNullOrEmpty(downloadManager.LastFailedReportFullPath) ? 1f : 0f;
            retryButton.Alpha = finishedWithFailures ? 1f : 0f;
            dismissButton.Alpha = finishedWithFailures ? 1f : 0f;
        }

        protected override void Dispose(bool isDisposing)
        {
            if (downloadManager != null)
                downloadManager.StateChanged -= refresh;
            base.Dispose(isDisposing);
        }
    }

    /// <summary>
    /// Built-in dark-glass file picker modal for selecting .osdb or collection.db files without leaving Torii.
    /// Provides its own <see cref="OverlayColourProvider"/> so <see cref="OsuFileSelector"/> always resolves cleanly.
    /// </summary>
    internal partial class ToriiCollectionFilePickerModal : CompositeDrawable
    {
        [Cached]
        private readonly OverlayColourProvider colourProvider = new OverlayColourProvider(OverlayColourScheme.Blue);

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
                new ClickableBackdrop(onClose),
                new ModalCardContainer
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    RelativeSizeAxes = Axes.Both,
                    Size = new Vector2(0.88f, 0.86f),
                    Masking = true,
                    CornerRadius = ToriiCollectionsPalette.CornerPanel,
                    CornerExponent = BriefingTheme.SquircleExponent,
                    BorderThickness = 1f,
                    BorderColour = ToriiCollectionsPalette.BorderGlass,
                    EdgeEffect = new EdgeEffectParameters
                    {
                        Type = EdgeEffectType.Shadow,
                        Colour = Color4.Black.Opacity(0.45f),
                        Radius = 24f,
                        Offset = new Vector2(0, 6f),
                        Roundness = 6f,
                    },
                    Children = new Drawable[]
                    {
                        new GlassBackdrop
                        {
                            RelativeSizeAxes = Axes.Both,
                            TintColour = ToriiCollectionsPalette.ModalGlassTint,
                            BlurSigma = 4.0f,
                        },
                        new Box
                        {
                            RelativeSizeAxes = Axes.X,
                            Height = 48f,
                            Colour = ColourInfo.GradientVertical(Color4.White.Opacity(0.055f), Color4.White.Opacity(0f)),
                        },
                        new GridContainer
                        {
                            RelativeSizeAxes = Axes.Both,
                            RowDimensions = new[]
                            {
                                new Dimension(GridSizeMode.Absolute, 52f),
                                new Dimension(GridSizeMode.Absolute, 1f),
                                new Dimension(),
                            },
                            Content = new[]
                            {
                                new Drawable[]
                                {
                                    new Container
                                    {
                                        RelativeSizeAxes = Axes.Both,
                                        Padding = new MarginPadding { Horizontal = 18f },
                                        Children = new Drawable[]
                                        {
                                            new FillFlowContainer
                                            {
                                                Anchor = Anchor.CentreLeft,
                                                Origin = Anchor.CentreLeft,
                                                AutoSizeAxes = Axes.Both,
                                                Direction = FillDirection.Horizontal,
                                                Spacing = new Vector2(10f, 0),
                                                Children = new Drawable[]
                                                {
                                                    new SpriteIcon
                                                    {
                                                        Anchor = Anchor.CentreLeft,
                                                        Origin = Anchor.CentreLeft,
                                                        Size = new Vector2(15f),
                                                        Icon = FontAwesome.Solid.FileImport,
                                                        Colour = ToriiCollectionsPalette.AccentSuccess,
                                                    },
                                                    new OsuSpriteText
                                                    {
                                                        Anchor = Anchor.CentreLeft,
                                                        Origin = Anchor.CentreLeft,
                                                        Text = "Select a .osdb or collection.db file (or drag & drop onto Torii)",
                                                        Font = OsuFont.Torus.With(size: 14.5f, weight: FontWeight.SemiBold),
                                                        Colour = ToriiCollectionsPalette.TextPrimary,
                                                    },
                                                },
                                            },
                                            new IconButton
                                            {
                                                Anchor = Anchor.CentreRight,
                                                Origin = Anchor.CentreRight,
                                                Size = new Vector2(30f),
                                                Icon = FontAwesome.Solid.Times,
                                                IconScale = new Vector2(0.7f),
                                                IconColour = Color4.White.Opacity(0.65f),
                                                IconHoverColour = Color4.White,
                                                TooltipText = "Close",
                                                Action = onClose,
                                            },
                                        },
                                    },
                                },
                                new Drawable[]
                                {
                                    new Box
                                    {
                                        RelativeSizeAxes = Axes.Both,
                                        Colour = ToriiCollectionsPalette.DividerLine,
                                    },
                                },
                                new Drawable[]
                                {
                                    new Container
                                    {
                                        RelativeSizeAxes = Axes.Both,
                                        Padding = new MarginPadding(10f),
                                        Child = new Container
                                        {
                                            RelativeSizeAxes = Axes.Both,
                                            Masking = true,
                                            CornerRadius = ToriiCollectionsPalette.CornerControl,
                                            Child = selector = new OsuFileSelector(validFileExtensions: new[] { ".osdb", ".db" })
                                            {
                                                RelativeSizeAxes = Axes.Both,
                                            },
                                        },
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
                    string selectedPath = file.NewValue.FullName;
                    Schedule(() =>
                    {
                        onFileSelected(selectedPath);
                        onClose();
                    });
                }
            });
        }

        private partial class ClickableBackdrop : CompositeDrawable
        {
            private readonly Action onClick;

            public ClickableBackdrop(Action onClick)
            {
                this.onClick = onClick;
                RelativeSizeAxes = Axes.Both;
                InternalChild = new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = Color4.Black.Opacity(0.60f),
                };
            }

            protected override bool OnClick(ClickEvent e)
            {
                onClick();
                return true;
            }

            protected override bool OnMouseDown(MouseDownEvent e) => true;
        }

        private partial class ModalCardContainer : Container
        {
            protected override bool OnClick(ClickEvent e) => true;
            protected override bool OnMouseDown(MouseDownEvent e) => true;
        }
    }
}
