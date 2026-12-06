// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Effects;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input.Events;
using osu.Game.Configuration;
using osu.Game.Graphics;
using osu.Game.Graphics.Backdrops;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Overlays.ToriiBriefing
{
    internal partial class BriefingWelcomePanel : CompositeDrawable
    {
        private static readonly Color4 glass_tint = new Color4(12, 14, 22, 210);
        private static readonly Color4 surface_card = Color4.White.Opacity(0.048f);
        private static readonly Color4 surface_card_hover = Color4.White.Opacity(0.095f);
        private static readonly Color4 border_glass = Color4.White.Opacity(0.14f);
        private static readonly Color4 border_subtle = Color4.White.Opacity(0.09f);
        private static readonly Color4 divider_line = Color4.White.Opacity(0.08f);

        [Resolved(canBeNull: true)]
        private OsuConfigManager config { get; set; }

        private readonly TruncatingSpriteText heading;
        private readonly OsuTextFlowContainer summary;
        private readonly TruncatingSpriteText context;
        private readonly GridContainer stats;
        private readonly Container header;
        private readonly FillFlowContainer updates;
        private readonly OsuScrollContainer scroll;
        private readonly BriefingGlassButton detailsButton;
        private readonly Action<int> openBeatmap;
        private readonly HashSet<string> expandedGroups = new HashSet<string>();
        private BriefingDigest digest;
        private bool expanded;
        private float desiredHeight = 340;
        private Vector2 lastAvailable;
        private float lastDesired;

        internal bool IsQuiet => digest?.IsQuiet ?? true;
        internal bool DetailsExpanded => expanded;
        internal int VisibleUpdateCount => updates.Count;
        internal bool IsGroupExpanded(string title) => expandedGroups.Contains(title);
        private bool reducedMotion => config?.Get<bool>(OsuSetting.CosmeticsReducedMotion) ?? false;

        public BriefingWelcomePanel(Action dismiss, Action<int> openBeatmap = null)
        {
            this.openBeatmap = openBeatmap;
            Anchor = Anchor.Centre;
            Origin = Anchor.Centre;
            Size = new Vector2(740, 340);
            Masking = true;
            CornerRadius = 18f;
            CornerExponent = BriefingTheme.SquircleExponent;
            MaskingSmoothness = 1.4f;
            BorderThickness = 1f;
            BorderColour = border_glass;
            EdgeEffect = new EdgeEffectParameters
            {
                Type = EdgeEffectType.Shadow,
                Colour = Color4.Black.Opacity(0.42f),
                Radius = 28f,
                Offset = new Vector2(0, 8f),
                Roundness = 6f,
            };

            InternalChildren = new Drawable[]
            {
                new GlassBackdrop
                {
                    RelativeSizeAxes = Axes.Both,
                    TintColour = glass_tint,
                    BlurSigma = 3.5f,
                },
                new Box
                {
                    RelativeSizeAxes = Axes.X,
                    Height = 64f,
                    Colour = ColourInfo.GradientVertical(Color4.White.Opacity(0.055f), Color4.White.Opacity(0f)),
                },
                new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Padding = new MarginPadding { Horizontal = 24f, Vertical = 20f },
                    Child = new GridContainer
                    {
                        RelativeSizeAxes = Axes.Both,
                        RowDimensions = new[]
                        {
                            new Dimension(GridSizeMode.AutoSize),
                            new Dimension(GridSizeMode.Absolute, 14f),
                            new Dimension(GridSizeMode.Absolute, 92f),
                            new Dimension(GridSizeMode.Absolute, 12f),
                            new Dimension(),
                            new Dimension(GridSizeMode.Absolute, 50f),
                        },
                        Content = new[]
                        {
                            new Drawable[]
                            {
                                header = new Container
                                {
                                    RelativeSizeAxes = Axes.X,
                                    AutoSizeAxes = Axes.Y,
                                    Padding = new MarginPadding { Right = 34f },
                                    Children = new Drawable[]
                                    {
                                        new Container
                                        {
                                            Anchor = Anchor.CentreLeft,
                                            Origin = Anchor.CentreLeft,
                                            Size = new Vector2(40f),
                                            Children = new Drawable[]
                                            {
                                                new Circle { RelativeSizeAxes = Axes.Both, Colour = BriefingTheme.AccentCyan.Opacity(0.16f) },
                                                new SpriteIcon
                                                {
                                                    Anchor = Anchor.Centre,
                                                    Origin = Anchor.Centre,
                                                    Size = new Vector2(18f),
                                                    Icon = FontAwesome.Solid.ToriiGate,
                                                    Colour = BriefingTheme.AccentCyan,
                                                },
                                            },
                                        },
                                        new Container
                                        {
                                            RelativeSizeAxes = Axes.X,
                                            AutoSizeAxes = Axes.Y,
                                            Padding = new MarginPadding { Left = 52f },
                                            Children = new Drawable[]
                                            {
                                                heading = new TruncatingSpriteText
                                                {
                                                    RelativeSizeAxes = Axes.X,
                                                    Width = 1,
                                                    Font = OsuFont.Torus.With(size: 25f, weight: FontWeight.Bold),
                                                    Colour = Color4.White.Opacity(0.96f),
                                                },
                                                summary = new OsuTextFlowContainer(t => t.Font = OsuFont.Torus.With(size: 13.5f))
                                                {
                                                    RelativeSizeAxes = Axes.X,
                                                    AutoSizeAxes = Axes.Y,
                                                    Y = 32f,
                                                    Colour = Color4.White.Opacity(0.62f),
                                                },
                                            },
                                        },
                                    },
                                },
                            },
                            new Drawable[]
                            {
                                new Container
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    Child = new Box
                                    {
                                        Anchor = Anchor.Centre,
                                        Origin = Anchor.Centre,
                                        RelativeSizeAxes = Axes.X,
                                        Height = 1f,
                                        Colour = divider_line,
                                    },
                                },
                            },
                            new Drawable[]
                            {
                                stats = new GridContainer
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    ColumnDimensions = new[]
                                    {
                                        new Dimension(),
                                        new Dimension(GridSizeMode.Absolute, 12f),
                                        new Dimension(),
                                    },
                                },
                            },
                            new Drawable[] { Empty() },
                            new Drawable[]
                            {
                                scroll = new OsuScrollContainer
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    ScrollbarOverlapsContent = false,
                                    Child = updates = new FillFlowContainer
                                    {
                                        RelativeSizeAxes = Axes.X,
                                        AutoSizeAxes = Axes.Y,
                                        Direction = FillDirection.Vertical,
                                        Spacing = new Vector2(0, 7f),
                                        Padding = new MarginPadding { Right = 4f },
                                    },
                                },
                            },
                            new Drawable[]
                            {
                                new Container
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    Children = new Drawable[]
                                    {
                                        new Box
                                        {
                                            RelativeSizeAxes = Axes.X,
                                            Height = 1f,
                                            Colour = divider_line,
                                        },
                                        detailsButton = new BriefingGlassButton("Show details", BriefingTheme.AccentCyan, primary: false, height: 34f, fontSize: 12.5f, horizontalPadding: 14f)
                                        {
                                            Anchor = Anchor.BottomLeft,
                                            Origin = Anchor.BottomLeft,
                                            Action = ToggleDetails,
                                        },
                                        new BriefingGlassButton("Continue", BriefingTheme.AccentPink, primary: true, height: 34f, fontSize: 13f, horizontalPadding: 18f)
                                        {
                                            Anchor = Anchor.BottomRight,
                                            Origin = Anchor.BottomRight,
                                            Action = dismiss,
                                        },
                                        context = new TruncatingSpriteText
                                        {
                                            Anchor = Anchor.BottomLeft,
                                            Origin = Anchor.BottomLeft,
                                            Y = -8f,
                                            Font = OsuFont.Torus.With(size: 12f, weight: FontWeight.Medium),
                                            Colour = Color4.White.Opacity(0.45f),
                                        },
                                    },
                                },
                            },
                        },
                    },
                },
                new IconButton
                {
                    Anchor = Anchor.TopRight,
                    Origin = Anchor.TopRight,
                    Position = new Vector2(-14f, 14f),
                    Size = new Vector2(30f),
                    Icon = FontAwesome.Solid.Times,
                    IconScale = new Vector2(0.70f),
                    IconColour = Color4.White.Opacity(0.60f),
                    IconHoverColour = Color4.White,
                    TooltipText = "Dismiss",
                    Action = dismiss,
                },
            };
        }

        protected override bool OnClick(ClickEvent e) => true;

        protected override bool OnMouseDown(MouseDownEvent e) => true;

        public void SetPayload(BriefingPayload value, bool preserveDetails = false)
        {
            digest = new BriefingDigest(value);
            if (!preserveDetails)
            {
                expanded = false;
                expandedGroups.Clear();
            }

            heading.Text = digest.Heading;
            summary.Text = digest.Summary;
            context.Text = value.Ruleset?.ShortName switch
            {
                "taiko" => "Torii Drums",
                "mania" => "Torii Keys",
                "fruits" => "Torii Fruits",
                _ => "Torii",
            };
            stats.Content = new[]
            {
                new Drawable[]
                {
                    statistic("GLOBAL RANK", value.Current?.GlobalRank is > 0 and var rank ? $"#{rank:N0}" : "Unranked", digest.RankDelta, false, BriefingTheme.AccentCyan),
                    Empty(),
                    statistic("PERFORMANCE", value.Current?.PP is double pp ? pp.ToString("N2", CultureInfo.InvariantCulture) + "pp" : "--", digest.PpDelta, true, BriefingTheme.AccentPink),
                },
            };
            rebuildUpdates(preserveDetails);
        }

        internal void ToggleDetails()
        {
            if (digest == null || (digest.Details.Count == 0 && digest.Updates.Count <= 3))
                return;

            expanded = !expanded;
            rebuildUpdates();
        }

        internal void ToggleGroup(string title)
        {
            if (string.IsNullOrEmpty(title))
                return;

            if (!expandedGroups.Add(title))
                expandedGroups.Remove(title);

            rebuildUpdates(preserveScroll: true);
        }

        private void rebuildUpdates(bool preserveScroll = false)
        {
            updates.Clear();
            var rows = (expanded ? digest.Details : digest.Updates.Take(3)).ToList();
            updates.AddRange(rows.Select(updateRow));
            if (!preserveScroll)
                scroll.ScrollToStart();

            bool hasDetails = digest.Details.Count > 0 || digest.Updates.Count > 3;
            detailsButton.Alpha = hasDetails ? 1 : 0;
            detailsButton.Label = expanded ? "Hide details" : digest.Updates.Count > 3 ? $"All {digest.Updates.Count} updates" : "Show details";
            context.Alpha = hasDetails ? 0 : 1;

            float contentHeight = 0;
            foreach (var row in rows)
            {
                contentHeight += 76;
                if (!expanded && row.Children is { Count: > 0 } && expandedGroups.Contains(row.Title))
                    contentHeight += row.Children.Count * 58 + 10;
            }

            float maxListHeight = expanded ? 360 : 340;
            desiredHeight = digest.IsQuiet ? 286 : 294 + Math.Min(maxListHeight, contentHeight);
            if (IsLoaded && !reducedMotion)
                updates.FadeInFromZero(180, Easing.OutQuint);
        }

        private static Drawable statistic(string label, string value, double? delta, bool pp, Color4 accent) => new Container
        {
            RelativeSizeAxes = Axes.Both,
            Masking = true,
            CornerRadius = 12f,
            CornerExponent = BriefingTheme.SquircleExponent,
            BorderThickness = 1f,
            BorderColour = border_subtle,
            Children = new Drawable[]
            {
                new Box { RelativeSizeAxes = Axes.Both, Colour = surface_card },
                new Box
                {
                    RelativeSizeAxes = Axes.X,
                    Height = 2f,
                    Colour = ColourInfo.GradientHorizontal(accent.Opacity(0.65f), accent.Opacity(0.10f)),
                },
                new FillFlowContainer
                {
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    Padding = new MarginPadding { Horizontal = 14f, Vertical = 10f },
                    Direction = FillDirection.Vertical,
                    Spacing = new Vector2(0, 3f),
                    Children = new Drawable[]
                    {
                        new OsuSpriteText
                        {
                            Text = label,
                            Font = OsuFont.Torus.With(size: 10.5f, weight: FontWeight.Bold),
                            Colour = Color4.White.Opacity(0.46f),
                        },
                        new TruncatingSpriteText
                        {
                            RelativeSizeAxes = Axes.X,
                            Text = value,
                            Font = OsuFont.Torus.With(size: 23f, weight: FontWeight.Bold),
                            Colour = Color4.White.Opacity(0.96f),
                        },
                        new OsuTextFlowContainer(t => t.Font = OsuFont.Torus.With(size: 11.5f, weight: FontWeight.SemiBold))
                        {
                            RelativeSizeAxes = Axes.X,
                            AutoSizeAxes = Axes.Y,
                            Text = delta.HasValue ? $"{delta.Value.ToString("+0.##;-0.##;0", CultureInfo.InvariantCulture)}{(pp ? "pp" : string.Empty)} since last session" : "No change since last session",
                            Colour = delta.HasValue
                                ? (delta < 0 ? BriefingTheme.AccentLoss : BriefingTheme.AccentGain)
                                : Color4.White.Opacity(0.38f),
                        },
                    },
                },
            },
        };

        private Drawable updateRow(BriefingUpdate update)
        {
            var (icon, accent) = update.Kind switch
            {
                BriefingUpdateKind.Messages => (FontAwesome.Solid.Comments, BriefingTheme.AccentCyan),
                BriefingUpdateKind.Recalculation => (FontAwesome.Solid.SyncAlt, BriefingTheme.AccentPink),
                _ => (FontAwesome.Solid.Crosshairs, BriefingTheme.AccentSky),
            };
            if (update.IsLoss)
                accent = BriefingTheme.AccentLoss;

            bool hasGroup = !expanded && update.Children is { Count: > 0 };
            bool isGroupOpen = hasGroup && expandedGroups.Contains(update.Title);
            bool hasMapAction = !hasGroup && update.BeatmapId is > 0 && openBeatmap != null;
            bool hasRightButton = hasGroup || hasMapAction;

            var children = new List<Drawable>
            {
                new Box { RelativeSizeAxes = Axes.Both, Colour = surface_card },
                new Container
                {
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    X = 12f,
                    Size = new Vector2(34f),
                    Children = new Drawable[]
                    {
                        new Circle { RelativeSizeAxes = Axes.Both, Colour = accent.Opacity(0.16f) },
                        new SpriteIcon
                        {
                            Anchor = Anchor.Centre,
                            Origin = Anchor.Centre,
                            Icon = icon,
                            Size = new Vector2(14f),
                            Colour = accent,
                        },
                    },
                },
                new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Padding = new MarginPadding { Left = 56f, Right = hasRightButton ? 118f : string.IsNullOrEmpty(update.Value) ? 12f : 96f },
                    Children = new Drawable[]
                    {
                        new TruncatingSpriteText
                        {
                            RelativeSizeAxes = Axes.X,
                            Y = 14f,
                            Text = update.Title,
                            Font = OsuFont.Torus.With(size: 15f, weight: FontWeight.SemiBold),
                            Colour = Color4.White.Opacity(0.95f),
                        },
                        new TruncatingSpriteText
                        {
                            RelativeSizeAxes = Axes.X,
                            Y = 36f,
                            Text = update.Detail ?? string.Empty,
                            Font = OsuFont.Torus.With(size: 12.5f),
                            Colour = Color4.White.Opacity(0.56f),
                        },
                    },
                },
                new TruncatingSpriteText
                {
                    Anchor = Anchor.CentreRight,
                    Origin = Anchor.CentreRight,
                    X = -14f,
                    MaxWidth = 90f,
                    Text = update.Value,
                    Font = OsuFont.Torus.With(size: 15f, weight: FontWeight.Bold),
                    Colour = accent,
                },
            };

            if (hasGroup)
            {
                children.Add(new BriefingGlassButton(isGroupOpen ? "Hide maps" : "View maps", accent, primary: false, height: 30f, fontSize: 11.5f, horizontalPadding: 11f)
                {
                    Anchor = Anchor.CentreRight,
                    Origin = Anchor.CentreRight,
                    X = -12f,
                    Action = () => ToggleGroup(update.Title),
                });
            }
            else if (hasMapAction)
            {
                children.Add(new BriefingGlassButton("Go to map", accent, primary: false, height: 30f, fontSize: 11.5f, horizontalPadding: 11f)
                {
                    Anchor = Anchor.CentreRight,
                    Origin = Anchor.CentreRight,
                    X = -12f,
                    Action = () => TryOpenMap(update),
                });
            }

            var headerRow = new Container
            {
                RelativeSizeAxes = Axes.X,
                Height = 68f,
                Masking = true,
                CornerRadius = 11f,
                CornerExponent = BriefingTheme.SquircleExponent,
                BorderThickness = 1f,
                BorderColour = border_subtle,
                Children = children.ToArray(),
            };

            if (!isGroupOpen)
                return headerRow;

            var groupFlow = new FillFlowContainer
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Direction = FillDirection.Vertical,
                Spacing = new Vector2(0, 6f),
                Child = headerRow,
            };

            var childContainer = new FillFlowContainer
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Direction = FillDirection.Vertical,
                Padding = new MarginPadding { Left = 24f, Bottom = 4f },
                Spacing = new Vector2(0, 5f),
            };

            foreach (var child in update.Children)
                childContainer.Add(groupedMapRow(child, accent));

            groupFlow.Add(childContainer);
            return groupFlow;
        }

        private Drawable groupedMapRow(BriefingUpdate child, Color4 accent)
        {
            bool hasMapAction = child.BeatmapId is > 0 && openBeatmap != null;
            var rowChildren = new List<Drawable>
            {
                new Box { RelativeSizeAxes = Axes.Both, Colour = Color4.White.Opacity(0.038f) },
                new Box { RelativeSizeAxes = Axes.Y, Width = 2.5f, Colour = accent.Opacity(0.75f) },
                new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Padding = new MarginPadding { Left = 14f, Right = hasMapAction ? 106f : 12f },
                    Children = new Drawable[]
                    {
                        new TruncatingSpriteText
                        {
                            RelativeSizeAxes = Axes.X,
                            Y = 8f,
                            Text = child.Title,
                            Font = OsuFont.Torus.With(size: 13.5f, weight: FontWeight.SemiBold),
                            Colour = Color4.White.Opacity(0.94f),
                        },
                        new TruncatingSpriteText
                        {
                            RelativeSizeAxes = Axes.X,
                            Y = 28f,
                            Text = child.Detail ?? string.Empty,
                            Font = OsuFont.Torus.With(size: 11.5f),
                            Colour = Color4.White.Opacity(0.55f),
                        },
                    },
                },
            };

            if (hasMapAction)
            {
                rowChildren.Add(new BriefingGlassButton("Go to map", accent, primary: false, height: 28f, fontSize: 11f, horizontalPadding: 10f)
                {
                    Anchor = Anchor.CentreRight,
                    Origin = Anchor.CentreRight,
                    X = -10f,
                    Action = () => TryOpenMap(child),
                });
            }

            return new Container
            {
                RelativeSizeAxes = Axes.X,
                Height = 52f,
                Masking = true,
                CornerRadius = 9f,
                BorderThickness = 1f,
                BorderColour = Color4.White.Opacity(0.07f),
                Children = rowChildren.ToArray(),
            };
        }

        internal bool TryOpenMap(BriefingUpdate update)
        {
            if (update.BeatmapId is not > 0 || openBeatmap == null)
                return false;

            openBeatmap(update.BeatmapId.Value);
            return true;
        }

        protected override void Update()
        {
            base.Update();
            float height = desiredHeight + Math.Max(0, header.DrawHeight - 64);
            if (Parent == null || (Parent.DrawSize == lastAvailable && height == lastDesired))
                return;

            lastAvailable = Parent.DrawSize;
            lastDesired = height;
            var target = new Vector2(Math.Min(740, lastAvailable.X * 0.92f), Math.Min(height, lastAvailable.Y * 0.88f));
            this.ResizeTo(target, reducedMotion || (Width == 740 && Height == 340) ? 0 : 240, Easing.OutQuint);
        }

        private partial class BriefingGlassButton : OsuClickableContainer
        {
            private Box bg;
            private OsuSpriteText labelText;
            private string label;
            private readonly Color4 accent;
            private readonly bool primary;
            private readonly float fontSize;
            private readonly float horizontalPadding;

            public string Label
            {
                get => label;
                set
                {
                    label = value;
                    if (labelText != null)
                        labelText.Text = value;
                }
            }

            public BriefingGlassButton(string label, Color4 accent, bool primary, float height, float fontSize, float horizontalPadding)
            {
                this.label = label;
                this.accent = accent;
                this.primary = primary;
                this.fontSize = fontSize;
                this.horizontalPadding = horizontalPadding;

                AutoSizeAxes = Axes.X;
                Height = height;
                Masking = true;
                CornerRadius = 8f;
                BorderThickness = 1f;
            }

            [BackgroundDependencyLoader]
            private void load()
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

            protected override void LoadComplete()
            {
                base.LoadComplete();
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
                if (primary)
                {
                    BorderColour = accent.Lighten(0.14f).Opacity(0.85f);
                    bg.FadeColour(IsHovered ? accent.Lighten(0.08f) : accent.Opacity(0.90f), dur, Easing.OutQuint);
                    labelText.FadeColour(new Color4(10, 12, 20, 255), dur, Easing.OutQuint);
                }
                else
                {
                    BorderColour = IsHovered ? accent.Opacity(0.55f) : border_subtle;
                    bg.FadeColour(IsHovered ? surface_card_hover : surface_card, dur, Easing.OutQuint);
                    labelText.FadeColour(IsHovered ? Color4.White : Color4.White.Opacity(0.92f), dur, Easing.OutQuint);
                }
            }
        }
    }
}
