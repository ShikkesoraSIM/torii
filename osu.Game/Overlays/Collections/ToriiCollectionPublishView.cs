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
using osu.Framework.Threading;
using osu.Game.Collections;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Online.API;
using osu.Game.Online.API.Requests;
using osu.Game.Overlays.Notifications;
using osu.Game.Overlays.ToriiBriefing;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Overlays.Collections
{
    /// <summary>
    /// 2-column dark-glass publisher for Torii Collections:
    /// - Left column: live SR distribution & stats, collection name, description, tag selector, and Publish CTA.
    /// - Right column: searchable beatmap list with disk-cached cover thumbnails, SR pills, and 1-click exclude/restore.
    /// </summary>
    internal partial class ToriiCollectionPublishView : CompositeDrawable
    {
        private static readonly string[] preset_tags =
        {
            "streams", "aim", "jumps", "tech", "speed", "reading",
            "farm", "warmup", "tournament", "stamina", "fingercontrol",
            "alt", "precision", "dt", "hr", "hd", "nm", "marathon", "chill", "beginner",
        };

        private readonly string initialName;
        private readonly string initialDescription;
        private readonly List<APIToriiCollectionItem> allItems;
        private readonly HashSet<APIToriiCollectionItem> excludedItems = new HashSet<APIToriiCollectionItem>();
        private readonly Action<APIToriiCollection> onPublished;
        private readonly Action onCancel;

        [Resolved]
        private IAPIProvider api { get; set; } = null!;

        [Resolved]
        private ToriiCollectionDownloadManager downloadManager { get; set; } = null!;

        [Resolved]
        private OsuColour colours { get; set; } = null!;

        [Resolved(CanBeNull = true)]
        private INotificationOverlay? notifications { get; set; }

        private ToriiGlassTextBox nameBox = null!;
        private ToriiGlassTextBox descriptionBox = null!;
        private ToriiGlassTextBox mapFilterBox = null!;
        private ScheduledDelegate? filterDebounce;
        private string mapFilterQuery = string.Empty;

        private readonly HashSet<string> selectedTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private OsuSpriteText statsSummaryText = null!;
        private Container histogramHost = null!;
        private OsuSpriteText mapListHeaderText = null!;
        private ToriiCollectionButton restoreExcludedButton = null!;
        private FillFlowContainer beatmapsFlow = null!;
        private OsuSpriteText statusText = null!;
        private ToriiCollectionButton publishButton = null!;
        private bool submitting;
        private bool resolveStarted;

        public ToriiCollectionPublishView(
            string initialName,
            string initialDescription,
            List<APIToriiCollectionItem> items,
            Action<APIToriiCollection> onPublished,
            Action onCancel)
        {
            this.initialName = initialName;
            this.initialDescription = initialDescription;
            allItems = new List<APIToriiCollectionItem>(items);
            this.onPublished = onPublished;
            this.onCancel = onCancel;

            RelativeSizeAxes = Axes.Both;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            downloadManager.EnrichItemsFromLocalRealm(allItems);
            downloadManager.EnrichItemsFromCache(allItems);

            var tagsFlow = new FillFlowContainer
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Direction = FillDirection.Full,
                Spacing = new Vector2(5f, 5f),
            };

            foreach (string tag in preset_tags)
            {
                ToriiCollectionChip chip = null!;
                chip = new ToriiCollectionChip($"#{tag}", ToriiCollectionsPalette.AccentViolet, initialActive: false, height: 24f, fontSize: 10.5f)
                {
                    Action = () =>
                    {
                        if (selectedTags.Remove(tag))
                        {
                            chip.Active = false;
                        }
                        else if (selectedTags.Count < 6)
                        {
                            selectedTags.Add(tag);
                            chip.Active = true;
                        }
                        else
                        {
                            statusText.Text = "You can pick up to 6 tags.";
                            statusText.Colour = ToriiCollectionsPalette.AccentAmber;
                        }
                    },
                };
                tagsFlow.Add(chip);
            }

            InternalChild = new GridContainer
            {
                RelativeSizeAxes = Axes.Both,
                RowDimensions = new[]
                {
                    new Dimension(GridSizeMode.Absolute, 36f),
                    new Dimension(GridSizeMode.Absolute, 10f),
                    new Dimension(),
                },
                Content = new[]
                {
                    // Top header row
                    new Drawable[]
                    {
                        new Container
                        {
                            RelativeSizeAxes = Axes.Both,
                            Children = new Drawable[]
                            {
                                new ToriiCollectionButton("Back", ToriiCollectionsPalette.TextSecondary, icon: FontAwesome.Solid.ArrowLeft, height: 28f, fontSize: 11.5f, horizontalPadding: 10f)
                                {
                                    Anchor = Anchor.CentreLeft,
                                    Origin = Anchor.CentreLeft,
                                    Action = onCancel,
                                },
                                new OsuSpriteText
                                {
                                    Anchor = Anchor.Centre,
                                    Origin = Anchor.Centre,
                                    Text = "Publish Collection to Torii",
                                    Font = OsuFont.Torus.With(size: 17f, weight: FontWeight.Bold),
                                    Colour = ToriiCollectionsPalette.TextPrimary,
                                },
                            },
                        },
                    },
                    new Drawable[] { Empty() },
                    // 2-column body: Left = form & stats, Right = searchable beatmap preview list
                    new Drawable[]
                    {
                        new GridContainer
                        {
                            RelativeSizeAxes = Axes.Both,
                            ColumnDimensions = new[]
                            {
                                new Dimension(GridSizeMode.Relative, 0.45f),
                                new Dimension(GridSizeMode.Absolute, 14f),
                                new Dimension(),
                            },
                            Content = new[]
                            {
                                new Drawable[]
                                {
                                    // LEFT COLUMN: Form + Stats + Submit CTA
                                    new GridContainer
                                    {
                                        RelativeSizeAxes = Axes.Both,
                                        RowDimensions = new[]
                                        {
                                            new Dimension(),
                                            new Dimension(GridSizeMode.Absolute, 48f),
                                        },
                                        Content = new[]
                                        {
                                            new Drawable[]
                                            {
                                                new OsuScrollContainer
                                                {
                                                    RelativeSizeAxes = Axes.Both,
                                                    Child = new FillFlowContainer
                                                    {
                                                        RelativeSizeAxes = Axes.X,
                                                        AutoSizeAxes = Axes.Y,
                                                        Direction = FillDirection.Vertical,
                                                        Spacing = new Vector2(0, 10f),
                                                        Padding = new MarginPadding { Right = 6f, Bottom = 10f },
                                                        Children = new Drawable[]
                                                        {
                                                            // Frosted stats & SR distribution card
                                                            new Container
                                                            {
                                                                RelativeSizeAxes = Axes.X,
                                                                AutoSizeAxes = Axes.Y,
                                                                Masking = true,
                                                                CornerRadius = ToriiCollectionsPalette.CornerCard,
                                                                CornerExponent = BriefingTheme.SquircleExponent,
                                                                BorderThickness = 1f,
                                                                BorderColour = ToriiCollectionsPalette.AccentViolet.Opacity(0.32f),
                                                                Children = new Drawable[]
                                                                {
                                                                    new Box { RelativeSizeAxes = Axes.Both, Colour = ToriiCollectionsPalette.SurfaceCard },
                                                                    new FillFlowContainer
                                                                    {
                                                                        RelativeSizeAxes = Axes.X,
                                                                        AutoSizeAxes = Axes.Y,
                                                                        Direction = FillDirection.Vertical,
                                                                        Spacing = new Vector2(0, 7f),
                                                                        Padding = new MarginPadding(13f),
                                                                        Children = new Drawable[]
                                                                        {
                                                                            statsSummaryText = new OsuSpriteText
                                                                            {
                                                                                Font = OsuFont.Torus.With(size: 12f, weight: FontWeight.SemiBold),
                                                                                Colour = ToriiCollectionsPalette.TextPrimary,
                                                                            },
                                                                            histogramHost = new Container
                                                                            {
                                                                                RelativeSizeAxes = Axes.X,
                                                                                Height = 32f,
                                                                            },
                                                                        },
                                                                    },
                                                                },
                                                            },
                                                            new OsuSpriteText
                                                            {
                                                                Text = "Collection Name",
                                                                Font = OsuFont.Torus.With(size: 12f, weight: FontWeight.Bold),
                                                                Colour = ToriiCollectionsPalette.TextSecondary,
                                                            },
                                                            nameBox = new ToriiGlassTextBox
                                                            {
                                                                RelativeSizeAxes = Axes.X,
                                                                Height = 36f,
                                                                Text = initialName,
                                                                PlaceholderText = "e.g. 6* Tech & Fingercontrol",
                                                                LengthLimit = 120,
                                                            },
                                                            new OsuSpriteText
                                                            {
                                                                Text = "Short Description (optional)",
                                                                Font = OsuFont.Torus.With(size: 12f, weight: FontWeight.Bold),
                                                                Colour = ToriiCollectionsPalette.TextSecondary,
                                                            },
                                                            descriptionBox = new ToriiGlassTextBox
                                                            {
                                                                RelativeSizeAxes = Axes.X,
                                                                Height = 36f,
                                                                Text = initialDescription,
                                                                PlaceholderText = "BPM, skillset, warmup, tournament pool...",
                                                                LengthLimit = 500,
                                                            },
                                                            new OsuSpriteText
                                                            {
                                                                Text = "Tags (up to 6)",
                                                                Font = OsuFont.Torus.With(size: 12f, weight: FontWeight.Bold),
                                                                Colour = ToriiCollectionsPalette.TextSecondary,
                                                            },
                                                            tagsFlow,
                                                        },
                                                    },
                                                },
                                            },
                                            new Drawable[]
                                            {
                                                new Container
                                                {
                                                    RelativeSizeAxes = Axes.Both,
                                                    Padding = new MarginPadding { Top = 8f },
                                                    Children = new Drawable[]
                                                    {
                                                        new Box
                                                        {
                                                            RelativeSizeAxes = Axes.X,
                                                            Height = 1f,
                                                            Colour = ToriiCollectionsPalette.DividerLine,
                                                        },
                                                        statusText = new TruncatingSpriteText
                                                        {
                                                            Anchor = Anchor.BottomLeft,
                                                            Origin = Anchor.BottomLeft,
                                                            Y = -8f,
                                                            MaxWidth = 240f,
                                                            Text = allItems.Count > 1500 ? "First 1500 maps will be uploaded." : "Ready to share on Torii.",
                                                            Font = OsuFont.Torus.With(size: 11.5f, weight: FontWeight.Medium),
                                                            Colour = ToriiCollectionsPalette.TextMuted,
                                                        },
                                                        publishButton = new ToriiCollectionButton("Publish to Torii", ToriiCollectionsPalette.AccentViolet, primary: true, icon: FontAwesome.Solid.CloudUploadAlt, height: 34f, fontSize: 12.5f, horizontalPadding: 16f)
                                                        {
                                                            Anchor = Anchor.BottomRight,
                                                            Origin = Anchor.BottomRight,
                                                            Action = submit,
                                                        },
                                                    },
                                                },
                                            },
                                        },
                                    },
                                    Empty(),
                                    // RIGHT COLUMN: Searchable beatmaps list with disk-cached cover thumbnails & exclude button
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
                                            new GridContainer
                                            {
                                                RelativeSizeAxes = Axes.Both,
                                                Padding = new MarginPadding(12f),
                                                RowDimensions = new[]
                                                {
                                                    new Dimension(GridSizeMode.Absolute, 26f),
                                                    new Dimension(GridSizeMode.Absolute, 8f),
                                                    new Dimension(GridSizeMode.Absolute, 32f),
                                                    new Dimension(GridSizeMode.Absolute, 8f),
                                                    new Dimension(),
                                                },
                                                Content = new[]
                                                {
                                                    new Drawable[]
                                                    {
                                                        new Container
                                                        {
                                                            RelativeSizeAxes = Axes.Both,
                                                            Children = new Drawable[]
                                                            {
                                                                mapListHeaderText = new OsuSpriteText
                                                                {
                                                                    Anchor = Anchor.CentreLeft,
                                                                    Origin = Anchor.CentreLeft,
                                                                    Font = OsuFont.Torus.With(size: 13f, weight: FontWeight.Bold),
                                                                    Colour = ToriiCollectionsPalette.TextPrimary,
                                                                },
                                                                restoreExcludedButton = new ToriiCollectionButton("Restore removed", ToriiCollectionsPalette.AccentPrimary, height: 24f, fontSize: 10.5f, horizontalPadding: 9f)
                                                                {
                                                                    Anchor = Anchor.CentreRight,
                                                                    Origin = Anchor.CentreRight,
                                                                    Alpha = 0f,
                                                                    Action = restoreAllExcluded,
                                                                },
                                                            },
                                                        },
                                                    },
                                                    new Drawable[] { Empty() },
                                                    new Drawable[]
                                                    {
                                                        mapFilterBox = new ToriiGlassTextBox
                                                        {
                                                            Anchor = Anchor.CentreLeft,
                                                            Origin = Anchor.CentreLeft,
                                                            RelativeSizeAxes = Axes.X,
                                                            Height = 32f,
                                                            PlaceholderText = "Filter included beatmaps by title, artist, or diff...",
                                                        },
                                                    },
                                                    new Drawable[] { Empty() },
                                                    new Drawable[]
                                                    {
                                                        new OsuScrollContainer
                                                        {
                                                            RelativeSizeAxes = Axes.Both,
                                                            Child = beatmapsFlow = new FillFlowContainer
                                                            {
                                                                RelativeSizeAxes = Axes.X,
                                                                AutoSizeAxes = Axes.Y,
                                                                Direction = FillDirection.Vertical,
                                                                Spacing = new Vector2(0, 5f),
                                                                Padding = new MarginPadding { Right = 4f },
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
            };

            mapFilterBox.Current.BindValueChanged(e =>
            {
                mapFilterQuery = e.NewValue?.Trim() ?? string.Empty;
                filterDebounce?.Cancel();
                filterDebounce = Scheduler.AddDelayed(rebuildBeatmapList, 140);
            });
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            refreshStatsAndHeader();
            rebuildBeatmapList();
            resolveMissingMetadataOnline();
        }

        private List<APIToriiCollectionItem> getIncludedItems() =>
            allItems.Where(i => !excludedItems.Contains(i)).ToList();

        private void excludeItem(APIToriiCollectionItem item) => Schedule(() =>
        {
            if (IsDisposed || !excludedItems.Add(item))
                return;

            refreshStatsAndHeader();
            rebuildBeatmapList();
        });

        private void restoreAllExcluded() => Schedule(() =>
        {
            if (IsDisposed || excludedItems.Count == 0)
                return;

            excludedItems.Clear();
            refreshStatsAndHeader();
            rebuildBeatmapList();
        });

        private void refreshStatsAndHeader()
        {
            var included = getIncludedItems();
            var stars = included.Where(i => i.Stars > 0).Select(i => i.Stars).ToList();
            var bpms = included.Where(i => i.Bpm >= 20 && i.Bpm <= 1000).Select(i => i.Bpm).ToList();
            int uniqueSets = included.Where(i => i.BeatmapSetId > 0).Select(i => i.BeatmapSetId).Distinct().Count();

            var histogram = new int[10];
            foreach (double sr in stars)
                histogram[Math.Clamp((int)sr, 0, 9)]++;

            string statsLine = $"{included.Count} beatmap{(included.Count == 1 ? "" : "s")}"
                + (uniqueSets > 0 ? $"  ({uniqueSets} sets)" : string.Empty)
                + (stars.Count > 0 ? $"   {stars.Min():0.0}* - {stars.Max():0.0}*" : string.Empty)
                + (bpms.Count > 0 ? $"   {bpms.Min():0}-{bpms.Max():0} BPM" : string.Empty);

            statsSummaryText.Text = statsLine;

            if (stars.Count > 0)
            {
                histogramHost.Height = 32f;
                histogramHost.Child = new StarRatingHistogram(histogram) { RelativeSizeAxes = Axes.Both };
            }
            else
            {
                histogramHost.Height = 0f;
                histogramHost.Clear();
            }

            mapListHeaderText.Text = $"Included Beatmaps ({included.Count})";

            if (excludedItems.Count > 0)
            {
                restoreExcludedButton.Label = $"Restore removed ({excludedItems.Count})";
                restoreExcludedButton.Alpha = 1f;
            }
            else
            {
                restoreExcludedButton.Alpha = 0f;
            }
        }

        private void rebuildBeatmapList()
        {
            if (beatmapsFlow == null!)
                return;

            beatmapsFlow.Clear();

            var included = getIncludedItems();
            IEnumerable<APIToriiCollectionItem> filtered = included;

            if (!string.IsNullOrWhiteSpace(mapFilterQuery))
            {
                string q = mapFilterQuery;
                filtered = included.Where(i =>
                    (i.Title?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false)
                    || (i.Artist?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false)
                    || (i.Version?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false)
                    || (i.Creator?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false)
                    || (i.Md5Hash?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false));
            }

            var list = filtered.ToList();
            if (list.Count == 0)
            {
                beatmapsFlow.Add(new OsuSpriteText
                {
                    Text = included.Count == 0
                        ? "All beatmaps were removed. Click 'Restore removed' to add them back."
                        : "No beatmaps match your filter.",
                    Font = OsuFont.Torus.With(size: 12f, weight: FontWeight.Medium),
                    Colour = ToriiCollectionsPalette.TextMuted,
                    Margin = new MarginPadding(12f),
                });
                return;
            }

            int shown = 0;
            foreach (var item in list)
            {
                if (shown >= 400)
                {
                    beatmapsFlow.Add(new OsuSpriteText
                    {
                        Text = $"+ {list.Count - shown} more beatmaps included (use the search box above to find any map)",
                        Font = OsuFont.Torus.With(size: 11f, weight: FontWeight.Medium),
                        Colour = ToriiCollectionsPalette.TextMuted,
                        Margin = new MarginPadding { Vertical = 8f, Left = 4f },
                    });
                    break;
                }

                beatmapsFlow.Add(new PublishBeatmapRow(item, colours, excludeItem));
                shown++;
            }
        }

        private void resolveMissingMetadataOnline()
        {
            if (resolveStarted)
                return;

            var missingHashes = allItems
                .Where(i => !string.IsNullOrWhiteSpace(i.Md5Hash) && (string.IsNullOrWhiteSpace(i.Title) || i.BeatmapSetId <= 0))
                .Select(i => i.Md5Hash.Trim().ToLowerInvariant())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (missingHashes.Count == 0)
                return;

            resolveStarted = true;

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
                    foreach (var item in allItems)
                    {
                        if (string.IsNullOrWhiteSpace(item.Md5Hash) || !byHash.TryGetValue(item.Md5Hash, out var hit))
                            continue;

                        if (item.BeatmapId <= 0 && hit.BeatmapId > 0) { item.BeatmapId = hit.BeatmapId; anyChanged = true; }
                        if (item.BeatmapSetId <= 0 && hit.BeatmapSetId > 0) { item.BeatmapSetId = hit.BeatmapSetId; anyChanged = true; }
                        if (string.IsNullOrWhiteSpace(item.Artist) && !string.IsNullOrWhiteSpace(hit.Artist)) { item.Artist = hit.Artist; anyChanged = true; }
                        if (string.IsNullOrWhiteSpace(item.Title) && !string.IsNullOrWhiteSpace(hit.Title)) { item.Title = hit.Title; anyChanged = true; }
                        if (string.IsNullOrWhiteSpace(item.Version) && !string.IsNullOrWhiteSpace(hit.Version)) { item.Version = hit.Version; anyChanged = true; }
                        if (string.IsNullOrWhiteSpace(item.Creator) && !string.IsNullOrWhiteSpace(hit.Creator)) { item.Creator = hit.Creator; anyChanged = true; }
                        if (item.Stars <= 0 && hit.Stars > 0) { item.Stars = hit.Stars; anyChanged = true; }
                        if (item.Bpm <= 0 && hit.Bpm > 0) { item.Bpm = hit.Bpm; anyChanged = true; }
                        if (item.LengthSeconds <= 0 && hit.LengthSeconds > 0) item.LengthSeconds = hit.LengthSeconds;
                        if (item.RulesetId == 0 && hit.RulesetId > 0) item.RulesetId = hit.RulesetId;
                    }

                    if (anyChanged)
                    {
                        refreshStatsAndHeader();
                        rebuildBeatmapList();
                    }
                });
                api.Queue(req);
            }
        }

        internal void SimulatePublishSuccessForTest(APIToriiCollection created) => Schedule(() =>
        {
            if (IsDisposed)
                return;

            onPublished(created);
        });

        private void submit()
        {
            if (submitting)
                return;

            if (!api.IsLoggedIn)
            {
                statusText.Text = "Sign in to your Torii account to publish.";
                statusText.Colour = ToriiCollectionsPalette.AccentAmber;
                return;
            }

            string name = nameBox.Text.Trim();
            if (string.IsNullOrEmpty(name))
            {
                statusText.Text = "Please enter a collection name.";
                statusText.Colour = ToriiCollectionsPalette.AccentDanger;
                return;
            }

            var included = getIncludedItems();
            if (included.Count == 0)
            {
                statusText.Text = "Add at least one beatmap to publish.";
                statusText.Colour = ToriiCollectionsPalette.AccentDanger;
                return;
            }

            submitting = true;
            publishButton.Enabled.Value = false;
            publishButton.Label = "Publishing...";
            statusText.Text = "Uploading collection to Torii...";
            statusText.Colour = ToriiCollectionsPalette.AccentPrimary;

            var payloadItems = included.Take(1500).ToList();
            var req = new CreateToriiCollectionRequest(
                name,
                descriptionBox.Text.Trim(),
                selectedTags.ToList(),
                payloadItems);

            req.Success += created => Schedule(() =>
            {
                if (IsDisposed)
                    return;

                submitting = false;
                notifications?.Post(new SimpleNotification
                {
                    Text = $"Published '{created.Name}' ({created.BeatmapCount} maps) to Torii Collections!",
                });
                onPublished(created);
            });

            req.Failure += ex => Schedule(() =>
            {
                if (IsDisposed)
                    return;

                submitting = false;
                publishButton.Enabled.Value = true;
                publishButton.Label = "Publish to Torii";
                statusText.Text = $"Publish failed: {ex.Message}";
                statusText.Colour = ToriiCollectionsPalette.AccentDanger;
            });

            api.Queue(req);
        }

        private partial class PublishBeatmapRow : CompositeDrawable, IHasTooltip
        {
            public LocalisableString TooltipText { get; }

            private Box rowBg = null!;

            public PublishBeatmapRow(APIToriiCollectionItem item, OsuColour colours, Action<APIToriiCollectionItem> onExclude)
            {
                RelativeSizeAxes = Axes.X;
                Height = 44f;
                Masking = true;
                CornerRadius = ToriiCollectionsPalette.CornerControl;

                bool hasTitle = !string.IsNullOrWhiteSpace(item.Title);
                Color4 srColour = item.Stars > 0 ? colours.ForStarDifficulty(item.Stars) : ToriiCollectionsPalette.TextMuted;

                string primaryTitle = hasTitle
                    ? $"{(string.IsNullOrWhiteSpace(item.Artist) ? "" : item.Artist + " - ")}{item.Title}"
                    : (item.BeatmapSetId > 0 ? $"Beatmapset #{item.BeatmapSetId}" : "Unknown / unsubmitted beatmap");

                var subParts = new List<string>();
                if (!string.IsNullOrWhiteSpace(item.Version))
                    subParts.Add($"[{item.Version}]");
                if (item.Bpm >= 20 && item.Bpm <= 1000)
                    subParts.Add($"{item.Bpm:0} BPM");
                if (!hasTitle && item.BeatmapSetId <= 0 && !string.IsNullOrWhiteSpace(item.Md5Hash))
                    subParts.Add("not indexed locally or on server");

                string subtitleLine = string.Join("   ", subParts);

                if (!hasTitle && !string.IsNullOrWhiteSpace(item.Md5Hash))
                    TooltipText = $"MD5: {item.Md5Hash}";

                InternalChildren = new Drawable[]
                {
                    rowBg = new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = ToriiCollectionsPalette.SurfaceCard,
                    },
                    new Container
                    {
                        RelativeSizeAxes = Axes.Both,
                        Padding = new MarginPadding { Left = 8f, Right = 6f },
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
                                    new ToriiBeatmapCoverThumbnail(item.BeatmapSetId, new Vector2(50f, 32f), cornerRadius: 5f)
                                    {
                                        Anchor = Anchor.CentreLeft,
                                        Origin = Anchor.CentreLeft,
                                    },
                                    new Container
                                    {
                                        Anchor = Anchor.CentreLeft,
                                        Origin = Anchor.CentreLeft,
                                        Width = 44f,
                                        Height = 20f,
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
                                                Font = OsuFont.Torus.With(size: 10f, weight: FontWeight.Bold),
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
                                                Font = OsuFont.Torus.With(size: 12.5f, weight: hasTitle ? FontWeight.SemiBold : FontWeight.Medium),
                                                Colour = hasTitle ? ToriiCollectionsPalette.TextPrimary : ToriiCollectionsPalette.TextSecondary,
                                                MaxWidth = 330f,
                                            },
                                            new TruncatingSpriteText
                                            {
                                                Text = subtitleLine,
                                                Font = OsuFont.Torus.With(size: 10.5f, weight: FontWeight.Medium),
                                                Colour = ToriiCollectionsPalette.TextMuted,
                                                MaxWidth = 330f,
                                                Alpha = string.IsNullOrEmpty(subtitleLine) ? 0f : 1f,
                                            },
                                        },
                                    },
                                },
                            },
                            new IconButton
                            {
                                Anchor = Anchor.CentreRight,
                                Origin = Anchor.CentreRight,
                                Size = new Vector2(26f),
                                Icon = FontAwesome.Solid.Times,
                                IconScale = new Vector2(0.60f),
                                IconColour = Color4.White.Opacity(0.38f),
                                IconHoverColour = ToriiCollectionsPalette.AccentDanger,
                                TooltipText = "Exclude this beatmap from upload",
                                Action = () => onExclude(item),
                            },
                        },
                    },
                };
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
        }
    }
}
