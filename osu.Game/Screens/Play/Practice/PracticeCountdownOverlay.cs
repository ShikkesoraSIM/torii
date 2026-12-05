// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Allocation;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Screens.Play.Practice
{
    /// <summary>
    /// Crisp, non-intrusive 3 -> 2 -> 1 -> GO! countdown overlay with a smooth draining handoff bar
    /// displayed during Practice lead-in / Auto warmup so the player enters manual control on rhythm.
    /// </summary>
    public partial class PracticeCountdownOverlay : CompositeDrawable
    {
        private readonly double warmupStartTime;
        private readonly double manualStartTime;
        private readonly double stepMs;
        private readonly double autoLeadInMs;
        private readonly int autoNoteCount;
        private readonly bool showOverlay;

        private OsuSpriteText numberText = null!;
        private Container subtitlePill = null!;
        private OsuSpriteText subtitleText = null!;
        private Box handoffProgressFill = null!;

        private int lastStage = -1;

        public PracticeCountdownOverlay(
            double warmupStartTime,
            double manualStartTime,
            double beatLengthMs,
            double autoLeadInMs,
            int autoNoteCount,
            bool showOverlay = true)
        {
            this.warmupStartTime = warmupStartTime;
            this.manualStartTime = manualStartTime;
            this.autoLeadInMs = autoLeadInMs;
            this.autoNoteCount = autoNoteCount;
            this.showOverlay = showOverlay;

            if (autoLeadInMs >= 500.0 && autoNoteCount > 0)
            {
                // Time-based Auto warmup (e.g. 1.5s -> 500ms per step): crisp 3 -> 2 -> 1 -> GO! into manual play.
                double effectiveWindow = Math.Max(autoLeadInMs, manualStartTime - warmupStartTime);
                stepMs = Math.Clamp(effectiveWindow / 3.0, 240.0, 1000.0);
            }
            else
            {
                // Clamp step to a comfortable rhythmic cadence even on very fast or very slow BPM maps.
                double safeBeat = double.IsFinite(beatLengthMs) && beatLengthMs > 50 ? beatLengthMs : 450.0;
                while (safeBeat < 320.0) safeBeat *= 2.0;
                while (safeBeat > 650.0) safeBeat *= 0.5;
                stepMs = safeBeat;
            }

            Anchor = Anchor.Centre;
            Origin = Anchor.Centre;
            AutoSizeAxes = Axes.Both;
            Y = -115f;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            bool hasAutoBar = autoNoteCount > 0 && manualStartTime > warmupStartTime;

            InternalChild = new FillFlowContainer
            {
                AutoSizeAxes = Axes.Both,
                Direction = FillDirection.Vertical,
                Spacing = new Vector2(0, 6f),
                Children = new Drawable[]
                {
                    numberText = new OsuSpriteText
                    {
                        Anchor = Anchor.TopCentre,
                        Origin = Anchor.TopCentre,
                        Font = OsuFont.Numeric.With(size: 56f, weight: FontWeight.Bold),
                        Colour = PracticePalette.AccentStart,
                        Shadow = true,
                        ShadowColour = Color4.Black.Opacity(0.65f),
                        ShadowOffset = new Vector2(0, 0.08f),
                        Alpha = 0f,
                    },
                    subtitlePill = new Container
                    {
                        Anchor = Anchor.TopCentre,
                        Origin = Anchor.TopCentre,
                        AutoSizeAxes = Axes.Both,
                        Masking = true,
                        CornerRadius = 8f,
                        BorderThickness = 1f,
                        BorderColour = (autoNoteCount > 0 ? PracticePalette.AccentLoop : PracticePalette.AccentStart).Opacity(0.45f),
                        Alpha = 0f,
                        Children = new Drawable[]
                        {
                            new Box
                            {
                                RelativeSizeAxes = Axes.Both,
                                Colour = new Color4(10, 14, 22, 215),
                            },
                            subtitleText = new OsuSpriteText
                            {
                                Anchor = Anchor.Centre,
                                Origin = Anchor.Centre,
                                Text = autoNoteCount > 0
                                    ? (autoLeadInMs > 0 ? $"AUTO {PracticeSectionConfig.FormatWarmupSeconds(autoLeadInMs)}" : $"AUTO WARMUP ({autoNoteCount})")
                                    : "GET READY",
                                Font = OsuFont.Default.With(size: 11f, weight: FontWeight.Bold),
                                Colour = autoNoteCount > 0 ? PracticePalette.AccentLoop : PracticePalette.AccentStart,
                                Margin = new MarginPadding { Horizontal = 11f, Top = 3f, Bottom = hasAutoBar ? 6f : 3f },
                            },
                            handoffProgressFill = new Box
                            {
                                Anchor = Anchor.BottomLeft,
                                Origin = Anchor.BottomLeft,
                                RelativeSizeAxes = Axes.X,
                                Height = 2.5f,
                                Width = hasAutoBar ? 1f : 0f,
                                Colour = PracticePalette.AccentLoop,
                                Alpha = hasAutoBar ? 0.92f : 0f,
                            },
                        },
                    },
                },
            };
        }

        public void UpdateCountdown(double gameplayTime)
        {
            if (!IsLoaded || !showOverlay)
                return;

            double remaining = manualStartTime - gameplayTime;

            if (autoNoteCount > 0 && manualStartTime > warmupStartTime)
            {
                double totalWarmup = Math.Max(1.0, manualStartTime - warmupStartTime);
                handoffProgressFill.Width = (float)Math.Clamp(remaining / totalWarmup, 0.0, 1.0);
            }

            int stage;
            if (remaining > stepMs * 3.0)
                stage = 0; // before countdown window
            else if (remaining > stepMs * 2.0)
                stage = 1; // "3"
            else if (remaining > stepMs * 1.0)
                stage = 2; // "2"
            else if (remaining > 0.0)
                stage = 3; // "1"
            else if (remaining > -Math.Min(420.0, stepMs))
                stage = 4; // "GO!"
            else
                stage = 5; // finished

            if (stage == lastStage)
                return;

            lastStage = stage;

            switch (stage)
            {
                case 0:
                    numberText.Alpha = 0f;
                    subtitlePill.Alpha = 0f;
                    break;

                case 1:
                    popNumber("3", PracticePalette.AccentStart, tiltDegrees: -5f, showSubtitle: true);
                    break;

                case 2:
                    popNumber("2", PracticePalette.AccentStart, tiltDegrees: 4.5f, showSubtitle: true);
                    break;

                case 3:
                    popNumber("1", PracticePalette.AccentEnd, tiltDegrees: -3.5f, showSubtitle: true);
                    break;

                case 4:
                    subtitlePill.ScaleTo(0.88f, 140, Easing.InQuint).FadeOut(140, Easing.OutQuint);
                    numberText.Text = "GO!";
                    numberText.Colour = PracticePalette.AccentLoop;
                    numberText.FinishTransforms();
                    numberText.RotateTo(3f).RotateTo(0f, 320, Easing.OutElasticHalf);
                    numberText.ScaleTo(1.50f).ScaleTo(1.0f, 380, Easing.OutElasticHalf);
                    numberText.FadeIn(50).Then(190).FadeOut(180, Easing.OutQuint);
                    break;

                case 5:
                    numberText.FadeOut(120, Easing.OutQuint);
                    subtitlePill.FadeOut(120, Easing.OutQuint);
                    break;
            }
        }

        private void popNumber(string text, Color4 colour, float tiltDegrees, bool showSubtitle)
        {
            numberText.Text = text;
            numberText.Colour = colour;
            numberText.FinishTransforms();
            numberText.RotateTo(tiltDegrees).RotateTo(0f, 360, Easing.OutElasticHalf);
            numberText.ScaleTo(1.55f).ScaleTo(1.0f, 380, Easing.OutElasticHalf);
            numberText.FadeTo(0.96f, 60, Easing.OutQuint);

            if (showSubtitle && subtitlePill.Alpha < 0.5f)
            {
                subtitlePill.ScaleTo(0.82f).ScaleTo(1f, 340, Easing.OutElasticHalf);
                subtitlePill.FadeIn(140, Easing.OutQuint);
            }
        }
    }
}
