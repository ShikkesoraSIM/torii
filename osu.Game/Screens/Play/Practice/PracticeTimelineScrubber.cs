// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Lines;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Input.Events;
using osu.Framework.Layout;
using osu.Game.Beatmaps;
using osu.Game.Graphics;
using osu.Game.Graphics.Cursor;
using osu.Game.Graphics.Sprites;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Difficulty;
using osu.Game.Rulesets.Mods;
using osuTK;
using osuTK.Graphics;
using osuTK.Input;

namespace osu.Game.Screens.Play.Practice
{
    /// <summary>
    /// Interactive mini strain-graph timeline scrubber for Torii Practice Mode.
    /// Supports dragging the Start handle, dragging the End handle, or sweeping a new range directly across the graph.
    /// </summary>
    public partial class PracticeTimelineScrubber : CompositeDrawable, IRequiresPrecisionCursor
    {
        private const int bucket_count = 64;
        private const float path_radius = 1.15f;
        private const float handle_grab_px = 14f;

        private enum DragMode
        {
            None,
            StartHandle,
            EndHandle,
            SweepNewRange,
        }

        private readonly LayoutValue pathLayout = new LayoutValue(Invalidation.DrawSize);
        private readonly Box[] areaBars = new Box[bucket_count];
        private SmoothPath curvePath = null!;

        private Box leftCurtain = null!;
        private Box rightCurtain = null!;
        private Container selectionBand = null!;
        private PracticeRangeHandle startHandle = null!;
        private PracticeRangeHandle endHandle = null!;
        private Box playheadLine = null!;
        private Box hoverLine = null!;
        private Container hoverBadge = null!;
        private OsuSpriteText hoverBadgeText = null!;

        private CancellationTokenSource? calcCts;
        private float[] values = Array.Empty<float>();

        private double beatmapStart;
        private double beatmapEnd;
        private double selectedStart;
        private double selectedEnd;
        private double? currentPlayheadTime;

        private DragMode dragMode = DragMode.None;
        private double sweepAnchorTime;

        public Action<double, double>? RangeChanged;
        public Action<PracticePreviewViewMode>? ActiveEdgeChanged;

        public PracticeTimelineScrubber()
        {
            AddLayout(pathLayout);
            Masking = true;
            CornerRadius = 7f;
            BorderThickness = 1f;
            BorderColour = PracticePalette.BorderSubtle;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            var barsContainer = new Container
            {
                RelativeSizeAxes = Axes.Both,
                Padding = new MarginPadding { Top = path_radius + 4f, Bottom = path_radius, Left = path_radius, Right = path_radius },
            };

            float barWidth = 1f / bucket_count;
            var barGradient = ColourInfo.GradientVertical(PracticePalette.AccentStart.Opacity(0.36f), PracticePalette.AccentStart.Opacity(0.02f));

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
                    Colour = barGradient,
                };
                areaBars[i] = bar;
                barsContainer.Add(bar);
            }

            InternalChildren = new Drawable[]
            {
                new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = new Color4(10, 11, 17, 255),
                },
                barsContainer,
                curvePath = new SmoothPath
                {
                    AutoSizeAxes = Axes.None,
                    RelativeSizeAxes = Axes.Both,
                    PathRadius = path_radius,
                    Colour = PracticePalette.AccentStart.Lighten(0.20f),
                    Alpha = 0f,
                },
                // Smooth feathered vignette curtains outside [selectedStart, selectedEnd]
                leftCurtain = new Box
                {
                    Anchor = Anchor.TopLeft,
                    Origin = Anchor.TopLeft,
                    RelativeSizeAxes = Axes.Both,
                    Width = 0f,
                    Colour = ColourInfo.GradientHorizontal(Color4.Black.Opacity(0.50f), Color4.Black.Opacity(0.14f)),
                },
                rightCurtain = new Box
                {
                    Anchor = Anchor.TopRight,
                    Origin = Anchor.TopRight,
                    RelativeSizeAxes = Axes.Both,
                    Width = 0f,
                    Colour = ColourInfo.GradientHorizontal(Color4.Black.Opacity(0.14f), Color4.Black.Opacity(0.50f)),
                },
                selectionBand = new Container
                {
                    Anchor = Anchor.TopLeft,
                    Origin = Anchor.TopLeft,
                    RelativePositionAxes = Axes.X,
                    RelativeSizeAxes = Axes.Both,
                    Children = new Drawable[]
                    {
                        new Box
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
                    },
                },
                playheadLine = new Box
                {
                    Anchor = Anchor.TopLeft,
                    Origin = Anchor.TopCentre,
                    RelativePositionAxes = Axes.X,
                    RelativeSizeAxes = Axes.Y,
                    Width = 1.5f,
                    Colour = Color4.White.Opacity(0.85f),
                    Alpha = 0f,
                },
                hoverLine = new Box
                {
                    Anchor = Anchor.TopLeft,
                    Origin = Anchor.TopCentre,
                    RelativePositionAxes = Axes.X,
                    RelativeSizeAxes = Axes.Y,
                    Width = 1f,
                    Colour = Color4.White.Opacity(0.35f),
                    Alpha = 0f,
                },
                startHandle = new PracticeRangeHandle(PracticePalette.AccentStart),
                endHandle = new PracticeRangeHandle(PracticePalette.AccentEnd),
                hoverBadge = new Container
                {
                    Anchor = Anchor.TopLeft,
                    Origin = Anchor.TopCentre,
                    RelativePositionAxes = Axes.X,
                    AutoSizeAxes = Axes.Both,
                    Y = 3f,
                    Masking = true,
                    CornerRadius = 3f,
                    Alpha = 0f,
                    Children = new Drawable[]
                    {
                        new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = new Color4(8, 10, 15, 225),
                        },
                        hoverBadgeText = new OsuSpriteText
                        {
                            Font = OsuFont.Default.With(size: 10f, weight: FontWeight.SemiBold),
                            Colour = Color4.White.Opacity(0.92f),
                            Margin = new MarginPadding { Horizontal = 4f, Vertical = 1f },
                        },
                    },
                },
            };
        }

        public void SetRange(double bmStart, double bmEnd, double start, double end, double? playhead = null)
        {
            if (!double.IsFinite(bmStart)) bmStart = 0;
            if (!double.IsFinite(bmEnd)) bmEnd = bmStart + 1.0;
            if (!double.IsFinite(start)) start = bmStart;
            if (!double.IsFinite(end)) end = bmEnd;

            beatmapStart = bmStart;
            beatmapEnd = Math.Max(bmStart + 1.0, bmEnd);
            selectedStart = Math.Clamp(start, beatmapStart, beatmapEnd);
            selectedEnd = Math.Clamp(end, selectedStart, beatmapEnd);
            currentPlayheadTime = playhead.HasValue && double.IsFinite(playhead.Value) ? playhead : null;
            updateOverlayGeometry();
        }

        public void LoadStrainGraph(WorkingBeatmap? working, RulesetInfo? rulesetInfo, IReadOnlyList<Mod> mods)
        {
            calcCts?.Cancel();

            if (working == null || rulesetInfo == null)
                return;

            var cts = calcCts = new CancellationTokenSource();
            var modsSnapshot = mods.Select(m => m.DeepClone()).ToArray();

            Task.Run(() =>
            {
                try
                {
                    var rulesetInstance = rulesetInfo.CreateInstance();
                    var calculator = rulesetInstance.CreateDifficultyCalculator(working);
                    var data = calculator.CalculateStrainGraph(modsSnapshot, bucket_count, cts.Token);

                    if (cts.IsCancellationRequested || IsDisposed)
                        return;

                    Schedule(() =>
                    {
                        if (!cts.IsCancellationRequested && !IsDisposed)
                            applyStrainData(data);
                    });
                }
                catch
                {
                }
            }, cts.Token);
        }

        private void applyStrainData(DifficultyCalculator.StrainGraphData data)
        {
            values = data.Values;

            for (int i = 0; i < bucket_count; i++)
            {
                float target = i < values.Length ? values[i] : 0f;
                areaBars[i].ResizeHeightTo(target, 220, Easing.OutQuint);
            }

            pathLayout.Invalidate();
        }

        protected override void Update()
        {
            base.Update();

            if (!pathLayout.IsValid)
            {
                rebuildCurvePath();
                pathLayout.Validate();
            }
        }

        private void rebuildCurvePath()
        {
            curvePath.ClearVertices();

            if (values.Length < 2 || DrawWidth <= path_radius * 2 || DrawHeight <= path_radius * 2 + 4f)
            {
                curvePath.Alpha = 0f;
                return;
            }

            float innerWidth = DrawWidth - 2f * path_radius;
            float innerHeight = DrawHeight - 2f * path_radius - 4f;

            for (int i = 0; i < values.Length; i++)
            {
                float x = path_radius + i / (float)(values.Length - 1) * innerWidth;
                float y = 4f + path_radius + (1f - values[i]) * innerHeight;
                curvePath.AddVertex(new Vector2(x, y));
            }

            curvePath.FadeIn(180, Easing.OutQuint);
        }

        private float timeToFraction(double t)
        {
            double span = Math.Max(1.0, beatmapEnd - beatmapStart);
            return (float)Math.Clamp((t - beatmapStart) / span, 0.0, 1.0);
        }

        private double xToTime(float localX)
        {
            float frac = DrawWidth > 0 ? Math.Clamp(localX / DrawWidth, 0f, 1f) : 0f;
            return beatmapStart + frac * Math.Max(1.0, beatmapEnd - beatmapStart);
        }

        private void updateOverlayGeometry()
        {
            if (!IsLoaded)
                return;

            float sFrac = timeToFraction(selectedStart);
            float eFrac = timeToFraction(selectedEnd);

            leftCurtain.Width = sFrac;
            rightCurtain.Width = Math.Max(0f, 1f - eFrac);
            selectionBand.X = sFrac;
            selectionBand.Width = Math.Max(0.002f, eFrac - sFrac);

            startHandle.X = sFrac;
            endHandle.X = eFrac;

            if (currentPlayheadTime.HasValue)
            {
                playheadLine.X = timeToFraction(currentPlayheadTime.Value);
                playheadLine.Alpha = 1f;
            }
            else
            {
                playheadLine.Alpha = 0f;
            }
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            updateOverlayGeometry();
        }

        protected override bool OnMouseMove(MouseMoveEvent e)
        {
            updateHover(e.MousePosition.X);
            return base.OnMouseMove(e);
        }

        protected override void OnHoverLost(HoverLostEvent e)
        {
            if (dragMode == DragMode.None)
            {
                hoverLine.FadeOut(120);
                hoverBadge.FadeOut(120);
                startHandle.SetInteractionState(false, false);
                endHandle.SetInteractionState(false, false);
            }

            base.OnHoverLost(e);
        }

        protected override bool OnMouseDown(MouseDownEvent e)
        {
            if (e.Button != MouseButton.Left)
                return false;

            float mouseX = e.MousePosition.X;
            float startPx = timeToFraction(selectedStart) * DrawWidth;
            float endPx = timeToFraction(selectedEnd) * DrawWidth;

            float distStart = Math.Abs(mouseX - startPx);
            float distEnd = Math.Abs(mouseX - endPx);

            if (distStart <= handle_grab_px && distStart <= distEnd)
            {
                dragMode = DragMode.StartHandle;
                startHandle.SetInteractionState(true, true);
                endHandle.SetInteractionState(false, false);
                ActiveEdgeChanged?.Invoke(PracticePreviewViewMode.Start);
            }
            else if (distEnd <= handle_grab_px)
            {
                dragMode = DragMode.EndHandle;
                startHandle.SetInteractionState(false, false);
                endHandle.SetInteractionState(true, true);
                ActiveEdgeChanged?.Invoke(PracticePreviewViewMode.End);
            }
            else
            {
                dragMode = DragMode.SweepNewRange;
                sweepAnchorTime = xToTime(mouseX);
                ActiveEdgeChanged?.Invoke(PracticePreviewViewMode.Start);
                applyDragPosition(mouseX);
            }

            return true;
        }

        protected override bool OnDragStart(DragStartEvent e) => e.Button == MouseButton.Left && dragMode != DragMode.None;

        protected override void OnDrag(DragEvent e)
        {
            applyDragPosition(e.MousePosition.X);
            updateHover(e.MousePosition.X);
            base.OnDrag(e);
        }

        protected override void OnDragEnd(DragEndEvent e)
        {
            dragMode = DragMode.None;
            updateHover(e.MousePosition.X);
            base.OnDragEnd(e);
        }

        protected override void OnMouseUp(MouseUpEvent e)
        {
            dragMode = DragMode.None;
            updateHover(e.MousePosition.X);
            base.OnMouseUp(e);
        }

        private void applyDragPosition(float localX)
        {
            double t = xToTime(localX);
            double minGap = Math.Min(PracticeSectionConfig.MIN_SECTION_MS, Math.Max(0, beatmapEnd - beatmapStart));

            switch (dragMode)
            {
                case DragMode.StartHandle:
                    selectedStart = Math.Clamp(t, beatmapStart, Math.Max(beatmapStart, selectedEnd - minGap));
                    break;

                case DragMode.EndHandle:
                    selectedEnd = Math.Clamp(t, Math.Min(beatmapEnd, selectedStart + minGap), beatmapEnd);
                    break;

                case DragMode.SweepNewRange:
                    if (Math.Abs(t - sweepAnchorTime) < minGap)
                    {
                        selectedStart = Math.Clamp(sweepAnchorTime, beatmapStart, Math.Max(beatmapStart, beatmapEnd - minGap));
                        selectedEnd = Math.Max(selectedStart + minGap, selectedEnd);
                        selectedEnd = Math.Clamp(selectedEnd, selectedStart + minGap, beatmapEnd);
                    }
                    else
                    {
                        selectedStart = Math.Min(sweepAnchorTime, t);
                        selectedEnd = Math.Max(sweepAnchorTime, t);
                    }
                    break;
            }

            updateOverlayGeometry();
            RangeChanged?.Invoke(selectedStart, selectedEnd);
        }

        private void updateHover(float localX)
        {
            if (DrawWidth <= 0)
                return;

            float frac = Math.Clamp(localX / DrawWidth, 0f, 1f);
            double t = xToTime(localX);

            float startPx = timeToFraction(selectedStart) * DrawWidth;
            float endPx = timeToFraction(selectedEnd) * DrawWidth;
            float distStart = Math.Abs(localX - startPx);
            float distEnd = Math.Abs(localX - endPx);

            bool hoverStart = dragMode == DragMode.StartHandle || (dragMode == DragMode.None && distStart <= handle_grab_px && distStart <= distEnd);
            bool hoverEnd = dragMode == DragMode.EndHandle || (dragMode == DragMode.None && !hoverStart && distEnd <= handle_grab_px);

            startHandle.SetInteractionState(hoverStart, dragMode == DragMode.StartHandle);
            endHandle.SetInteractionState(hoverEnd, dragMode == DragMode.EndHandle);

            hoverLine.X = frac;
            hoverLine.Alpha = (hoverStart || hoverEnd) ? 0f : 1f;

            string ts = PracticeSectionConfig.FormatTime(t, showTenths: true);
            if (hoverStart)
            {
                hoverBadgeText.Text = $"Start  {ts}";
                hoverBadgeText.Colour = PracticePalette.AccentStart.Lighten(0.18f);
            }
            else if (hoverEnd)
            {
                hoverBadgeText.Text = $"End  {ts}";
                hoverBadgeText.Colour = PracticePalette.AccentEnd.Lighten(0.18f);
            }
            else
            {
                hoverBadgeText.Text = ts;
                hoverBadgeText.Colour = Color4.White.Opacity(0.92f);
            }

            hoverBadge.X = Math.Clamp(frac, 0.12f, 0.88f);
            hoverBadge.Alpha = 1f;
        }

        protected override void Dispose(bool isDisposing)
        {
            calcCts?.Cancel();
            calcCts?.Dispose();
            base.Dispose(isDisposing);
        }
    }
}
