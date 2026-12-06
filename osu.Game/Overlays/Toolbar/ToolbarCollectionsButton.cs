// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Game.Collections;
using osu.Game.Overlays.Collections;
using osuTK.Graphics;

namespace osu.Game.Overlays.Toolbar
{
    /// <summary>
    /// Toolbar toggle button for Torii Collections with a subtle live progress indicator when downloading a collection.
    /// </summary>
    public partial class ToolbarCollectionsButton : ToolbarOverlayToggleButton
    {
        protected override Anchor TooltipAnchor => Anchor.TopRight;

        [Resolved(CanBeNull = true)]
        private ToriiCollectionDownloadManager? downloadManager { get; set; }

        private Box progressBar = null!;

        public ToolbarCollectionsButton()
        {
            SetIcon(FontAwesome.Solid.LayerGroup);
            TooltipMain = "Collections";
            TooltipSub = "Browse, share & download Torii beatmap collections";
        }

        [BackgroundDependencyLoader(true)]
        private void load(ToriiCollectionsOverlay? collectionsOverlay)
        {
            StateContainer = collectionsOverlay;

            Add(progressBar = new Box
            {
                Anchor = Anchor.BottomLeft,
                Origin = Anchor.BottomLeft,
                RelativeSizeAxes = Axes.X,
                Width = 0f,
                Height = 2.5f,
                Colour = new Color4(56, 189, 248, 255),
                Alpha = 0f,
            });
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            if (downloadManager != null)
            {
                downloadManager.StateChanged += updateDownloadProgress;
                updateDownloadProgress();
            }
        }

        private void updateDownloadProgress()
        {
            if (downloadManager == null || !IsLoaded)
                return;

            if (downloadManager.IsActive)
            {
                progressBar.FadeIn(150, Easing.OutQuint);
                progressBar.ResizeWidthTo(downloadManager.Progress, 180, Easing.OutQuint);
                TooltipSub = $"Downloading {downloadManager.ActiveCollectionName} ({downloadManager.CompletedSets}/{downloadManager.TotalSets})";
            }
            else
            {
                progressBar.FadeOut(200, Easing.OutQuint);
                progressBar.Width = 0f;
                TooltipSub = "Browse, share & download Torii beatmap collections";
            }
        }

        protected override void Dispose(bool isDisposing)
        {
            if (downloadManager != null)
                downloadManager.StateChanged -= updateDownloadProgress;
            base.Dispose(isDisposing);
        }
    }
}
