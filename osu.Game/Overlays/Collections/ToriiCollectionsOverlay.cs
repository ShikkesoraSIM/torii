// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Effects;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input.Events;
using osu.Framework.Threading;
using osu.Game.Beatmaps;
using osu.Game.Collections;
using osu.Game.Graphics;
using osu.Game.Graphics.Backdrops;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Input.Bindings;
using osu.Game.Online.API;
using osu.Game.Online.API.Requests;
using osu.Game.Overlays.Notifications;
using osu.Game.Overlays.ToriiBriefing;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Overlays.Collections
{
    /// <summary>
    /// Full-featured native Torii Collections overlay styled with the PointsEarnedCard dark frosted glass theme:
    /// - Explore community collections hosted on api.toriinova.com (search, ruleset, tags, sort, SR histograms).
    /// - 1-click Acquire (creates local Realm collection + polite deduplicated background download queue).
    /// - My Collections manager with inline Quick Create, 1-click Publish to Torii, Download Missing, and Import/Export .osdb & collection.db.
    /// </summary>
    public partial class ToriiCollectionsOverlay : OsuFocusedOverlayContainer
    {
        private enum ActiveTab
        {
            Explore,
            MyCollections,
            MyUploads,
        }

        private static readonly string[] quick_filter_tags =
        {
            "streams", "aim", "jumps", "tech", "speed", "reading", "farm", "warmup", "tournament", "dt",
        };

        [Cached]
        private readonly OverlayColourProvider colourProvider = new OverlayColourProvider(OverlayColourScheme.Blue);

        protected override string PopInSampleName => @"UI/overlay-big-pop-in";
        protected override string PopOutSampleName => @"UI/overlay-big-pop-out";
        public override bool BlockScreenWideMouse => true;

        [Resolved]
        private IAPIProvider api { get; set; } = null!;

        [Resolved]
        private ToriiCollectionDownloadManager downloadManager { get; set; } = null!;

        [Resolved]
        private IBindable<WorkingBeatmap> beatmap { get; set; } = null!;

        [Resolved(CanBeNull = true)]
        private INotificationOverlay? notifications { get; set; }

        private ActiveTab activeTab = ActiveTab.Explore;
        private string selectedRuleset = "all";
        private string selectedSort = "popular";
        private string? selectedTag;
        private bool tagsTrayOpen;
        private string searchQuery = string.Empty;
        private int currentPage = 1;
        private int totalResults;
        private bool hasFetchedInitialExplore;

        private Container mainPanel = null!;
        private ToriiCollectionChip exploreTabChip = null!;
        private ToriiCollectionChip myCollectionsTabChip = null!;
        private ToriiCollectionChip myUploadsTabChip = null!;
        private Container bodyHost = null!;
        private Container modalHost = null!;

        // Explore controls
        private ToriiGlassTextBox? searchBox;
        private ScheduledDelegate? searchDebounce;
        private FillFlowContainer? cardsGrid;
        private OsuSpriteText? exploreEmptyText;
        private ToriiCollectionButton? loadMoreButton;
        private GetToriiCollectionsRequest? activeListRequest;

        // My Collections controls
        private ToriiGlassTextBox? quickCreateNameBox;
        private ToriiCollectionChip? includeCurrentMapChip;
        private bool includeCurrentMap = true;
        private FillFlowContainer? localCollectionsFlow;

        // My Uploads controls
        private FillFlowContainer? myUploadsFlow;
        private OsuSpriteText? myUploadsEmptyText;
        private GetToriiCollectionsRequest? activeUploadsRequest;

        public ToriiCollectionsOverlay()
        {
            RelativeSizeAxes = Axes.Both;
            Alpha = 0f;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            Children = new Drawable[]
            {
                new DismissDimLayer(Hide),
                mainPanel = new PanelSurface
                {
                    Anchor = Anchor.Centre,
                    Origin = Anchor.Centre,
                    RelativeSizeAxes = Axes.Both,
                    Size = new Vector2(0.84f, 0.86f),
                    Masking = true,
                    CornerRadius = ToriiCollectionsPalette.CornerPanel,
                    MaskingSmoothness = ToriiCollectionsPalette.Smoothness,
                    BorderThickness = 1f,
                    BorderColour = ToriiCollectionsPalette.BorderGlass,
                    EdgeEffect = new EdgeEffectParameters
                    {
                        Type = EdgeEffectType.Shadow,
                        Colour = Color4.Black.Opacity(0.42f),
                        Radius = 28f,
                        Offset = new Vector2(0, 8f),
                        Roundness = 6f,
                    },
                    Children = new Drawable[]
                    {
                        new GlassBackdrop
                        {
                            RelativeSizeAxes = Axes.Both,
                            TintColour = ToriiCollectionsPalette.GlassTint,
                            BlurSigma = ToriiCollectionsPalette.GlassBlurSigma,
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
                            Padding = new MarginPadding { Horizontal = 22f, Vertical = 18f },
                            Child = new GridContainer
                            {
                                RelativeSizeAxes = Axes.Both,
                                RowDimensions = new[]
                                {
                                    new Dimension(GridSizeMode.Absolute, 48f),
                                    new Dimension(GridSizeMode.Absolute, 13f),
                                    new Dimension(),
                                    new Dimension(GridSizeMode.AutoSize),
                                },
                                Content = new[]
                                {
                                    // Top header bar (PointsEarnedCard / PointsHistoryOverlay style)
                                    new Drawable[]
                                    {
                                        new Container
                                        {
                                            RelativeSizeAxes = Axes.Both,
                                            Children = new Drawable[]
                                            {
                                                new FillFlowContainer
                                                {
                                                    Anchor = Anchor.CentreLeft,
                                                    Origin = Anchor.CentreLeft,
                                                    AutoSizeAxes = Axes.Both,
                                                    Direction = FillDirection.Horizontal,
                                                    Spacing = new Vector2(12f, 0),
                                                    Children = new Drawable[]
                                                    {
                                                        new Container
                                                        {
                                                            Anchor = Anchor.CentreLeft,
                                                            Origin = Anchor.CentreLeft,
                                                            Size = new Vector2(36f),
                                                            Children = new Drawable[]
                                                            {
                                                                new Circle { RelativeSizeAxes = Axes.Both, Colour = ToriiCollectionsPalette.AccentPrimary.Opacity(0.16f) },
                                                                new SpriteIcon
                                                                {
                                                                    Anchor = Anchor.Centre,
                                                                    Origin = Anchor.Centre,
                                                                    Size = new Vector2(16f),
                                                                    Icon = FontAwesome.Solid.LayerGroup,
                                                                    Colour = ToriiCollectionsPalette.AccentPrimary,
                                                                },
                                                            },
                                                        },
                                                        new FillFlowContainer
                                                        {
                                                            Anchor = Anchor.CentreLeft,
                                                            Origin = Anchor.CentreLeft,
                                                            AutoSizeAxes = Axes.Both,
                                                            Direction = FillDirection.Vertical,
                                                            Spacing = new Vector2(0, 1f),
                                                            Children = new Drawable[]
                                                            {
                                                                new OsuSpriteText
                                                                {
                                                                    Text = "Torii Collections",
                                                                    Font = OsuFont.Torus.With(size: 19f, weight: FontWeight.Bold),
                                                                    Colour = ToriiCollectionsPalette.TextPrimary,
                                                                },
                                                                new OsuSpriteText
                                                                {
                                                                    Text = "Browse, share & install beatmap packs",
                                                                    Font = OsuFont.Torus.With(size: 11f),
                                                                    Colour = ToriiCollectionsPalette.TextMuted,
                                                                },
                                                            },
                                                        },
                                                        new Container
                                                        {
                                                            Anchor = Anchor.CentreLeft,
                                                            Origin = Anchor.CentreLeft,
                                                            AutoSizeAxes = Axes.Both,
                                                            Masking = true,
                                                            CornerRadius = 17f,
                                                            BorderThickness = 1f,
                                                            BorderColour = ToriiCollectionsPalette.BorderSubtle,
                                                            Margin = new MarginPadding { Left = 6f },
                                                            Children = new Drawable[]
                                                            {
                                                                new Box { RelativeSizeAxes = Axes.Both, Colour = ToriiCollectionsPalette.SurfacePillWell },
                                                                new FillFlowContainer
                                                                {
                                                                    AutoSizeAxes = Axes.Both,
                                                                    Direction = FillDirection.Horizontal,
                                                                    Spacing = new Vector2(4f, 0),
                                                                    Padding = new MarginPadding(3f),
                                                                    Children = new Drawable[]
                                                                    {
                                                                        exploreTabChip = new ToriiCollectionChip("Explore", ToriiCollectionsPalette.AccentPrimary, initialActive: true, height: 26f, fontSize: 12f)
                                                                        {
                                                                            Anchor = Anchor.CentreLeft,
                                                                            Origin = Anchor.CentreLeft,
                                                                            Action = () => switchTab(ActiveTab.Explore),
                                                                        },
                                                                        myCollectionsTabChip = new ToriiCollectionChip("My Collections", ToriiCollectionsPalette.AccentViolet, initialActive: false, height: 26f, fontSize: 12f)
                                                                        {
                                                                            Anchor = Anchor.CentreLeft,
                                                                            Origin = Anchor.CentreLeft,
                                                                            Action = () => switchTab(ActiveTab.MyCollections),
                                                                        },
                                                                        myUploadsTabChip = new ToriiCollectionChip("My Uploads", ToriiCollectionsPalette.AccentSuccess, initialActive: false, height: 26f, fontSize: 12f)
                                                                        {
                                                                            Anchor = Anchor.CentreLeft,
                                                                            Origin = Anchor.CentreLeft,
                                                                            Action = () => switchTab(ActiveTab.MyUploads),
                                                                        },
                                                                    },
                                                                },
                                                            },
                                                        },
                                                    },
                                                },
                                                new FillFlowContainer
                                                {
                                                    Anchor = Anchor.CentreRight,
                                                    Origin = Anchor.CentreRight,
                                                    AutoSizeAxes = Axes.Both,
                                                    Direction = FillDirection.Horizontal,
                                                    Spacing = new Vector2(8f, 0),
                                                    Children = new Drawable[]
                                                    {
                                                        new ToriiCollectionButton("Import .osdb / .db", ToriiCollectionsPalette.AccentSuccess, icon: FontAwesome.Solid.FileImport, height: 30f, fontSize: 11.5f, horizontalPadding: 11f)
                                                        {
                                                            Anchor = Anchor.CentreLeft,
                                                            Origin = Anchor.CentreLeft,
                                                            TooltipText = "Import a portable .osdb or collection.db file (you can also drag & drop it onto Torii!)",
                                                            Action = openFilePickerModal,
                                                        },
                                                        new IconButton
                                                        {
                                                            Anchor = Anchor.CentreLeft,
                                                            Origin = Anchor.CentreLeft,
                                                            Size = new Vector2(30f),
                                                            Icon = FontAwesome.Solid.Times,
                                                            IconScale = new Vector2(0.70f),
                                                            IconColour = Color4.White.Opacity(0.60f),
                                                            IconHoverColour = Color4.White,
                                                            TooltipText = "Close",
                                                            Action = Hide,
                                                        },
                                                    },
                                                },
                                            },
                                        },
                                    },
                                    // Hairline separator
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
                                                Colour = ToriiCollectionsPalette.DividerLine,
                                            },
                                        },
                                    },
                                    // Main dynamic view host (Explore, My Collections, Detail, or Publish)
                                    new Drawable[]
                                    {
                                        bodyHost = new Container
                                        {
                                            RelativeSizeAxes = Axes.Both,
                                        },
                                    },
                                    // Persistent live download queue bar
                                    new Drawable[]
                                    {
                                        new Container
                                        {
                                            RelativeSizeAxes = Axes.X,
                                            AutoSizeAxes = Axes.Y,
                                            Padding = new MarginPadding { Top = 10f },
                                            Child = new ToriiCollectionDownloadBar(),
                                        },
                                    },
                                },
                            },
                        },
                        modalHost = new Container
                        {
                            RelativeSizeAxes = Axes.Both,
                        },
                    },
                },
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            renderExploreView(fetchImmediately: false);
        }

        public override bool OnPressed(KeyBindingPressEvent<GlobalAction> e)
        {
            if (e.Action == GlobalAction.Back && modalHost.Count > 0)
            {
                closeFilePickerModal();
                return true;
            }

            return base.OnPressed(e);
        }

        protected override void PopIn()
        {
            this.FadeIn(220, Easing.OutQuint);
            mainPanel.ScaleTo(0.96f).ScaleTo(1f, 320, Easing.OutQuint);

            if (activeTab == ActiveTab.Explore && (!hasFetchedInitialExplore || (cardsGrid != null && cardsGrid.Count == 0)))
                fetchExplorePage(reset: true);
            else if (activeTab == ActiveTab.MyCollections)
                refreshLocalCollectionsList();
            else if (activeTab == ActiveTab.MyUploads)
                fetchMyUploads();
        }

        protected override void PopOut()
        {
            base.PopOut();
            modalHost.Clear();
            this.FadeOut(170, Easing.OutQuint);
            mainPanel.ScaleTo(0.97f, 170, Easing.OutQuint);
        }

        /// <summary>
        /// Opens the overlay directly to a freshly drag-and-dropped or file-picked .osdb / collection.db import.
        /// </summary>
        public void ShowImportedCollections(List<APIToriiCollection> imported) => Schedule(() =>
        {
            if (imported.Count == 0)
                return;

            Show();

            if (imported.Count == 1)
                openDetailView(imported[0]);
            else
                switchTab(ActiveTab.MyCollections);
        });

        /// <summary>
        /// Accepts a dragged PNG/JPG/WebP file directly from Windows/OS Explorer when Publish or Edit is open,
        /// so players can drop a custom banner onto Torii without digging through the in-game file browser.
        /// </summary>
        public bool TryHandleDroppedBannerImage(string path)
        {
            if (IsDisposed || State.Value != Visibility.Visible || string.IsNullOrWhiteSpace(path))
                return false;

            string ext = System.IO.Path.GetExtension(path);
            bool isSupportedImage = ext.Equals(".png", StringComparison.OrdinalIgnoreCase)
                                    || ext.Equals(".jpg", StringComparison.OrdinalIgnoreCase)
                                    || ext.Equals(".jpeg", StringComparison.OrdinalIgnoreCase)
                                    || ext.Equals(".webp", StringComparison.OrdinalIgnoreCase);

            if (!isSupportedImage || !System.IO.File.Exists(path))
                return false;

            var activeEdit = bodyHost?.Children.OfType<ToriiCollectionEditView>().FirstOrDefault();
            var activePublish = bodyHost?.Children.OfType<ToriiCollectionPublishView>().FirstOrDefault();

            if (activeEdit == null && activePublish == null)
                return false;

            Schedule(() =>
            {
                if (IsDisposed)
                    return;

                modalHost.Clear();

                if (activeEdit != null)
                    activeEdit.ApplyDroppedBannerFile(path);
                else if (activePublish != null)
                    activePublish.ApplyDroppedBannerFile(path);
            });

            return true;
        }

        internal void OpenFilePickerModalForTest() => openFilePickerModal();

        internal void SwitchToMyCollectionsForTest() => switchTab(ActiveTab.MyCollections);

        internal void SwitchToMyUploadsForTest() => switchTab(ActiveTab.MyUploads);

        internal void OpenPublishViewForTest(string name, List<APIToriiCollectionItem> items) => openPublishView(name, string.Empty, items);

        internal void OpenEditViewForTest(APIToriiCollection collection) => openEditView(collection, returnToDetail: false);

        private void switchTab(ActiveTab tab, bool animate = true) => Schedule(() =>
        {
            if (IsDisposed)
                return;

            activeTab = tab;
            exploreTabChip.Active = tab == ActiveTab.Explore;
            myCollectionsTabChip.Active = tab == ActiveTab.MyCollections;
            myUploadsTabChip.Active = tab == ActiveTab.MyUploads;

            if (tab == ActiveTab.Explore)
                renderExploreView(fetchImmediately: true, animate: animate);
            else if (tab == ActiveTab.MyCollections)
                renderMyCollectionsView(animate: animate);
            else
                renderMyUploadsView(animate: animate);
        });

        private void renderExploreView(bool fetchImmediately, bool animate = false)
        {
            var rulesetOptions = new Dictionary<string, ToriiSegmentedOption>();
            var sortOptions = new Dictionary<string, ToriiSegmentedOption>();
            var tagChips = new Dictionary<string, ToriiCollectionChip>();

            ToriiCollectionButton tagsToggleButton = null!;
            Container tagsTrayWrapper = null!;

            var rulesetFlow = new FillFlowContainer
            {
                AutoSizeAxes = Axes.Both,
                Direction = FillDirection.Horizontal,
                Spacing = new Vector2(2f, 0),
                Padding = new MarginPadding(3f),
            };

            var allOption = new ToriiSegmentedOption(label: "All", initialActive: selectedRuleset == "all", height: 26f, fontSize: 11.5f)
            {
                TooltipText = "All modes",
                Action = () =>
                {
                    selectedRuleset = "all";
                    foreach (var kv in rulesetOptions)
                        kv.Value.Active = kv.Key == "all";
                    fetchExplorePage(reset: true);
                },
            };
            rulesetOptions["all"] = allOption;
            rulesetFlow.Add(allOption);

            foreach (var (key, tooltip) in new[]
            {
                ("osu", "torii"),
                ("taiko", "torii drums"),
                ("fruits", "torii fruits"),
                ("mania", "torii keys"),
            })
            {
                var opt = new ToriiSegmentedOption(rulesetShortName: key, initialActive: selectedRuleset == key, height: 26f)
                {
                    TooltipText = tooltip,
                    Action = () =>
                    {
                        selectedRuleset = key;
                        foreach (var kv in rulesetOptions)
                            kv.Value.Active = kv.Key == key;
                        fetchExplorePage(reset: true);
                    },
                };
                rulesetOptions[key] = opt;
                rulesetFlow.Add(opt);
            }

            var rulesetWell = new Container
            {
                Anchor = Anchor.CentreLeft,
                Origin = Anchor.CentreLeft,
                AutoSizeAxes = Axes.Both,
                Masking = true,
                CornerRadius = 16f,
                BorderThickness = 1f,
                BorderColour = ToriiCollectionsPalette.BorderSubtle,
                Children = new Drawable[]
                {
                    new Box { RelativeSizeAxes = Axes.Both, Colour = ToriiCollectionsPalette.SurfacePillWell },
                    rulesetFlow,
                },
            };

            var sortFlow = new FillFlowContainer
            {
                AutoSizeAxes = Axes.Both,
                Direction = FillDirection.Horizontal,
                Spacing = new Vector2(2f, 0),
                Padding = new MarginPadding(3f),
            };

            foreach (var (key, label) in new[]
            {
                ("popular", "Popular"),
                ("newest", "Newest"),
                ("downloads", "Downloads"),
                ("likes", "Likes"),
            })
            {
                var opt = new ToriiSegmentedOption(label: label, initialActive: selectedSort == key, height: 26f, fontSize: 11.5f)
                {
                    Action = () =>
                    {
                        selectedSort = key;
                        foreach (var kv in sortOptions)
                            kv.Value.Active = kv.Key == key;
                        fetchExplorePage(reset: true);
                    },
                };
                sortOptions[key] = opt;
                sortFlow.Add(opt);
            }

            var sortWell = new Container
            {
                Anchor = Anchor.CentreRight,
                Origin = Anchor.CentreRight,
                AutoSizeAxes = Axes.Both,
                Masking = true,
                CornerRadius = 16f,
                BorderThickness = 1f,
                BorderColour = ToriiCollectionsPalette.BorderSubtle,
                Children = new Drawable[]
                {
                    new Box { RelativeSizeAxes = Axes.Both, Colour = ToriiCollectionsPalette.SurfacePillWell },
                    sortFlow,
                },
            };

            var tagsFlow = new FillFlowContainer
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Direction = FillDirection.Full,
                Spacing = new Vector2(5f, 5f),
                Padding = new MarginPadding { Horizontal = 10f, Vertical = 8f },
            };

            foreach (string tag in quick_filter_tags)
            {
                var chip = new ToriiCollectionChip($"#{tag}", ToriiCollectionsPalette.AccentPrimary, initialActive: selectedTag == tag, height: 23f, fontSize: 10.5f)
                {
                    Action = () =>
                    {
                        selectedTag = selectedTag == tag ? null : tag;
                        foreach (var kv in tagChips)
                            kv.Value.Active = kv.Key == selectedTag;
                        tagsToggleButton.Label = selectedTag != null ? $"#{selectedTag}" : "Tags";
                        tagsToggleButton.Accent = selectedTag != null ? ToriiCollectionsPalette.AccentPrimary : ToriiCollectionsPalette.TextSecondary;
                        fetchExplorePage(reset: true);
                    },
                };
                tagChips[tag] = chip;
                tagsFlow.Add(chip);
            }

            tagsToggleButton = new ToriiCollectionButton(
                selectedTag != null ? $"#{selectedTag}" : "Tags",
                selectedTag != null ? ToriiCollectionsPalette.AccentPrimary : ToriiCollectionsPalette.TextSecondary,
                icon: FontAwesome.Solid.Tag,
                height: 36f,
                fontSize: 11.5f,
                horizontalPadding: 12f)
            {
                Anchor = Anchor.CentreLeft,
                Origin = Anchor.CentreLeft,
                TooltipText = "Filter collections by skillset tag",
                Action = () =>
                {
                    tagsTrayOpen = !tagsTrayOpen;
                    tagsTrayWrapper.ClearTransforms();
                    tagsTrayWrapper.ResizeHeightTo(tagsTrayOpen ? 44f : 0f, 220, Easing.OutExpo);
                    tagsTrayWrapper.FadeTo(tagsTrayOpen ? 1f : 0f, tagsTrayOpen ? 180 : 130, Easing.OutQuint);
                    tagsFlow.ClearTransforms();
                    tagsFlow.MoveToY(tagsTrayOpen ? 0f : -6f, 220, Easing.OutExpo);
                },
            };

            tagsTrayWrapper = new Container
            {
                RelativeSizeAxes = Axes.X,
                Height = tagsTrayOpen ? 44f : 0f,
                Masking = true,
                CornerRadius = ToriiCollectionsPalette.CornerCard,
                MaskingSmoothness = ToriiCollectionsPalette.Smoothness,
                BorderThickness = 1f,
                BorderColour = ToriiCollectionsPalette.BorderSubtle,
                Alpha = tagsTrayOpen ? 1f : 0f,
                Children = new Drawable[]
                {
                    new Box { RelativeSizeAxes = Axes.Both, Colour = ToriiCollectionsPalette.SurfacePanel },
                    tagsFlow,
                },
            };

            var view = new GridContainer
            {
                RelativeSizeAxes = Axes.Both,
                RowDimensions = new[]
                {
                    new Dimension(GridSizeMode.AutoSize),
                    new Dimension(),
                },
                Content = new[]
                {
                    new Drawable[]
                    {
                        new FillFlowContainer
                        {
                            RelativeSizeAxes = Axes.X,
                            AutoSizeAxes = Axes.Y,
                            Direction = FillDirection.Vertical,
                            Spacing = new Vector2(0, 9f),
                            Padding = new MarginPadding { Bottom = 12f },
                            Children = new Drawable[]
                            {
                                new GridContainer
                                {
                                    RelativeSizeAxes = Axes.X,
                                    Height = 36f,
                                    RowDimensions = new[] { new Dimension() },
                                    ColumnDimensions = new[]
                                    {
                                        new Dimension(),
                                        new Dimension(GridSizeMode.Absolute, 8f),
                                        new Dimension(GridSizeMode.AutoSize),
                                    },
                                    Content = new[]
                                    {
                                        new Drawable[]
                                        {
                                            searchBox = new ToriiGlassTextBox
                                            {
                                                Anchor = Anchor.CentreLeft,
                                                Origin = Anchor.CentreLeft,
                                                RelativeSizeAxes = Axes.X,
                                                Height = 36f,
                                                Text = searchQuery,
                                                PlaceholderText = "Search collections by title, author, or tag...",
                                            },
                                            Empty(),
                                            tagsToggleButton,
                                        },
                                    },
                                },
                                new Container
                                {
                                    RelativeSizeAxes = Axes.X,
                                    Height = 32f,
                                    Children = new Drawable[]
                                    {
                                        rulesetWell,
                                        sortWell,
                                    },
                                },
                                tagsTrayWrapper,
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
                                new OsuScrollContainer
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    Child = new FillFlowContainer
                                    {
                                        RelativeSizeAxes = Axes.X,
                                        AutoSizeAxes = Axes.Y,
                                        Direction = FillDirection.Vertical,
                                        Spacing = new Vector2(0, 12f),
                                        Padding = new MarginPadding { Right = 8f, Bottom = 12f },
                                        Children = new Drawable[]
                                        {
                                            cardsGrid = new FillFlowContainer
                                            {
                                                RelativeSizeAxes = Axes.X,
                                                AutoSizeAxes = Axes.Y,
                                                Direction = FillDirection.Full,
                                                Spacing = new Vector2(10f, 10f),
                                            },
                                            loadMoreButton = new ToriiCollectionButton("Load More", ToriiCollectionsPalette.AccentPrimary, height: 30f, fontSize: 12f, horizontalPadding: 18f)
                                            {
                                                Anchor = Anchor.TopCentre,
                                                Origin = Anchor.TopCentre,
                                                Alpha = 0f,
                                                Action = () => fetchExplorePage(reset: false),
                                            },
                                        },
                                    },
                                },
                                exploreEmptyText = new OsuSpriteText
                                {
                                    Anchor = Anchor.Centre,
                                    Origin = Anchor.Centre,
                                    Text = "Loading community collections...",
                                    Font = OsuFont.Torus.With(size: 14f, weight: FontWeight.SemiBold),
                                    Colour = ToriiCollectionsPalette.TextMuted,
                                },
                            },
                        },
                    },
                },
            };

            bodyHost.Child = view;
            if (animate)
                ToriiCollectionsMotion.AnimateViewEnter(view, forward: false);

            searchBox.Current.BindValueChanged(e =>
            {
                searchQuery = e.NewValue;
                searchDebounce?.Cancel();
                searchDebounce = Scheduler.AddDelayed(() => fetchExplorePage(reset: true), 280);
            });

            if (fetchImmediately)
                fetchExplorePage(reset: true);
        }

        private void fetchExplorePage(bool reset)
        {
            if (cardsGrid == null || exploreEmptyText == null || loadMoreButton == null)
                return;

            hasFetchedInitialExplore = true;
            activeListRequest?.Cancel();

            if (reset)
            {
                currentPage = 1;
                cardsGrid.Clear();
                exploreEmptyText.Text = "Loading community collections...";
                exploreEmptyText.Alpha = 1f;
                loadMoreButton.Alpha = 0f;
            }
            else
            {
                currentPage++;
                loadMoreButton.Label = "Loading...";
            }

            var req = activeListRequest = new GetToriiCollectionsRequest
            {
                Query = searchQuery,
                Ruleset = selectedRuleset,
                Tag = selectedTag,
                Sort = selectedSort,
                Page = currentPage,
                Limit = 24,
            };

            req.Success += res => Schedule(() =>
            {
                if (IsDisposed || req != activeListRequest || cardsGrid == null || exploreEmptyText == null || loadMoreButton == null)
                    return;

                totalResults = res.Total;

                foreach (var coll in res.Collections)
                {
                    cardsGrid.Add(new Container
                    {
                        RelativeSizeAxes = Axes.X,
                        Width = 0.492f,
                        Height = 164f,
                        Child = new ToriiCollectionCard(coll, openDetailView),
                    });
                }

                if (cardsGrid.Count == 0)
                {
                    exploreEmptyText.Text = "No collections yet matching your filter. Switch to 'My Collections' to publish the first one!";
                    exploreEmptyText.Alpha = 1f;
                }
                else
                {
                    exploreEmptyText.Alpha = 0f;
                }

                bool hasMore = cardsGrid.Count < totalResults;
                loadMoreButton.Label = "Load More";
                loadMoreButton.Alpha = hasMore ? 1f : 0f;
            });

            req.Failure += _ => Schedule(() =>
            {
                if (IsDisposed || req != activeListRequest || exploreEmptyText == null || loadMoreButton == null)
                    return;

                exploreEmptyText.Text = "Could not load online collections right now. You can still use 'My Collections' & Import .osdb!";
                exploreEmptyText.Alpha = cardsGrid != null && cardsGrid.Count == 0 ? 1f : 0f;
                loadMoreButton.Alpha = 0f;
            });

            api.Queue(req);
        }

        private void renderMyCollectionsView(bool animate = false)
        {
            var view = new GridContainer
            {
                RelativeSizeAxes = Axes.Both,
                RowDimensions = new[]
                {
                    new Dimension(GridSizeMode.AutoSize),
                    new Dimension(),
                },
                Content = new[]
                {
                    new Drawable[]
                    {
                        // Frosted Quick Create + Drag-and-Drop banner
                        new Container
                        {
                            RelativeSizeAxes = Axes.X,
                            AutoSizeAxes = Axes.Y,
                            Masking = true,
                            CornerRadius = ToriiCollectionsPalette.CornerCard,
                            MaskingSmoothness = ToriiCollectionsPalette.Smoothness,
                            BorderThickness = 1f,
                            BorderColour = ToriiCollectionsPalette.AccentViolet.Opacity(0.32f),
                            Margin = new MarginPadding { Bottom = 12f },
                            Children = new Drawable[]
                            {
                                new Box { RelativeSizeAxes = Axes.Both, Colour = ToriiCollectionsPalette.SurfaceCard },
                                new FillFlowContainer
                                {
                                    RelativeSizeAxes = Axes.X,
                                    AutoSizeAxes = Axes.Y,
                                    Direction = FillDirection.Vertical,
                                    Spacing = new Vector2(0, 9f),
                                    Padding = new MarginPadding(14f),
                                    Children = new Drawable[]
                                    {
                                        new OsuSpriteText
                                        {
                                            Text = "Create a new local collection in 1 click, or drag & drop any .osdb / collection.db onto Torii",
                                            Font = OsuFont.Torus.With(size: 12.5f, weight: FontWeight.SemiBold),
                                            Colour = ToriiCollectionsPalette.TextSecondary,
                                        },
                                        new GridContainer
                                        {
                                            RelativeSizeAxes = Axes.X,
                                            Height = 36f,
                                            RowDimensions = new[] { new Dimension() },
                                            ColumnDimensions = new[]
                                            {
                                                new Dimension(),
                                                new Dimension(GridSizeMode.Absolute, 8f),
                                                new Dimension(GridSizeMode.AutoSize),
                                                new Dimension(GridSizeMode.Absolute, 8f),
                                                new Dimension(GridSizeMode.AutoSize),
                                            },
                                            Content = new[]
                                            {
                                                new Drawable[]
                                                {
                                                    quickCreateNameBox = new ToriiGlassTextBox
                                                    {
                                                        Anchor = Anchor.CentreLeft,
                                                        Origin = Anchor.CentreLeft,
                                                        RelativeSizeAxes = Axes.X,
                                                        Height = 36f,
                                                        PlaceholderText = "New collection name (press Enter)...",
                                                        LengthLimit = 120,
                                                    },
                                                    Empty(),
                                                    includeCurrentMapChip = new ToriiCollectionChip("Include current map", ToriiCollectionsPalette.AccentPrimary, initialActive: includeCurrentMap, height: 30f, fontSize: 11f)
                                                    {
                                                        Anchor = Anchor.CentreLeft,
                                                        Origin = Anchor.CentreLeft,
                                                        Action = () =>
                                                        {
                                                            includeCurrentMap = !includeCurrentMap;
                                                            includeCurrentMapChip.Active = includeCurrentMap;
                                                        },
                                                    },
                                                    Empty(),
                                                    new ToriiCollectionButton("Create", ToriiCollectionsPalette.AccentViolet, primary: true, icon: FontAwesome.Solid.Plus, height: 32f, fontSize: 12f, horizontalPadding: 14f)
                                                    {
                                                        Anchor = Anchor.CentreLeft,
                                                        Origin = Anchor.CentreLeft,
                                                        Action = handleQuickCreate,
                                                    },
                                                },
                                            },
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
                            Masking = true,
                            CornerRadius = ToriiCollectionsPalette.CornerCard,
                            MaskingSmoothness = ToriiCollectionsPalette.Smoothness,
                            BorderThickness = 1f,
                            BorderColour = ToriiCollectionsPalette.BorderSubtle,
                            Children = new Drawable[]
                            {
                                new Box { RelativeSizeAxes = Axes.Both, Colour = ToriiCollectionsPalette.SurfacePanel },
                                new OsuScrollContainer
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    Padding = new MarginPadding(10f),
                                    Child = localCollectionsFlow = new FillFlowContainer
                                    {
                                        RelativeSizeAxes = Axes.X,
                                        AutoSizeAxes = Axes.Y,
                                        Direction = FillDirection.Vertical,
                                        Spacing = new Vector2(0, 6f),
                                    },
                                },
                            },
                        },
                    },
                },
            };

            bodyHost.Child = view;
            if (animate)
                ToriiCollectionsMotion.AnimateViewEnter(view, forward: false);

            quickCreateNameBox.OnCommit += (_, _) => handleQuickCreate();
            refreshLocalCollectionsList();
        }

        private void handleQuickCreate()
        {
            if (quickCreateNameBox == null)
                return;

            string name = quickCreateNameBox.Text.Trim();
            if (string.IsNullOrEmpty(name))
                return;

            string? currentMd5 = includeCurrentMap && !beatmap.IsDefault
                ? beatmap.Value?.BeatmapInfo?.MD5Hash
                : null;

            downloadManager.CreateQuickLocalCollection(name, currentMd5);
            quickCreateNameBox.Text = string.Empty;
            notifications?.Post(new SimpleNotification
            {
                Text = string.IsNullOrEmpty(currentMd5)
                    ? $"Created collection '{name}'!"
                    : $"Created collection '{name}' with the current beatmap!",
            });

            refreshLocalCollectionsList();
        }

        private void refreshLocalCollectionsList()
        {
            if (localCollectionsFlow == null)
                return;

            localCollectionsFlow.Clear();
            var summaries = downloadManager.GetLocalCollectionSummaries();

            if (summaries.Count == 0)
            {
                localCollectionsFlow.Add(new OsuSpriteText
                {
                    Text = "You have no local collections yet. Create one above, import a .osdb / collection.db, or acquire one from Explore!",
                    Font = OsuFont.Torus.With(size: 13f, weight: FontWeight.Medium),
                    Colour = ToriiCollectionsPalette.TextMuted,
                    Margin = new MarginPadding(14f),
                });
                return;
            }

            foreach (var s in summaries)
                localCollectionsFlow.Add(createLocalCollectionRow(s));
        }

        private Drawable createLocalCollectionRow(LocalCollectionSummary summary)
        {
            var actions = new FillFlowContainer
            {
                Anchor = Anchor.CentreRight,
                Origin = Anchor.CentreRight,
                AutoSizeAxes = Axes.Both,
                Direction = FillDirection.Horizontal,
                Spacing = new Vector2(6f, 0),
            };

            if (summary.MissingCount > 0)
            {
                actions.Add(new ToriiCollectionButton($"Download Missing ({summary.MissingCount})", ToriiCollectionsPalette.AccentPrimary, primary: true, icon: FontAwesome.Solid.Download, height: 26f, fontSize: 11f, horizontalPadding: 9f)
                {
                    Action = () =>
                    {
                        var items = downloadManager.BuildItemsFromLocalCollection(summary.Id, out string collName);
                        if (items.Count > 0)
                            downloadManager.AcquireCollection(collName, items, noVideo: true);
                    },
                });
            }

            if (summary.TotalHashes > 0)
            {
                actions.Add(new ToriiCollectionButton("View", ToriiCollectionsPalette.TextSecondary, icon: FontAwesome.Solid.ListUl, height: 26f, fontSize: 11f, horizontalPadding: 9f)
                {
                    TooltipText = "Inspect maps, star distribution, and missing sets in this collection",
                    Action = () => openLocalDetail(summary.Id),
                });

                actions.Add(new ToriiCollectionButton("Publish", ToriiCollectionsPalette.AccentViolet, primary: summary.MissingCount == 0, icon: FontAwesome.Solid.CloudUploadAlt, height: 26f, fontSize: 11f, horizontalPadding: 10f)
                {
                    TooltipText = "Upload and share this collection on Torii Collections",
                    Action = () => openPublishFromLocal(summary.Id),
                });

                actions.Add(new ToriiCollectionButton("Export .osdb", ToriiCollectionsPalette.TextSecondary, icon: FontAwesome.Solid.FileExport, height: 26f, fontSize: 11f, horizontalPadding: 9f)
                {
                    TooltipText = "Export to a portable .osdb file in exports/",
                    Action = () =>
                    {
                        var items = downloadManager.BuildItemsFromLocalCollection(summary.Id, out string collName);
                        downloadManager.ExportCollectionToOsdb(collName, items);
                    },
                });
            }

            return new Container
            {
                RelativeSizeAxes = Axes.X,
                Height = 56f,
                Masking = true,
                CornerRadius = ToriiCollectionsPalette.CornerControl,
                BorderThickness = 1f,
                BorderColour = ToriiCollectionsPalette.BorderSubtle,
                Children = new Drawable[]
                {
                    new Box { RelativeSizeAxes = Axes.Both, Colour = ToriiCollectionsPalette.SurfaceCard },
                    new Container
                    {
                        RelativeSizeAxes = Axes.Both,
                        Padding = new MarginPadding { Horizontal = 12f },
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
                                    summary.SampleCoverSetIds.Length > 0
                                        ? (Drawable)new ToriiCollectionCoverStrip(summary.SampleCoverSetIds, new Vector2(40f, 26f), maxCovers: 3, cornerRadius: 5f)
                                        {
                                            Anchor = Anchor.CentreLeft,
                                            Origin = Anchor.CentreLeft,
                                        }
                                        : new ToriiBeatmapCoverThumbnail(0, new Vector2(40f, 26f), cornerRadius: 5f)
                                        {
                                            Anchor = Anchor.CentreLeft,
                                            Origin = Anchor.CentreLeft,
                                        },
                                    new FillFlowContainer
                                    {
                                        Anchor = Anchor.CentreLeft,
                                        Origin = Anchor.CentreLeft,
                                        AutoSizeAxes = Axes.Both,
                                        Direction = FillDirection.Vertical,
                                        Spacing = new Vector2(0, 2f),
                                        Children = new Drawable[]
                                        {
                                            new TruncatingSpriteText
                                            {
                                                Text = summary.Name,
                                                Font = OsuFont.Torus.With(size: 14f, weight: FontWeight.Bold),
                                                Colour = ToriiCollectionsPalette.TextPrimary,
                                                MaxWidth = 300f,
                                            },
                                            new OsuSpriteText
                                            {
                                                Text = summary.MissingCount > 0
                                                    ? $"{summary.TotalHashes} maps  ({summary.OwnedCount} owned, {summary.MissingCount} missing)"
                                                    : $"{summary.TotalHashes} maps  (all installed)",
                                                Font = OsuFont.Torus.With(size: 11.5f, weight: FontWeight.Medium),
                                                Colour = summary.MissingCount > 0 ? ToriiCollectionsPalette.AccentAmber : ToriiCollectionsPalette.AccentSuccess,
                                            },
                                        },
                                    },
                                },
                            },
                            actions,
                        },
                    },
                },
            };
        }

        private void setBodyView(Drawable view, bool animateForward = true) => Schedule(() =>
        {
            if (IsDisposed)
                return;

            bodyHost.Child = view;
            ToriiCollectionsMotion.AnimateViewEnter(view, animateForward);
        });

        private void closeFilePickerModal() => Schedule(() =>
        {
            if (!IsDisposed)
                modalHost.Clear();
        });

        private void openBannerImagePickerModal(Action<string> onImageSelected) => Schedule(() =>
        {
            if (IsDisposed)
                return;

            modalHost.Child = new ToriiCollectionFilePickerModal(
                onFileSelected: filePath => Schedule(() =>
                {
                    if (!IsDisposed)
                        onImageSelected(filePath);
                }),
                onClose: closeFilePickerModal,
                title: "Choose a custom banner image (PNG, JPG, WebP - max 4 MB)",
                validExtensions: new[] { ".png", ".jpg", ".jpeg", ".webp" },
                headerIcon: FontAwesome.Solid.Image);
        });

        private void renderMyUploadsView(bool animate = false)
        {
            var view = new GridContainer
            {
                RelativeSizeAxes = Axes.Both,
                RowDimensions = new[]
                {
                    new Dimension(GridSizeMode.AutoSize),
                    new Dimension(),
                },
                Content = new[]
                {
                    new Drawable[]
                    {
                        new Container
                        {
                            RelativeSizeAxes = Axes.X,
                            AutoSizeAxes = Axes.Y,
                            Masking = true,
                            CornerRadius = ToriiCollectionsPalette.CornerCard,
                            MaskingSmoothness = ToriiCollectionsPalette.Smoothness,
                            BorderThickness = 1f,
                            BorderColour = ToriiCollectionsPalette.BorderSubtle,
                            Margin = new MarginPadding { Bottom = 12f },
                            Children = new Drawable[]
                            {
                                new Box { RelativeSizeAxes = Axes.Both, Colour = ToriiCollectionsPalette.SurfaceCard },
                                new Container
                                {
                                    RelativeSizeAxes = Axes.X,
                                    AutoSizeAxes = Axes.Y,
                                    Padding = new MarginPadding { Horizontal = 14f, Vertical = 11f },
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
                                                new OsuSpriteText
                                                {
                                                    Text = "Your Published Collections",
                                                    Font = OsuFont.Torus.With(size: 14f, weight: FontWeight.Bold),
                                                    Colour = ToriiCollectionsPalette.TextPrimary,
                                                },
                                                new OsuSpriteText
                                                {
                                                    Text = "Edit title, description, tags, or custom banner anytime without touching beatmaps or hashes.",
                                                    Font = OsuFont.Torus.With(size: 11.5f, weight: FontWeight.Medium),
                                                    Colour = ToriiCollectionsPalette.TextMuted,
                                                },
                                            },
                                        },
                                        new ToriiCollectionButton("Refresh", ToriiCollectionsPalette.AccentPrimary, icon: FontAwesome.Solid.SyncAlt, height: 28f, fontSize: 11.5f, horizontalPadding: 10f)
                                        {
                                            Anchor = Anchor.CentreRight,
                                            Origin = Anchor.CentreRight,
                                            Action = fetchMyUploads,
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
                            Masking = true,
                            CornerRadius = ToriiCollectionsPalette.CornerCard,
                            MaskingSmoothness = ToriiCollectionsPalette.Smoothness,
                            BorderThickness = 1f,
                            BorderColour = ToriiCollectionsPalette.BorderSubtle,
                            Children = new Drawable[]
                            {
                                new Box { RelativeSizeAxes = Axes.Both, Colour = ToriiCollectionsPalette.SurfacePanel },
                                new OsuScrollContainer
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    Padding = new MarginPadding(10f),
                                    Child = myUploadsFlow = new FillFlowContainer
                                    {
                                        RelativeSizeAxes = Axes.X,
                                        AutoSizeAxes = Axes.Y,
                                        Direction = FillDirection.Vertical,
                                        Spacing = new Vector2(0, 8f),
                                    },
                                },
                                myUploadsEmptyText = new OsuSpriteText
                                {
                                    Anchor = Anchor.Centre,
                                    Origin = Anchor.Centre,
                                    Text = "Loading your uploaded collections...",
                                    Font = OsuFont.Torus.With(size: 13.5f, weight: FontWeight.SemiBold),
                                    Colour = ToriiCollectionsPalette.TextMuted,
                                },
                            },
                        },
                    },
                },
            };

            bodyHost.Child = view;
            if (animate)
                ToriiCollectionsMotion.AnimateViewEnter(view, forward: false);

            fetchMyUploads();
        }

        private void fetchMyUploads()
        {
            if (myUploadsFlow == null || myUploadsEmptyText == null)
                return;

            activeUploadsRequest?.Cancel();
            myUploadsFlow.Clear();

            if (!api.IsLoggedIn)
            {
                myUploadsEmptyText.Text = "Sign in to your Torii account to manage your uploaded collections.";
                myUploadsEmptyText.Alpha = 1f;
                return;
            }

            myUploadsEmptyText.Text = "Loading your uploaded collections...";
            myUploadsEmptyText.Alpha = 1f;

            var req = activeUploadsRequest = new GetToriiCollectionsRequest
            {
                Mine = true,
                Sort = "newest",
                Page = 1,
                Limit = 50,
            };

            req.Success += res => Schedule(() =>
            {
                if (IsDisposed || req != activeUploadsRequest || myUploadsFlow == null || myUploadsEmptyText == null)
                    return;

                myUploadsFlow.Clear();

                if (res.Collections.Count == 0)
                {
                    myUploadsEmptyText.Text = "You haven't published any collections yet. Publish one from 'My Collections'!";
                    myUploadsEmptyText.Alpha = 1f;
                    return;
                }

                myUploadsEmptyText.Alpha = 0f;
                foreach (var coll in res.Collections)
                    myUploadsFlow.Add(createMyUploadRow(coll));
            });

            req.Failure += _ => Schedule(() =>
            {
                if (IsDisposed || req != activeUploadsRequest || myUploadsEmptyText == null)
                    return;

                myUploadsEmptyText.Text = "Could not load your uploaded collections right now.";
                myUploadsEmptyText.Alpha = 1f;
            });

            api.Queue(req);
        }

        private Drawable createMyUploadRow(APIToriiCollection collection)
        {
            int heroSetId = collection.CoverSetIds != null && collection.CoverSetIds.Length > 0 ? collection.CoverSetIds[0] : 0;

            var metaParts = new List<string>
            {
                $"{collection.BeatmapCount} maps ({Math.Max(1, collection.BeatmapSetCount)} sets)",
            };
            if (collection.MaxStars > 0)
                metaParts.Add($"{collection.MinStars:0.0}* - {collection.MaxStars:0.0}*");
            metaParts.Add($"{collection.LikesCount} likes");
            metaParts.Add($"{collection.Downloads} downloads");

            return new Container
            {
                RelativeSizeAxes = Axes.X,
                Height = 68f,
                Masking = true,
                CornerRadius = ToriiCollectionsPalette.CornerCard,
                MaskingSmoothness = ToriiCollectionsPalette.Smoothness,
                BorderThickness = 1f,
                BorderColour = ToriiCollectionsPalette.BorderSubtle,
                Children = new Drawable[]
                {
                    new Box { RelativeSizeAxes = Axes.Both, Colour = ToriiCollectionsPalette.SurfaceCard },
                    new ToriiCollectionBannerSurface(collection.BannerUrl, heroSetId, topScrimAlpha: 0.62f, bottomScrimAlpha: 0.88f),
                    new Container
                    {
                        RelativeSizeAxes = Axes.Both,
                        Padding = new MarginPadding { Horizontal = 14f },
                        Children = new Drawable[]
                        {
                            new FillFlowContainer
                            {
                                Anchor = Anchor.CentreLeft,
                                Origin = Anchor.CentreLeft,
                                AutoSizeAxes = Axes.Both,
                                Direction = FillDirection.Horizontal,
                                Spacing = new Vector2(12f, 0),
                                Children = new Drawable[]
                                {
                                    new Container
                                    {
                                        Anchor = Anchor.CentreLeft,
                                        Origin = Anchor.CentreLeft,
                                        Size = new Vector2(92f, 44f),
                                        Masking = true,
                                        CornerRadius = 7f,
                                        MaskingSmoothness = ToriiCollectionsPalette.Smoothness,
                                        BorderThickness = 1f,
                                        BorderColour = ToriiCollectionsPalette.BorderSubtle,
                                        Child = new ToriiCollectionBannerSurface(collection.BannerUrl, heroSetId, topScrimAlpha: 0.12f, bottomScrimAlpha: 0.30f),
                                    },
                                    new FillFlowContainer
                                    {
                                        Anchor = Anchor.CentreLeft,
                                        Origin = Anchor.CentreLeft,
                                        AutoSizeAxes = Axes.Both,
                                        Direction = FillDirection.Vertical,
                                        Spacing = new Vector2(0, 3f),
                                        Children = new Drawable[]
                                        {
                                            new FillFlowContainer
                                            {
                                                AutoSizeAxes = Axes.Both,
                                                Direction = FillDirection.Horizontal,
                                                Spacing = new Vector2(7f, 0),
                                                Children = new Drawable[]
                                                {
                                                    new ToriiRulesetIconBadge(collection.Ruleset, iconSize: 15f, tint: Color4.White.Opacity(0.82f))
                                                    {
                                                        Anchor = Anchor.CentreLeft,
                                                        Origin = Anchor.CentreLeft,
                                                    },
                                                    new TruncatingSpriteText
                                                    {
                                                        Anchor = Anchor.CentreLeft,
                                                        Origin = Anchor.CentreLeft,
                                                        Text = collection.Name,
                                                        Font = OsuFont.Torus.With(size: 14.5f, weight: FontWeight.Bold),
                                                        Colour = ToriiCollectionsPalette.TextPrimary,
                                                        MaxWidth = 340f,
                                                    },
                                                },
                                            },
                                            new TruncatingSpriteText
                                            {
                                                Text = string.Join("  /  ", metaParts),
                                                Font = OsuFont.Torus.With(size: 11f, weight: FontWeight.Medium),
                                                Colour = ToriiCollectionsPalette.TextSecondary,
                                                MaxWidth = 420f,
                                            },
                                        },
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
                                    new ToriiCollectionButton("Edit", ToriiCollectionsPalette.AccentViolet, primary: true, icon: FontAwesome.Solid.Edit, height: 28f, fontSize: 11.5f, horizontalPadding: 11f)
                                    {
                                        TooltipText = "Edit name, description, tags, or banner (hashes stay intact)",
                                        Action = () => openEditView(collection, returnToDetail: false),
                                    },
                                    new ToriiCollectionButton("Open", ToriiCollectionsPalette.AccentPrimary, icon: FontAwesome.Solid.ExternalLinkAlt, height: 28f, fontSize: 11.5f, horizontalPadding: 10f)
                                    {
                                        TooltipText = "View beatmaps & stats",
                                        Action = () => openDetailView(collection),
                                    },
                                    new ToriiCollectionButton("Delete", ToriiCollectionsPalette.AccentDanger, icon: FontAwesome.Solid.Trash, height: 28f, fontSize: 11.5f, horizontalPadding: 9f)
                                    {
                                        TooltipText = "Delete this uploaded collection",
                                        Action = () => deleteUploadedCollection(collection),
                                    },
                                },
                            },
                        },
                    },
                },
            };
        }

        private void deleteUploadedCollection(APIToriiCollection collection)
        {
            if (collection.Id <= 0)
                return;

            var req = new DeleteToriiCollectionRequest(collection.Id);
            req.Success += _ => Schedule(() =>
            {
                if (IsDisposed)
                    return;

                notifications?.Post(new SimpleNotification { Text = $"Deleted collection '{collection.Name}'." });
                fetchMyUploads();
            });
            req.Failure += _ => Schedule(() =>
            {
                if (!IsDisposed)
                    notifications?.Post(new SimpleErrorNotification { Text = "Could not delete collection." });
            });
            api.Queue(req);
        }

        private void openEditView(APIToriiCollection collection, bool returnToDetail)
        {
            setBodyView(new ToriiCollectionEditView(
                collection,
                onPickBannerImage: openBannerImagePickerModal,
                onSaved: updated => Schedule(() =>
                {
                    if (IsDisposed)
                        return;

                    if (returnToDetail)
                        openDetailView(updated);
                    else
                        switchTab(ActiveTab.MyUploads);
                }),
                onCancel: () =>
                {
                    if (returnToDetail)
                        openDetailView(collection);
                    else
                        switchTab(activeTab);
                }), animateForward: true);
        }

        private void openDetailView(APIToriiCollection collection)
        {
            setBodyView(new ToriiCollectionDetailView(
                collection,
                onBack: () => switchTab(activeTab),
                onPickBannerImage: openBannerImagePickerModal,
                onEdit: c => openEditView(c, returnToDetail: true),
                onPublishImported: imported =>
                {
                    openPublishView(imported.Name, string.Empty, imported.Items ?? new List<APIToriiCollectionItem>());
                },
                onDeleted: _ => Schedule(() =>
                {
                    if (IsDisposed)
                        return;

                    if (activeTab == ActiveTab.Explore)
                        fetchExplorePage(reset: true);
                    else if (activeTab == ActiveTab.MyUploads)
                        fetchMyUploads();
                })), animateForward: true);
        }

        private void openLocalDetail(Guid collectionId)
        {
            var items = downloadManager.BuildItemsFromLocalCollection(collectionId, out string name);
            var coll = new APIToriiCollection
            {
                Id = 0,
                Name = name,
                Description = "Local Torii collection",
                AuthorUsername = api.IsLoggedIn ? api.LocalUser.Value.Username : "Local",
                Ruleset = "osu",
                Items = items,
            };
            ToriiCollectionDownloadManager.RecomputeCollectionStats(coll, items);
            openDetailView(coll);
        }

        private void openPublishFromLocal(Guid collectionId)
        {
            var items = downloadManager.BuildItemsFromLocalCollection(collectionId, out string name);
            if (items.Count == 0)
            {
                notifications?.Post(new SimpleNotification { Text = "Add at least one beatmap to this collection before publishing." });
                return;
            }

            openPublishView(name, string.Empty, items);
        }

        private void openPublishView(string name, string description, List<APIToriiCollectionItem> items)
        {
            setBodyView(new ToriiCollectionPublishView(
                name,
                description,
                items,
                onPickBannerImage: openBannerImagePickerModal,
                onPublished: created => Schedule(() =>
                {
                    if (IsDisposed)
                        return;

                    activeTab = ActiveTab.MyUploads;
                    exploreTabChip.Active = false;
                    myCollectionsTabChip.Active = false;
                    myUploadsTabChip.Active = true;
                    openDetailView(created);
                }),
                onCancel: () => switchTab(activeTab)), animateForward: true);
        }

        private void openFilePickerModal() => Schedule(() =>
        {
            if (IsDisposed)
                return;

            modalHost.Child = new ToriiCollectionFilePickerModal(
                onFileSelected: filePath => Schedule(() =>
                {
                    if (IsDisposed)
                        return;

                    try
                    {
                        var importer = new ToriiCollectionFileImporter(
                            () => downloadManager,
                            ShowImportedCollections,
                            n => notifications?.Post(n));
                        importer.Import(filePath);
                    }
                    catch (Exception ex)
                    {
                        notifications?.Post(new SimpleErrorNotification { Text = $"Could not import file: {ex.Message}" });
                    }
                }),
                onClose: closeFilePickerModal);
        });

        private partial class DismissDimLayer : CompositeDrawable
        {
            private readonly Action onDismiss;

            public DismissDimLayer(Action onDismiss)
            {
                this.onDismiss = onDismiss;
                RelativeSizeAxes = Axes.Both;
                InternalChild = new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = ColourInfo.GradientVertical(Color4.Black.Opacity(0.50f), Color4.Black.Opacity(0.68f)),
                };
            }

            protected override bool OnClick(ClickEvent e)
            {
                onDismiss();
                return true;
            }

            protected override bool OnMouseDown(MouseDownEvent e) => true;
        }

        private partial class PanelSurface : Container
        {
            protected override bool OnClick(ClickEvent e) => true;
            protected override bool OnMouseDown(MouseDownEvent e) => true;
        }
    }
}
