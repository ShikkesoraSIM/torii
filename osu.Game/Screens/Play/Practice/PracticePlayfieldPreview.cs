// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Framework.Allocation;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Lines;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Input.Events;
using osu.Framework.Layout;
using osu.Framework.Localisation;
using osu.Game.Beatmaps;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Types;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Screens.Play.Practice
{
    /// <summary>
    /// Framed 4:3 (512x384) mini playfield preview showing the exact notes around the selected Practice StartTime.
    /// Players can click any circle to snap StartTime directly to that hit object's timestamp.
    /// </summary>
    public partial class PracticePlayfieldPreview : CompositeDrawable
    {
        private const float playfield_width = 512f;
        private const float playfield_height = 384f;
        private const int max_upcoming_objects = 12;
        private const int max_preceding_context = 2;

        private readonly LayoutValue rebuildLayout = new LayoutValue(Invalidation.DrawSize);

        private Container canvas = null!;
        private OsuSpriteText footerHint = null!;

        private IBeatmap? beatmap;
        private double startTime;
        private double endTime;
        private bool isolate;
        private double autoLeadInMs;

        public Action<double>? OnObjectSelected;

        public PracticePlayfieldPreview()
        {
            AddLayout(rebuildLayout);
            Masking = true;
            CornerRadius = 8f;
            BorderThickness = 1f;
            BorderColour = PracticePalette.BorderSubtle;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            InternalChildren = new Drawable[]
            {
                new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = new Color4(9, 11, 17, 255),
                },
                // Subtle playfield center crosshair for spatial orientation
                new Box
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    RelativeSizeAxes = Axes.X,
                    Height = 1f,
                    Colour = Color4.White.Opacity(0.045f),
                },
                new Box
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    RelativeSizeAxes = Axes.Y,
                    Width = 1f,
                    Colour = Color4.White.Opacity(0.045f),
                },
                canvas = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Padding = new MarginPadding(12f),
                },
                footerHint = new OsuSpriteText
                {
                    Anchor = Anchor.BottomLeft,
                    Origin = Anchor.BottomLeft,
                    Margin = new MarginPadding { Left = 6f, Bottom = 3f },
                    Text = "Click a note to snap start",
                    Font = OsuFont.Default.With(size: 9.5f, weight: FontWeight.Medium),
                    Colour = Color4.White.Opacity(0.42f),
                },
            };
        }

        public void UpdatePreview(IBeatmap? targetBeatmap, double start, double end, bool isolateSection, double autoLeadInDurationMs)
        {
            beatmap = targetBeatmap;
            startTime = start;
            endTime = end;
            isolate = isolateSection;
            autoLeadInMs = autoLeadInDurationMs;

            rebuildLayout.Invalidate();
        }

        protected override void Update()
        {
            base.Update();

            if (!rebuildLayout.IsValid)
            {
                rebuildCanvas();
                rebuildLayout.Validate();
            }
        }

        private void rebuildCanvas()
        {
            if (!IsLoaded)
                return;

            canvas.Clear();

            if (beatmap == null || beatmap.HitObjects.Count == 0 || canvas.DrawWidth <= 8f || canvas.DrawHeight <= 8f)
            {
                footerHint.Text = "No notes available";
                return;
            }

            var all = beatmap.HitObjects;

            // Find index of first hit object >= startTime.
            int firstIdx = all.Count - 1;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].StartTime >= startTime - 1.0)
                {
                    firstIdx = i;
                    break;
                }
            }

            int windowStart = Math.Max(0, firstIdx - max_preceding_context);
            int windowEnd = Math.Min(all.Count - 1, firstIdx + max_upcoming_objects - 1);

            double firstStartTime = all[firstIdx].StartTime;
            double autoCutoffTime = autoLeadInMs > 0 ? firstStartTime + autoLeadInMs : double.NegativeInfinity;

            // Determine exact first manual hit object index (always leaving at least 1 manual note if possible).
            int firstManualRel = 0;
            if (autoLeadInMs > 0)
            {
                for (int i = firstIdx; i <= windowEnd; i++)
                {
                    if (all[i].StartTime < autoCutoffTime && i < all.Count - 1)
                        firstManualRel = (i - firstIdx) + 1;
                    else
                        break;
                }
            }

            var slice = new List<(HitObject Obj, int GlobalIndex, int RelFromStart, Vector2 NormPos)>();
            bool has2D = all[firstIdx] is IHasPosition;

            for (int i = windowStart; i <= windowEnd; i++)
            {
                var h = all[i];
                int rel = i - firstIdx;

                if (rel > 0 && isolate && h.StartTime > endTime)
                    break;

                Vector2 normPos;
                if (has2D && h is IHasPosition pos)
                {
                    normPos = new Vector2(
                        Math.Clamp(pos.Position.X / playfield_width, 0f, 1f),
                        Math.Clamp(pos.Position.Y / playfield_height, 0f, 1f)
                    );
                }
                else
                {
                    float tFrac = windowEnd > windowStart ? (i - windowStart) / (float)(windowEnd - windowStart) : 0.5f;
                    normPos = new Vector2(tFrac, 0.5f);
                }

                slice.Add((h, i, rel, normPos));
            }

            if (slice.Count == 0)
            {
                footerHint.Text = "No notes in window";
                return;
            }

            footerHint.Text = autoLeadInMs > 0
                ? $"#{firstIdx + 1} · Auto {PracticeSectionConfig.FormatWarmupSeconds(autoLeadInMs)} · Click to snap"
                : $"#{firstIdx + 1} · {PracticeSectionConfig.FormatTime(firstStartTime, showTenths: true)} · Click to snap";

            float w = canvas.DrawWidth;
            float hCanvas = canvas.DrawHeight;

            // Preserve true 4:3 playfield aspect ratio inside the canvas so slider curves never stretch.
            float scale = Math.Min(w / playfield_width, hCanvas / playfield_height);
            float offsetX = (w - playfield_width * scale) * 0.5f;
            float offsetY = (hCanvas - playfield_height * scale) * 0.5f;

            Vector2 toCanvas(Vector2 playfieldPos) => new Vector2(
                offsetX + Math.Clamp(playfieldPos.X, 0f, playfield_width) * scale,
                offsetY + Math.Clamp(playfieldPos.Y, 0f, playfield_height) * scale);

            // 1. Slider body previews (clean smooth curves anchored accurately via PositionInBoundingBox, NO followpoints)
            for (int idx = slice.Count - 1; idx >= 0; idx--)
            {
                var item = slice[idx];
                if (item.Obj is IHasPath hasPath && item.Obj is IHasPosition hasPos && hasPath.Path != null)
                {
                    Color4 sliderColour = getNoteColour(item.RelFromStart, firstManualRel, out float sAlpha);
                    const int samples = 24;
                    var pts = new Vector2[samples + 1];

                    for (int s = 0; s <= samples; s++)
                        pts[s] = toCanvas(hasPos.Position + hasPath.Path.PositionAt(s / (float)samples));

                    // Skip degenerate zero-length slider paths
                    if ((pts[samples] - pts[0]).LengthSquared < 1f)
                        continue;

                    var borderPath = new SmoothPath
                    {
                        Anchor = Anchor.TopLeft,
                        Origin = Anchor.TopLeft,
                        PathRadius = 6.2f,
                        Colour = sliderColour.Opacity(sAlpha * 0.55f),
                    };

                    var fillPath = new SmoothPath
                    {
                        Anchor = Anchor.TopLeft,
                        Origin = Anchor.TopLeft,
                        PathRadius = 4.6f,
                        Colour = new Color4(18, 22, 34, 255).Opacity(sAlpha * 0.88f),
                    };

                    for (int s = 0; s <= samples; s++)
                    {
                        borderPath.AddVertex(pts[s]);
                        fillPath.AddVertex(pts[s]);
                    }

                    // PositionInBoundingBox(Zero) returns -vertexBounds.TopLeft, so negating places vertex (pts[0]) at exact pts[0].
                    borderPath.Position = -borderPath.PositionInBoundingBox(Vector2.Zero);
                    fillPath.Position = -fillPath.PositionInBoundingBox(Vector2.Zero);

                    canvas.Add(borderPath);
                    canvas.Add(fillPath);

                    // Clean tail cap dot (and subtle repeat indicator for reverse sliders)
                    int repeats = item.Obj is IHasRepeats hasRepeats ? hasRepeats.RepeatCount : 0;
                    if (repeats > 0)
                    {
                        canvas.Add(new Container
                        {
                            Anchor = Anchor.TopLeft,
                            Origin = Anchor.Centre,
                            Position = pts[samples],
                            AutoSizeAxes = Axes.Both,
                            Masking = true,
                            CornerRadius = 3f,
                            Children = new Drawable[]
                            {
                                new Box
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    Colour = new Color4(12, 16, 24, 230),
                                },
                                new OsuSpriteText
                                {
                                    Text = $"x{repeats + 1}",
                                    Font = OsuFont.Default.With(size: 7.5f, weight: FontWeight.Bold),
                                    Colour = sliderColour.Opacity(Math.Min(1f, sAlpha + 0.15f)),
                                    Margin = new MarginPadding { Horizontal = 2.5f, Vertical = 0.5f },
                                },
                            },
                        });
                    }
                    else
                    {
                        canvas.Add(new Circle
                        {
                            Anchor = Anchor.TopLeft,
                            Origin = Anchor.Centre,
                            Position = pts[samples],
                            Size = new Vector2(4.2f),
                            Colour = sliderColour.Opacity(sAlpha * 0.72f),
                        });
                    }
                }
            }

            // 2. Draw clickable note markers in reverse order so the primary start note sits cleanly on top
            for (int idx = slice.Count - 1; idx >= 0; idx--)
            {
                var item = slice[idx];
                Color4 colour = getNoteColour(item.RelFromStart, firstManualRel, out float alpha);
                bool isPrimaryStart = item.RelFromStart == firstManualRel;
                bool isAutoNote = autoLeadInMs > 0 && item.RelFromStart >= 0 && item.RelFromStart < firstManualRel;

                string badgeText;
                if (item.RelFromStart < 0)
                    badgeText = $"{item.RelFromStart}";
                else if (isAutoNote)
                    badgeText = "A";
                else
                    badgeText = $"{item.RelFromStart - firstManualRel + 1}";

                Vector2 markerPos = has2D && item.Obj is IHasPosition objPos
                    ? toCanvas(objPos.Position)
                    : new Vector2(item.NormPos.X * w, item.NormPos.Y * hCanvas);

                double capturedTime = item.Obj.StartTime;
                var marker = new PlayfieldNoteMarker(
                    badgeText,
                    colour,
                    alpha,
                    isPrimaryStart,
                    isAutoNote,
                    $"Snap start to #{item.GlobalIndex + 1} ({PracticeSectionConfig.FormatTime(capturedTime, showTenths: true)})",
                    () => OnObjectSelected?.Invoke(capturedTime))
                {
                    Anchor = Anchor.TopLeft,
                    Origin = Anchor.Centre,
                    Position = markerPos,
                };

                canvas.Add(marker);
            }
        }

        private Color4 getNoteColour(int relFromStart, int firstManualRel, out float alpha)
        {
            if (relFromStart < 0)
            {
                alpha = 0.28f;
                return Color4.White;
            }

            if (autoLeadInMs > 0 && relFromStart < firstManualRel)
            {
                // Dimmed ghosted appearance matching how Auto 3s notes render in gameplay
                alpha = 0.45f;
                return PracticePalette.AccentLoop;
            }

            if (relFromStart == firstManualRel)
            {
                alpha = 1.0f;
                return PracticePalette.AccentStart;
            }

            int stepsAhead = relFromStart - firstManualRel;
            alpha = Math.Clamp(0.84f - stepsAhead * 0.055f, 0.36f, 0.84f);
            return Color4Extensions.FromHex("#CBD5E1");
        }

        private partial class PlayfieldNoteMarker : OsuClickableContainer, IHasTooltip
        {
            public LocalisableString TooltipText { get; }

            private readonly string label;
            private readonly Color4 colour;
            private readonly float baseAlpha;
            private readonly bool isPrimary;
            private readonly bool isAuto;

            private Circle outerRing = null!;

            public PlayfieldNoteMarker(
                string label,
                Color4 colour,
                float baseAlpha,
                bool isPrimary,
                bool isAuto,
                string tooltip,
                Action onClick)
            {
                this.label = label;
                this.colour = colour;
                this.baseAlpha = baseAlpha;
                this.isPrimary = isPrimary;
                this.isAuto = isAuto;
                TooltipText = tooltip;

                float diameter = isPrimary ? 19f : (isAuto ? 17f : 15f);
                Size = new Vector2(diameter);
                Action = onClick;
            }

            [BackgroundDependencyLoader]
            private void load()
            {
                Alpha = baseAlpha;
                Children = new Drawable[]
                {
                    // Subtle dark shadow behind each note marker so overlapping streams/stacks stay readable
                    new Circle
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Size = new Vector2(Size.X + 3f),
                        Colour = Color4.Black.Opacity(0.55f),
                    },
                    outerRing = new Circle
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Size = new Vector2(Size.X + (isPrimary ? 5.5f : 3.5f)),
                        Colour = colour.Opacity(isPrimary ? 0.36f : 0f),
                    },
                    new CircularContainer
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        RelativeSizeAxes = Axes.Both,
                        Masking = true,
                        BorderThickness = isPrimary ? 1.8f : 1.2f,
                        BorderColour = colour,
                        Children = new Drawable[]
                        {
                            new Box
                            {
                                RelativeSizeAxes = Axes.Both,
                                Colour = isPrimary ? colour.Opacity(0.32f) : new Color4(16, 19, 28, 225),
                            },
                            new OsuSpriteText
                            {
                                Anchor = Anchor.Centre,
                                Origin = Anchor.Centre,
                                Text = label,
                                Font = OsuFont.Default.With(size: isPrimary ? 9.5f : 8.5f, weight: FontWeight.Bold),
                                Colour = isPrimary ? Color4.White : colour.Lighten(0.15f),
                            },
                        },
                    },
                };
            }

            protected override bool OnHover(HoverEvent e)
            {
                this.FadeTo(1f, 90, Easing.OutQuint);
                this.ScaleTo(1.22f, 110, Easing.OutQuint);
                outerRing.FadeColour(Color4.White.Opacity(0.45f), 90);
                return base.OnHover(e);
            }

            protected override void OnHoverLost(HoverLostEvent e)
            {
                this.FadeTo(baseAlpha, 120, Easing.OutQuint);
                this.ScaleTo(1f, 120, Easing.OutQuint);
                outerRing.FadeColour(colour.Opacity(isPrimary ? 0.34f : 0f), 120);
                base.OnHoverLost(e);
            }
        }
    }
}
