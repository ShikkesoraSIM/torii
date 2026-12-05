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
        private int autoLeadInCount;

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

        public void UpdatePreview(IBeatmap? targetBeatmap, double start, double end, bool isolateSection, int autoLeadIn)
        {
            beatmap = targetBeatmap;
            startTime = start;
            endTime = end;
            isolate = isolateSection;
            autoLeadInCount = autoLeadIn;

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

            footerHint.Text = autoLeadInCount > 0
                ? $"Note #{firstIdx + 1} (Auto {Math.Min(autoLeadInCount, Math.Max(0, slice.Count - 1))}) · Click to snap"
                : $"Note #{firstIdx + 1} · Click circle to snap";

            float w = canvas.DrawWidth;
            float hCanvas = canvas.DrawHeight;

            // 1. Sequence connector line between upcoming notes
            if (slice.Count >= 2)
            {
                var seqPath = new Path
                {
                    AutoSizeAxes = Axes.None,
                    RelativeSizeAxes = Axes.Both,
                    PathRadius = 0.85f,
                    Colour = Color4.White.Opacity(0.14f),
                };

                foreach (var item in slice)
                {
                    if (item.RelFromStart >= 0)
                        seqPath.AddVertex(new Vector2(item.NormPos.X * w, item.NormPos.Y * hCanvas));
                }

                if (seqPath.Vertices.Count >= 2)
                    canvas.Add(seqPath);
            }

            // 2. Slider body previews (subtle curved path)
            foreach (var item in slice)
            {
                if (item.Obj is IHasPath hasPath && item.Obj is IHasPosition hasPos && hasPath.Path != null)
                {
                    var sliderPath = new Path
                    {
                        AutoSizeAxes = Axes.None,
                        RelativeSizeAxes = Axes.Both,
                        PathRadius = 2.6f,
                        Colour = getNoteColour(item.RelFromStart, out float sAlpha).Opacity(sAlpha * 0.42f),
                    };

                    const int samples = 7;
                    for (int s = 0; s <= samples; s++)
                    {
                        Vector2 p = hasPos.Position + hasPath.Path.PositionAt(s / (float)samples);
                        float nx = Math.Clamp(p.X / playfield_width, 0f, 1f);
                        float ny = Math.Clamp(p.Y / playfield_height, 0f, 1f);
                        sliderPath.AddVertex(new Vector2(nx * w, ny * hCanvas));
                    }

                    canvas.Add(sliderPath);
                }
            }

            // 3. Draw clickable note markers in reverse order so note #1 sits cleanly on top
            for (int idx = slice.Count - 1; idx >= 0; idx--)
            {
                var item = slice[idx];
                Color4 colour = getNoteColour(item.RelFromStart, out float alpha);
                bool isPrimaryStart = (autoLeadInCount == 0 && item.RelFromStart == 0)
                    || (autoLeadInCount > 0 && item.RelFromStart == autoLeadInCount);
                bool isAutoNote = autoLeadInCount > 0 && item.RelFromStart >= 0 && item.RelFromStart < autoLeadInCount;

                string badgeText;
                if (item.RelFromStart < 0)
                    badgeText = $"{item.RelFromStart}";
                else if (isAutoNote)
                    badgeText = $"A{item.RelFromStart + 1}";
                else
                    badgeText = $"{(autoLeadInCount > 0 ? item.RelFromStart - autoLeadInCount + 1 : item.RelFromStart + 1)}";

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
                    Position = new Vector2(item.NormPos.X * w, item.NormPos.Y * hCanvas),
                };

                canvas.Add(marker);
            }
        }

        private Color4 getNoteColour(int relFromStart, out float alpha)
        {
            if (relFromStart < 0)
            {
                alpha = 0.32f;
                return Color4.White;
            }

            if (autoLeadInCount > 0 && relFromStart < autoLeadInCount)
            {
                alpha = 0.90f;
                return PracticePalette.AccentLoop;
            }

            if ((autoLeadInCount == 0 && relFromStart == 0) || (autoLeadInCount > 0 && relFromStart == autoLeadInCount))
            {
                alpha = 1.0f;
                return PracticePalette.AccentStart;
            }

            int stepsAhead = autoLeadInCount > 0 ? relFromStart - autoLeadInCount : relFromStart;
            alpha = Math.Clamp(0.82f - stepsAhead * 0.055f, 0.34f, 0.82f);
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
                    outerRing = new Circle
                    {
                        Anchor = Anchor.Centre,
                        Origin = Anchor.Centre,
                        Size = new Vector2(Size.X + (isPrimary ? 5f : 3f)),
                        Colour = colour.Opacity(isPrimary ? 0.34f : 0f),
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
