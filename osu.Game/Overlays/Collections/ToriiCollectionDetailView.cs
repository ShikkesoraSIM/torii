// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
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
using osu.Game.Overlays.ToriiBriefing;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Overlays.Collections
{
    /// <summary>
    /// Full dark-glass collection detail view with live metadata resolution (local Realm + batch server lookup),
    /// mini beatmap cover thumbnails, reactive SR histogram (hidden when unrated), ownership progress bar,
    /// 1-click Acquire (Add + Download Missing), No Video toggle, Like, Export .osdb, Publish, and Delete.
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

        [Resolved]
        private ToriiCollectionDownloadManager downloadManager { get; set; } = null!;

        [Resolved]
        private IAPIProvider api { get; set; } = null!;

        [Resolved]
        private OsuColour colours { get; set; } = null!;

        [Resolved(CanBeNull = true)]
        private BeatmapSetOverlay? beatmapSetOverlay { get; set; }

        [Resolved(CanBeNull = true)]
        private INotificationOverlay? notifications { get; set; }

        private bool noVideo = true;
        private bool liked;
        private int likesCount;
        private bool metadataResolveStarted;
        private BeatmapRowFilter rowFilter = BeatmapRowFilter.All;
        private List<APIToriiCollectionItem> items = new List<APIToriiCollectionItem>();
        private LocalOwnedIndex ownedIndex;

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
            Action<long>? onDeleted = null)
        {
            this.collection = collection;
            this.onBack = onBack;
            this.onPublishImported = onPublishImported;
            this.onDeleted = onDeleted;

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
                            CornerExponent = BriefingTheme.SquircleExponent,
                            BorderThickness = 1f,
                            BorderColour = accent.Opacity(0.32f),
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
                                                            new OsuSpriteText
                                                            {
                                                                Text = collection.Name,
                                                                Font = OsuFont.Torus.With(size: 20f, weight: FontWeight.Bold),
                                                                Colour = ToriiCollectionsPalette.TextPrimary,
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
                            CornerExponent = BriefingTheme.SquircleExponent,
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

            refreshHistogramAndMeta();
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
                    downloadManager.EnrichItemsFromLocalRealm(items);
                    ToriiCollectionDownloadManager.RecomputeCollectionStats(collection, items);
                    loadingText.Alpha = 0f;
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
            string rulesetName = ToriiCollectionsPalette.FormatRulesetDisplayName(collection.Ruleset);
            string srSummary = collection.MaxStars > 0
                ? $"{collection.MinStars:0.0}* - {collection.MaxStars:0.0}* (avg {collection.AvgStars:0.0}*)"
                : string.Empty;
            string bpmSummary = collection.MaxBpm > 0
                ? $"{collection.MinBpm:0}-{collection.MaxBpm:0} BPM"
                : string.Empty;

            var parts = new List<string> { $"by {collection.AuthorUsername}", rulesetName };
            if (!string.IsNullOrEmpty(srSummary))
                parts.Add(srSummary);
            if (!string.IsNullOrEmpty(bpmSummary))
                parts.Add(bpmSummary);

            return string.Join("   ", parts);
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
                refreshHistogramAndMeta();
                rebuildBeatmapRows();
                return;
            }

            updateOwnershipSummary();

            foreach (var row in beatmapsFlow.Children.OfType<BeatmapItemRow>())
                row.RefreshState(ownedIndex, downloadManager);
        }

        private void setRowFilter(BeatmapRowFilter filter)
        {
            if (rowFilter == filter)
                return;

            rowFilter = filter;
            filterAllChip.Active = filter == BeatmapRowFilter.All;
            filterMissingChip.Active = filter == BeatmapRowFilter.MissingOnly;
            filterOwnedChip.Active = filter == BeatmapRowFilter.OwnedOnly;
            rebuildBeatmapRows();
        }

        private void rebuildBeatmapRows()
        {
            ownedIndex = downloadManager.BuildOwnedIndex();
            beatmapsFlow.Clear();

            string apiRoot = (api.Endpoints.APIUrl ?? "https://api.toriinova.com").TrimEnd('/');

            IEnumerable<APIToriiCollectionItem> visible = rowFilter switch
            {
                BeatmapRowFilter.MissingOnly => items.Where(i => !ownedIndex.Owns(i)),
                BeatmapRowFilter.OwnedOnly => items.Where(i => ownedIndex.Owns(i)),
                _ => items,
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

            foreach (var item in visibleList)
            {
                // Cap initial rendered rows at 400 to keep scrolling silky-smooth even on giant 1500-map packs.
                if (shown >= 400)
                {
                    beatmapsFlow.Add(new OsuSpriteText
                    {
                        Text = $"+ {visibleList.Count - shown} more beatmaps included when acquiring this collection",
                        Font = OsuFont.Torus.With(size: 11.5f, weight: FontWeight.Medium),
                        Colour = ToriiCollectionsPalette.TextMuted,
                        Margin = new MarginPadding { Vertical = 8f, Left = 6f },
                    });
                    break;
                }

                beatmapsFlow.Add(new BeatmapItemRow(item, ownedIndex, downloadManager, colours, apiRoot, setId =>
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
                notifications?.Post(new SimpleNotification { Text = $"Deleted collection '{collection.Name}'." });
                onDeleted?.Invoke(collection.Id);
                onBack();
            });
            req.Failure += _ => Schedule(() =>
            {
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

        private partial class BeatmapItemRow : OsuClickableContainer, IHasTooltip
        {
            public LocalisableString TooltipText { get; }

            private readonly APIToriiCollectionItem item;
            private Box rowBg = null!;
            private Box statusBg = null!;
            private OsuSpriteText statusText = null!;

            public BeatmapItemRow(
                APIToriiCollectionItem item,
                LocalOwnedIndex ownedIndex,
                ToriiCollectionDownloadManager downloadManager,
                OsuColour colours,
                string apiRoot,
                Action<int> onClickSet)
            {
                this.item = item;

                RelativeSizeAxes = Axes.X;
                Height = 46f;
                Masking = true;
                CornerRadius = ToriiCollectionsPalette.CornerControl;
                Action = () => onClickSet(item.BeatmapSetId);

                bool hasTitle = !string.IsNullOrWhiteSpace(item.Title);
                Color4 srColour = item.Stars > 0 ? colours.ForStarDifficulty(item.Stars) : ToriiCollectionsPalette.TextMuted;

                string primaryTitle = hasTitle
                    ? $"{(string.IsNullOrWhiteSpace(item.Artist) ? "" : item.Artist + " - ")}{item.Title}"
                    : (item.BeatmapSetId > 0 ? $"Beatmapset #{item.BeatmapSetId}" : "Unknown / unsubmitted beatmap");

                var subParts = new List<string>();
                if (!string.IsNullOrWhiteSpace(item.Version))
                    subParts.Add($"[{item.Version}]");
                if (!string.IsNullOrWhiteSpace(item.Creator))
                    subParts.Add($"mapped by {item.Creator}");
                if (item.Bpm >= 20 && item.Bpm <= 1000)
                    subParts.Add($"{item.Bpm:0} BPM");
                if (!hasTitle && item.BeatmapSetId <= 0 && !string.IsNullOrWhiteSpace(item.Md5Hash))
                    subParts.Add("not indexed locally or on server");

                string subtitleLine = string.Join("   ", subParts);

                if (!string.IsNullOrWhiteSpace(item.Md5Hash) && !hasTitle)
                    TooltipText = $"MD5: {item.Md5Hash}";
                else if (item.BeatmapSetId > 0)
                    TooltipText = "Click to view beatmapset";

                Drawable thumbnail;
                if (item.BeatmapSetId > 0)
                {
                    var coverModel = new APIBeatmapSet
                    {
                        OnlineID = item.BeatmapSetId,
                        Covers = new BeatmapSetOnlineCovers
                        {
                            List = $"{apiRoot}/api/v2/beatmapsets/{item.BeatmapSetId}/covers/list.jpg",
                            Cover = $"{apiRoot}/api/v2/beatmapsets/{item.BeatmapSetId}/covers/cover.jpg",
                        },
                    };

                    thumbnail = new Container
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        Size = new Vector2(56f, 34f),
                        Masking = true,
                        CornerRadius = 6f,
                        BorderThickness = 1f,
                        BorderColour = Color4.White.Opacity(0.10f),
                        Children = new Drawable[]
                        {
                            new Box { RelativeSizeAxes = Axes.Both, Colour = Color4.White.Opacity(0.06f) },
                            new SpriteIcon
                            {
                                Anchor = Anchor.Centre,
                                Origin = Anchor.Centre,
                                Size = new Vector2(13f),
                                Icon = FontAwesome.Solid.Music,
                                Colour = Color4.White.Opacity(0.24f),
                            },
                            new UpdateableOnlineBeatmapSetCover(BeatmapSetCoverType.List, timeBeforeLoad: 60, timeBeforeUnload: 2000)
                            {
                                RelativeSizeAxes = Axes.Both,
                                OnlineInfo = coverModel,
                            },
                        },
                    };
                }
                else
                {
                    thumbnail = new Container
                    {
                        Anchor = Anchor.CentreLeft,
                        Origin = Anchor.CentreLeft,
                        Size = new Vector2(56f, 34f),
                        Masking = true,
                        CornerRadius = 6f,
                        BorderThickness = 1f,
                        BorderColour = Color4.White.Opacity(0.08f),
                        Children = new Drawable[]
                        {
                            new Box { RelativeSizeAxes = Axes.Both, Colour = Color4.White.Opacity(0.045f) },
                            new SpriteIcon
                            {
                                Anchor = Anchor.Centre,
                                Origin = Anchor.Centre,
                                Size = new Vector2(13f),
                                Icon = FontAwesome.Solid.Music,
                                Colour = Color4.White.Opacity(0.28f),
                            },
                        },
                    };
                }

                Children = new Drawable[]
                {
                    rowBg = new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = ToriiCollectionsPalette.SurfaceCard,
                    },
                    new Container
                    {
                        RelativeSizeAxes = Axes.Both,
                        Padding = new MarginPadding { Horizontal = 10f },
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
                                    thumbnail,
                                    new Container
                                    {
                                        Anchor = Anchor.CentreLeft,
                                        Origin = Anchor.CentreLeft,
                                        Width = 46f,
                                        Height = 22f,
                                        Masking = true,
                                        CornerRadius = 5f,
                                        Children = new Drawable[]
                                        {
                                            new Box { RelativeSizeAxes = Axes.Both, Colour = srColour.Opacity(item.Stars > 0 ? 0.20f : 0.10f) },
                                            new OsuSpriteText
                                            {
                                                Anchor = Anchor.Centre,
                                                Origin = Anchor.Centre,
                                                Text = item.Stars > 0 ? $"{item.Stars:0.00}*" : "--",
                                                Font = OsuFont.Torus.With(size: 10.5f, weight: FontWeight.Bold),
                                                Colour = item.Stars > 0 ? srColour.Lighten(0.15f) : ToriiCollectionsPalette.TextMuted,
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
                                            new TruncatingSpriteText
                                            {
                                                Text = primaryTitle,
                                                Font = OsuFont.Torus.With(size: 13f, weight: hasTitle ? FontWeight.SemiBold : FontWeight.Medium),
                                                Colour = hasTitle ? ToriiCollectionsPalette.TextPrimary : ToriiCollectionsPalette.TextSecondary,
                                                MaxWidth = 470f,
                                            },
                                            new TruncatingSpriteText
                                            {
                                                Text = subtitleLine,
                                                Font = OsuFont.Torus.With(size: 11f, weight: FontWeight.Medium),
                                                Colour = ToriiCollectionsPalette.TextMuted,
                                                MaxWidth = 470f,
                                                Alpha = string.IsNullOrEmpty(subtitleLine) ? 0f : 1f,
                                            },
                                        },
                                    },
                                },
                            },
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
                if (owned.Owns(item))
                {
                    statusBg.Colour = ToriiCollectionsPalette.AccentSuccess.Opacity(0.18f);
                    statusText.Colour = ToriiCollectionsPalette.AccentSuccess;
                    statusText.Text = "Owned";
                    return;
                }

                var st = manager.GetItemState(item);
                switch (st)
                {
                    case CollectionSetDownloadState.Completed:
                        statusBg.Colour = ToriiCollectionsPalette.AccentSuccess.Opacity(0.18f);
                        statusText.Colour = ToriiCollectionsPalette.AccentSuccess;
                        statusText.Text = "Downloaded";
                        break;

                    case CollectionSetDownloadState.Downloading:
                        int pct = (int)Math.Round(manager.GetSetProgress(item.BeatmapSetId) * 100f);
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
                        statusBg.Colour = Color4.White.Opacity(0.07f);
                        statusText.Colour = ToriiCollectionsPalette.TextMuted;
                        statusText.Text = "Missing";
                        break;
                }
            }
        }
    }
}
