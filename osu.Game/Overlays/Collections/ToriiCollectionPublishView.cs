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
using osu.Framework.Threading;
using osu.Game.Collections;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Online.API;
using osu.Game.Online.API.Requests;
using osu.Game.Overlays.Notifications;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Overlays.Collections
{
    /// <summary>
    /// 2-column dark-glass publisher for Torii Collections:
    /// - Left column: live banner picker (auto 1st map, random map, or custom uploaded image), live SR distribution & stats,
    ///   collection name, description, tag selector, and Publish CTA.
    /// - Right column: searchable beatmapset-grouped list with disk-cached cover thumbnails, dual-SR range pills, and 1-click exclude/restore.
    /// </summary>
    internal partial class ToriiCollectionPublishView : CompositeDrawable
    {
        private enum BannerSourceMode
        {
            AutoFirstMap,
            RandomMap,
            CustomImage,
        }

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
        private readonly Action<Action<string>>? onPickBannerImage;
        private readonly Random bannerRandom = new Random();

        [Resolved]
        private IAPIProvider api { get; set; } = null!;

        [Resolved]
        private ToriiCollectionDownloadManager downloadManager { get; set; } = null!;

        [Resolved(CanBeNull = true)]
        private INotificationOverlay? notifications { get; set; }

        private ToriiGlassTextBox nameBox = null!;
        private ToriiGlassTextBox descriptionBox = null!;
        private ToriiGlassTextBox mapFilterBox = null!;
        private ScheduledDelegate? filterDebounce;
        private string mapFilterQuery = string.Empty;

        private BannerSourceMode bannerMode = BannerSourceMode.AutoFirstMap;
        private int selectedBannerSetId;
        private string? selectedBannerUrl;
        private string? selectedLocalBannerPath;
        private Container bannerPreviewHost = null!;
        private OsuSpriteText bannerSourceLabel = null!;
        private ToriiCollectionButton? uploadBannerButton;
        private ToriiCollectionButton randomBannerButton = null!;
        private ToriiCollectionButton autoBannerButton = null!;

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
            Action onCancel,
            Action<Action<string>>? onPickBannerImage = null)
        {
            this.initialName = initialName;
            this.initialDescription = initialDescription;
            allItems = new List<APIToriiCollectionItem>(items);
            this.onPublished = onPublished;
            this.onCancel = onCancel;
            this.onPickBannerImage = onPickBannerImage;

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
                                                                MaskingSmoothness = ToriiCollectionsPalette.Smoothness,
                                                                BorderThickness = 1f,
                                                                BorderColour = ToriiCollectionsPalette.BorderGlass,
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
                                                            // Collection Banner Picker (auto 1st map / random map / custom image)
                                                            new Container
                                                            {
                                                                RelativeSizeAxes = Axes.X,
                                                                AutoSizeAxes = Axes.Y,
                                                                Children = new Drawable[]
                                                                {
                                                                    new OsuSpriteText
                                                                    {
                                                                        Anchor = Anchor.CentreLeft,
                                                                        Origin = Anchor.CentreLeft,
                                                                        Text = "Collection Banner",
                                                                        Font = OsuFont.Torus.With(size: 12f, weight: FontWeight.Bold),
                                                                        Colour = ToriiCollectionsPalette.TextSecondary,
                                                                    },
                                                                    bannerSourceLabel = new TruncatingSpriteText
                                                                    {
                                                                        Anchor = Anchor.CentreRight,
                                                                        Origin = Anchor.CentreRight,
                                                                        MaxWidth = 220f,
                                                                        Text = "Auto",
                                                                        Font = OsuFont.Torus.With(size: 10.5f, weight: FontWeight.Medium),
                                                                        Colour = ToriiCollectionsPalette.TextMuted,
                                                                    },
                                                                },
                                                            },
                                                            new Container
                                                            {
                                                                RelativeSizeAxes = Axes.X,
                                                                AutoSizeAxes = Axes.Y,
                                                                Masking = true,
                                                                CornerRadius = ToriiCollectionsPalette.CornerCard,
                                                                MaskingSmoothness = ToriiCollectionsPalette.Smoothness,
                                                                BorderThickness = 1f,
                                                                BorderColour = ToriiCollectionsPalette.BorderSubtle,
                                                                Child = new FillFlowContainer
                                                                {
                                                                    RelativeSizeAxes = Axes.X,
                                                                    AutoSizeAxes = Axes.Y,
                                                                    Direction = FillDirection.Vertical,
                                                                    Children = new Drawable[]
                                                                    {
                                                                        new ClickableBannerPreview(
                                                                            out bannerPreviewHost,
                                                                            height: 74f,
                                                                            onClick: onPickBannerImage != null ? () => onPickBannerImage(applyCustomBannerFile) : null),
                                                                        new Box
                                                                        {
                                                                            RelativeSizeAxes = Axes.X,
                                                                            Height = 1f,
                                                                            Colour = ToriiCollectionsPalette.DividerLine,
                                                                        },
                                                                        new Container
                                                                        {
                                                                            RelativeSizeAxes = Axes.X,
                                                                            Height = 36f,
                                                                            Children = new Drawable[]
                                                                            {
                                                                                new Box
                                                                                {
                                                                                    RelativeSizeAxes = Axes.Both,
                                                                                    Colour = new Color4(10, 12, 20, 220),
                                                                                },
                                                                                new Container
                                                                                {
                                                                                    RelativeSizeAxes = Axes.Both,
                                                                                    Padding = new MarginPadding { Horizontal = 10f },
                                                                                    Children = new Drawable[]
                                                                                    {
                                                                                        new OsuSpriteText
                                                                                        {
                                                                                            Anchor = Anchor.CentreLeft,
                                                                                            Origin = Anchor.CentreLeft,
                                                                                            Text = "Change banner",
                                                                                            Font = OsuFont.Torus.With(size: 10.5f, weight: FontWeight.SemiBold),
                                                                                            Colour = ToriiCollectionsPalette.TextSecondary,
                                                                                        },
                                                                                        new FillFlowContainer
                                                                                        {
                                                                                            Anchor = Anchor.CentreRight,
                                                                                            Origin = Anchor.CentreRight,
                                                                                            AutoSizeAxes = Axes.Both,
                                                                                            Direction = FillDirection.Horizontal,
                                                                                            Spacing = new Vector2(5f, 0),
                                                                                            Children = buildBannerActionButtons(),
                                                                                        },
                                                                                    },
                                                                                },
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
                                    // RIGHT COLUMN: Searchable beatmapset-grouped list with disk-cached covers & exclude button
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
            refreshBannerPreview();
            rebuildBeatmapList();
            resolveMissingMetadataOnline();
        }

        private Drawable[] buildBannerActionButtons()
        {
            var buttons = new List<Drawable>();

            if (onPickBannerImage != null)
            {
                uploadBannerButton = new ToriiCollectionButton("Upload Image", ToriiCollectionsPalette.AccentViolet, primary: false, icon: FontAwesome.Solid.Upload, height: 23f, fontSize: 10f, horizontalPadding: 8f)
                {
                    TooltipText = "Choose a custom PNG, JPG, or WebP banner image from your PC (max 4 MB)",
                    Action = () => onPickBannerImage(applyCustomBannerFile),
                };
                buttons.Add(uploadBannerButton);
            }

            randomBannerButton = new ToriiCollectionButton("Random", ToriiCollectionsPalette.AccentPrimary, primary: false, icon: FontAwesome.Solid.Random, height: 23f, fontSize: 10f, horizontalPadding: 8f)
            {
                TooltipText = "Use a random beatmap cover from this collection as the banner",
                Action = pickRandomMapBanner,
            };
            buttons.Add(randomBannerButton);

            autoBannerButton = new ToriiCollectionButton("Auto", ToriiCollectionsPalette.AccentPrimary, primary: false, icon: FontAwesome.Solid.Magic, height: 23f, fontSize: 10f, horizontalPadding: 8f)
            {
                TooltipText = "Use the automatic beatmap cover banner",
                Action = useAutoBanner,
            };
            buttons.Add(autoBannerButton);

            return buttons.ToArray();
        }

        private void useAutoBanner() => Schedule(() =>
        {
            if (IsDisposed)
                return;

            bannerMode = BannerSourceMode.AutoFirstMap;
            selectedLocalBannerPath = null;
            selectedBannerUrl = null;
            refreshBannerPreview();
        });

        private void pickRandomMapBanner() => Schedule(() =>
        {
            if (IsDisposed)
                return;

            var setIds = getIncludedItems()
                .Where(i => i.BeatmapSetId > 0)
                .Select(i => i.BeatmapSetId)
                .Distinct()
                .ToList();

            if (setIds.Count == 0)
            {
                statusText.Text = "No resolved beatmap covers available yet.";
                statusText.Colour = ToriiCollectionsPalette.AccentAmber;
                return;
            }

            int picked = setIds[bannerRandom.Next(setIds.Count)];
            if (setIds.Count > 1 && picked == selectedBannerSetId)
            {
                int nextIdx = (setIds.IndexOf(picked) + 1) % setIds.Count;
                picked = setIds[nextIdx];
            }

            string apiRoot = (api?.Endpoints.APIUrl ?? "https://api.toriinova.com").TrimEnd('/');
            bannerMode = BannerSourceMode.RandomMap;
            selectedLocalBannerPath = null;
            selectedBannerSetId = picked;
            selectedBannerUrl = $"{apiRoot}/api/v2/beatmapsets/{picked}/covers/cover.jpg";
            refreshBannerPreview();
        });

        internal void ApplyDroppedBannerFile(string filePath) => applyCustomBannerFile(filePath);

        private void applyCustomBannerFile(string filePath) => Schedule(() =>
        {
            if (IsDisposed || string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
                return;

            try
            {
                var info = new FileInfo(filePath);
                if (info.Length > 4 * 1024 * 1024)
                {
                    statusText.Text = "Banner image must be 4 MB or smaller.";
                    statusText.Colour = ToriiCollectionsPalette.AccentDanger;
                    return;
                }
            }
            catch
            {
                statusText.Text = "Could not read selected banner file.";
                statusText.Colour = ToriiCollectionsPalette.AccentDanger;
                return;
            }

            bannerMode = BannerSourceMode.CustomImage;
            selectedLocalBannerPath = filePath;
            selectedBannerUrl = null;
            statusText.Text = $"Banner ready: {Path.GetFileName(filePath)}";
            statusText.Colour = ToriiCollectionsPalette.AccentSuccess;
            refreshBannerPreview();
        });

        private void refreshBannerPreview()
        {
            if (bannerPreviewHost == null!)
                return;

            var included = getIncludedItems();
            int firstSetId = included.FirstOrDefault(i => i.BeatmapSetId > 0)?.BeatmapSetId ?? 0;

            if (uploadBannerButton != null)
                uploadBannerButton.Primary = bannerMode == BannerSourceMode.CustomImage;
            randomBannerButton.Primary = bannerMode == BannerSourceMode.RandomMap;
            autoBannerButton.Primary = bannerMode == BannerSourceMode.AutoFirstMap;

            switch (bannerMode)
            {
                case BannerSourceMode.CustomImage when !string.IsNullOrWhiteSpace(selectedLocalBannerPath):
                    bannerSourceLabel.Text = $"Custom: {Path.GetFileName(selectedLocalBannerPath)}";
                    bannerPreviewHost.Child = new ToriiCollectionBannerSurface(null, 0, selectedLocalBannerPath, topScrimAlpha: 0.10f, bottomScrimAlpha: 0.30f, lazyLoad: false);
                    break;

                case BannerSourceMode.RandomMap when selectedBannerSetId > 0:
                    var match = included.FirstOrDefault(i => i.BeatmapSetId == selectedBannerSetId);
                    bannerSourceLabel.Text = match != null && !string.IsNullOrWhiteSpace(match.Title)
                        ? $"Map: {match.Title}"
                        : $"Beatmapset #{selectedBannerSetId}";
                    bannerPreviewHost.Child = new ToriiCollectionBannerSurface(null, selectedBannerSetId, null, topScrimAlpha: 0.12f, bottomScrimAlpha: 0.34f, lazyLoad: false);
                    break;

                default:
                    selectedBannerSetId = firstSetId;
                    bannerSourceLabel.Text = "Auto";
                    bannerPreviewHost.Child = new ToriiCollectionBannerSurface(null, firstSetId, null, topScrimAlpha: 0.12f, bottomScrimAlpha: 0.34f, lazyLoad: false);
                    break;
            }
        }

        private List<APIToriiCollectionItem> getIncludedItems() =>
            allItems.Where(i => !excludedItems.Contains(i)).ToList();

        private void excludeGroup(ToriiBeatmapSetGroup group) => Schedule(() =>
        {
            if (IsDisposed)
                return;

            bool any = false;
            foreach (var item in group.Items)
            {
                if (excludedItems.Add(item))
                    any = true;
            }

            if (!any)
                return;

            refreshStatsAndHeader();
            if (bannerMode == BannerSourceMode.AutoFirstMap)
                refreshBannerPreview();
            rebuildBeatmapList();
        });

        private void restoreAllExcluded() => Schedule(() =>
        {
            if (IsDisposed || excludedItems.Count == 0)
                return;

            excludedItems.Clear();
            refreshStatsAndHeader();
            if (bannerMode == BannerSourceMode.AutoFirstMap)
                refreshBannerPreview();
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

            var groups = ToriiBeatmapSetGroup.GroupItemsBySet(included);
            mapListHeaderText.Text = uniqueSets > 0
                ? $"Included Beatmaps ({included.Count} maps / {groups.Count} sets)"
                : $"Included Beatmaps ({included.Count})";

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
            var allGroups = ToriiBeatmapSetGroup.GroupItemsBySet(included);
            IEnumerable<ToriiBeatmapSetGroup> filtered = allGroups;

            if (!string.IsNullOrWhiteSpace(mapFilterQuery))
            {
                string q = mapFilterQuery;
                filtered = allGroups.Where(g => g.Items.Any(i =>
                    (i.Title?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false)
                    || (i.Artist?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false)
                    || (i.Version?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false)
                    || (i.Creator?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false)
                    || (i.Md5Hash?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false)));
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
            foreach (var group in list)
            {
                if (shown >= 400)
                {
                    beatmapsFlow.Add(new OsuSpriteText
                    {
                        Text = $"+ {list.Count - shown} more beatmapsets included (use the search box above to find any map)",
                        Font = OsuFont.Torus.With(size: 11f, weight: FontWeight.Medium),
                        Colour = ToriiCollectionsPalette.TextMuted,
                        Margin = new MarginPadding { Vertical = 8f, Left = 4f },
                    });
                    break;
                }

                beatmapsFlow.Add(new PublishBeatmapSetRow(group, excludeGroup));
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
                        if (bannerMode == BannerSourceMode.AutoFirstMap)
                            refreshBannerPreview();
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

            var payloadItems = included.Take(1500).ToList();

            if (!string.IsNullOrWhiteSpace(selectedLocalBannerPath) && File.Exists(selectedLocalBannerPath))
            {
                statusText.Text = "Uploading custom banner...";
                statusText.Colour = ToriiCollectionsPalette.AccentPrimary;

                var uploadReq = new UploadToriiCollectionBannerRequest(selectedLocalBannerPath);
                uploadReq.Success += uploadRes => Schedule(() =>
                {
                    if (IsDisposed)
                        return;

                    createCollectionWithBanner(name, payloadItems, uploadRes.BannerUrl);
                });
                uploadReq.Failure += ex => Schedule(() =>
                {
                    if (IsDisposed)
                        return;

                    submitting = false;
                    publishButton.Enabled.Value = true;
                    publishButton.Label = "Publish to Torii";
                    statusText.Text = $"Banner upload failed: {ex.Message}";
                    statusText.Colour = ToriiCollectionsPalette.AccentDanger;
                });
                api.Queue(uploadReq);
            }
            else
            {
                createCollectionWithBanner(name, payloadItems, selectedBannerUrl);
            }
        }

        private void createCollectionWithBanner(string name, List<APIToriiCollectionItem> payloadItems, string? bannerUrl)
        {
            statusText.Text = "Uploading collection to Torii...";
            statusText.Colour = ToriiCollectionsPalette.AccentPrimary;

            var req = new CreateToriiCollectionRequest(
                name,
                descriptionBox.Text.Trim(),
                selectedTags.ToList(),
                payloadItems,
                bannerUrl: bannerUrl);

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

        private partial class PublishBeatmapSetRow : CompositeDrawable, IHasTooltip
        {
            public LocalisableString TooltipText { get; }

            private Box rowBg = null!;

            public PublishBeatmapSetRow(ToriiBeatmapSetGroup group, Action<ToriiBeatmapSetGroup> onExclude)
            {
                RelativeSizeAxes = Axes.X;
                Height = 48f;
                Masking = true;
                CornerRadius = ToriiCollectionsPalette.CornerControl;
                MaskingSmoothness = ToriiCollectionsPalette.Smoothness;

                var primary = group.Primary;
                bool hasTitle = !string.IsNullOrWhiteSpace(primary.Title);
                bool multiDiff = group.Items.Count > 1;

                string primaryTitle = hasTitle
                    ? $"{(string.IsNullOrWhiteSpace(primary.Artist) ? "" : primary.Artist + " - ")}{primary.Title}"
                    : (group.BeatmapSetId > 0 ? $"Beatmapset #{group.BeatmapSetId}" : "Unknown / unsubmitted beatmap");

                var subParts = new List<string>();
                if (multiDiff)
                    subParts.Add($"{group.Items.Count} diffs");
                else if (!string.IsNullOrWhiteSpace(primary.Version))
                    subParts.Add($"[{primary.Version}]");

                if (group.Bpm >= 20 && group.Bpm <= 1000)
                    subParts.Add($"{group.Bpm:0} BPM");
                if (!hasTitle && group.BeatmapSetId <= 0 && !string.IsNullOrWhiteSpace(primary.Md5Hash))
                    subParts.Add("not indexed locally or on server");

                string subtitleLine = string.Join("  /  ", subParts);

                if (multiDiff)
                {
                    var tipLines = group.Items
                        .Take(10)
                        .Select(i =>
                        {
                            string v = string.IsNullOrWhiteSpace(i.Version) ? "Diff" : i.Version;
                            return i.Stars > 0 ? $"[{v}] {i.Stars:0.00}*" : $"[{v}]";
                        })
                        .ToList();

                    if (group.Items.Count > 10)
                        tipLines.Add($"+ {group.Items.Count - 10} more");

                    TooltipText = string.Join("\n", tipLines);
                }
                else if (!hasTitle && !string.IsNullOrWhiteSpace(primary.Md5Hash))
                {
                    TooltipText = $"MD5: {primary.Md5Hash}";
                }

                InternalChildren = new Drawable[]
                {
                    rowBg = new Box
                    {
                        RelativeSizeAxes = Axes.Both,
                        Colour = ToriiCollectionsPalette.SurfaceCard,
                    },
                    new GridContainer
                    {
                        RelativeSizeAxes = Axes.Both,
                        Padding = new MarginPadding { Left = 8f, Right = 6f },
                        RowDimensions = new[] { new Dimension() },
                        ColumnDimensions = new[]
                        {
                            new Dimension(GridSizeMode.Absolute, 50f),
                            new Dimension(GridSizeMode.Absolute, 8f),
                            new Dimension(GridSizeMode.Absolute, 122f),
                            new Dimension(GridSizeMode.Absolute, 8f),
                            new Dimension(),
                            new Dimension(GridSizeMode.Absolute, 6f),
                            new Dimension(GridSizeMode.Absolute, 26f),
                        },
                        Content = new[]
                        {
                            new Drawable[]
                            {
                                new ToriiBeatmapCoverThumbnail(group.BeatmapSetId, new Vector2(50f, 32f), cornerRadius: 5f)
                                {
                                    Anchor = Anchor.CentreLeft,
                                    Origin = Anchor.CentreLeft,
                                },
                                Empty(),
                                new Container
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    Child = new ToriiStarRatingRangePill(group.MinStars, group.MaxStars, height: 20f)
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
                                            Font = OsuFont.Torus.With(size: 12.5f, weight: hasTitle ? FontWeight.SemiBold : FontWeight.Medium),
                                            Colour = hasTitle ? ToriiCollectionsPalette.TextPrimary : ToriiCollectionsPalette.TextSecondary,
                                        },
                                        new TruncatingSpriteText
                                        {
                                            RelativeSizeAxes = Axes.X,
                                            Text = subtitleLine,
                                            Font = OsuFont.Torus.With(size: 10.5f, weight: FontWeight.Medium),
                                            Colour = ToriiCollectionsPalette.TextMuted,
                                            Alpha = string.IsNullOrEmpty(subtitleLine) ? 0f : 1f,
                                        },
                                    },
                                },
                                Empty(),
                                new IconButton
                                {
                                    Anchor = Anchor.CentreRight,
                                    Origin = Anchor.CentreRight,
                                    Size = new Vector2(26f),
                                    Icon = FontAwesome.Solid.Times,
                                    IconScale = new Vector2(0.60f),
                                    IconColour = Color4.White.Opacity(0.38f),
                                    IconHoverColour = ToriiCollectionsPalette.AccentDanger,
                                    TooltipText = multiDiff ? $"Exclude all {group.Items.Count} diffs in this beatmapset" : "Exclude this beatmap from upload",
                                    Action = () => onExclude(group),
                                },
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

        private partial class ClickableBannerPreview : OsuClickableContainer
        {
            private readonly Container hoverOverlay;
            private readonly Container dropHintPill;

            public ClickableBannerPreview(out Container previewHost, float height, Action? onClick)
            {
                RelativeSizeAxes = Axes.X;
                Height = height;
                if (onClick != null)
                {
                    Action = onClick;
                    TooltipText = "Drag & drop an image onto Torii, or click to browse";
                }

                Children = new Drawable[]
                {
                    new Box { RelativeSizeAxes = Axes.Both, Colour = ToriiCollectionsPalette.SurfaceInput },
                    previewHost = new Container
                    {
                        RelativeSizeAxes = Axes.Both,
                    },
                    dropHintPill = new Container
                    {
                        Anchor = Anchor.BottomRight,
                        Origin = Anchor.BottomRight,
                        AutoSizeAxes = Axes.Both,
                        Margin = new MarginPadding(7f),
                        Masking = true,
                        CornerRadius = 6f,
                        BorderThickness = 1f,
                        BorderColour = Color4.White.Opacity(0.14f),
                        Alpha = 0.86f,
                        Children = new Drawable[]
                        {
                            new Box { RelativeSizeAxes = Axes.Both, Colour = new Color4(10, 12, 20, 175) },
                            new FillFlowContainer
                            {
                                AutoSizeAxes = Axes.Both,
                                Direction = FillDirection.Horizontal,
                                Spacing = new Vector2(5f, 0),
                                Padding = new MarginPadding { Horizontal = 7f, Vertical = 3f },
                                Children = new Drawable[]
                                {
                                    new SpriteIcon
                                    {
                                        Anchor = Anchor.CentreLeft,
                                        Origin = Anchor.CentreLeft,
                                        Size = new Vector2(9.5f),
                                        Icon = FontAwesome.Solid.Upload,
                                        Colour = ToriiCollectionsPalette.AccentViolet,
                                    },
                                    new OsuSpriteText
                                    {
                                        Anchor = Anchor.CentreLeft,
                                        Origin = Anchor.CentreLeft,
                                        Text = "Drag image here to upload",
                                        Font = OsuFont.Torus.With(size: 9.5f, weight: FontWeight.SemiBold),
                                        Colour = Color4.White.Opacity(0.88f),
                                    },
                                },
                            },
                        },
                    },
                    hoverOverlay = new Container
                    {
                        RelativeSizeAxes = Axes.Both,
                        Alpha = 0f,
                        Children = new Drawable[]
                        {
                            new Box { RelativeSizeAxes = Axes.Both, Colour = new Color4(10, 12, 20, 165) },
                            new FillFlowContainer
                            {
                                Anchor = Anchor.Centre,
                                Origin = Anchor.Centre,
                                AutoSizeAxes = Axes.Both,
                                Direction = FillDirection.Horizontal,
                                Spacing = new Vector2(7f, 0),
                                Children = new Drawable[]
                                {
                                    new SpriteIcon
                                    {
                                        Anchor = Anchor.CentreLeft,
                                        Origin = Anchor.CentreLeft,
                                        Size = new Vector2(13f),
                                        Icon = FontAwesome.Solid.Upload,
                                        Colour = Color4.White,
                                    },
                                    new OsuSpriteText
                                    {
                                        Anchor = Anchor.CentreLeft,
                                        Origin = Anchor.CentreLeft,
                                        Text = "Drag image here or click to browse",
                                        Font = OsuFont.Torus.With(size: 12f, weight: FontWeight.SemiBold),
                                        Colour = Color4.White,
                                    },
                                },
                            },
                        },
                    },
                };
            }

            protected override bool OnHover(HoverEvent e)
            {
                if (Action != null)
                {
                    hoverOverlay.FadeIn(140, Easing.OutQuint);
                    dropHintPill.FadeOut(120, Easing.OutQuint);
                }
                return base.OnHover(e);
            }

            protected override void OnHoverLost(HoverLostEvent e)
            {
                hoverOverlay.FadeOut(160, Easing.OutQuint);
                dropHintPill.FadeTo(0.86f, 160, Easing.OutQuint);
                base.OnHoverLost(e);
            }
        }
    }
}
