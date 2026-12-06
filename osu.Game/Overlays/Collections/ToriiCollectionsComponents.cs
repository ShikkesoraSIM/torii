// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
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
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Drawables;
using osu.Game.Collections;
using osu.Game.Graphics;
using osu.Game.Graphics.Backdrops;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Online.API.Requests;
using osu.Game.Overlays.ToriiBriefing;
using osu.Game.Rulesets;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Overlays.Collections
{
    internal static class ToriiCollectionsPalette
    {
        // Matches PointsEarnedCard dark frosted glass material with clean circular corners.
        public static readonly Color4 GlassTint = new Color4(12, 14, 22, 210);
        public static readonly Color4 ModalGlassTint = new Color4(10, 12, 20, 228);
        public const float GlassBlurSigma = 3.5f;
        public const float CornerPanel = 14f;
        public const float CornerCard = 12f;
        public const float CornerControl = 8f;
        public const float Smoothness = 1.5f;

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
    /// Reusable lightweight Apple-like motion primitives (pure GPU transforms, zero framebuffers).
    /// </summary>
    internal static class ToriiCollectionsMotion
    {
        public static void AnimateViewEnter(Drawable view, bool forward = true)
        {
            view.Anchor = Anchor.Centre;
            view.Origin = Anchor.Centre;
            view.FadeInFromZero(160, Easing.OutCubic);
            view.ScaleTo(forward ? 0.986f : 1.008f).ScaleTo(1f, 220, Easing.OutExpo);
            view.MoveToY(forward ? 8f : -4f).MoveToY(0f, 220, Easing.OutExpo);
        }

        public static void AnimateModalEnter(Drawable backdrop, Drawable card)
        {
            backdrop.FadeInFromZero(160, Easing.OutQuint);
            card.FadeInFromZero(170, Easing.OutQuint);
            card.ScaleTo(0.96f).ScaleTo(1f, 240, Easing.OutExpo);
        }
    }

    /// <summary>
    /// Groups multiple difficulties belonging to the same beatmapset into a single row with min/max SR bounds.
    /// </summary>
    internal sealed class ToriiBeatmapSetGroup
    {
        public int BeatmapSetId { get; }
        public List<APIToriiCollectionItem> Items { get; }
        public APIToriiCollectionItem Primary { get; }
        public double MinStars { get; }
        public double MaxStars { get; }
        public double Bpm { get; }

        public ToriiBeatmapSetGroup(int beatmapSetId, List<APIToriiCollectionItem> items)
        {
            BeatmapSetId = beatmapSetId;
            Items = items.OrderBy(i => i.Stars).ThenBy(i => i.Version, StringComparer.OrdinalIgnoreCase).ToList();
            Primary = Items.FirstOrDefault(i => !string.IsNullOrWhiteSpace(i.Title)) ?? Items[0];

            var rated = Items.Where(i => i.Stars > 0).Select(i => i.Stars).ToList();
            MinStars = rated.Count > 0 ? rated.Min() : 0;
            MaxStars = rated.Count > 0 ? rated.Max() : 0;
            Bpm = Items.Where(i => i.Bpm >= 20 && i.Bpm <= 1000).Select(i => i.Bpm).FirstOrDefault();
        }

        public static List<ToriiBeatmapSetGroup> GroupItemsBySet(IReadOnlyList<APIToriiCollectionItem> items)
        {
            var result = new List<ToriiBeatmapSetGroup>();
            var setBuckets = new Dictionary<int, List<APIToriiCollectionItem>>();
            var orderedEntries = new List<(int SetId, APIToriiCollectionItem? Single)>();

            foreach (var item in items)
            {
                if (item.BeatmapSetId > 0)
                {
                    if (!setBuckets.TryGetValue(item.BeatmapSetId, out var bucket))
                    {
                        bucket = new List<APIToriiCollectionItem>();
                        setBuckets[item.BeatmapSetId] = bucket;
                        orderedEntries.Add((item.BeatmapSetId, null));
                    }
                    bucket.Add(item);
                }
                else
                {
                    orderedEntries.Add((0, item));
                }
            }

            foreach (var (setId, single) in orderedEntries)
            {
                if (setId > 0)
                    result.Add(new ToriiBeatmapSetGroup(setId, setBuckets[setId]));
                else if (single != null)
                    result.Add(new ToriiBeatmapSetGroup(0, new List<APIToriiCollectionItem> { single }));
            }

            return result;
        }
    }

    /// <summary>
    /// Pixel-perfect Multiplayer Lounge dual star-rating "yin-yang" capsule using native <see cref="StarRatingDisplay"/>
    /// inside a cached <see cref="BufferedContainer"/> + <see cref="CircularContainer"/> with exact colour-matched halves.
    /// Renders a clean single pill for 1 difficulty or an interlocking dual-SR pill for multi-diff beatmapsets.
    /// </summary>
    internal partial class ToriiStarRatingRangePill : CompositeDrawable
    {
        private readonly double minStars;
        private readonly double maxStars;
        private BufferedContainer? bufferedContent;

        public ToriiStarRatingRangePill(double minStars, double maxStars, float height = 22f)
        {
            this.minStars = minStars;
            this.maxStars = maxStars;
            AutoSizeAxes = Axes.Both;
        }

        [BackgroundDependencyLoader]
        private void load(OsuColour colours)
        {
            if (maxStars <= 0)
            {
                InternalChild = new CircularContainer
                {
                    AutoSizeAxes = Axes.X,
                    Height = 20f,
                    Masking = true,
                    BorderThickness = 1f,
                    BorderColour = Color4.White.Opacity(0.10f),
                    Children = new Drawable[]
                    {
                        new Box { RelativeSizeAxes = Axes.Both, Colour = Color4.White.Opacity(0.06f) },
                        new OsuSpriteText
                        {
                            Anchor = Anchor.Centre,
                            Origin = Anchor.Centre,
                            Text = "--",
                            Font = OsuFont.Torus.With(size: 11f, weight: FontWeight.Bold),
                            Colour = ToriiCollectionsPalette.TextMuted,
                            Margin = new MarginPadding { Horizontal = 12f },
                        },
                    },
                };
                return;
            }

            double lo = minStars > 0 ? minStars : maxStars;
            bool isRange = minStars > 0 && Math.Abs(Math.Round(maxStars, 2) - Math.Round(minStars, 2)) >= 0.01;

            if (!isRange)
            {
                InternalChild = new StarRatingDisplay(new StarDifficulty(maxStars, 0), StarRatingDisplaySize.Range);
                return;
            }

            Color4 minCol = colours.ForStarDifficulty(lo);
            Color4 maxCol = colours.ForStarDifficulty(maxStars);

            // Pixel-perfect match to Multiplayer Lounge StarRatingRangeDisplay:
            // identical solid minCol/maxCol backing halves + native StarRatingDisplay pills inside a cached framebuffer.
            InternalChild = new CircularContainer
            {
                AutoSizeAxes = Axes.Both,
                Masking = true,
                Padding = new MarginPadding(-0.1f),
                Child = bufferedContent = new BufferedContainer(pixelSnapping: true, cachedFrameBuffer: true)
                {
                    AutoSizeAxes = Axes.Both,
                    Children = new Drawable[]
                    {
                        new Box
                        {
                            Anchor = Anchor.TopCentre,
                            Origin = Anchor.TopCentre,
                            RelativeSizeAxes = Axes.Both,
                            Size = new Vector2(1, 0.5f),
                            Colour = minCol,
                        },
                        new Box
                        {
                            Anchor = Anchor.BottomCentre,
                            Origin = Anchor.BottomCentre,
                            RelativeSizeAxes = Axes.Both,
                            Size = new Vector2(1, 0.5f),
                            Colour = maxCol,
                        },
                        new FillFlowContainer
                        {
                            AutoSizeAxes = Axes.Both,
                            Direction = FillDirection.Horizontal,
                            Children = new Drawable[]
                            {
                                new StarRatingDisplay(new StarDifficulty(lo, 0), StarRatingDisplaySize.Range),
                                new StarRatingDisplay(new StarDifficulty(maxStars, 0), StarRatingDisplaySize.Range),
                            },
                        },
                    },
                },
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            bufferedContent?.ForceRedraw();
        }
    }

    /// <summary>
    /// Full-bleed widescreen collection banner surface (custom uploaded banner, local preview, or beatmapset cover.jpg)
    /// with silky dark glass scrim. Intentionally does NOT set Masking=true so the parent rounded card's CornerRadius clips it cleanly!
    /// </summary>
    internal partial class ToriiCollectionBannerSurface : Container
    {
        public ToriiCollectionBannerSurface(
            string? bannerUrl,
            int fallbackBeatmapSetId,
            string? localFilePath = null,
            float topScrimAlpha = 0.50f,
            float bottomScrimAlpha = 0.88f,
            bool lazyLoad = true)
        {
            RelativeSizeAxes = Axes.Both;

            var children = new List<Drawable>();

            bool hasBannerSource = !string.IsNullOrWhiteSpace(localFilePath)
                                   || !string.IsNullOrWhiteSpace(bannerUrl)
                                   || fallbackBeatmapSetId > 0;

            if (hasBannerSource)
            {
                if (lazyLoad)
                {
                    children.Add(new DelayedLoadUnloadWrapper(
                        () => new CachedBannerSprite(bannerUrl, fallbackBeatmapSetId, localFilePath, instantReveal: false),
                        timeBeforeLoad: 25,
                        timeBeforeUnload: 3000)
                    {
                        RelativeSizeAxes = Axes.Both,
                    });
                }
                else
                {
                    children.Add(new DelayedLoadWrapper(
                        () => new CachedBannerSprite(bannerUrl, fallbackBeatmapSetId, localFilePath, instantReveal: true),
                        timeBeforeLoad: 0)
                    {
                        RelativeSizeAxes = Axes.Both,
                    });
                }
            }

            children.Add(new Box
            {
                RelativeSizeAxes = Axes.Both,
                Colour = ColourInfo.GradientVertical(
                    new Color4(12, 14, 22, (byte)Math.Clamp((int)(topScrimAlpha * 255), 0, 255)),
                    new Color4(12, 14, 22, (byte)Math.Clamp((int)(bottomScrimAlpha * 255), 0, 255))),
            });

            Children = children.ToArray();
        }

        [LongRunningLoad]
        private partial class CachedBannerSprite : Sprite
        {
            private readonly string? bannerUrl;
            private readonly int fallbackBeatmapSetId;
            private readonly string? localFilePath;
            private readonly bool instantReveal;

            public CachedBannerSprite(string? bannerUrl, int fallbackBeatmapSetId, string? localFilePath, bool instantReveal)
            {
                this.bannerUrl = bannerUrl;
                this.fallbackBeatmapSetId = fallbackBeatmapSetId;
                this.localFilePath = localFilePath;
                this.instantReveal = instantReveal;
                RelativeSizeAxes = Axes.Both;
                Anchor = Anchor.Centre;
                Origin = Anchor.Centre;
                FillMode = FillMode.Fill;
                Alpha = instantReveal ? 1f : 0f;
            }

            [BackgroundDependencyLoader]
            private void load(ToriiCollectionDownloadManager downloadManager)
            {
                Texture = downloadManager.GetCachedBannerTexture(bannerUrl, fallbackBeatmapSetId, localFilePath);
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();
                if (Texture == null)
                {
                    Alpha = 0f;
                    return;
                }

                if (!instantReveal)
                    this.FadeIn(160, Easing.OutQuint);
            }
        }
    }

    /// <summary>
    /// Renders the native Torii ruleset icon resolved from <see cref="RulesetStore"/> (circles, drums, fruits, keys).
    /// </summary>
    internal partial class ToriiRulesetIconBadge : CompositeDrawable, IHasTooltip
    {
        public LocalisableString TooltipText { get; }

        private readonly string rulesetShortName;
        private readonly float iconSize;
        private readonly Color4 tint;

        public ToriiRulesetIconBadge(string? rulesetShortName, float iconSize = 16f, Color4? tint = null)
        {
            this.rulesetShortName = string.IsNullOrWhiteSpace(rulesetShortName) ? "osu" : rulesetShortName.ToLowerInvariant();
            this.iconSize = iconSize;
            this.tint = tint ?? Color4.White.Opacity(0.75f);
            TooltipText = ToriiCollectionsPalette.FormatRulesetDisplayName(this.rulesetShortName);
            Size = new Vector2(iconSize);
        }

        [BackgroundDependencyLoader(true)]
        private void load(RulesetStore? rulesets)
        {
            Drawable icon;
            if (rulesetShortName == "mixed")
            {
                icon = new SpriteIcon { Icon = FontAwesome.Solid.LayerGroup };
            }
            else
            {
                var info = rulesets?.GetRuleset(rulesetShortName);
                icon = info != null
                    ? info.CreateInstance().CreateIcon()
                    : new SpriteIcon { Icon = FontAwesome.Solid.Circle };
            }

            icon.Anchor = Anchor.Centre;
            icon.Origin = Anchor.Centre;
            icon.RelativeSizeAxes = Axes.Both;
            icon.FillMode = FillMode.Fit;
            icon.Colour = tint;
            InternalChild = icon;
        }
    }

    /// <summary>
    /// Compact segmented icon/text toggle pill used inside dark-glass segmented filter wells.
    /// </summary>
    internal partial class ToriiSegmentedOption : OsuClickableContainer, IHasTooltip
    {
        public LocalisableString TooltipText { get; set; }

        private Box bg = null!;
        private Drawable contentDrawable = null!;
        private bool active;
        private readonly string? label;
        private readonly string? rulesetShortName;
        private readonly float fontSize;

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

        public ToriiSegmentedOption(string? label = null, string? rulesetShortName = null, bool initialActive = false, float height = 26f, float fontSize = 11.5f)
        {
            this.label = label;
            this.rulesetShortName = rulesetShortName;
            this.fontSize = fontSize;
            active = initialActive;

            AutoSizeAxes = string.IsNullOrEmpty(rulesetShortName) ? Axes.X : Axes.None;
            if (!string.IsNullOrEmpty(rulesetShortName))
                Width = 32f;
            Height = height;
            Masking = true;
            CornerRadius = height * 0.5f;
        }

        [BackgroundDependencyLoader(true)]
        private void load(RulesetStore? rulesets)
        {
            if (!string.IsNullOrEmpty(rulesetShortName))
            {
                var info = rulesets?.GetRuleset(rulesetShortName);
                Drawable icon = info != null
                    ? info.CreateInstance().CreateIcon()
                    : new SpriteIcon { Icon = FontAwesome.Solid.Circle };
                icon.Anchor = Anchor.Centre;
                icon.Origin = Anchor.Centre;
                icon.Size = new Vector2(15f);
                icon.FillMode = FillMode.Fit;
                contentDrawable = icon;
            }
            else
            {
                contentDrawable = new OsuSpriteText
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Text = label ?? string.Empty,
                    Font = OsuFont.Torus.With(size: fontSize, weight: FontWeight.SemiBold),
                    Margin = new MarginPadding { Horizontal = 10f },
                };
            }

            Children = new Drawable[]
            {
                bg = new Box { RelativeSizeAxes = Axes.Both },
                contentDrawable,
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            updateVisuals(instant: true);
        }

        protected override bool OnHover(HoverEvent e)
        {
            updateVisuals();
            return base.OnHover(e);
        }

        protected override void OnHoverLost(HoverLostEvent e)
        {
            updateVisuals();
            base.OnHoverLost(e);
        }

        private void updateVisuals(bool instant = false)
        {
            if (!IsLoaded)
                return;

            double dur = instant ? 0 : 120;
            bg.FadeColour(
                active ? Color4.White.Opacity(IsHovered ? 0.17f : 0.13f) : (IsHovered ? Color4.White.Opacity(0.06f) : Color4.White.Opacity(0f)),
                dur,
                Easing.OutQuint);
            contentDrawable.FadeColour(
                active ? Color4.White : (IsHovered ? Color4.White.Opacity(0.88f) : Color4.White.Opacity(0.54f)),
                dur,
                Easing.OutQuint);
        }
    }

    /// <summary>
    /// Lazy-loaded, disk-cached beatmapset cover thumbnail with dark frosted fallback icon.
    /// Off-screen instances unload automatically via DelayedLoadUnloadWrapper so 400+ row lists stay lightweight.
    /// </summary>
    internal partial class ToriiBeatmapCoverThumbnail : Container
    {
        public ToriiBeatmapCoverThumbnail(int beatmapSetId, Vector2 size, float cornerRadius = 6f, bool showFallbackIcon = true)
        {
            Size = size;
            Masking = true;
            CornerRadius = cornerRadius;
            BorderThickness = showFallbackIcon ? 1f : 0f;
            BorderColour = Color4.White.Opacity(beatmapSetId > 0 ? 0.11f : 0.08f);

            var children = new System.Collections.Generic.List<Drawable>();
            if (showFallbackIcon)
            {
                children.Add(new Box { RelativeSizeAxes = Axes.Both, Colour = Color4.White.Opacity(beatmapSetId > 0 ? 0.055f : 0.042f) });
                children.Add(new SpriteIcon
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Size = new Vector2(Math.Clamp(size.Y * 0.40f, 9f, 14f)),
                    Icon = FontAwesome.Solid.Music,
                    Colour = Color4.White.Opacity(0.26f),
                });
            }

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
    /// Clean, game-native frosted dark-glass Explore card for a Torii Collection:
    /// subtle atmospheric cover art fade, native ruleset icon, SR histogram, and cached mini covers.
    /// </summary>
    internal partial class ToriiCollectionCard : OsuClickableContainer
    {
        public readonly APIToriiCollection Collection;

        private Box cardBg = null!;
        private Box hoverSheen = null!;

        public ToriiCollectionCard(APIToriiCollection collection, Action<APIToriiCollection> onOpen)
        {
            Collection = collection;
            Anchor = Anchor.Centre;
            Origin = Anchor.Centre;
            RelativeSizeAxes = Axes.X;
            Height = 164f;
            Masking = true;
            CornerRadius = ToriiCollectionsPalette.CornerCard;
            MaskingSmoothness = ToriiCollectionsPalette.Smoothness;
            BorderThickness = 1f;
            BorderColour = ToriiCollectionsPalette.BorderSubtle;
            Action = () => onOpen(collection);
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            var metaParts = new System.Collections.Generic.List<string> { $"by {Collection.AuthorUsername}" };
            if (Collection.MaxStars > 0)
                metaParts.Add($"{Collection.MinStars:0.0}* - {Collection.MaxStars:0.0}*");
            if (Collection.MaxBpm > 0)
                metaParts.Add($"{Collection.MinBpm:0}-{Collection.MaxBpm:0} BPM");

            string metaLine = string.Join("  /  ", metaParts);
            bool hasDescription = !string.IsNullOrWhiteSpace(Collection.Description);
            bool hasTags = Collection.Tags != null && Collection.Tags.Count > 0;
            bool hasStars = Collection.StarHistogram != null && Collection.StarHistogram.Any(c => c > 0);
            int heroSetId = Collection.CoverSetIds != null && Collection.CoverSetIds.Length > 0 ? Collection.CoverSetIds[0] : 0;

            var bodyChildren = new System.Collections.Generic.List<Drawable>
            {
                // Top row: Title + native Ruleset Icon (responsive width, never overlaps icon)
                new Container
                {
                    RelativeSizeAxes = Axes.X,
                    Height = 22f,
                    Children = new Drawable[]
                    {
                        new Container
                        {
                            RelativeSizeAxes = Axes.Both,
                            Padding = new MarginPadding { Right = 26f },
                            Child = new TruncatingSpriteText
                            {
                                Anchor = Anchor.CentreLeft,
                                Origin = Anchor.CentreLeft,
                                RelativeSizeAxes = Axes.X,
                                Text = Collection.Name,
                                Font = OsuFont.Torus.With(size: 16f, weight: FontWeight.Bold),
                                Colour = ToriiCollectionsPalette.TextPrimary,
                            },
                        },
                        new ToriiRulesetIconBadge(Collection.Ruleset, iconSize: 18f, tint: Color4.White.Opacity(0.76f))
                        {
                            Anchor = Anchor.CentreRight,
                            Origin = Anchor.CentreRight,
                        },
                    },
                },
                // Author / SR / BPM single quiet line
                new TruncatingSpriteText
                {
                    RelativeSizeAxes = Axes.X,
                    Text = metaLine,
                    Font = OsuFont.Torus.With(size: 11.5f, weight: FontWeight.Medium),
                    Colour = ToriiCollectionsPalette.TextMuted,
                },
            };

            if (hasDescription)
            {
                bodyChildren.Add(new TruncatingSpriteText
                {
                    RelativeSizeAxes = Axes.X,
                    Text = Collection.Description,
                    Font = OsuFont.Torus.With(size: 12f),
                    Colour = ToriiCollectionsPalette.TextSecondary,
                });
            }

            if (hasStars)
            {
                bodyChildren.Add(new StarRatingHistogram(Collection.StarHistogram)
                {
                    RelativeSizeAxes = Axes.X,
                    Height = hasDescription ? 18f : 24f,
                    Margin = new MarginPadding { Top = 4f },
                });
            }

            if (hasTags)
            {
                bodyChildren.Add(new TruncatingSpriteText
                {
                    RelativeSizeAxes = Axes.X,
                    Text = string.Join("   ", Collection.Tags.Take(5).Select(t => $"#{t}")),
                    Font = OsuFont.Torus.With(size: 10.5f, weight: FontWeight.Medium),
                    Colour = ToriiCollectionsPalette.TextMuted,
                });
            }

            cardBg = new Box
            {
                RelativeSizeAxes = Axes.Both,
                Colour = ToriiCollectionsPalette.SurfaceCard,
            };

            var layers = new System.Collections.Generic.List<Drawable> { cardBg };

            if (!string.IsNullOrWhiteSpace(Collection.BannerUrl) || heroSetId > 0)
            {
                layers.Add(new ToriiCollectionBannerSurface(
                    Collection.BannerUrl,
                    heroSetId,
                    topScrimAlpha: 0.50f,
                    bottomScrimAlpha: 0.90f));
            }

            layers.Add(hoverSheen = new Box
            {
                RelativeSizeAxes = Axes.Both,
                Colour = Color4.White,
                Alpha = 0f,
            });

            layers.Add(new Container
            {
                RelativeSizeAxes = Axes.Both,
                Padding = new MarginPadding { Horizontal = 15f, Top = 13f, Bottom = 11f },
                Children = new Drawable[]
                {
                    new FillFlowContainer
                    {
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                        Direction = FillDirection.Vertical,
                        Spacing = new Vector2(0, 5f),
                        Children = bodyChildren.ToArray(),
                    },
                    // Bottom metrics footer
                    new Container
                    {
                        Anchor = Anchor.BottomLeft,
                        Origin = Anchor.BottomLeft,
                        RelativeSizeAxes = Axes.X,
                        Height = 30f,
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
                                    new ToriiCollectionCoverStrip(Collection.CoverSetIds, new Vector2(36f, 21f), maxCovers: 3, cornerRadius: 4f)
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
                                    createStatBadge(FontAwesome.Solid.Download, Collection.Downloads.ToString(), ToriiCollectionsPalette.TextSecondary),
                                },
                            },
                        },
                    },
                },
            });

            Children = layers.ToArray();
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
            cardBg.FadeColour(ToriiCollectionsPalette.SurfaceCardHover, 140, Easing.OutQuint);
            hoverSheen.FadeTo(0.055f, 140, Easing.OutQuint);
            BorderColour = Color4.White.Opacity(0.24f);
            this.ScaleTo(1.008f, 180, Easing.OutQuint);
            return base.OnHover(e);
        }

        protected override void OnHoverLost(HoverLostEvent e)
        {
            cardBg.FadeColour(ToriiCollectionsPalette.SurfaceCard, 180, Easing.OutQuint);
            hoverSheen.FadeOut(180, Easing.OutQuint);
            BorderColour = ToriiCollectionsPalette.BorderSubtle;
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
    /// Built-in dark-glass file picker modal for selecting .osdb / collection.db or custom banner images without leaving Torii.
    /// Provides its own <see cref="OverlayColourProvider"/> so <see cref="OsuFileSelector"/> always resolves cleanly.
    /// </summary>
    internal partial class ToriiCollectionFilePickerModal : CompositeDrawable
    {
        [Cached]
        private readonly OverlayColourProvider colourProvider = new OverlayColourProvider(OverlayColourScheme.Blue);

        private readonly Action<string> onFileSelected;
        private readonly Action onClose;
        private readonly string title;
        private readonly string[] validExtensions;
        private readonly IconUsage headerIcon;

        private Drawable backdrop = null!;
        private Drawable modalCard = null!;

        public ToriiCollectionFilePickerModal(
            Action<string> onFileSelected,
            Action onClose,
            string title = "Select a .osdb or collection.db file (or drag & drop onto Torii)",
            string[]? validExtensions = null,
            IconUsage? headerIcon = null)
        {
            this.onFileSelected = onFileSelected;
            this.onClose = onClose;
            this.title = title;
            this.validExtensions = validExtensions ?? new[] { ".osdb", ".db" };
            this.headerIcon = headerIcon ?? FontAwesome.Solid.FileImport;

            RelativeSizeAxes = Axes.Both;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            OsuFileSelector selector;

            InternalChildren = new Drawable[]
            {
                backdrop = new ClickableBackdrop(onClose),
                modalCard = new ModalCardContainer
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    RelativeSizeAxes = Axes.Both,
                    Size = new Vector2(0.88f, 0.86f),
                    Masking = true,
                    CornerRadius = ToriiCollectionsPalette.CornerPanel,
                    MaskingSmoothness = ToriiCollectionsPalette.Smoothness,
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
                                                        Icon = headerIcon,
                                                        Colour = ToriiCollectionsPalette.AccentSuccess,
                                                    },
                                                    new OsuSpriteText
                                                    {
                                                        Anchor = Anchor.CentreLeft,
                                                        Origin = Anchor.CentreLeft,
                                                        Text = title,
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
                                            Child = selector = new OsuFileSelector(validFileExtensions: validExtensions)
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
                    onFileSelected(selectedPath);
                    onClose();
                }
            });
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            ToriiCollectionsMotion.AnimateModalEnter(backdrop, modalCard);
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
