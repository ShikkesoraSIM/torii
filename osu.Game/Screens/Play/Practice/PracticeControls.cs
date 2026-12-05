// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Framework.Allocation;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Screens.Play.Practice
{
    /// <summary>
    /// Shared sleek UI primitives for Torii Practice Mode (used in both the Song Select floating popover and Pause Menu panel).
    /// </summary>
    internal static class PracticePalette
    {
        public static readonly Color4 Surface = new Color4(15, 16, 23, 245);
        public static readonly Color4 SurfaceElevated = new Color4(24, 26, 36, 255);
        public static readonly Color4 SurfaceHover = new Color4(36, 40, 56, 255);
        public static readonly Color4 BorderSubtle = Color4.White.Opacity(0.11f);
        public static readonly Color4 AccentStart = Color4Extensions.FromHex("#38BDF8");    // Sky cyan
        public static readonly Color4 AccentEnd = Color4Extensions.FromHex("#FB923C");      // Warm amber
        public static readonly Color4 AccentLoop = Color4Extensions.FromHex("#34D399");     // Emerald
        public static readonly Color4 AccentPractice = Color4Extensions.FromHex("#8B5CF6"); // Electric violet (Rank P)
        public static readonly Color4 AccentWarn = Color4Extensions.FromHex("#FBBF24");
        public static readonly Color4 TextPrimary = Color4.White.Opacity(0.95f);
        public static readonly Color4 TextMuted = Color4.White.Opacity(0.58f);
    }

    /// <summary>
    /// Apple-style translucent glass grab handle for Practice Start (blue) and End (orange) markers.
    /// Wraps the notch in a frosted tinted capsule that smoothly scales up and illuminates on hover/drag
    /// so it is unmistakable which edge will be adjusted.
    /// </summary>
    internal partial class PracticeRangeHandle : CompositeDrawable
    {
        private readonly Color4 accent;

        private Box guideLine = null!;
        private Container halo = null!;
        private Container glassPill = null!;
        private Box glassFill = null!;
        private Box notchGrip = null!;

        private bool isHighlighted;
        private bool isDragging;

        public PracticeRangeHandle(Color4 accent)
        {
            this.accent = accent;

            Anchor = Anchor.TopLeft;
            Origin = Anchor.TopCentre;
            RelativePositionAxes = Axes.X;
            RelativeSizeAxes = Axes.Y;
            Width = 18f;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            InternalChildren = new Drawable[]
            {
                // Full-height vertical guide line
                guideLine = new Box
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    RelativeSizeAxes = Axes.Y,
                    Width = 2f,
                    Colour = accent.Opacity(0.92f),
                },
                // Soft translucent outer glow halo (visible on hover / drag)
                halo = new Container
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Size = new Vector2(18f, 28f),
                    Masking = true,
                    CornerRadius = 9f,
                    Alpha = 0f,
                    Child = new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = accent.Opacity(0.28f),
                    },
                },
                // Translucent glass grab capsule containing the notch
                glassPill = new Container
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    Size = new Vector2(12f, 22f),
                    Masking = true,
                    CornerRadius = 6f,
                    BorderThickness = 1.25f,
                    BorderColour = accent.Opacity(0.85f),
                    Children = new Drawable[]
                    {
                        glassFill = new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = accent.Opacity(0.26f),
                        },
                        notchGrip = new Box
                        {
                            Anchor = Anchor.Centre,
                            Origin = Anchor.Centre,
                            Size = new Vector2(2.4f, 10f),
                            Colour = Color4.White.Opacity(0.92f),
                        },
                    },
                },
            };
        }

        public void SetInteractionState(bool hovered, bool dragging)
        {
            if (isHighlighted == hovered && isDragging == dragging)
                return;

            isHighlighted = hovered;
            isDragging = dragging;

            if (!IsLoaded)
                return;

            const double dur = 140;

            if (dragging)
            {
                guideLine.ResizeWidthTo(3.2f, dur, Easing.OutBack);
                guideLine.FadeColour(accent.Lighten(0.18f), dur, Easing.OutQuint);
                halo.FadeTo(1f, dur, Easing.OutQuint);
                halo.ScaleTo(1.22f, 260, Easing.OutBack);
                glassPill.ScaleTo(1.28f, 280, Easing.OutBack);
                glassPill.RotateTo(0f, 140, Easing.OutQuint);
                glassPill.BorderColour = Color4.White.Opacity(0.96f);
                glassFill.FadeColour(accent.Opacity(0.56f), dur, Easing.OutQuint);
                notchGrip.ResizeHeightTo(12.5f, 240, Easing.OutBack);
            }
            else if (hovered)
            {
                guideLine.ResizeWidthTo(2.8f, dur, Easing.OutBack);
                guideLine.FadeColour(accent.Lighten(0.12f), dur, Easing.OutQuint);
                halo.FadeTo(0.85f, dur, Easing.OutQuint);
                halo.ScaleTo(1.12f, 340, Easing.OutElasticHalf);
                glassPill.ScaleTo(1.22f, 360, Easing.OutElasticHalf);
                // Playful subtle tilt wobble so it feels immediately tactile & grabbable
                glassPill.RotateTo(-4.5f, 80, Easing.OutQuint)
                         .Then().RotateTo(3.0f, 100, Easing.InOutSine)
                         .Then().RotateTo(0f, 220, Easing.OutElasticHalf);
                glassPill.BorderColour = Color4.White.Opacity(0.88f);
                glassFill.FadeColour(accent.Opacity(0.44f), dur, Easing.OutQuint);
                notchGrip.ResizeHeightTo(11.5f, 280, Easing.OutElasticHalf);
            }
            else
            {
                guideLine.ResizeWidthTo(2f, 180, Easing.OutQuint);
                guideLine.FadeColour(accent.Opacity(0.92f), 180, Easing.OutQuint);
                halo.FadeOut(180, Easing.OutQuint);
                halo.ScaleTo(1f, 260, Easing.OutQuint);
                glassPill.ScaleTo(1f, 340, Easing.OutElasticHalf);
                glassPill.RotateTo(0f, 180, Easing.OutQuint);
                glassPill.BorderColour = accent.Opacity(0.85f);
                glassFill.FadeColour(accent.Opacity(0.26f), 180, Easing.OutQuint);
                notchGrip.ResizeHeightTo(10f, 220, Easing.OutQuint);
            }
        }
    }

    internal partial class PracticePillToggle : OsuClickableContainer, IHasTooltip
    {
        public LocalisableString TooltipText { get; set; }

        private string label;
        private readonly Color4 activeAccent;

        private Box bg = null!;
        private Circle dot = null!;
        private OsuSpriteText text = null!;

        private bool active;

        public string Label
        {
            get => label;
            set
            {
                if (label == value)
                    return;

                label = value;
                if (IsLoaded)
                    text.Text = value;
            }
        }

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

        public Action<bool>? Toggled;

        public PracticePillToggle(string label, Color4 activeAccent, bool initial = false)
        {
            this.label = label;
            this.activeAccent = activeAccent;
            active = initial;

            AutoSizeAxes = Axes.X;
            Height = 24f;
            Masking = true;
            CornerRadius = 6f;
            BorderThickness = 1f;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            Children = new Drawable[]
            {
                bg = new Box { RelativeSizeAxes = Axes.Both },
                new FillFlowContainer
                {
                    AutoSizeAxes = Axes.X,
                    RelativeSizeAxes = Axes.Y,
                    Direction = FillDirection.Horizontal,
                    Spacing = new Vector2(5f, 0),
                    Padding = new MarginPadding { Horizontal = 7.5f },
                    Children = new Drawable[]
                    {
                        dot = new Circle
                        {
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            Size = new Vector2(5.5f),
                        },
                        text = new OsuSpriteText
                        {
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            Text = label,
                            Font = OsuFont.Default.With(size: 11.2f, weight: FontWeight.SemiBold),
                        },
                    },
                },
            };

            Action = () =>
            {
                Active = !Active;
                if (Active)
                    dot.ScaleTo(1.65f, 120, Easing.OutBack).Then().ScaleTo(1f, 320, Easing.OutElasticHalf);
                else
                    dot.ScaleTo(0.75f, 80, Easing.OutQuint).Then().ScaleTo(1f, 220, Easing.OutQuint);
                Toggled?.Invoke(Active);
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            updateVisuals(instant: true);
        }

        protected override bool OnHover(HoverEvent e)
        {
            this.ScaleTo(1.045f, 280, Easing.OutBack);
            updateVisuals();
            return base.OnHover(e);
        }

        protected override void OnHoverLost(HoverLostEvent e)
        {
            this.ScaleTo(1f, 300, Easing.OutElasticHalf);
            updateVisuals();
            base.OnHoverLost(e);
        }

        protected override bool OnMouseDown(MouseDownEvent e)
        {
            this.ScaleTo(0.91f, 65, Easing.OutQuint);
            return base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseUpEvent e)
        {
            this.ScaleTo(IsHovered ? 1.045f : 1f, 340, Easing.OutElasticHalf);
            base.OnMouseUp(e);
        }

        private void updateVisuals(bool instant = false)
        {
            if (!IsLoaded)
                return;

            double dur = instant ? 0 : 140;
            Color4 targetBg = active
                ? activeAccent.Opacity(IsHovered ? 0.28f : 0.20f)
                : (IsHovered ? PracticePalette.SurfaceHover : PracticePalette.SurfaceElevated);

            BorderColour = active ? activeAccent.Opacity(0.70f) : PracticePalette.BorderSubtle;
            bg.FadeColour(targetBg, dur, Easing.OutQuint);
            dot.FadeColour(active ? activeAccent : Color4.White.Opacity(0.25f), dur, Easing.OutQuint);
            text.FadeColour(active ? Color4.White : PracticePalette.TextMuted, dur, Easing.OutQuint);
        }
    }

    internal partial class PracticeMiniButton : OsuClickableContainer, IHasTooltip
    {
        public LocalisableString TooltipText { get; set; }

        private Box bg = null!;
        private OsuSpriteText text = null!;
        private SpriteIcon? iconSprite;
        private Color4 accent;
        private bool highlighted;
        private IconUsage? icon;

        public IconUsage? Icon
        {
            get => icon;
            set
            {
                icon = value;
                if (IsLoaded && iconSprite != null)
                {
                    if (value.HasValue)
                    {
                        iconSprite.Icon = value.Value;
                        iconSprite.Alpha = 1f;
                    }
                    else
                    {
                        iconSprite.Alpha = 0f;
                    }
                }
            }
        }

        public Color4 Accent
        {
            get => accent;
            set
            {
                if (accent == value)
                    return;

                accent = value;
                updateVisuals();
            }
        }

        public string Label
        {
            get => label;
            set
            {
                label = value;
                if (IsLoaded)
                    text.Text = value;
            }
        }

        private string label;

        public bool Highlighted
        {
            get => highlighted;
            set
            {
                if (highlighted == value)
                    return;

                highlighted = value;
                updateVisuals();
            }
        }

        public PracticeMiniButton(string label, Color4? accent = null, float height = 24f, float fontSize = 11.5f, float horizontalPadding = 7f, IconUsage? icon = null)
        {
            this.label = label;
            this.accent = accent ?? PracticePalette.AccentStart;
            this.icon = icon;

            AutoSizeAxes = Axes.X;
            Height = height;
            Masking = true;
            CornerRadius = 5f;
            BorderThickness = 1f;

            this.fontSize = fontSize;
            this.horizontalPadding = horizontalPadding;
        }

        private readonly float fontSize;
        private readonly float horizontalPadding;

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
                        Spacing = new Vector2(5f, 0),
                        Margin = new MarginPadding { Horizontal = horizontalPadding },
                        Children = new Drawable[]
                        {
                            iconSprite = new SpriteIcon
                            {
                                Anchor = Anchor.CentreLeft,
                                Origin = Anchor.CentreLeft,
                                Size = new Vector2(fontSize - 1.5f),
                                Icon = icon.Value,
                            },
                            text = new OsuSpriteText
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
                    text = new OsuSpriteText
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
            this.ScaleTo(1.045f, 260, Easing.OutBack);
            updateVisuals();
            return base.OnHover(e);
        }

        protected override void OnHoverLost(HoverLostEvent e)
        {
            this.ScaleTo(1f, 300, Easing.OutElasticHalf);
            updateVisuals();
            base.OnHoverLost(e);
        }

        protected override bool OnMouseDown(MouseDownEvent e)
        {
            this.ScaleTo(0.92f, 65, Easing.OutQuint);
            return base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseUpEvent e)
        {
            this.ScaleTo(IsHovered ? 1.045f : 1f, 340, Easing.OutElasticHalf);
            base.OnMouseUp(e);
        }

        private void updateVisuals(bool instant = false)
        {
            if (!IsLoaded)
                return;

            double dur = instant ? 0 : 120;
            if (highlighted)
            {
                BorderColour = accent.Lighten(0.15f);
                bg.FadeColour(IsHovered ? accent.Lighten(0.10f) : accent.Opacity(0.88f), dur, Easing.OutQuint);
                text.FadeColour(new Color4(10, 12, 18, 255), dur, Easing.OutQuint);
                iconSprite?.FadeColour(new Color4(10, 12, 18, 255), dur, Easing.OutQuint);
            }
            else
            {
                BorderColour = IsHovered ? accent.Opacity(0.55f) : PracticePalette.BorderSubtle;
                bg.FadeColour(IsHovered ? PracticePalette.SurfaceHover : PracticePalette.SurfaceElevated, dur, Easing.OutQuint);
                text.FadeColour(IsHovered ? Color4.White : PracticePalette.TextPrimary, dur, Easing.OutQuint);
                iconSprite?.FadeColour(IsHovered ? accent.Lighten(0.15f) : accent, dur, Easing.OutQuint);
            }
        }
    }

    /// <summary>
    /// Sleek Apple-style paired icon capsule ([ &lt; | &gt; ]) using crisp FontAwesome chevrons to step Start/End by 1 note.
    /// </summary>
    internal partial class PracticeNoteStepper : CompositeDrawable
    {
        private readonly StepButton prevButton;
        private readonly StepButton nextButton;
        private Color4 accent;

        public Color4 Accent
        {
            get => accent;
            set
            {
                if (accent == value)
                    return;

                accent = value;
                prevButton.Accent = value;
                nextButton.Accent = value;
                BorderColour = value.Opacity(0.32f);
            }
        }

        public PracticeNoteStepper(Color4 accent, Action onPrev, Action onNext)
        {
            this.accent = accent;

            AutoSizeAxes = Axes.X;
            Height = 24f;
            Masking = true;
            CornerRadius = 6f;
            BorderThickness = 1f;
            BorderColour = accent.Opacity(0.32f);

            InternalChildren = new Drawable[]
            {
                new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = PracticePalette.SurfaceElevated,
                },
                new FillFlowContainer
                {
                    AutoSizeAxes = Axes.X,
                    RelativeSizeAxes = Axes.Y,
                    Direction = FillDirection.Horizontal,
                    Children = new Drawable[]
                    {
                        prevButton = new StepButton(FontAwesome.Solid.ChevronLeft, accent, "Previous note (or scroll wheel)", onPrev),
                        new Box
                        {
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            Width = 1f,
                            Height = 12f,
                            Colour = Color4.White.Opacity(0.12f),
                        },
                        nextButton = new StepButton(FontAwesome.Solid.ChevronRight, accent, "Next note (or scroll wheel)", onNext),
                    },
                },
            };
        }

        private partial class StepButton : OsuClickableContainer, IHasTooltip
        {
            public LocalisableString TooltipText { get; }

            private readonly IconUsage iconUsage;
            private Box hoverBg = null!;
            private SpriteIcon icon = null!;
            private Color4 accent;

            public Color4 Accent
            {
                get => accent;
                set
                {
                    accent = value;
                    if (IsLoaded)
                        icon.FadeColour(IsHovered ? Color4.White : accent.Lighten(0.12f), 120, Easing.OutQuint);
                }
            }

            public StepButton(IconUsage iconUsage, Color4 accent, string tooltip, Action onClick)
            {
                this.iconUsage = iconUsage;
                this.accent = accent;
                TooltipText = tooltip;

                Width = 30f;
                RelativeSizeAxes = Axes.Y;
                Action = onClick;
            }

            [BackgroundDependencyLoader]
            private void load()
            {
                Children = new Drawable[]
                {
                    hoverBg = new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = accent.Opacity(0.22f),
                        Alpha = 0f,
                    },
                    icon = new SpriteIcon
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Size = new Vector2(9.5f),
                        Icon = iconUsage,
                        Colour = accent.Lighten(0.12f),
                    },
                };
            }

            protected override bool OnHover(HoverEvent e)
            {
                hoverBg.FadeColour(accent.Opacity(0.24f), 100).FadeIn(110, Easing.OutQuint);
                icon.FadeColour(Color4.White, 100, Easing.OutQuint);
                icon.ScaleTo(1.22f, 260, Easing.OutElasticHalf);
                return base.OnHover(e);
            }

            protected override void OnHoverLost(HoverLostEvent e)
            {
                hoverBg.FadeOut(140, Easing.OutQuint);
                icon.FadeColour(accent.Lighten(0.12f), 140, Easing.OutQuint);
                icon.ScaleTo(1f, 280, Easing.OutElasticHalf);
                base.OnHoverLost(e);
            }

            protected override bool OnMouseDown(MouseDownEvent e)
            {
                float kick = iconUsage.Equals(FontAwesome.Solid.ChevronLeft) ? -2f : 2f;
                icon.MoveToX(kick, 60, Easing.OutQuint).ScaleTo(0.88f, 60, Easing.OutQuint);
                return base.OnMouseDown(e);
            }

            protected override void OnMouseUp(MouseUpEvent e)
            {
                icon.MoveToX(0f, 300, Easing.OutElasticHalf).ScaleTo(IsHovered ? 1.22f : 1f, 320, Easing.OutElasticHalf);
                base.OnMouseUp(e);
            }
        }
    }

    /// <summary>
    /// Sleek Apple-style clickable card for Start (blue) or End (orange) timestamp in Practice Mode.
    /// Clicking selects this edge as the active mini-playfield preview view; scrolling steps by 1 hit object.
    /// </summary>
    internal partial class PracticeEdgeCard : OsuClickableContainer, IHasTooltip
    {
        public LocalisableString TooltipText { get; set; }

        private readonly string title;
        private readonly Color4 accent;

        private Box bg = null!;
        private Circle dot = null!;
        private OsuSpriteText valueText = null!;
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

        public string TimeText
        {
            get => timeText;
            set
            {
                bool changed = timeText != value;
                timeText = value;
                if (valueText != null!)
                {
                    valueText.Text = value;
                    if (IsLoaded && changed)
                        valueText.ScaleTo(1.14f, 65, Easing.OutQuint).Then().ScaleTo(1f, 300, Easing.OutElasticHalf);
                }
            }
        }

        private string timeText = "00:00.0";

        public Action<int>? OnScrollStep;

        public PracticeEdgeCard(string title, Color4 accent, bool initialActive = false)
        {
            this.title = title;
            this.accent = accent;
            active = initialActive;

            RelativeSizeAxes = Axes.X;
            Height = 42f;
            Masking = true;
            CornerRadius = 7f;
            BorderThickness = 1.2f;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            Children = new Drawable[]
            {
                bg = new Box { RelativeSizeAxes = Axes.Both },
                new FillFlowContainer
                {
                    Anchor = Anchor.CentreLeft,
                    Origin = Anchor.CentreLeft,
                    AutoSizeAxes = Axes.Both,
                    Direction = FillDirection.Vertical,
                    Spacing = new Vector2(0, 1.5f),
                    Padding = new MarginPadding { Left = 7f, Right = 5f },
                    Children = new Drawable[]
                    {
                        new FillFlowContainer
                        {
                            AutoSizeAxes = Axes.Both,
                            Direction = FillDirection.Horizontal,
                            Spacing = new Vector2(4f, 0),
                            Children = new Drawable[]
                            {
                                dot = new Circle
                                {
                                    Anchor = Anchor.CentreLeft,
                                    Origin = Anchor.CentreLeft,
                                    Size = new Vector2(5f),
                                    Colour = accent,
                                },
                                new OsuSpriteText
                                {
                                    Anchor = Anchor.CentreLeft,
                                    Origin = Anchor.CentreLeft,
                                    Text = title,
                                    Font = OsuFont.Default.With(size: 9.2f, weight: FontWeight.Bold),
                                    Colour = PracticePalette.TextMuted,
                                },
                            },
                        },
                        valueText = new OsuSpriteText
                        {
                            Text = timeText,
                            Font = OsuFont.Default.With(size: 14.5f, weight: FontWeight.Bold),
                            Colour = accent,
                        },
                    },
                },
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            valueText.Text = timeText;
            updateVisuals(instant: true);
        }

        protected override bool OnHover(HoverEvent e)
        {
            this.ScaleTo(1.028f, 260, Easing.OutBack);
            this.MoveToY(-1.5f, 220, Easing.OutBack);
            dot.ScaleTo(1.45f, 140, Easing.OutBack).Then().ScaleTo(1.1f, 260, Easing.OutElasticHalf);
            updateVisuals();
            return base.OnHover(e);
        }

        protected override void OnHoverLost(HoverLostEvent e)
        {
            this.ScaleTo(1f, 320, Easing.OutElasticHalf);
            this.MoveToY(0f, 260, Easing.OutQuint);
            dot.ScaleTo(1f, 220, Easing.OutQuint);
            updateVisuals();
            base.OnHoverLost(e);
        }

        protected override bool OnMouseDown(MouseDownEvent e)
        {
            this.ScaleTo(0.95f, 65, Easing.OutQuint);
            return base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseUpEvent e)
        {
            this.ScaleTo(IsHovered ? 1.028f : 1f, 360, Easing.OutElasticHalf);
            base.OnMouseUp(e);
        }

        protected override bool OnScroll(ScrollEvent e)
        {
            if (Math.Abs(e.ScrollDelta.Y) > 0.01f && OnScrollStep != null)
            {
                int delta = e.ScrollDelta.Y > 0 ? -1 : 1;
                if (e.ShiftPressed)
                    delta *= 5;
                OnScrollStep.Invoke(delta);
                return true;
            }

            return base.OnScroll(e);
        }

        private void updateVisuals(bool instant = false)
        {
            if (!IsLoaded)
                return;

            double dur = instant ? 0 : 140;
            Color4 targetBg = active
                ? accent.Opacity(IsHovered ? 0.22f : 0.15f)
                : (IsHovered ? PracticePalette.SurfaceHover : PracticePalette.SurfaceElevated);

            BorderColour = active ? accent.Opacity(0.82f) : (IsHovered ? accent.Opacity(0.42f) : PracticePalette.BorderSubtle);
            bg.FadeColour(targetBg, dur, Easing.OutQuint);
            dot.FadeColour(active ? accent : accent.Opacity(0.55f), dur, Easing.OutQuint);
            valueText.FadeColour(active ? accent.Lighten(0.12f) : accent.Opacity(0.88f), dur, Easing.OutQuint);
        }
    }

    /// <summary>
    /// Shared top-center HUD pill for both live <see cref="PracticePlayer"/> and saved Practice replays in <see cref="ReplayPlayer"/>.
    /// </summary>
    internal partial class PracticeHudBadge : CompositeDrawable
    {
        private readonly PracticeSectionConfig config;
        private readonly PracticeSliceSummary summary;
        private readonly bool isReplay;
        private OsuSpriteText label = null!;

        public PracticeHudBadge(PracticeSectionConfig config, PracticeSliceSummary summary, bool isReplay = false)
        {
            this.config = config;
            this.summary = summary;
            this.isReplay = isReplay;
            AutoSizeAxes = Axes.Both;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            Color4 accent = isReplay ? PracticePalette.AccentPractice : PracticePalette.AccentStart;

            Masking = true;
            CornerRadius = 11f;
            BorderThickness = 1f;
            BorderColour = accent.Opacity(0.50f);

            InternalChildren = new Drawable[]
            {
                new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = new Color4(12, 14, 20, 220),
                },
                new FillFlowContainer
                {
                    AutoSizeAxes = Axes.Both,
                    Direction = FillDirection.Horizontal,
                    Spacing = new Vector2(8, 0),
                    Padding = new MarginPadding { Horizontal = 12, Vertical = 5 },
                    Children = new Drawable[]
                    {
                        new Circle
                        {
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            Size = new Vector2(6f),
                            Colour = accent,
                        },
                        label = new OsuSpriteText
                        {
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            Font = OsuFont.Default.With(size: 12f, weight: FontWeight.SemiBold),
                            Colour = Color4.White.Opacity(0.94f),
                        },
                    },
                },
            };

            Refresh();
        }

        public void Refresh()
        {
            if (!IsLoaded)
                return;

            string startStr = PracticeSectionConfig.FormatTime(config.StartTime, showTenths: true);
            string endStr = config.IsEndAtBeatmapEnd && !config.IsolateSection
                ? "END"
                : PracticeSectionConfig.FormatTime(config.EndTime, showTenths: true);

            var parts = new List<string>
            {
                isReplay ? "PRACTICE REPLAY" : "PRACTICE",
                $"{startStr} - {endStr}",
                $"{summary.KeptCount} obj",
            };

            if (config.IsolateSection)
                parts.Add("ISOLATED");

            if (config.AutoLeadInMs > 0)
                parts.Add($"AUTO {PracticeSectionConfig.FormatWarmupSeconds(config.AutoLeadInMs)}");
            else if (config.LegacyAutoLeadInCount > 0)
                parts.Add($"AUTO {config.LegacyAutoLeadInCount}");

            if (!isReplay && config.LoopSection)
                parts.Add(config.LoopCount > 0 ? $"LOOP #{config.LoopCount + 1}" : "LOOP");

            label.Text = string.Join("   ", parts);
        }
    }
}
