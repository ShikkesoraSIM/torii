// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using osu.Framework.Allocation;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Cursor;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Drawables;
using osu.Game.Collections;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Online.API;
using osu.Game.Online.API.Requests;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Overlays.Notifications;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Overlays.Collections
{
    /// <summary>
    /// Full dark-glass collection detail view with full-bleed banner header (editable by author),
    /// live metadata resolution (local Realm + batch server lookup), beatmapset-grouped rows with
    /// dual-SR yin-yang range pills, reactive SR histogram, ownership progress bar, 1-click Acquire,
    /// No Video toggle, Like, Export .osdb, Publish, and Delete.
    /// </summary>
    internal partial class ToriiCollectionDetailView : CompositeDrawable
    {
        private enum BeatmapRowFilter
        {
            All,
            MissingOnly,
            OwnedOnly,
        }

        private readonly APIToriiCollection collection;
        private readonly Action onBack;
        private readonly Action<APIToriiCollection>? onPublishImported;
        private readonly Action<long>? onDeleted;
        private readonly Action<Action<string>>? onPickBannerImage;
        private readonly Action<APIToriiCollection>? onEdit;

        [Resolved]
        private ToriiCollectionDownloadManager downloadManager { get; set; } = null!;

        [Resolved]
        private IAPIProvider api { get; set; } = null!;

        [Resolved(CanBeNull = true)]
        private BeatmapSetOverlay? beatmapSetOverlay { get; set; }

        [Resolved(CanBeNull = true)]
        private INotificationOverlay? notifications { get; set; }

        private bool noVideo = true;
        private bool liked;
        private int likesCount;
        private bool metadataResolveStarted;
        private int currentBannerSetId;
        private BeatmapRowFilter rowFilter = BeatmapRowFilter.All;
        private List<APIToriiCollectionItem> items = new List<APIToriiCollectionItem>();
        private LocalOwnedIndex ownedIndex;

        private Container headerBannerHost = null!;
        private OsuSpriteText metaSummaryText = null!;
        private FillFlowContainer starHistogramSection = null!;
        private Container starHistogramHost = null!;
        private OsuSpriteText ownedSummaryText = null!;
        private OsuSpriteText ownedPercentText = null!;
        private Box ownedProgressFill = null!;
        private ToriiCollectionButton acquireButton = null!;
        private ToriiCollectionChip noVideoChip = null!;
        private ToriiCollectionChip filterAllChip = null!;
        private ToriiCollectionChip filterMissingChip = null!;
        private ToriiCollectionChip filterOwnedChip = null!;
        private ToriiCollectionButton likeButton = null!;
        private FillFlowContainer beatmapsFlow = null!;
        private OsuSpriteText loadingText = null!;

        public ToriiCollectionDetailView(
            APIToriiCollection collection,
            Action onBack,
            Action<APIToriiCollection>? onPublishImported = null,
            Action<long>? onDeleted = null,
            Action<Action<string>>? onPickBannerImage = null,
            Action<APIToriiCollection>? onEdit = null)
        {
            this.collection = collection;
            this.onBack = onBack;
            this.onPublishImported = onPublishImported;
            this.onDeleted = onDeleted;
            this.onPickBannerImage = onPickBannerImage;
            this.onEdit = onEdit;

            liked = collection.LikedByMe;
            likesCount = collection.LikesCount;
            if (collection.Items != null)
                items = new List<APIToriiCollectionItem>(collection.Items);

            RelativeSizeAxes = Axes.Both;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            ownedIndex = downloadManager.BuildOwnedIndex();
            if (items.Count > 0)
            {
                downloadManager.EnrichItemsFromLocalRealm(items);
                downloadManager.EnrichItemsFromCache(items);
                ToriiCollectionDownloadManager.RecomputeCollectionStats(collection, items);
            }

            Color4 accent = ToriiCollectionsPalette.GetRulesetAccent(collection.Ruleset);
            bool isOnline = collection.Id > 0;
            bool isAuthor = isOnline && api.IsLoggedIn && api.LocalUser.Value.Id == collection.AuthorId;

            var topActionFlow = new FillFlowContainer
            {
                Anchor = Anchor.CentreRight,
                Origin = Anchor.CentreRight,
                AutoSizeAxes = Axes.Both,
                Direction = FillDirection.Horizontal,
                Spacing = new Vector2(6f, 0),
            };

            if (isOnline)
            {
                likeButton = new ToriiCollectionButton(
                    $"{likesCount}",
                    liked ? ToriiCollectionsPalette.AccentPink : ToriiCollectionsPalette.TextSecondary,
                    primary: liked,
                    icon: FontAwesome.Solid.Heart,
                    height: 28f,
                    fontSize: 11.5f,
                    horizontalPadding: 10f)
                {
                    TooltipText = "Like this collection",
                    Action = toggleLike,
                };
                topActionFlow.Add(likeButton);
            }

            topActionFlow.Add(new ToriiCollectionButton("Export .osdb", ToriiCollectionsPalette.AccentPrimary, icon: FontAwesome.Solid.FileExport, height: 28f, fontSize: 11.5f, horizontalPadding: 10f)
            {
                TooltipText = "Save this collection as a portable .osdb file",
                Action = () =>
                {
                    if (items.Count > 0)
                        downloadManager.ExportCollectionToOsdb(collection.Name, items);
                },
            });

            if (!isOnline && onPublishImported != null)
            {
                topActionFlow.Add(new ToriiCollectionButton("Publish to Torii", ToriiCollectionsPalette.AccentViolet, primary: true, icon: FontAwesome.Solid.CloudUploadAlt, height: 28f, fontSize: 11.5f, horizontalPadding: 11f)
                {
                    TooltipText = "Share this imported collection with the Torii community",
                    Action = () => onPublishImported(collection),
                });
            }

            if (isAuthor)
            {
                if (onEdit != null)
                {
                    topActionFlow.Add(new ToriiCollectionButton("Edit", ToriiCollectionsPalette.AccentViolet, icon: FontAwesome.Solid.Edit, height: 28f, fontSize: 11.5f, horizontalPadding: 10f)
                    {
                        TooltipText = "Edit title, description, tags, or banner (keeps all beatmaps & hashes intact)",
                        Action = () => onEdit(collection),
                    });
                }
                else if (onPickBannerImage != null)
                {
                    topActionFlow.Add(new ToriiCollectionButton("Banner", ToriiCollectionsPalette.AccentPrimary, icon: FontAwesome.Solid.Image, height: 28f, fontSize: 11.5f, horizontalPadding: 10f)
                    {
                        TooltipText = "Upload a custom banner image (PNG, JPG, WebP) for this collection",
                        Action = () => onPickBannerImage(uploadAndApplyBanner),
                    });
                }

                topActionFlow.Add(new ToriiCollectionButton("Delete", ToriiCollectionsPalette.AccentDanger, icon: FontAwesome.Solid.Trash, height: 28f, fontSize: 11.5f, horizontalPadding: 10f)
                {
                    TooltipText = "Delete this published collection",
                    Action = deleteCollection,
                });
            }

            var tagsFlow = new FillFlowContainer
            {
                AutoSizeAxes = Axes.Both,
                Direction = FillDirection.Horizontal,
                Spacing = new Vector2(5f, 0),
            };

            foreach (string tag in collection.Tags)
            {
                tagsFlow.Add(new Container
                {
                    AutoSizeAxes = Axes.Both,
                    Masking = true,
                    CornerRadius = 5f,
                    Children = new Drawable[]
                    {
                        new Box { RelativeSizeAxes = Axes.Both, Colour = accent.Opacity(0.15f) },
                        new OsuSpriteText
                        {
                            Text = $"#{tag}",
                            Font = OsuFont.Torus.With(size: 10.5f, weight: FontWeight.SemiBold),
                            Colour = accent,
                            Margin = new MarginPadding { Horizontal = 7f, Vertical = 2f },
                        },
                    },
                });
            }

            InternalChild = new GridContainer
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
                        // Top frosted metadata + 1-click Acquire banner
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
                                headerBannerHost = new Container
                                {
                                    RelativeSizeAxes = Axes.Both,
                                },
                                new FillFlowContainer
                                {
                                    RelativeSizeAxes = Axes.X,
                                    AutoSizeAxes = Axes.Y,
                                    Direction = FillDirection.Vertical,
                                    Spacing = new Vector2(0, 9f),
                                    Padding = new MarginPadding(15f),
                                    Children = new Drawable[]
                                    {
                                        // Back + Right actions
                                        new Container
                                        {
                                            RelativeSizeAxes = Axes.X,
                                            Height = 28f,
                                            Children = new Drawable[]
                                            {
                                                new ToriiCollectionButton("Back", ToriiCollectionsPalette.TextSecondary, icon: FontAwesome.Solid.ArrowLeft, height: 28f, fontSize: 11.5f, horizontalPadding: 10f)
                                                {
                                                    Anchor = Anchor.CentreLeft,
                                                    Origin = Anchor.CentreLeft,
                                                    Action = onBack,
                                                },
                                                topActionFlow,
                                            },
                                        },
                                        // Title + meta + Reactive Right Summary (SR Histogram only when rated + Ownership Progress)
                                        new GridContainer
                                        {
                                            RelativeSizeAxes = Axes.X,
                                            AutoSizeAxes = Axes.Y,
                                            RowDimensions = new[] { new Dimension(GridSizeMode.AutoSize) },
                                            ColumnDimensions = new[]
                                            {
                                                new Dimension(),
                                                new Dimension(GridSizeMode.Absolute, 16f),
                                                new Dimension(GridSizeMode.Absolute, 230f),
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
                                                        Spacing = new Vector2(0, 4f),
                                                        Children = new Drawable[]
                                                        {
                                                            new FillFlowContainer
                                                            {
                                                                AutoSizeAxes = Axes.Both,
                                                                Direction = FillDirection.Horizontal,
                                                                Spacing = new Vector2(8f, 0),
                                                                Children = new Drawable[]
                                                                {
                                                                    new ToriiRulesetIconBadge(collection.Ruleset, iconSize: 19f, tint: Color4.White.Opacity(0.80f))
                                                                    {
                                                                        Anchor = Anchor.CentreLeft,
                                                                        Origin = Anchor.CentreLeft,
                                                                    },
                                                                    new OsuSpriteText
                                                                    {
                                                                        Anchor = Anchor.CentreLeft,
                                                                        Origin = Anchor.CentreLeft,
                                                                        Text = collection.Name,
                                                                        Font = OsuFont.Torus.With(size: 20f, weight: FontWeight.Bold),
                                                                        Colour = ToriiCollectionsPalette.TextPrimary,
                                                                    },
                                                                },
                                                            },
                                                            metaSummaryText = new OsuSpriteText
                                                            {
                                                                Text = buildMetaSummaryLine(),
                                                                Font = OsuFont.Torus.With(size: 11.5f, weight: FontWeight.Medium),
                                                                Colour = ToriiCollectionsPalette.TextMuted,
                                                            },
                                                            new OsuSpriteText
                                                            {
                                                                Text = string.IsNullOrWhiteSpace(collection.Description) ? "No description provided." : collection.Description,
                                                                Font = OsuFont.Torus.With(size: 12.5f),
                                                                Colour = ToriiCollectionsPalette.TextSecondary,
                                                            },
                                                            tagsFlow,
                                                        },
                                                    },
                                                    Empty(),
                                                    new FillFlowContainer
                                                    {
                                                        RelativeSizeAxes = Axes.X,
                                                        AutoSizeAxes = Axes.Y,
                                                        Direction = FillDirection.Vertical,
                                                        Spacing = new Vector2(0, 8f),
                                                        Children = new Drawable[]
                                                        {
                                                            // Only shown when star data actually exists!
                                                            starHistogramSection = new FillFlowContainer
                                                            {
                                                                RelativeSizeAxes = Axes.X,
                                                                AutoSizeAxes = Axes.Y,
                                                                Direction = FillDirection.Vertical,
                                                                Spacing = new Vector2(0, 4f),
                                                                Alpha = 0f,
                                                                Children = new Drawable[]
                                                                {
                                                                    new OsuSpriteText
                                                                    {
                                                                        Text = "STAR DISTRIBUTION",
                                                                        Font = OsuFont.Torus.With(size: 9.5f, weight: FontWeight.Bold),
                                                                        Colour = ToriiCollectionsPalette.TextMuted,
                                                                    },
                                                                    starHistogramHost = new Container
                                                                    {
                                                                        RelativeSizeAxes = Axes.X,
                                                                        Height = 34f,
                                                                    },
                                                                },
                                                            },
                                                            // Clean frosted ownership progress card
                                                            new Container
                                                            {
                                                                RelativeSizeAxes = Axes.X,
                                                                AutoSizeAxes = Axes.Y,
                                                                Masking = true,
                                                                CornerRadius = ToriiCollectionsPalette.CornerControl,
                                                                BorderThickness = 1f,
                                                                BorderColour = ToriiCollectionsPalette.BorderSubtle,
                                                                Children = new Drawable[]
                                                                {
                                                                    new Box { RelativeSizeAxes = Axes.Both, Colour = Color4.White.Opacity(0.04f) },
                                                                    new FillFlowContainer
                                                                    {
                                                                        RelativeSizeAxes = Axes.X,
                                                                        AutoSizeAxes = Axes.Y,
                                                                        Direction = FillDirection.Vertical,
                                                                        Spacing = new Vector2(0, 5f),
                                                                        Padding = new MarginPadding { Horizontal = 10f, Vertical = 7f },
                                                                        Children = new Drawable[]
                                                                        {
                                                                            new Container
                                                                            {
                                                                                RelativeSizeAxes = Axes.X,
                                                                                Height = 14f,
                                                                                Children = new Drawable[]
                                                                                {
                                                                                    ownedSummaryText = new OsuSpriteText
                                                                                    {
                                                                                        Anchor = Anchor.CentreLeft,
                                                                                        Origin = Anchor.CentreLeft,
                                                                                        Font = OsuFont.Torus.With(size: 11f, weight: FontWeight.SemiBold),
                                                                                        Colour = ToriiCollectionsPalette.AccentPrimary,
                                                                                    },
                                                                                    ownedPercentText = new OsuSpriteText
                                                                                    {
                                                                                        Anchor = Anchor.CentreRight,
                                                                                        Origin = Anchor.CentreRight,
                                                                                        Font = OsuFont.Torus.With(size: 10.5f, weight: FontWeight.Bold),
                                                                                        Colour = ToriiCollectionsPalette.TextMuted,
                                                                                    },
                                                                                },
                                                                            },
                                                                            new Container
                                                                            {
                                                                                RelativeSizeAxes = Axes.X,
                                                                                Height = 4f,
                                                                                Masking = true,
                                                                                CornerRadius = 2f,
                                                                                Children = new Drawable[]
                                                                                {
                                                                                    new Box { RelativeSizeAxes = Axes.Both, Colour = Color4.White.Opacity(0.08f) },
                                                                                    ownedProgressFill = new Box
                                                                                    {
                                                                                        RelativeSizeAxes = Axes.Both,
                                                                                        Width = 0f,
                                                                                        Colour = ToriiCollectionsPalette.AccentPrimary,
                                                                                    },
                                                                                },
                                                                            },
                                                                        },
                                                                    },
                                                                },
                                                            },
                                                        },
                                                    },
                                                },
                                            },
                                        },
                                        // 1-Click Acquire Bar
                                        new Container
                                        {
                                            RelativeSizeAxes = Axes.X,
                                            Height = 34f,
                                            Margin = new MarginPadding { Top = 2f },
                                            Children = new Drawable[]
                                            {
                                                new FillFlowContainer
                                                {
                                                    Anchor = Anchor.CentreLeft,
                                                    Origin = Anchor.CentreLeft,
                                                    AutoSizeAxes = Axes.Both,
                                                    Direction = FillDirection.Horizontal,
                                                    Spacing = new Vector2(8f, 0),
                                                    Children = new Drawable[]
                                                    {
                                                        acquireButton = new ToriiCollectionButton("Loading maps...", ToriiCollectionsPalette.AccentPrimary, primary: true, icon: FontAwesome.Solid.Download, height: 32f, fontSize: 12.5f, horizontalPadding: 15f)
                                                        {
                                                            Action = () =>
                                                            {
                                                                if (items.Count > 0)
                                                                    downloadManager.AcquireCollection(collection.Name, items, noVideo, collection.Id > 0 ? collection.Id : null);
                                                            },
                                                        },
                                                        new ToriiCollectionButton("Add Collection Only", ToriiCollectionsPalette.TextSecondary, icon: FontAwesome.Solid.FolderPlus, height: 32f, fontSize: 11.5f, horizontalPadding: 11f)
                                                        {
                                                            TooltipText = "Create/merge this collection in Song Select without downloading missing maps yet",
                                                            Action = () =>
                                                            {
                                                                if (items.Count > 0)
                                                                {
                                                                    downloadManager.AddOrMergeLocalCollection(collection.Name, items.Select(i => i.Md5Hash));
                                                                    notifications?.Post(new SimpleNotification
                                                                    {
                                                                        Text = $"Added '{collection.Name}' to your local collections!",
                                                                    });
                                                                }
                                                            },
                                                        },
                                                        noVideoChip = new ToriiCollectionChip("No Video", ToriiCollectionsPalette.AccentSuccess, initialActive: noVideo, height: 28f, fontSize: 11f)
                                                        {
                                                            Anchor = Anchor.CentreLeft,
                                                            Origin = Anchor.CentreLeft,
                                                            Action = () =>
                                                            {
                                                                noVideo = !noVideo;
                                                                noVideoChip.Active = noVideo;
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
                                                    Spacing = new Vector2(5f, 0),
                                                    Children = new Drawable[]
                                                    {
                                                        filterAllChip = new ToriiCollectionChip("All", ToriiCollectionsPalette.AccentPrimary, initialActive: true, height: 24f, fontSize: 10.5f)
                                                        {
                                                            Action = () => setRowFilter(BeatmapRowFilter.All),
                                                        },
                                                        filterMissingChip = new ToriiCollectionChip("Missing", ToriiCollectionsPalette.AccentAmber, initialActive: false, height: 24f, fontSize: 10.5f)
                                                        {
                                                            Action = () => setRowFilter(BeatmapRowFilter.MissingOnly),
                                                        },
                                                        filterOwnedChip = new ToriiCollectionChip("Owned", ToriiCollectionsPalette.AccentSuccess, initialActive: false, height: 24f, fontSize: 10.5f)
                                                        {
                                                            Action = () => setRowFilter(BeatmapRowFilter.OwnedOnly),
                                                        },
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
                        // Scrollable frosted beatmap list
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
                                    Child = beatmapsFlow = new FillFlowContainer
                                    {
                                        RelativeSizeAxes = Axes.X,
                                        AutoSizeAxes = Axes.Y,
                                        Direction = FillDirection.Vertical,
                                        Spacing = new Vector2(0, 5f),
                                    },
                                },
                                loadingText = new OsuSpriteText
                                {
                                    Anchor = Anchor.Centre,
                                    Origin = Anchor.Centre,
                                    Text = "Loading beatmaps...",
                                    Font = OsuFont.Torus.With(size: 13.5f, weight: FontWeight.SemiBold),
                                    Colour = ToriiCollectionsPalette.TextMuted,
                                    Alpha = items.Count > 0 ? 0f : 1f,
                                },
                            },
                        },
                    },
                },
            };

            refreshHeaderBanner(force: true);
            refreshHistogramAndMeta();
        }

        private void refreshHeaderBanner(bool force = false)
        {
            if (headerBannerHost == null!)
                return;

            int heroSetId = (collection.CoverSetIds ?? Array.Empty<int>()).FirstOrDefault(id => id > 0);
            if (heroSetId <= 0)
                heroSetId = items.FirstOrDefault(i => i.BeatmapSetId > 0)?.BeatmapSetId ?? 0;

            if (!force && heroSetId == currentBannerSetId && string.IsNullOrWhiteSpace(collection.BannerUrl))
                return;

            currentBannerSetId = heroSetId;
            headerBannerHost.Child = new ToriiCollectionBannerSurface(
                collection.BannerUrl,
                heroSetId,
                topScrimAlpha: 0.54f,
                bottomScrimAlpha: 0.90f,
                lazyLoad: false);
        }

        private void uploadAndApplyBanner(string filePath)
        {
            if (IsDisposed || collection.Id <= 0 || string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
                return;

            try
            {
                var info = new FileInfo(filePath);
                if (info.Length > 4 * 1024 * 1024)
                {
                    notifications?.Post(new SimpleErrorNotification { Text = "Banner image must be 4 MB or smaller." });
                    return;
                }
            }
            catch
            {
                notifications?.Post(new SimpleErrorNotification { Text = "Could not read selected banner file." });
                return;
            }

            notifications?.Post(new SimpleNotification { Text = "Uploading custom collection banner..." });

            var uploadReq = new UploadToriiCollectionBannerRequest(filePath);
            uploadReq.Success += res => Schedule(() =>
            {
                if (IsDisposed || string.IsNullOrWhiteSpace(res.BannerUrl))
                    return;

                var updateReq = new UpdateToriiCollectionRequest(collection.Id, bannerUrl: res.BannerUrl);
                updateReq.Success += updated => Schedule(() =>
                {
                    if (IsDisposed)
                        return;

                    collection.BannerUrl = updated.BannerUrl;
                    refreshHeaderBanner(force: true);
                    notifications?.Post(new SimpleNotification { Text = "Updated collection banner!" });
                });
                updateReq.Failure += _ => Schedule(() =>
                {
                    if (!IsDisposed)
                        notifications?.Post(new SimpleErrorNotification { Text = "Could not save banner to collection." });
                });
                api.Queue(updateReq);
            });
            uploadReq.Failure += ex => Schedule(() =>
            {
                if (!IsDisposed)
                    notifications?.Post(new SimpleErrorNotification { Text = $"Banner upload failed: {ex.Message}" });
            });
            api.Queue(uploadReq);
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            downloadManager.StateChanged += onDownloadStateChanged;

            if (items.Count > 0)
            {
                rebuildBeatmapRows();
                resolveMissingHashMetadataOnline();
            }
            else if (collection.Id > 0)
            {
                var req = new GetToriiCollectionDetailRequest(collection.Id);
                req.Success += detail => Schedule(() =>
                {
                    if (IsDisposed)
                        return;

                    items = detail.Items ?? new List<APIToriiCollectionItem>();
                    if (!string.IsNullOrWhiteSpace(detail.BannerUrl))
                        collection.BannerUrl = detail.BannerUrl;
                    downloadManager.EnrichItemsFromLocalRealm(items);
                    downloadManager.EnrichItemsFromCache(items);
                    ToriiCollectionDownloadManager.RecomputeCollectionStats(collection, items);
                    loadingText.Alpha = 0f;
                    refreshHeaderBanner();
                    refreshHistogramAndMeta();
                    rebuildBeatmapRows();
                    resolveMissingHashMetadataOnline();
                });
                req.Failure += _ => Schedule(() =>
                {
                    if (!IsDisposed)
                        loadingText.Text = "Failed to load collection beatmaps.";
                });
                api.Queue(req);
            }
            else
            {
                loadingText.Text = "No beatmaps in this collection.";
            }
        }

        private string buildMetaSummaryLine()
        {
            string srSummary = collection.MaxStars > 0
                ? $"{collection.MinStars:0.0}* - {collection.MaxStars:0.0}* (avg {collection.AvgStars:0.0}*)"
                : string.Empty;
            string bpmSummary = collection.MaxBpm > 0
                ? $"{collection.MinBpm:0}-{collection.MaxBpm:0} BPM"
                : string.Empty;

            var parts = new List<string> { $"by {collection.AuthorUsername}" };
            if (!string.IsNullOrEmpty(srSummary))
                parts.Add(srSummary);
            if (!string.IsNullOrEmpty(bpmSummary))
                parts.Add(bpmSummary);

            return string.Join("  /  ", parts);
        }

        private void refreshHistogramAndMeta()
        {
            if (metaSummaryText != null!)
                metaSummaryText.Text = buildMetaSummaryLine();

            bool hasStarData = collection.StarHistogram != null && collection.StarHistogram.Any(c => c > 0);
            if (starHistogramSection == null!)
                return;

            if (hasStarData)
            {
                starHistogramHost.Child = new StarRatingHistogram(collection.StarHistogram)
                {
                    RelativeSizeAxes = Axes.Both,
                };
                starHistogramSection.Alpha = 1f;
            }
            else
            {
                starHistogramHost.Clear();
                starHistogramSection.Alpha = 0f;
            }
        }

        private void resolveMissingHashMetadataOnline()
        {
            if (metadataResolveStarted)
                return;

            var missingHashes = items
                .Where(i => !string.IsNullOrWhiteSpace(i.Md5Hash) && (string.IsNullOrWhiteSpace(i.Title) || i.BeatmapSetId <= 0))
                .Select(i => i.Md5Hash.Trim().ToLowerInvariant())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (missingHashes.Count == 0)
                return;

            metadataResolveStarted = true;

            for (int offset = 0; offset < missingHashes.Count; offset += 400)
            {
                var chunk = missingHashes.Skip(offset).Take(400).ToList();
                var req = new ResolveToriiCollectionHashesRequest(chunk);
                req.Success += res => Schedule(() =>
                {
                    if (IsDisposed || res.Items == null || res.Items.Count == 0)
                        return;

                    downloadManager.StoreResolvedMetadata(res.Items);

                    var byHash = new Dictionary<string, APIToriiCollectionItem>(StringComparer.OrdinalIgnoreCase);
                    foreach (var hit in res.Items)
                    {
                        if (!string.IsNullOrWhiteSpace(hit.Md5Hash) && !byHash.ContainsKey(hit.Md5Hash))
                            byHash[hit.Md5Hash] = hit;
                    }

                    bool anyChanged = false;
                    foreach (var item in items)
                    {
                        if (string.IsNullOrWhiteSpace(item.Md5Hash) || !byHash.TryGetValue(item.Md5Hash, out var hit))
                            continue;

                        if (item.BeatmapId <= 0 && hit.BeatmapId > 0)
                        {
                            item.BeatmapId = hit.BeatmapId;
                            anyChanged = true;
                        }

                        if (item.BeatmapSetId <= 0 && hit.BeatmapSetId > 0)
                        {
                            item.BeatmapSetId = hit.BeatmapSetId;
                            anyChanged = true;
                        }

                        if (string.IsNullOrWhiteSpace(item.Artist) && !string.IsNullOrWhiteSpace(hit.Artist))
                        {
                            item.Artist = hit.Artist;
                            anyChanged = true;
                        }

                        if (string.IsNullOrWhiteSpace(item.Title) && !string.IsNullOrWhiteSpace(hit.Title))
                        {
                            item.Title = hit.Title;
                            anyChanged = true;
                        }

                        if (string.IsNullOrWhiteSpace(item.Version) && !string.IsNullOrWhiteSpace(hit.Version))
                        {
                            item.Version = hit.Version;
                            anyChanged = true;
                        }

                        if (string.IsNullOrWhiteSpace(item.Creator) && !string.IsNullOrWhiteSpace(hit.Creator))
                        {
                            item.Creator = hit.Creator;
                            anyChanged = true;
                        }

                        if (item.Stars <= 0 && hit.Stars > 0)
                        {
                            item.Stars = hit.Stars;
                            anyChanged = true;
                        }

                        if (item.Bpm <= 0 && hit.Bpm > 0)
                        {
                            item.Bpm = hit.Bpm;
                            anyChanged = true;
                        }

                        if (item.LengthSeconds <= 0 && hit.LengthSeconds > 0)
                            item.LengthSeconds = hit.LengthSeconds;

                        if (item.RulesetId == 0 && hit.RulesetId > 0)
                            item.RulesetId = hit.RulesetId;
                    }

                    if (anyChanged)
                    {
                        ToriiCollectionDownloadManager.RecomputeCollectionStats(collection, items);
                        refreshHeaderBanner();
                        refreshHistogramAndMeta();
                        rebuildBeatmapRows();
                    }
                });
                api.Queue(req);
            }
        }

        private void onDownloadStateChanged()
        {
            if (!IsLoaded || IsDisposed)
                return;

            ownedIndex = downloadManager.BuildOwnedIndex();
            int newlyEnriched = downloadManager.EnrichItemsFromLocalRealm(items);
            if (newlyEnriched > 0)
            {
                ToriiCollectionDownloadManager.RecomputeCollectionStats(collection, items);
                refreshHeaderBanner();
                refreshHistogramAndMeta();
                rebuildBeatmapRows();
                return;
            }

            updateOwnershipSummary();

            foreach (var row in beatmapsFlow.Children.OfType<BeatmapSetGroupRow>())
                row.RefreshState(ownedIndex, downloadManager);
        }

        private void setRowFilter(BeatmapRowFilter filter) => Schedule(() =>
        {
            if (IsDisposed || rowFilter == filter)
                return;

            rowFilter = filter;
            filterAllChip.Active = filter == BeatmapRowFilter.All;
            filterMissingChip.Active = filter == BeatmapRowFilter.MissingOnly;
            filterOwnedChip.Active = filter == BeatmapRowFilter.OwnedOnly;
            rebuildBeatmapRows();
        });

        private void rebuildBeatmapRows()
        {
            ownedIndex = downloadManager.BuildOwnedIndex();
            beatmapsFlow.Clear();

            var allGroups = ToriiBeatmapSetGroup.GroupItemsBySet(items);
            IEnumerable<ToriiBeatmapSetGroup> visible = rowFilter switch
            {
                BeatmapRowFilter.MissingOnly => allGroups.Where(g => g.Items.Any(i => !ownedIndex.Owns(i))),
                BeatmapRowFilter.OwnedOnly => allGroups.Where(g => g.Items.Any(i => ownedIndex.Owns(i))),
                _ => allGroups,
            };

            var visibleList = visible.ToList();
            int shown = 0;

            if (visibleList.Count == 0 && items.Count > 0)
            {
                beatmapsFlow.Add(new OsuSpriteText
                {
                    Text = rowFilter == BeatmapRowFilter.MissingOnly
                        ? "All beatmaps in this collection are installed locally!"
                        : "No installed beatmaps in this collection yet.",
                    Font = OsuFont.Torus.With(size: 12.5f, weight: FontWeight.Medium),
                    Colour = ToriiCollectionsPalette.TextMuted,
                    Margin = new MarginPadding(14f),
                });
                updateOwnershipSummary();
                return;
            }

            foreach (var group in visibleList)
            {
                // Cap initial rendered rows at 400 sets to keep scrolling silky-smooth even on giant packs.
                if (shown >= 400)
                {
                    beatmapsFlow.Add(new OsuSpriteText
                    {
                        Text = $"+ {visibleList.Count - shown} more beatmapsets included when acquiring this collection",
                        Font = OsuFont.Torus.With(size: 11.5f, weight: FontWeight.Medium),
                        Colour = ToriiCollectionsPalette.TextMuted,
                        Margin = new MarginPadding { Vertical = 8f, Left = 6f },
                    });
                    break;
                }

                beatmapsFlow.Add(new BeatmapSetGroupRow(group, ownedIndex, downloadManager, setId =>
                {
                    if (setId > 0)
                        beatmapSetOverlay?.FetchAndShowBeatmapSet(setId);
                }));
                shown++;
            }

            updateOwnershipSummary();
        }

        private void updateOwnershipSummary()
        {
            int ownedMaps = items.Count(i => ownedIndex.Owns(i));
            var missingSets = new HashSet<int>();
            int hashOnlyMissing = 0;

            foreach (var item in items)
            {
                if (ownedIndex.Owns(item))
                    continue;
                if (item.BeatmapSetId > 0)
                    missingSets.Add(item.BeatmapSetId);
                else if (!string.IsNullOrEmpty(item.Md5Hash) || item.BeatmapId > 0)
                    hashOnlyMissing++;
            }

            int missingCount = missingSets.Count + hashOnlyMissing;
            float ratio = items.Count > 0 ? Math.Clamp((float)ownedMaps / items.Count, 0f, 1f) : 0f;
            int pct = (int)Math.Round(ratio * 100f);
            Color4 progressAccent = missingCount == 0 && items.Count > 0
                ? ToriiCollectionsPalette.AccentSuccess
                : ToriiCollectionsPalette.AccentPrimary;

            ownedSummaryText.Text = $"{ownedMaps} / {items.Count} owned locally";
            ownedSummaryText.Colour = progressAccent;
            ownedPercentText.Text = $"{pct}%";
            ownedProgressFill.ResizeWidthTo(ratio, 220, Easing.OutQuint);
            ownedProgressFill.FadeColour(progressAccent, 180);

            if (items.Count == 0)
            {
                acquireButton.Label = "No Beatmaps";
                acquireButton.Enabled.Value = false;
            }
            else if (missingCount == 0)
            {
                acquireButton.Label = "Add to My Collections (All Owned)";
                acquireButton.Accent = ToriiCollectionsPalette.AccentSuccess;
                acquireButton.Enabled.Value = true;
            }
            else
            {
                acquireButton.Label = $"Add & Download Missing ({missingCount} set{(missingCount == 1 ? "" : "s")})";
                acquireButton.Accent = ToriiCollectionsPalette.AccentPrimary;
                acquireButton.Enabled.Value = true;
            }
        }

        private void toggleLike()
        {
            if (!api.IsLoggedIn)
            {
                notifications?.Post(new SimpleNotification { Text = "Sign in to like collections." });
                return;
            }

            var req = new ToggleToriiCollectionLikeRequest(collection.Id);
            req.Success += res => Schedule(() =>
            {
                if (IsDisposed)
                    return;

                liked = res.Liked;
                likesCount = res.LikesCount;
                collection.LikedByMe = liked;
                collection.LikesCount = likesCount;
                likeButton.Label = likesCount.ToString();
                likeButton.Primary = liked;
                likeButton.Accent = liked ? ToriiCollectionsPalette.AccentPink : ToriiCollectionsPalette.TextSecondary;
            });
            api.Queue(req);
        }

        private void deleteCollection()
        {
            if (collection.Id <= 0)
                return;

            var req = new DeleteToriiCollectionRequest(collection.Id);
            req.Success += _ => Schedule(() =>
            {
                if (IsDisposed)
                    return;

                notifications?.Post(new SimpleNotification { Text = $"Deleted collection '{collection.Name}'." });
                onDeleted?.Invoke(collection.Id);
                onBack();
            });
            req.Failure += _ => Schedule(() =>
            {
                if (IsDisposed)
                    return;

                notifications?.Post(new SimpleErrorNotification { Text = "Could not delete collection." });
            });
            api.Queue(req);
        }

        protected override void Dispose(bool isDisposing)
        {
            if (downloadManager != null)
                downloadManager.StateChanged -= onDownloadStateChanged;
            base.Dispose(isDisposing);
        }

        private partial class BeatmapSetGroupRow : OsuClickableContainer, IHasTooltip
        {
            public LocalisableString TooltipText { get; }

            private readonly ToriiBeatmapSetGroup group;
            private Box rowBg = null!;
            private Box statusBg = null!;
            private OsuSpriteText statusText = null!;

            public BeatmapSetGroupRow(
                ToriiBeatmapSetGroup group,
                LocalOwnedIndex ownedIndex,
                ToriiCollectionDownloadManager downloadManager,
                Action<int> onClickSet)
            {
                this.group = group;

                RelativeSizeAxes = Axes.X;
                Height = 50f;
                Masking = true;
                CornerRadius = ToriiCollectionsPalette.CornerControl;
                MaskingSmoothness = ToriiCollectionsPalette.Smoothness;
                Action = () => onClickSet(group.BeatmapSetId);

                var primary = group.Primary;
                bool hasTitle = !string.IsNullOrWhiteSpace(primary.Title);
                bool multiDiff = group.Items.Count > 1;

                string primaryTitle = hasTitle
                    ? $"{(string.IsNullOrWhiteSpace(primary.Artist) ? "" : primary.Artist + " - ")}{primary.Title}"
                    : (group.BeatmapSetId > 0 ? $"Beatmapset #{group.BeatmapSetId}" : "Unknown / unsubmitted beatmap");

                var subParts = new List<string>();
                if (multiDiff)
                {
                    subParts.Add($"{group.Items.Count} diffs");
                }
                else if (!string.IsNullOrWhiteSpace(primary.Version))
                {
                    subParts.Add($"[{primary.Version}]");
                }

                if (!string.IsNullOrWhiteSpace(primary.Creator))
                    subParts.Add($"mapped by {primary.Creator}");
                if (group.Bpm >= 20 && group.Bpm <= 1000)
                    subParts.Add($"{group.Bpm:0} BPM");
                if (!hasTitle && group.BeatmapSetId <= 0 && !string.IsNullOrWhiteSpace(primary.Md5Hash))
                    subParts.Add("not indexed locally or on server");

                string subtitleLine = string.Join("  /  ", subParts);

                if (multiDiff)
                {
                    var tipLines = group.Items
                        .Take(12)
                        .Select(i =>
                        {
                            string v = string.IsNullOrWhiteSpace(i.Version) ? "Diff" : i.Version;
                            return i.Stars > 0 ? $"[{v}] {i.Stars:0.00}*" : $"[{v}]";
                        })
                        .ToList();

                    if (group.Items.Count > 12)
                        tipLines.Add($"+ {group.Items.Count - 12} more");
                    if (group.BeatmapSetId > 0)
                        tipLines.Add("Click to view beatmapset");

                    TooltipText = string.Join("\n", tipLines);
                }
                else if (!string.IsNullOrWhiteSpace(primary.Md5Hash) && !hasTitle)
                {
                    TooltipText = $"MD5: {primary.Md5Hash}";
                }
                else if (group.BeatmapSetId > 0)
                {
                    TooltipText = "Click to view beatmapset";
                }

                Children = new Drawable[]
                {
                    rowBg = new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = ToriiCollectionsPalette.SurfaceCard,
                    },
                    new GridContainer
                    {
                        RelativeSizeAxes = Axes.Both,
                        Padding = new MarginPadding { Horizontal = 10f },
                        RowDimensions = new[] { new Dimension() },
                        ColumnDimensions = new[]
                        {
                            new Dimension(GridSizeMode.Absolute, 58f),
                            new Dimension(GridSizeMode.Absolute, 10f),
                            new Dimension(GridSizeMode.Absolute, 124f),
                            new Dimension(GridSizeMode.Absolute, 10f),
                            new Dimension(),
                            new Dimension(GridSizeMode.Absolute, 10f),
                            new Dimension(GridSizeMode.AutoSize),
                        },
                        Content = new[]
                        {
                            new Drawable[]
                            {
                                new ToriiBeatmapCoverThumbnail(group.BeatmapSetId, new Vector2(58f, 36f), cornerRadius: 6f)
                                {
                                    Anchor = Anchor.CentreLeft,
                                    Origin = Anchor.CentreLeft,
                                },
                                Empty(),
                                new Container
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    Child = new ToriiStarRatingRangePill(group.MinStars, group.MaxStars, height: 22f)
                                    {
                                        Anchor = Anchor.CentreLeft,
                                        Origin = Anchor.CentreLeft,
                                    },
                                },
                                Empty(),
                                new FillFlowContainer
                                {
                                    Anchor = Anchor.CentreLeft,
                                    Origin = Anchor.CentreLeft,
                                    RelativeSizeAxes = Axes.X,
                                    AutoSizeAxes = Axes.Y,
                                    Direction = FillDirection.Vertical,
                                    Spacing = new Vector2(0, 1f),
                                    Children = new Drawable[]
                                    {
                                        new TruncatingSpriteText
                                        {
                                            RelativeSizeAxes = Axes.X,
                                            Text = primaryTitle,
                                            Font = OsuFont.Torus.With(size: 13f, weight: hasTitle ? FontWeight.SemiBold : FontWeight.Medium),
                                            Colour = hasTitle ? ToriiCollectionsPalette.TextPrimary : ToriiCollectionsPalette.TextSecondary,
                                        },
                                        new TruncatingSpriteText
                                        {
                                            RelativeSizeAxes = Axes.X,
                                            Text = subtitleLine,
                                            Font = OsuFont.Torus.With(size: 11f, weight: FontWeight.Medium),
                                            Colour = ToriiCollectionsPalette.TextMuted,
                                            Alpha = string.IsNullOrEmpty(subtitleLine) ? 0f : 1f,
                                        },
                                    },
                                },
                                Empty(),
                                new Container
                                {
                                    Anchor = Anchor.CentreRight,
                                    Origin = Anchor.CentreRight,
                                    AutoSizeAxes = Axes.Both,
                                    Masking = true,
                                    CornerRadius = 5f,
                                    Children = new Drawable[]
                                    {
                                        statusBg = new Box { RelativeSizeAxes = Axes.Both },
                                        statusText = new OsuSpriteText
                                        {
                                            Font = OsuFont.Torus.With(size: 10.5f, weight: FontWeight.Bold),
                                            Margin = new MarginPadding { Horizontal = 8f, Vertical = 3f },
                                        },
                                    },
                                },
                            },
                        },
                    },
                };

                RefreshState(ownedIndex, downloadManager);
            }

            protected override bool OnHover(HoverEvent e)
            {
                rowBg.FadeColour(ToriiCollectionsPalette.SurfaceCardHover, 120, Easing.OutQuint);
                return base.OnHover(e);
            }

            protected override void OnHoverLost(HoverLostEvent e)
            {
                rowBg.FadeColour(ToriiCollectionsPalette.SurfaceCard, 150, Easing.OutQuint);
                base.OnHoverLost(e);
            }

            public void RefreshState(LocalOwnedIndex owned, ToriiCollectionDownloadManager manager)
            {
                int ownedCount = group.Items.Count(owned.Owns);
                int totalCount = group.Items.Count;

                if (ownedCount >= totalCount && totalCount > 0)
                {
                    statusBg.Colour = ToriiCollectionsPalette.AccentSuccess.Opacity(0.18f);
                    statusText.Colour = ToriiCollectionsPalette.AccentSuccess;
                    statusText.Text = "Owned";
                    return;
                }

                CollectionSetDownloadState aggregateState = CollectionSetDownloadState.Missing;
                foreach (var it in group.Items)
                {
                    if (owned.Owns(it))
                        continue;

                    var st = manager.GetItemState(it);
                    if (st == CollectionSetDownloadState.Downloading)
                    {
                        aggregateState = st;
                        break;
                    }
                    if (st == CollectionSetDownloadState.Importing)
                        aggregateState = st;
                    else if (st == CollectionSetDownloadState.Queued && aggregateState != CollectionSetDownloadState.Importing)
                        aggregateState = st;
                    else if (st == CollectionSetDownloadState.Completed && aggregateState == CollectionSetDownloadState.Missing)
                        aggregateState = st;
                    else if (st == CollectionSetDownloadState.Failed && aggregateState == CollectionSetDownloadState.Missing)
                        aggregateState = st;
                }

                switch (aggregateState)
                {
                    case CollectionSetDownloadState.Completed:
                        statusBg.Colour = ToriiCollectionsPalette.AccentSuccess.Opacity(0.18f);
                        statusText.Colour = ToriiCollectionsPalette.AccentSuccess;
                        statusText.Text = "Downloaded";
                        break;

                    case CollectionSetDownloadState.Downloading:
                        int pct = (int)Math.Round(manager.GetSetProgress(group.BeatmapSetId) * 100f);
                        statusBg.Colour = ToriiCollectionsPalette.AccentPrimary.Opacity(0.22f);
                        statusText.Colour = ToriiCollectionsPalette.AccentPrimary;
                        statusText.Text = $"{pct}%";
                        break;

                    case CollectionSetDownloadState.Importing:
                        statusBg.Colour = ToriiCollectionsPalette.AccentViolet.Opacity(0.22f);
                        statusText.Colour = ToriiCollectionsPalette.AccentViolet;
                        statusText.Text = "Importing";
                        break;

                    case CollectionSetDownloadState.Queued:
                        statusBg.Colour = ToriiCollectionsPalette.AccentAmber.Opacity(0.18f);
                        statusText.Colour = ToriiCollectionsPalette.AccentAmber;
                        statusText.Text = "Queued";
                        break;

                    case CollectionSetDownloadState.Failed:
                        statusBg.Colour = ToriiCollectionsPalette.AccentDanger.Opacity(0.20f);
                        statusText.Colour = ToriiCollectionsPalette.AccentDanger;
                        statusText.Text = "Unavailable";
                        break;

                    default:
                        if (ownedCount > 0)
                        {
                            statusBg.Colour = ToriiCollectionsPalette.AccentAmber.Opacity(0.18f);
                            statusText.Colour = ToriiCollectionsPalette.AccentAmber;
                            statusText.Text = $"{ownedCount}/{totalCount} Owned";
                        }
                        else
                        {
                            statusBg.Colour = Color4.White.Opacity(0.07f);
                            statusText.Colour = ToriiCollectionsPalette.TextMuted;
                            statusText.Text = "Missing";
                        }
                        break;
                }
            }
        }
    }
}
