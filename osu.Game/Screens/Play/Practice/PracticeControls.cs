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
        public static readonly Color4 AccentStart = Color4Extensions.FromHex("#38BDF8"); // Sky cyan
        public static readonly Color4 AccentEnd = Color4Extensions.FromHex("#FB923C");   // Warm amber
        public static readonly Color4 AccentLoop = Color4Extensions.FromHex("#34D399");  // Emerald
        public static readonly Color4 AccentWarn = Color4Extensions.FromHex("#FBBF24");
        public static readonly Color4 TextPrimary = Color4.White.Opacity(0.95f);
        public static readonly Color4 TextMuted = Color4.White.Opacity(0.58f);
    }

    internal partial class PracticePillToggle : OsuClickableContainer, IHasTooltip
    {
        public LocalisableString TooltipText { get; set; }

        private readonly string label;
        private readonly Color4 activeAccent;

        private Box bg = null!;
        private Circle dot = null!;
        private OsuSpriteText text = null!;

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

        public Action<bool>? Toggled;

        public PracticePillToggle(string label, Color4 activeAccent, bool initial = false)
        {
            this.label = label;
            this.activeAccent = activeAccent;
            active = initial;

            AutoSizeAxes = Axes.X;
            Height = 26f;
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
                    Spacing = new Vector2(6f, 0),
                    Padding = new MarginPadding { Horizontal = 9f },
                    Children = new Drawable[]
                    {
                        dot = new Circle
                        {
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            Size = new Vector2(6f),
                        },
                        text = new OsuSpriteText
                        {
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            Text = label,
                            Font = OsuFont.Default.With(size: 12f, weight: FontWeight.SemiBold),
                        },
                    },
                },
            };

            Action = () =>
            {
                Active = !Active;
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
        private Color4 accent;
        private bool highlighted;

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

        public PracticeMiniButton(string label, Color4? accent = null, float height = 24f, float fontSize = 11.5f, float horizontalPadding = 7f)
        {
            this.label = label;
            this.accent = accent ?? PracticePalette.AccentStart;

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
            if (highlighted)
            {
                BorderColour = accent.Lighten(0.15f);
                bg.FadeColour(IsHovered ? accent.Lighten(0.10f) : accent.Opacity(0.88f), dur, Easing.OutQuint);
                text.FadeColour(new Color4(10, 12, 18, 255), dur, Easing.OutQuint);
            }
            else
            {
                BorderColour = IsHovered ? accent.Opacity(0.55f) : PracticePalette.BorderSubtle;
                bg.FadeColour(IsHovered ? PracticePalette.SurfaceHover : PracticePalette.SurfaceElevated, dur, Easing.OutQuint);
                text.FadeColour(IsHovered ? Color4.White : PracticePalette.TextPrimary, dur, Easing.OutQuint);
            }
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
            Color4 accent = isReplay ? PracticePalette.AccentLoop : PracticePalette.AccentStart;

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

            if (config.AutoLeadInCount > 0)
                parts.Add($"AUTO {config.AutoLeadInCount}");

            if (!isReplay && config.LoopSection)
                parts.Add(config.LoopCount > 0 ? $"LOOP #{config.LoopCount + 1}" : "LOOP");

            if (Math.Abs(config.PlaybackRate - 1.0) > 0.001)
                parts.Add($"{config.PlaybackRate:0.00}x");

            if (!isReplay && !config.NoFail)
                parts.Add("HP FAIL");

            label.Text = string.Join("   ", parts);
        }
    }
}
