// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Framework.Allocation;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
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
using osu.Game.Graphics.Cursor;
using osu.Game.Graphics.Sprites;
using osu.Game.Overlays;
using osu.Game.Rulesets.Objects;
using osu.Game.Rulesets.Objects.Types;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Screens.Play.Practice
{
    public enum PracticePreviewViewMode
    {
        Start,
        End,
    }

    /// <summary>
    /// Framed 4:3 (512x384) interactive mini playfield preview supporting both Start View (blue) and End View (orange),
    /// click-to-snap on any circle, scroll-to-step, accurate curved slider rendering without followpoints,
    /// and live animated + audio playback preview of the selected section.
    /// </summary>
    public partial class PracticePlayfieldPreview : CompositeDrawable, IRequiresPrecisionCursor
    {
        private const float playfield_width = 512f;
        private const float playfield_height = 384f;
        private const int max_static_objects = 10;
        private const double approach_window_ms = 620.0;
        private const double post_hit_fade_ms = 240.0;
        private const double max_preview_duration_ms = 4600.0;

        [Resolved(CanBeNull = true)]
        private MusicController? music { get; set; }

        private readonly LayoutValue rebuildLayout = new LayoutValue(Invalidation.DrawSize);
        private readonly bool allowAudioPreview;

        private Container staticCanvas = null!;
        private Container playbackCanvas = null!;
        private Box playbackProgressFill = null!;
        private OsuSpriteText viewBadgeText = null!;
        private Container viewBadge = null!;
        private OsuSpriteText footerHint = null!;

        private IBeatmap? beatmap;
        private double startTime;
        private double endTime;
        private bool isolate;
        private double autoLeadInMs;
        private PracticePreviewViewMode viewMode = PracticePreviewViewMode.Start;

        // Live playback preview state
        private bool isPlayingPreview;
        private double previewWindowStart;
        private double previewWindowEnd;
        private double previewCurrentTime;
        private bool usingMusicTrack;
        private bool savedMusicWasPlaying;
        private double savedMusicTime;
        private readonly List<LivePreviewObject> liveObjects = new List<LivePreviewObject>();

        public bool IsPlayingPreview => isPlayingPreview;
        public PracticePreviewViewMode ViewMode => viewMode;

        public Action<double>? OnObjectSelected;
        public Action<int>? OnScrollStep;
        public Action<bool>? OnPreviewPlaybackStateChanged;

        public PracticePlayfieldPreview(bool allowAudioPreview = false)
        {
            this.allowAudioPreview = allowAudioPreview;
            AddLayout(rebuildLayout);
            Masking = true;
            CornerRadius = 9f;
            BorderThickness = 1.2f;
            BorderColour = PracticePalette.AccentStart.Opacity(0.45f);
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
                staticCanvas = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Padding = new MarginPadding { Horizontal = 16f, Top = 18f, Bottom = 22f },
                },
                playbackCanvas = new Container
                {
                    RelativeSizeAxes = Axes.Both,
                    Padding = new MarginPadding { Horizontal = 16f, Top = 18f, Bottom = 22f },
                    Alpha = 0f,
                },
                // Bottom scrim so footer text never collides with circles
                new Box
                {
                    Anchor = Anchor.BottomLeft,
                    Origin = Anchor.BottomLeft,
                    RelativeSizeAxes = Axes.X,
                    Height = 20f,
                    Colour = ColourInfo.GradientVertical(new Color4(9, 11, 17, 0), new Color4(9, 11, 17, 235)),
                },
                // Top-left crisp view mode badge ("START" blue / "END" orange)
                viewBadge = new Container
                {
                    Anchor = Anchor.TopLeft,
                    Origin = Anchor.TopLeft,
                    Margin = new MarginPadding { Left = 6f, Top = 5f },
                    AutoSizeAxes = Axes.Both,
                    Masking = true,
                    CornerRadius = 4f,
                    BorderThickness = 1f,
                    BorderColour = PracticePalette.AccentStart.Opacity(0.55f),
                    Children = new Drawable[]
                    {
                        new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = new Color4(10, 13, 22, 215),
                        },
                        viewBadgeText = new OsuSpriteText
                        {
                            Text = "START",
                            Font = OsuFont.Default.With(size: 8.5f, weight: FontWeight.Bold),
                            Colour = PracticePalette.AccentStart,
                            Margin = new MarginPadding { Horizontal = 5f, Vertical = 1.5f },
                        },
                    },
                },
                footerHint = new OsuSpriteText
                {
                    Anchor = Anchor.BottomLeft,
                    Origin = Anchor.BottomLeft,
                    Margin = new MarginPadding { Left = 7f, Bottom = 4f },
                    Text = "Click note to snap",
                    Font = OsuFont.Default.With(size: 9.5f, weight: FontWeight.Medium),
                    Colour = Color4.White.Opacity(0.54f),
                },
                // Smooth live playback progress bar at the very bottom edge
                playbackProgressFill = new Box
                {
                    Anchor = Anchor.BottomLeft,
                    Origin = Anchor.BottomLeft,
                    RelativeSizeAxes = Axes.X,
                    Height = 2.2f,
                    Width = 0f,
                    Colour = PracticePalette.AccentStart,
                    Alpha = 0f,
                },
            };
        }

        public void SetViewMode(PracticePreviewViewMode mode)
        {
            if (viewMode == mode)
                return;

            bool wasPlaying = isPlayingPreview;
            if (wasPlaying)
                StopPreviewPlayback(restoreMusic: true);

            viewMode = mode;
            updateViewChrome();
            if (IsLoaded)
            {
                viewBadge.ScaleTo(0.80f).ScaleTo(1f, 340, Easing.OutElasticHalf);
                viewBadge.RotateTo(mode == PracticePreviewViewMode.End ? 4f : -4f).RotateTo(0f, 320, Easing.OutElasticHalf);
            }
            rebuildLayout.Invalidate();
        }

        public void UpdatePreview(IBeatmap? targetBeatmap, double start, double end, bool isolateSection, double autoLeadInDurationMs)
        {
            beatmap = targetBeatmap;
            startTime = start;
            endTime = end;
            isolate = isolateSection;
            autoLeadInMs = autoLeadInDurationMs;

            if (isPlayingPreview)
                StopPreviewPlayback(restoreMusic: true);

            updateViewChrome();
            rebuildLayout.Invalidate();
        }

        public void TogglePreviewPlayback()
        {
            if (isPlayingPreview)
                StopPreviewPlayback(restoreMusic: true);
            else
                StartPreviewPlayback();
        }

        public void StartPreviewPlayback()
        {
            if (!IsLoaded || beatmap == null || beatmap.HitObjects.Count == 0)
                return;

            StopPreviewPlayback(restoreMusic: false);

            double sectionSpan = Math.Max(1000.0, endTime - startTime);
            double previewDur = Math.Min(max_preview_duration_ms, sectionSpan + 400.0);

            if (viewMode == PracticePreviewViewMode.Start)
            {
                previewWindowStart = Math.Max(0, startTime - 350.0);
                previewWindowEnd = Math.Min(endTime + 350.0, startTime + previewDur);
            }
            else
            {
                previewWindowEnd = endTime + 350.0;
                previewWindowStart = Math.Max(Math.Max(0, startTime - 250.0), endTime - previewDur);
            }

            if (previewWindowEnd <= previewWindowStart + 300.0)
                previewWindowEnd = previewWindowStart + 2500.0;

            previewCurrentTime = previewWindowStart;
            usingMusicTrack = false;

            if (allowAudioPreview && music?.CurrentTrack != null && music.CurrentTrack.IsLoaded)
            {
                var track = music.CurrentTrack;
                savedMusicWasPlaying = track.IsRunning;
                savedMusicTime = track.CurrentTime;

                music.SeekTo(previewWindowStart);
                if (!track.IsRunning)
                    music.Play();

                usingMusicTrack = true;
            }

            buildPlaybackObjects();

            isPlayingPreview = true;
            staticCanvas.FadeTo(0.14f, 140, Easing.OutQuint);
            playbackCanvas.FadeIn(140, Easing.OutQuint);
            playbackProgressFill.Colour = activeAccent;
            playbackProgressFill.Alpha = 0.92f;

            OnPreviewPlaybackStateChanged?.Invoke(true);
        }

        public void StopPreviewPlayback(bool restoreMusic = true)
        {
            if (!isPlayingPreview)
                return;

            isPlayingPreview = false;

            if (usingMusicTrack && music?.CurrentTrack != null)
            {
                if (restoreMusic)
                {
                    music.SeekTo(savedMusicTime);
                    if (!savedMusicWasPlaying && music.CurrentTrack.IsRunning)
                        music.TogglePause();
                }

                usingMusicTrack = false;
            }

            liveObjects.Clear();
            playbackCanvas.Clear();
            playbackCanvas.FadeOut(120, Easing.OutQuint);
            staticCanvas.FadeIn(140, Easing.OutQuint);
            playbackProgressFill.FadeOut(120);
            playbackProgressFill.Width = 0f;

            updateStaticFooter();
            OnPreviewPlaybackStateChanged?.Invoke(false);
        }

        private Color4 activeAccent => viewMode == PracticePreviewViewMode.Start
            ? PracticePalette.AccentStart
            : PracticePalette.AccentEnd;

        private void updateViewChrome()
        {
            if (!IsLoaded)
                return;

            Color4 accent = activeAccent;
            BorderColour = accent.Opacity(0.50f);
            viewBadge.BorderColour = accent.Opacity(0.55f);
            viewBadgeText.Text = viewMode == PracticePreviewViewMode.Start ? "START VIEW" : "END VIEW";
            viewBadgeText.Colour = accent;
            playbackProgressFill.Colour = accent;
        }

        protected override bool OnScroll(ScrollEvent e)
        {
            if (Math.Abs(e.ScrollDelta.Y) > 0.01f && OnScrollStep != null)
            {
                int step = e.ScrollDelta.Y > 0 ? -1 : 1;
                if (e.ShiftPressed)
                    step *= 5;
                OnScrollStep.Invoke(step);
                return true;
            }

            return base.OnScroll(e);
        }

        protected override void Update()
        {
            base.Update();

            if (!rebuildLayout.IsValid)
            {
                rebuildStaticCanvas();
                rebuildLayout.Validate();
            }

            if (isPlayingPreview)
                updatePlaybackFrame();
        }

        private void updatePlaybackFrame()
        {
            if (usingMusicTrack && music?.CurrentTrack != null && music.CurrentTrack.IsRunning)
                previewCurrentTime = music.CurrentTrack.CurrentTime;
            else
                previewCurrentTime += Clock.ElapsedFrameTime;

            if (previewCurrentTime >= previewWindowEnd || (usingMusicTrack && music?.CurrentTrack != null && !music.CurrentTrack.IsRunning))
            {
                StopPreviewPlayback(restoreMusic: true);
                return;
            }

            float progress = (float)Math.Clamp((previewCurrentTime - previewWindowStart) / Math.Max(1.0, previewWindowEnd - previewWindowStart), 0.0, 1.0);
            playbackProgressFill.Width = progress;
            footerHint.Text = $"Playing · {PracticeSectionConfig.FormatTime(previewCurrentTime, showTenths: true)}";

            foreach (var obj in liveObjects)
                obj.UpdateAt(previewCurrentTime);
        }

        private void computeCanvasTransform(Container target, out float scale, out float offsetX, out float offsetY)
        {
            float w = Math.Max(1f, target.DrawWidth);
            float h = Math.Max(1f, target.DrawHeight);
            scale = Math.Min(w / playfield_width, h / playfield_height);
            offsetX = (w - playfield_width * scale) * 0.5f;
            offsetY = (h - playfield_height * scale) * 0.5f;
        }

        private static Vector2 mapToCanvas(Vector2 playfieldPos, float scale, float offsetX, float offsetY) => new Vector2(
            offsetX + Math.Clamp(playfieldPos.X, 0f, playfield_width) * scale,
            offsetY + Math.Clamp(playfieldPos.Y, 0f, playfield_height) * scale);

        private void buildPlaybackObjects()
        {
            playbackCanvas.Clear();
            liveObjects.Clear();

            if (beatmap == null || beatmap.HitObjects.Count == 0 || playbackCanvas.DrawWidth <= 8f)
                return;

            computeCanvasTransform(playbackCanvas, out float scale, out float offsetX, out float offsetY);
            Color4 accent = activeAccent;

            double firstInSectionTime = startTime;
            foreach (var h in beatmap.HitObjects)
            {
                if (h.StartTime >= startTime - 1.0)
                {
                    firstInSectionTime = h.StartTime;
                    break;
                }
            }

            double autoCutoff = autoLeadInMs > 0 ? firstInSectionTime + autoLeadInMs : double.NegativeInfinity;

            var windowObjs = new List<HitObject>();
            foreach (var h in beatmap.HitObjects)
            {
                if (h.StartTime < startTime - 1.0)
                    continue;
                if (isolate && h.StartTime > endTime + 1.0)
                    break;
                if (h.GetEndTime() < previewWindowStart - 100.0)
                    continue;
                if (h.StartTime > previewWindowEnd + approach_window_ms)
                    break;

                windowObjs.Add(h);
            }

            // Add in reverse so earlier notes render on top of later notes cleanly
            for (int i = windowObjs.Count - 1; i >= 0; i--)
            {
                var h = windowObjs[i];
                bool isAuto = autoLeadInMs > 0 && h.StartTime < autoCutoff;
                Color4 noteColour = isAuto ? PracticePalette.AccentLoop : accent;

                Vector2 headPos = h is IHasPosition pos
                    ? mapToCanvas(pos.Position, scale, offsetX, offsetY)
                    : new Vector2(playbackCanvas.DrawWidth * 0.5f, playbackCanvas.DrawHeight * 0.5f);

                var liveObj = new LivePreviewObject(h, headPos, noteColour, isAuto, scale, offsetX, offsetY);
                liveObjects.Add(liveObj);
                playbackCanvas.Add(liveObj);
            }
        }

        private string lastStaticFooter = "Click note to snap";

        private void updateStaticFooter()
        {
            if (IsLoaded)
                footerHint.Text = lastStaticFooter;
        }

        private void rebuildStaticCanvas()
        {
            if (!IsLoaded)
                return;

            staticCanvas.Clear();
            updateViewChrome();

            if (beatmap == null || beatmap.HitObjects.Count == 0 || staticCanvas.DrawWidth <= 8f || staticCanvas.DrawHeight <= 8f)
            {
                lastStaticFooter = "No notes available";
                updateStaticFooter();
                return;
            }

            var all = beatmap.HitObjects;
            var slice = new List<(HitObject Obj, int GlobalIndex, int OrderIndex, bool IsAnchor, bool IsAuto, Vector2 CanvasPos)>();
            computeCanvasTransform(staticCanvas, out float scale, out float offsetX, out float offsetY);
            bool has2D = all[0] is IHasPosition;

            int anchorGlobalIdx = 0;
            double anchorTime = startTime;

            if (viewMode == PracticePreviewViewMode.Start)
            {
                // Find first hit object >= startTime
                int firstIdx = all.Count - 1;
                for (int i = 0; i < all.Count; i++)
                {
                    if (all[i].StartTime >= startTime - 1.0)
                    {
                        firstIdx = i;
                        break;
                    }
                }

                anchorGlobalIdx = firstIdx;
                anchorTime = all[firstIdx].StartTime;
                double autoCutoff = autoLeadInMs > 0 ? anchorTime + autoLeadInMs : double.NegativeInfinity;

                int windowEnd = Math.Min(all.Count - 1, firstIdx + max_static_objects - 1);

                int firstManualRel = 0;
                if (autoLeadInMs > 0)
                {
                    for (int i = firstIdx; i <= windowEnd; i++)
                    {
                        if (all[i].StartTime < autoCutoff && i < all.Count - 1)
                            firstManualRel = (i - firstIdx) + 1;
                        else
                            break;
                    }
                }

                for (int i = firstIdx; i <= windowEnd; i++)
                {
                    var h = all[i];
                    int rel = i - firstIdx;

                    if (rel > 0 && isolate && h.StartTime > endTime + 1.0)
                        break;

                    bool isAuto = autoLeadInMs > 0 && rel < firstManualRel;
                    bool isAnchor = rel == firstManualRel;

                    Vector2 pos = has2D && h is IHasPosition p
                        ? mapToCanvas(p.Position, scale, offsetX, offsetY)
                        : new Vector2((windowEnd > firstIdx ? rel / (float)(windowEnd - firstIdx) : 0.5f) * staticCanvas.DrawWidth, staticCanvas.DrawHeight * 0.5f);

                    slice.Add((h, i, rel - firstManualRel, isAnchor, isAuto, pos));
                }

                lastStaticFooter = autoLeadInMs > 0
                    ? $"#{anchorGlobalIdx + 1} · Auto {PracticeSectionConfig.FormatWarmupSeconds(autoLeadInMs)} · Click to snap"
                    : $"#{anchorGlobalIdx + 1} · {PracticeSectionConfig.FormatTime(anchorTime, showTenths: true)} · Click to snap";
            }
            else
            {
                // End View: find last hit object <= endTime
                int lastIdx = 0;
                for (int i = all.Count - 1; i >= 0; i--)
                {
                    if (all[i].StartTime <= endTime + 1.0)
                    {
                        lastIdx = i;
                        break;
                    }
                }

                anchorGlobalIdx = lastIdx;
                anchorTime = all[lastIdx].StartTime;

                int windowStart = Math.Max(0, lastIdx - max_static_objects + 1);
                for (int i = windowStart; i <= lastIdx; i++)
                {
                    var h = all[i];
                    if (h.StartTime < startTime - 1.0 && i < lastIdx)
                        continue;

                    int distFromEnd = lastIdx - i; // 0 = the ending note
                    bool isAnchor = i == lastIdx;

                    Vector2 pos = has2D && h is IHasPosition p
                        ? mapToCanvas(p.Position, scale, offsetX, offsetY)
                        : new Vector2((lastIdx > windowStart ? (i - windowStart) / (float)(lastIdx - windowStart) : 0.5f) * staticCanvas.DrawWidth, staticCanvas.DrawHeight * 0.5f);

                    slice.Add((h, i, distFromEnd, isAnchor, false, pos));
                }

                lastStaticFooter = $"End #{anchorGlobalIdx + 1} · {PracticeSectionConfig.FormatTime(anchorTime, showTenths: true)} · Click to snap";
            }

            updateStaticFooter();

            if (slice.Count == 0)
                return;

            // 1. Render curved slider bodies accurately via PositionInBoundingBox (NO followpoints)
            for (int idx = slice.Count - 1; idx >= 0; idx--)
            {
                var item = slice[idx];
                if (item.Obj is IHasPath hasPath && item.Obj is IHasPosition hasPos && hasPath.Path != null)
                {
                    Color4 sliderColour = getNoteColour(item.OrderIndex, item.IsAnchor, item.IsAuto, out float sAlpha);
                    const int samples = 24;
                    var pts = new Vector2[samples + 1];

                    for (int s = 0; s <= samples; s++)
                        pts[s] = mapToCanvas(hasPos.Position + hasPath.Path.PositionAt(s / (float)samples), scale, offsetX, offsetY);

                    if ((pts[samples] - pts[0]).LengthSquared < 1f)
                        continue;

                    var borderPath = new SmoothPath
                    {
                        Anchor = Anchor.TopLeft,
                        Origin = Anchor.TopLeft,
                        PathRadius = 6.2f,
                        Colour = sliderColour.Opacity(sAlpha * 0.60f),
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

                    borderPath.Position = -borderPath.PositionInBoundingBox(Vector2.Zero);
                    fillPath.Position = -fillPath.PositionInBoundingBox(Vector2.Zero);

                    staticCanvas.Add(borderPath);
                    staticCanvas.Add(fillPath);

                    int repeats = item.Obj is IHasRepeats hasRepeats ? hasRepeats.RepeatCount : 0;
                    if (repeats > 0)
                    {
                        staticCanvas.Add(new Container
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
                        staticCanvas.Add(new Circle
                        {
                            Anchor = Anchor.TopLeft,
                            Origin = Anchor.Centre,
                            Position = pts[samples],
                            Size = new Vector2(4.2f),
                            Colour = sliderColour.Opacity(sAlpha * 0.78f),
                        });
                    }
                }
            }

            // 2. Render clickable note circles (anchor note always on top!)
            // In Start View: reverse order so first note sits on top. In End View: forward order so final orange End note sits on top!
            int startIdxLoop = viewMode == PracticePreviewViewMode.Start ? slice.Count - 1 : 0;
            int stepLoop = viewMode == PracticePreviewViewMode.Start ? -1 : 1;
            int cascadeRank = 0;

            for (int idx = startIdxLoop; idx >= 0 && idx < slice.Count; idx += stepLoop)
            {
                var item = slice[idx];
                Color4 colour = getNoteColour(item.OrderIndex, item.IsAnchor, item.IsAuto, out float alpha);

                string badgeText;
                if (item.IsAuto)
                    badgeText = "A";
                else if (viewMode == PracticePreviewViewMode.Start)
                    badgeText = $"{item.OrderIndex + 1}";
                else
                    badgeText = item.IsAnchor ? "E" : $"-{item.OrderIndex}";

                double capturedTime = item.Obj.StartTime;
                string actionVerb = viewMode == PracticePreviewViewMode.Start ? "Snap Start" : "Snap End";

                var marker = new PlayfieldNoteMarker(
                    badgeText,
                    colour,
                    alpha,
                    item.IsAnchor,
                    item.IsAuto,
                    $"{actionVerb} to #{item.GlobalIndex + 1} ({PracticeSectionConfig.FormatTime(capturedTime, showTenths: true)})",
                    () => OnObjectSelected?.Invoke(capturedTime),
                    entranceDelayMs: Math.Min(150.0, cascadeRank * 16.0))
                {
                    Anchor = Anchor.TopLeft,
                    Origin = Anchor.Centre,
                    Position = item.CanvasPos,
                };

                staticCanvas.Add(marker);
                cascadeRank++;
            }
        }

        private Color4 getNoteColour(int orderDist, bool isAnchor, bool isAuto, out float alpha)
        {
            if (isAuto)
            {
                alpha = 0.45f;
                return PracticePalette.AccentLoop;
            }

            Color4 accent = activeAccent;

            if (isAnchor)
            {
                alpha = 1.0f;
                return accent;
            }

            int dist = Math.Abs(orderDist);
            alpha = Math.Clamp(0.84f - dist * 0.065f, 0.34f, 0.84f);
            // Gently tint all notes in the active view's signature color (blue for Start View, orange for End View)
            return viewMode == PracticePreviewViewMode.Start
                ? Color4Extensions.FromHex("#7DD3FC")
                : Color4Extensions.FromHex("#FDBA74");
        }

        protected override void Dispose(bool isDisposing)
        {
            StopPreviewPlayback(restoreMusic: true);
            base.Dispose(isDisposing);
        }

        /// <summary>
        /// Animated hit object rendered during live Preview Playback (approach circle + hit flash + moving slider ball).
        /// </summary>
        private partial class LivePreviewObject : CompositeDrawable
        {
            private readonly HitObject hitObject;
            private readonly double startTime;
            private readonly double endTime;
            private readonly Color4 colour;
            private readonly bool isAuto;
            private readonly float scale;
            private readonly float offsetX;
            private readonly float offsetY;
            private readonly IHasPath? hasPath;
            private readonly Vector2 headPlayfieldPos;
            private readonly int repeatCount;

            private Container bodyContainer = null!;
            private CircularContainer approachRing = null!;
            private Circle? sliderBall;

            public LivePreviewObject(HitObject hitObject, Vector2 headCanvasPos, Color4 colour, bool isAuto, float scale, float offsetX, float offsetY)
            {
                this.hitObject = hitObject;
                startTime = hitObject.StartTime;
                endTime = hitObject.GetEndTime();
                this.colour = colour;
                this.isAuto = isAuto;
                this.scale = scale;
                this.offsetX = offsetX;
                this.offsetY = offsetY;

                hasPath = hitObject as IHasPath;
                headPlayfieldPos = hitObject is IHasPosition pos ? pos.Position : Vector2.Zero;
                repeatCount = hitObject is IHasRepeats rep ? rep.RepeatCount : 0;

                RelativeSizeAxes = Axes.Both;
                Alpha = 0f;

                if (hasPath?.Path != null)
                {
                    const int samples = 20;
                    var pts = new Vector2[samples + 1];
                    for (int s = 0; s <= samples; s++)
                        pts[s] = mapToCanvas(headPlayfieldPos + hasPath.Path.PositionAt(s / (float)samples), scale, offsetX, offsetY);

                    if ((pts[samples] - pts[0]).LengthSquared >= 1f)
                    {
                        var pathBorder = new SmoothPath
                        {
                            Anchor = Anchor.TopLeft,
                            Origin = Anchor.TopLeft,
                            PathRadius = 6.2f,
                            Colour = colour.Opacity(0.75f),
                        };
                        var pathFill = new SmoothPath
                        {
                            Anchor = Anchor.TopLeft,
                            Origin = Anchor.TopLeft,
                            PathRadius = 4.6f,
                            Colour = new Color4(18, 22, 34, 235),
                        };

                        for (int s = 0; s <= samples; s++)
                        {
                            pathBorder.AddVertex(pts[s]);
                            pathFill.AddVertex(pts[s]);
                        }

                        pathBorder.Position = -pathBorder.PositionInBoundingBox(Vector2.Zero);
                        pathFill.Position = -pathFill.PositionInBoundingBox(Vector2.Zero);

                        AddInternal(pathBorder);
                        AddInternal(pathFill);

                        AddInternal(sliderBall = new Circle
                        {
                            Anchor = Anchor.TopLeft,
                            Origin = Anchor.Centre,
                            Position = headCanvasPos,
                            Size = new Vector2(10f),
                            Colour = Color4.White,
                            Alpha = 0f,
                        });
                    }
                }

                AddInternal(bodyContainer = new Container
                {
                    Anchor = Anchor.TopLeft,
                    Origin = Anchor.Centre,
                    Position = headCanvasPos,
                    Size = new Vector2(17f),
                    Children = new Drawable[]
                    {
                        new CircularContainer
                        {
                            Anchor = Anchor.Centre,
                            Origin = Anchor.Centre,
                            RelativeSizeAxes = Axes.Both,
                            Masking = true,
                            BorderThickness = 2f,
                            BorderColour = colour,
                            Child = new Box
                            {
                                RelativeSizeAxes = Axes.Both,
                                Colour = colour.Opacity(0.35f),
                            },
                        },
                        approachRing = new CircularContainer
                        {
                            Anchor = Anchor.Centre,
                            Origin = Anchor.Centre,
                            Size = new Vector2(17f),
                            Masking = true,
                            BorderThickness = 1.4f,
                            BorderColour = colour.Lighten(0.25f),
                            Child = new Box
                            {
                                RelativeSizeAxes = Axes.Both,
                                Alpha = 0f,
                            },
                        },
                    },
                });
            }

            public void UpdateAt(double time)
            {
                double untilHit = startTime - time;
                double afterEnd = time - endTime;

                if (untilHit > approach_window_ms || afterEnd > post_hit_fade_ms)
                {
                    Alpha = 0f;
                    return;
                }

                float maxAlpha = isAuto ? 0.45f : 1.0f;

                if (untilHit > 0)
                {
                    // Approaching
                    float t = (float)(1.0 - untilHit / approach_window_ms);
                    Alpha = Math.Clamp(t * 1.4f, 0f, 1f) * maxAlpha;
                    approachRing.Alpha = 0.85f;
                    approachRing.Scale = new Vector2(1.0f + (1.0f - t) * 1.45f);
                    bodyContainer.Scale = Vector2.One;
                    if (sliderBall != null)
                        sliderBall.Alpha = 0f;
                }
                else if (time <= endTime)
                {
                    // Active slider span
                    Alpha = maxAlpha;
                    approachRing.Alpha = 0f;
                    bodyContainer.Scale = Vector2.One;

                    if (sliderBall != null && hasPath?.Path != null)
                    {
                        double spanCount = repeatCount + 1;
                        double duration = Math.Max(1.0, endTime - startTime);
                        double totalProgress = Math.Clamp((time - startTime) / duration, 0.0, 1.0) * spanCount;
                        int spanIdx = (int)Math.Min(repeatCount, Math.Floor(totalProgress));
                        double spanFrac = totalProgress - spanIdx;
                        if (spanIdx % 2 == 1)
                            spanFrac = 1.0 - spanFrac;

                        Vector2 ballPos = headPlayfieldPos + hasPath.Path.PositionAt(Math.Clamp(spanFrac, 0.0, 1.0));
                        sliderBall.Position = mapToCanvas(ballPos, scale, offsetX, offsetY);
                        sliderBall.Alpha = 1f;
                    }
                }
                else
                {
                    // Hit pop & fade out
                    float fade = (float)Math.Clamp(1.0 - afterEnd / post_hit_fade_ms, 0.0, 1.0);
                    Alpha = fade * maxAlpha;
                    approachRing.Alpha = 0f;
                    bodyContainer.Scale = new Vector2(1.0f + (1.0f - fade) * 0.25f);
                    if (sliderBall != null)
                        sliderBall.Alpha = fade;
                }
            }
        }

        private partial class PlayfieldNoteMarker : OsuClickableContainer, IHasTooltip
        {
            public LocalisableString TooltipText { get; }

            private readonly string label;
            private readonly Color4 colour;
            private readonly float baseAlpha;
            private readonly bool isPrimary;
            private readonly bool isAuto;
            private readonly double entranceDelayMs;

            private Circle outerRing = null!;

            public PlayfieldNoteMarker(
                string label,
                Color4 colour,
                float baseAlpha,
                bool isPrimary,
                bool isAuto,
                string tooltip,
                Action onClick,
                double entranceDelayMs = 0)
            {
                this.label = label;
                this.colour = colour;
                this.baseAlpha = baseAlpha;
                this.isPrimary = isPrimary;
                this.isAuto = isAuto;
                this.entranceDelayMs = entranceDelayMs;
                TooltipText = tooltip;

                float diameter = isPrimary ? 19f : (isAuto ? 16f : 15f);
                Size = new Vector2(diameter);
                Action = onClick;
            }

            [BackgroundDependencyLoader]
            private void load()
            {
                Alpha = baseAlpha;
                Children = new Drawable[]
                {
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
                        BorderThickness = isPrimary ? 1.8f : 1.25f,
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
                                Colour = isPrimary ? Color4.White : colour.Lighten(0.18f),
                            },
                        },
                    },
                };
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();

                // Elastic staggered pop-in when switching views or snapping notes
                Scale = new Vector2(0.55f);
                Alpha = 0f;
                this.Delay(entranceDelayMs)
                    .ScaleTo(1f, isPrimary ? 380 : 300, isPrimary ? Easing.OutElasticHalf : Easing.OutBack)
                    .FadeTo(baseAlpha, 180, Easing.OutQuint);

                // Gentle breathing pulse on the primary Start/End anchor ring
                if (isPrimary)
                {
                    outerRing.ScaleTo(1.20f, 880, Easing.InOutSine)
                             .Then()
                             .ScaleTo(0.95f, 880, Easing.InOutSine)
                             .Loop();
                }
            }

            protected override bool OnHover(HoverEvent e)
            {
                this.FadeTo(1f, 90, Easing.OutQuint);
                this.ScaleTo(1.28f, 320, Easing.OutElasticHalf);
                this.RotateTo(-6f, 75, Easing.OutQuint)
                    .Then().RotateTo(4f, 95, Easing.InOutSine)
                    .Then().RotateTo(0f, 200, Easing.OutElasticHalf);
                outerRing.FadeColour(Color4.White.Opacity(0.48f), 90);
                return base.OnHover(e);
            }

            protected override void OnHoverLost(HoverLostEvent e)
            {
                this.FadeTo(baseAlpha, 140, Easing.OutQuint);
                this.ScaleTo(1f, 320, Easing.OutElasticHalf);
                this.RotateTo(0f, 160, Easing.OutQuint);
                outerRing.FadeColour(colour.Opacity(isPrimary ? 0.36f : 0f), 140);
                base.OnHoverLost(e);
            }
        }
    }
}
