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
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Game.Collections;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Online.API;
using osu.Game.Online.API.Requests;
using osu.Game.Overlays.Notifications;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Overlays.Collections
{
    /// <summary>
    /// Dark-glass editor for an already-published Torii Collection.
    /// Allows the author to update Name, Short Description, Tags, and Banner (Auto, Random Map, or Custom Image)
    /// while preserving every beatmap and MD5 hash untouched on the server.
    /// </summary>
    internal partial class ToriiCollectionEditView : CompositeDrawable
    {
        private enum BannerMode
        {
            KeepCurrent,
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

        private readonly APIToriiCollection collection;
        private readonly Action<APIToriiCollection> onSaved;
        private readonly Action onCancel;
        private readonly Action<Action<string>>? onPickBannerImage;
        private readonly Random bannerRandom = new Random();
        private readonly List<int> availableSetIds = new List<int>();
        private readonly HashSet<string> selectedTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        [Resolved]
        private IAPIProvider api { get; set; } = null!;

        [Resolved(CanBeNull = true)]
        private INotificationOverlay? notifications { get; set; }

        private ToriiGlassTextBox nameBox = null!;
        private ToriiGlassTextBox descriptionBox = null!;
        private Container bannerPreviewHost = null!;
        private OsuSpriteText bannerSourceLabel = null!;
        private ToriiCollectionButton? uploadBannerButton;
        private ToriiCollectionButton randomBannerButton = null!;
        private ToriiCollectionButton autoBannerButton = null!;
        private OsuSpriteText statusText = null!;
        private ToriiCollectionButton saveButton = null!;

        private BannerMode bannerMode;
        private bool bannerChanged;
        private int selectedBannerSetId;
        private string? selectedBannerUrl;
        private string? selectedLocalBannerPath;
        private bool saving;

        public ToriiCollectionEditView(
            APIToriiCollection collection,
            Action<APIToriiCollection> onSaved,
            Action onCancel,
            Action<Action<string>>? onPickBannerImage = null)
        {
            this.collection = collection;
            this.onSaved = onSaved;
            this.onCancel = onCancel;
            this.onPickBannerImage = onPickBannerImage;

            if (collection.Tags != null)
            {
                foreach (string tag in collection.Tags.Take(6))
                {
                    if (!string.IsNullOrWhiteSpace(tag))
                        selectedTags.Add(tag.Trim().ToLowerInvariant());
                }
            }

            collectSetIds(collection.CoverSetIds, collection.Items);
            bannerMode = string.IsNullOrWhiteSpace(collection.BannerUrl) ? BannerMode.AutoFirstMap : BannerMode.KeepCurrent;
            selectedBannerUrl = collection.BannerUrl;

            RelativeSizeAxes = Axes.Both;
        }

        private void collectSetIds(int[]? coverSetIds, List<APIToriiCollectionItem>? items)
        {
            var seen = new HashSet<int>(availableSetIds);
            if (coverSetIds != null)
            {
                foreach (int id in coverSetIds)
                {
                    if (id > 0 && seen.Add(id))
                        availableSetIds.Add(id);
                }
            }

            if (items != null)
            {
                foreach (var item in items)
                {
                    if (item.BeatmapSetId > 0 && seen.Add(item.BeatmapSetId))
                        availableSetIds.Add(item.BeatmapSetId);
                }
            }
        }

        [BackgroundDependencyLoader]
        private void load()
        {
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
                bool initiallySelected = selectedTags.Contains(tag);
                chip = new ToriiCollectionChip($"#{tag}", ToriiCollectionsPalette.AccentViolet, initialActive: initiallySelected, height: 24f, fontSize: 10.5f)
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

            bool hasStars = collection.StarHistogram != null && collection.StarHistogram.Any(c => c > 0);

            var summaryCardChildren = new List<Drawable>
            {
                new FillFlowContainer
                {
                    AutoSizeAxes = Axes.Both,
                    Direction = FillDirection.Horizontal,
                    Spacing = new Vector2(8f, 0),
                    Children = new Drawable[]
                    {
                        new ToriiRulesetIconBadge(collection.Ruleset, iconSize: 18f, tint: Color4.White.Opacity(0.80f))
                        {
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                        },
                        new OsuSpriteText
                        {
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            Text = $"{collection.BeatmapCount} beatmaps ({Math.Max(1, collection.BeatmapSetCount)} sets)",
                            Font = OsuFont.Torus.With(size: 13.5f, weight: FontWeight.Bold),
                            Colour = ToriiCollectionsPalette.TextPrimary,
                        },
                    },
                },
                new OsuSpriteText
                {
                    Text = collection.MaxStars > 0
                        ? $"{collection.MinStars:0.0}* - {collection.MaxStars:0.0}*  /  {collection.MinBpm:0}-{collection.MaxBpm:0} BPM"
                        : "Unrated beatmap stats",
                    Font = OsuFont.Torus.With(size: 11.5f, weight: FontWeight.Medium),
                    Colour = ToriiCollectionsPalette.TextMuted,
                },
            };

            if (hasStars)
            {
                summaryCardChildren.Add(new StarRatingHistogram(collection.StarHistogram)
                {
                    RelativeSizeAxes = Axes.X,
                    Height = 36f,
                    Margin = new MarginPadding { Top = 4f },
                });
            }

            summaryCardChildren.Add(new Container
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Masking = true,
                CornerRadius = ToriiCollectionsPalette.CornerControl,
                MaskingSmoothness = ToriiCollectionsPalette.Smoothness,
                BorderThickness = 1f,
                BorderColour = ToriiCollectionsPalette.AccentSuccess.Opacity(0.28f),
                Margin = new MarginPadding { Top = 6f },
                Children = new Drawable[]
                {
                    new Box { RelativeSizeAxes = Axes.Both, Colour = ToriiCollectionsPalette.AccentSuccess.Opacity(0.08f) },
                    new FillFlowContainer
                    {
                        RelativeSizeAxes = Axes.X,
                        AutoSizeAxes = Axes.Y,
                        Direction = FillDirection.Horizontal,
                        Spacing = new Vector2(8f, 0),
                        Padding = new MarginPadding(10f),
                        Children = new Drawable[]
                        {
                            new SpriteIcon
                            {
                                Anchor = Anchor.CentreLeft,
                                Origin = Anchor.CentreLeft,
                                Size = new Vector2(13f),
                                Icon = FontAwesome.Solid.Lock,
                                Colour = ToriiCollectionsPalette.AccentSuccess,
                            },
                            new OsuTextFlowContainer(t =>
                            {
                                t.Font = OsuFont.Torus.With(size: 11.5f, weight: FontWeight.Medium);
                                t.Colour = ToriiCollectionsPalette.TextSecondary;
                            })
                            {
                                RelativeSizeAxes = Axes.X,
                                Width = 0.88f,
                                AutoSizeAxes = Axes.Y,
                                Text = "Beatmaps and MD5 hashes stay untouched: saving updates only the title, description, tags, and banner.",
                            },
                        },
                    },
                },
            });

            InternalChild = new GridContainer
            {
                RelativeSizeAxes = Axes.Both,
                RowDimensions = new[]
                {
                    new Dimension(GridSizeMode.Absolute, 36f),
                    new Dimension(GridSizeMode.Absolute, 10f),
                    new Dimension(),
                    new Dimension(GridSizeMode.Absolute, 48f),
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
                                    Text = "Edit Uploaded Collection",
                                    Font = OsuFont.Torus.With(size: 17f, weight: FontWeight.Bold),
                                    Colour = ToriiCollectionsPalette.TextPrimary,
                                },
                            },
                        },
                    },
                    new Drawable[] { Empty() },
                    new Drawable[]
                    {
                        new GridContainer
                        {
                            RelativeSizeAxes = Axes.Both,
                            ColumnDimensions = new[]
                            {
                                new Dimension(GridSizeMode.Relative, 0.58f),
                                new Dimension(GridSizeMode.Absolute, 14f),
                                new Dimension(),
                            },
                            Content = new[]
                            {
                                new Drawable[]
                                {
                                    // Left: Banner, Name, Description, Tags
                                    new OsuScrollContainer
                                    {
                                        RelativeSizeAxes = Axes.Both,
                                        Child = new FillFlowContainer
                                        {
                                            RelativeSizeAxes = Axes.X,
                                            AutoSizeAxes = Axes.Y,
                                            Direction = FillDirection.Vertical,
                                            Spacing = new Vector2(0, 10f),
                                            Padding = new MarginPadding { Right = 8f, Bottom = 10f },
                                            Children = new Drawable[]
                                            {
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
                                                            MaxWidth = 260f,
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
                                                            // Clean, unobstructed widescreen preview (also clickable to upload custom image)
                                                            new ClickableBannerPreview(
                                                                out bannerPreviewHost,
                                                                height: 98f,
                                                                onClick: onPickBannerImage != null ? () => onPickBannerImage(applyCustomBannerFile) : null),
                                                            new Box
                                                            {
                                                                RelativeSizeAxes = Axes.X,
                                                                Height = 1f,
                                                                Colour = ToriiCollectionsPalette.DividerLine,
                                                            },
                                                            // Dedicated dark toolbar so banner-change controls are 100% clear and legible
                                                            new Container
                                                            {
                                                                RelativeSizeAxes = Axes.X,
                                                                Height = 38f,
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
                                                                        Padding = new MarginPadding { Horizontal = 11f },
                                                                        Children = new Drawable[]
                                                                        {
                                                                            new FillFlowContainer
                                                                            {
                                                                                Anchor = Anchor.CentreLeft,
                                                                                Origin = Anchor.CentreLeft,
                                                                                AutoSizeAxes = Axes.Both,
                                                                                Direction = FillDirection.Horizontal,
                                                                                Spacing = new Vector2(6f, 0),
                                                                                Children = new Drawable[]
                                                                                {
                                                                                    new SpriteIcon
                                                                                    {
                                                                                        Anchor = Anchor.CentreLeft,
                                                                                        Origin = Anchor.CentreLeft,
                                                                                        Size = new Vector2(11f),
                                                                                        Icon = FontAwesome.Solid.Image,
                                                                                        Colour = ToriiCollectionsPalette.TextMuted,
                                                                                    },
                                                                                    new OsuSpriteText
                                                                                    {
                                                                                        Anchor = Anchor.CentreLeft,
                                                                                        Origin = Anchor.CentreLeft,
                                                                                        Text = "Change banner (drag image here)",
                                                                                        Font = OsuFont.Torus.With(size: 11f, weight: FontWeight.SemiBold),
                                                                                        Colour = ToriiCollectionsPalette.TextSecondary,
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
                                                                                Children = buildBannerButtons(),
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
                                                    Text = collection.Name,
                                                    PlaceholderText = "Collection name",
                                                    LengthLimit = 120,
                                                },
                                                new OsuSpriteText
                                                {
                                                    Text = "Short Description",
                                                    Font = OsuFont.Torus.With(size: 12f, weight: FontWeight.Bold),
                                                    Colour = ToriiCollectionsPalette.TextSecondary,
                                                },
                                                descriptionBox = new ToriiGlassTextBox
                                                {
                                                    RelativeSizeAxes = Axes.X,
                                                    Height = 36f,
                                                    Text = collection.Description,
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
                                    Empty(),
                                    // Right: Locked beatmaps summary & hash guarantee
                                    new Container
                                    {
                                        RelativeSizeAxes = Axes.X,
                                        AutoSizeAxes = Axes.Y,
                                        Masking = true,
                                        CornerRadius = ToriiCollectionsPalette.CornerCard,
                                        MaskingSmoothness = ToriiCollectionsPalette.Smoothness,
                                        BorderThickness = 1f,
                                        BorderColour = ToriiCollectionsPalette.BorderSubtle,
                                        Children = new Drawable[]
                                        {
                                            new Box { RelativeSizeAxes = Axes.Both, Colour = ToriiCollectionsPalette.SurfacePanel },
                                            new FillFlowContainer
                                            {
                                                RelativeSizeAxes = Axes.X,
                                                AutoSizeAxes = Axes.Y,
                                                Direction = FillDirection.Vertical,
                                                Spacing = new Vector2(0, 8f),
                                                Padding = new MarginPadding(15f),
                                                Children = summaryCardChildren.ToArray(),
                                            },
                                        },
                                    },
                                },
                            },
                        },
                    },
                    // Bottom Save Bar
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
                                    MaxWidth = 420f,
                                    Text = "Ready to update metadata & banner.",
                                    Font = OsuFont.Torus.With(size: 11.5f, weight: FontWeight.Medium),
                                    Colour = ToriiCollectionsPalette.TextMuted,
                                },
                                saveButton = new ToriiCollectionButton("Save Changes", ToriiCollectionsPalette.AccentPrimary, primary: true, icon: FontAwesome.Solid.Save, height: 34f, fontSize: 12.5f, horizontalPadding: 16f)
                                {
                                    Anchor = Anchor.BottomRight,
                                    Origin = Anchor.BottomRight,
                                    Action = saveChanges,
                                },
                            },
                        },
                    },
                },
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            refreshBannerPreview();

            // Lazily load full beatmapset IDs so Random Map can pick from the whole collection.
            if ((collection.Items == null || collection.Items.Count == 0) && collection.Id > 0)
            {
                var req = new GetToriiCollectionDetailRequest(collection.Id);
                req.Success += detail => Schedule(() =>
                {
                    if (IsDisposed)
                        return;

                    if (detail.Items != null)
                        collection.Items = detail.Items;
                    collectSetIds(detail.CoverSetIds, detail.Items);
                });
                api.Queue(req);
            }
        }

        private Drawable[] buildBannerButtons()
        {
            var buttons = new List<Drawable>();

            if (onPickBannerImage != null)
            {
                uploadBannerButton = new ToriiCollectionButton("Upload Image", ToriiCollectionsPalette.AccentViolet, primary: false, icon: FontAwesome.Solid.Upload, height: 24f, fontSize: 10.5f, horizontalPadding: 9f)
                {
                    TooltipText = "Choose a PNG, JPG, or WebP banner image from your PC (max 4 MB)",
                    Action = () => onPickBannerImage(applyCustomBannerFile),
                };
                buttons.Add(uploadBannerButton);
            }

            randomBannerButton = new ToriiCollectionButton("Random Cover", ToriiCollectionsPalette.AccentPrimary, primary: false, icon: FontAwesome.Solid.Random, height: 24f, fontSize: 10.5f, horizontalPadding: 9f)
            {
                TooltipText = "Use a random beatmap cover from this collection as the banner",
                Action = pickRandomMapBanner,
            };
            buttons.Add(randomBannerButton);

            autoBannerButton = new ToriiCollectionButton("Auto", ToriiCollectionsPalette.AccentPrimary, primary: false, icon: FontAwesome.Solid.Magic, height: 24f, fontSize: 10.5f, horizontalPadding: 9f)
            {
                TooltipText = "Reset to the automatic beatmap cover banner",
                Action = useAutoBanner,
            };
            buttons.Add(autoBannerButton);

            return buttons.ToArray();
        }

        private void useAutoBanner() => Schedule(() =>
        {
            if (IsDisposed)
                return;

            bannerMode = BannerMode.AutoFirstMap;
            bannerChanged = true;
            selectedLocalBannerPath = null;
            selectedBannerUrl = string.Empty;
            refreshBannerPreview();
        });

        private void pickRandomMapBanner() => Schedule(() =>
        {
            if (IsDisposed)
                return;

            if (availableSetIds.Count == 0)
            {
                statusText.Text = "No beatmapset covers available to pick from.";
                statusText.Colour = ToriiCollectionsPalette.AccentAmber;
                return;
            }

            int picked = availableSetIds[bannerRandom.Next(availableSetIds.Count)];
            if (availableSetIds.Count > 1 && picked == selectedBannerSetId)
            {
                int nextIdx = (availableSetIds.IndexOf(picked) + 1) % availableSetIds.Count;
                picked = availableSetIds[nextIdx];
            }

            string apiRoot = (api?.Endpoints.APIUrl ?? "https://api.toriinova.com").TrimEnd('/');
            bannerMode = BannerMode.RandomMap;
            bannerChanged = true;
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

            bannerMode = BannerMode.CustomImage;
            bannerChanged = true;
            selectedLocalBannerPath = filePath;
            selectedBannerUrl = null;
            statusText.Text = $"Banner ready: {Path.GetFileName(filePath)} (click Save Changes)";
            statusText.Colour = ToriiCollectionsPalette.AccentSuccess;
            refreshBannerPreview();
        });

        private void refreshBannerPreview()
        {
            if (bannerPreviewHost == null!)
                return;

            int firstSetId = availableSetIds.FirstOrDefault();

            if (uploadBannerButton != null)
                uploadBannerButton.Primary = bannerMode == BannerMode.CustomImage || (bannerMode == BannerMode.KeepCurrent && !string.IsNullOrWhiteSpace(collection.BannerUrl) && collection.BannerUrl.Contains("/collection_banners/", StringComparison.OrdinalIgnoreCase));
            randomBannerButton.Primary = bannerMode == BannerMode.RandomMap || (bannerMode == BannerMode.KeepCurrent && !string.IsNullOrWhiteSpace(collection.BannerUrl) && collection.BannerUrl.Contains("/beatmapsets/", StringComparison.OrdinalIgnoreCase));
            autoBannerButton.Primary = bannerMode == BannerMode.AutoFirstMap;

            switch (bannerMode)
            {
                case BannerMode.CustomImage when !string.IsNullOrWhiteSpace(selectedLocalBannerPath):
                    bannerSourceLabel.Text = $"Custom: {Path.GetFileName(selectedLocalBannerPath)}";
                    bannerPreviewHost.Child = new ToriiCollectionBannerSurface(null, 0, selectedLocalBannerPath, topScrimAlpha: 0.10f, bottomScrimAlpha: 0.30f, lazyLoad: false);
                    break;

                case BannerMode.RandomMap when selectedBannerSetId > 0:
                    var match = collection.Items?.FirstOrDefault(i => i.BeatmapSetId == selectedBannerSetId && !string.IsNullOrWhiteSpace(i.Title));
                    bannerSourceLabel.Text = match != null
                        ? $"Cover: {(string.IsNullOrWhiteSpace(match.Artist) ? "" : match.Artist + " - ")}{match.Title}"
                        : $"Cover: Beatmapset #{selectedBannerSetId}";
                    bannerPreviewHost.Child = new ToriiCollectionBannerSurface(null, selectedBannerSetId, null, topScrimAlpha: 0.12f, bottomScrimAlpha: 0.34f, lazyLoad: false);
                    break;

                case BannerMode.KeepCurrent when !string.IsNullOrWhiteSpace(collection.BannerUrl):
                    bannerSourceLabel.Text = "Custom banner";
                    bannerPreviewHost.Child = new ToriiCollectionBannerSurface(collection.BannerUrl, firstSetId, null, topScrimAlpha: 0.12f, bottomScrimAlpha: 0.34f, lazyLoad: false);
                    break;

                default:
                    bannerSourceLabel.Text = "Auto";
                    bannerPreviewHost.Child = new ToriiCollectionBannerSurface(null, firstSetId, null, topScrimAlpha: 0.12f, bottomScrimAlpha: 0.34f, lazyLoad: false);
                    break;
            }
        }

        private void saveChanges()
        {
            if (saving)
                return;

            string name = nameBox.Text.Trim();
            if (string.IsNullOrEmpty(name))
            {
                statusText.Text = "Collection name cannot be empty.";
                statusText.Colour = ToriiCollectionsPalette.AccentDanger;
                return;
            }

            saving = true;
            saveButton.Enabled.Value = false;
            saveButton.Label = "Saving...";

            if (!string.IsNullOrWhiteSpace(selectedLocalBannerPath) && File.Exists(selectedLocalBannerPath))
            {
                statusText.Text = "Uploading custom banner...";
                statusText.Colour = ToriiCollectionsPalette.AccentPrimary;

                var uploadReq = new UploadToriiCollectionBannerRequest(selectedLocalBannerPath);
                uploadReq.Success += res => Schedule(() =>
                {
                    if (IsDisposed)
                        return;

                    commitUpdate(name, res.BannerUrl);
                });
                uploadReq.Failure += ex => Schedule(() =>
                {
                    if (IsDisposed)
                        return;

                    saving = false;
                    saveButton.Enabled.Value = true;
                    saveButton.Label = "Save Changes";
                    statusText.Text = $"Banner upload failed: {ex.Message}";
                    statusText.Colour = ToriiCollectionsPalette.AccentDanger;
                });
                api.Queue(uploadReq);
            }
            else
            {
                string? bannerToSend = bannerChanged ? (selectedBannerUrl ?? string.Empty) : null;
                commitUpdate(name, bannerToSend);
            }
        }

        private void commitUpdate(string name, string? bannerUrlToSend)
        {
            statusText.Text = "Saving collection changes...";
            statusText.Colour = ToriiCollectionsPalette.AccentPrimary;

            // Passing items: null guarantees all beatmaps & MD5 hashes stay untouched on the server.
            var req = new UpdateToriiCollectionRequest(
                collection.Id,
                name: name,
                description: descriptionBox.Text.Trim(),
                tags: selectedTags.ToList(),
                items: null,
                bannerUrl: bannerUrlToSend);

            req.Success += updated => Schedule(() =>
            {
                if (IsDisposed)
                    return;

                saving = false;
                collection.Name = updated.Name;
                collection.Description = updated.Description;
                collection.Tags = updated.Tags;
                collection.BannerUrl = updated.BannerUrl;
                if (updated.Items != null)
                    collection.Items = updated.Items;

                notifications?.Post(new SimpleNotification
                {
                    Text = $"Saved changes to '{updated.Name}'!",
                });

                onSaved(collection);
            });

            req.Failure += ex => Schedule(() =>
            {
                if (IsDisposed)
                    return;

                saving = false;
                saveButton.Enabled.Value = true;
                saveButton.Label = "Save Changes";
                statusText.Text = $"Save failed: {ex.Message}";
                statusText.Colour = ToriiCollectionsPalette.AccentDanger;
            });

            api.Queue(req);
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
                        Margin = new MarginPadding(8f),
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
                                Padding = new MarginPadding { Horizontal = 8f, Vertical = 4f },
                                Children = new Drawable[]
                                {
                                    new SpriteIcon
                                    {
                                        Anchor = Anchor.CentreLeft,
                                        Origin = Anchor.CentreLeft,
                                        Size = new Vector2(10f),
                                        Icon = FontAwesome.Solid.Upload,
                                        Colour = ToriiCollectionsPalette.AccentViolet,
                                    },
                                    new OsuSpriteText
                                    {
                                        Anchor = Anchor.CentreLeft,
                                        Origin = Anchor.CentreLeft,
                                        Text = "Drag image here to upload",
                                        Font = OsuFont.Torus.With(size: 10f, weight: FontWeight.SemiBold),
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
                                        Size = new Vector2(14f),
                                        Icon = FontAwesome.Solid.Upload,
                                        Colour = Color4.White,
                                    },
                                    new OsuSpriteText
                                    {
                                        Anchor = Anchor.CentreLeft,
                                        Origin = Anchor.CentreLeft,
                                        Text = "Drag image here or click to browse",
                                        Font = OsuFont.Torus.With(size: 12.5f, weight: FontWeight.SemiBold),
                                        Colour = Color4.White,
                                    },
                                },
                            },
                        },
                    },
                };
            }

            protected override bool OnHover(osu.Framework.Input.Events.HoverEvent e)
            {
                if (Action != null)
                {
                    hoverOverlay.FadeIn(140, Easing.OutQuint);
                    dropHintPill.FadeOut(120, Easing.OutQuint);
                }
                return base.OnHover(e);
            }

            protected override void OnHoverLost(osu.Framework.Input.Events.HoverLostEvent e)
            {
                hoverOverlay.FadeOut(160, Easing.OutQuint);
                dropHintPill.FadeTo(0.86f, 160, Easing.OutQuint);
                base.OnHoverLost(e);
            }
        }
    }
}
