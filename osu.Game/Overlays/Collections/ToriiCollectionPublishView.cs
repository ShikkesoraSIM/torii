// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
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
using osu.Game.Overlays.ToriiBriefing;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Overlays.Collections
{
    /// <summary>
    /// Frictionless 1-screen dark-glass publisher to upload any local Torii collection (or imported .osdb) to Torii Collections.
    /// Pre-fills name & live SR histogram automatically; users just tap optional tags and hit Publish.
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
        private readonly List<APIToriiCollectionItem> items;
        private readonly Action<APIToriiCollection> onPublished;
        private readonly Action onCancel;

        [Resolved]
        private IAPIProvider api { get; set; } = null!;

        [Resolved(CanBeNull = true)]
        private INotificationOverlay? notifications { get; set; }

        private ToriiGlassTextBox nameBox = null!;
        private ToriiGlassTextBox descriptionBox = null!;
        private readonly HashSet<string> selectedTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private OsuSpriteText statusText = null!;
        private ToriiCollectionButton publishButton = null!;
        private bool submitting;

        public ToriiCollectionPublishView(
            string initialName,
            string initialDescription,
            List<APIToriiCollectionItem> items,
            Action<APIToriiCollection> onPublished,
            Action onCancel)
        {
            this.initialName = initialName;
            this.initialDescription = initialDescription;
            this.items = items;
            this.onPublished = onPublished;
            this.onCancel = onCancel;

            RelativeSizeAxes = Axes.Both;
        }

        [BackgroundDependencyLoader]
        private void load()
        {
            var stars = items.Where(i => i.Stars > 0).Select(i => i.Stars).ToList();
            var bpms = items.Where(i => i.Bpm >= 20 && i.Bpm <= 1000).Select(i => i.Bpm).ToList();
            int uniqueSets = items.Where(i => i.BeatmapSetId > 0).Select(i => i.BeatmapSetId).Distinct().Count();
            var histogram = new int[10];
            foreach (double sr in stars)
                histogram[Math.Clamp((int)sr, 0, 9)]++;

            string statsLine = $"{items.Count} beatmaps"
                + (uniqueSets > 0 ? $"  ({uniqueSets} sets)" : string.Empty)
                + (stars.Count > 0 ? $"   {stars.Min():0.0}* - {stars.Max():0.0}*" : string.Empty)
                + (bpms.Count > 0 ? $"   {bpms.Min():0}-{bpms.Max():0} BPM" : string.Empty);

            var tagsFlow = new FillFlowContainer
            {
                RelativeSizeAxes = Axes.X,
                AutoSizeAxes = Axes.Y,
                Direction = FillDirection.Full,
                Spacing = new Vector2(6f, 6f),
            };

            foreach (string tag in preset_tags)
            {
                ToriiCollectionChip chip = null!;
                chip = new ToriiCollectionChip($"#{tag}", ToriiCollectionsPalette.AccentViolet, initialActive: false, height: 25f, fontSize: 11f)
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

            InternalChild = new OsuScrollContainer
            {
                RelativeSizeAxes = Axes.Both,
                Child = new FillFlowContainer
                {
                    RelativeSizeAxes = Axes.X,
                    AutoSizeAxes = Axes.Y,
                    Direction = FillDirection.Vertical,
                    Spacing = new Vector2(0, 12f),
                    Padding = new MarginPadding { Horizontal = 4f, Bottom = 16f },
                    Children = new Drawable[]
                    {
                        new Container
                        {
                            RelativeSizeAxes = Axes.X,
                            Height = 30f,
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
                                    Font = OsuFont.Torus.With(size: 16.5f, weight: FontWeight.Bold),
                                    Colour = ToriiCollectionsPalette.TextPrimary,
                                },
                            },
                        },
                        // Frosted preview banner
                        new Container
                        {
                            RelativeSizeAxes = Axes.X,
                            AutoSizeAxes = Axes.Y,
                            Masking = true,
                            CornerRadius = ToriiCollectionsPalette.CornerCard,
                            CornerExponent = BriefingTheme.SquircleExponent,
                            BorderThickness = 1f,
                            BorderColour = ToriiCollectionsPalette.AccentViolet.Opacity(0.35f),
                            Children = new Drawable[]
                            {
                                new Box { RelativeSizeAxes = Axes.Both, Colour = ToriiCollectionsPalette.SurfaceCard },
                                new FillFlowContainer
                                {
                                    RelativeSizeAxes = Axes.X,
                                    AutoSizeAxes = Axes.Y,
                                    Direction = FillDirection.Vertical,
                                    Spacing = new Vector2(0, 7f),
                                    Padding = new MarginPadding(14f),
                                    Children = new Drawable[]
                                    {
                                        new OsuSpriteText
                                        {
                                            Text = statsLine,
                                            Font = OsuFont.Torus.With(size: 13f, weight: FontWeight.SemiBold),
                                            Colour = ToriiCollectionsPalette.TextPrimary,
                                        },
                                        new StarRatingHistogram(histogram)
                                        {
                                            RelativeSizeAxes = Axes.X,
                                            Height = 30f,
                                        },
                                    },
                                },
                            },
                        },
                        // Collection name
                        new OsuSpriteText
                        {
                            Text = "Collection Name",
                            Font = OsuFont.Torus.With(size: 12.5f, weight: FontWeight.Bold),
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
                        // Description
                        new OsuSpriteText
                        {
                            Text = "Short Description (optional)",
                            Font = OsuFont.Torus.With(size: 12.5f, weight: FontWeight.Bold),
                            Colour = ToriiCollectionsPalette.TextSecondary,
                        },
                        descriptionBox = new ToriiGlassTextBox
                        {
                            RelativeSizeAxes = Axes.X,
                            Height = 36f,
                            Text = initialDescription,
                            PlaceholderText = "What kind of maps are inside? (BPM, skillset, warmup, etc.)",
                            LengthLimit = 500,
                        },
                        // Tags
                        new OsuSpriteText
                        {
                            Text = "Tags (tap up to 6 so players can find it easily)",
                            Font = OsuFont.Torus.With(size: 12.5f, weight: FontWeight.Bold),
                            Colour = ToriiCollectionsPalette.TextSecondary,
                        },
                        tagsFlow,
                        // Status + Submit CTA
                        new Container
                        {
                            RelativeSizeAxes = Axes.X,
                            Height = 38f,
                            Margin = new MarginPadding { Top = 6f },
                            Children = new Drawable[]
                            {
                                statusText = new OsuSpriteText
                                {
                                    Anchor = Anchor.CentreLeft,
                                    Origin = Anchor.CentreLeft,
                                    Text = items.Count > 1500 ? "Only the first 1500 maps will be uploaded." : "Ready to share with the Torii community.",
                                    Font = OsuFont.Torus.With(size: 12f, weight: FontWeight.Medium),
                                    Colour = ToriiCollectionsPalette.TextMuted,
                                },
                                publishButton = new ToriiCollectionButton("Publish to Torii", ToriiCollectionsPalette.AccentViolet, primary: true, icon: FontAwesome.Solid.CloudUploadAlt, height: 34f, fontSize: 13f, horizontalPadding: 18f)
                                {
                                    Anchor = Anchor.CentreRight,
                                    Origin = Anchor.CentreRight,
                                    Action = submit,
                                },
                            },
                        },
                    },
                },
            };
        }

        private void submit()
        {
            if (submitting)
                return;

            if (!api.IsLoggedIn)
            {
                statusText.Text = "Sign in to your Torii account to publish collections.";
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

            if (items.Count == 0)
            {
                statusText.Text = "Collection has no beatmaps to publish.";
                statusText.Colour = ToriiCollectionsPalette.AccentDanger;
                return;
            }

            submitting = true;
            publishButton.Enabled.Value = false;
            publishButton.Label = "Publishing...";
            statusText.Text = "Uploading collection to Torii...";
            statusText.Colour = ToriiCollectionsPalette.AccentPrimary;

            var payloadItems = items.Take(1500).ToList();
            var req = new CreateToriiCollectionRequest(
                name,
                descriptionBox.Text.Trim(),
                selectedTags.ToList(),
                payloadItems);

            req.Success += created => Schedule(() =>
            {
                submitting = false;
                notifications?.Post(new SimpleNotification
                {
                    Text = $"Published '{created.Name}' ({created.BeatmapCount} maps) to Torii Collections!",
                });
                onPublished(created);
            });

            req.Failure += ex => Schedule(() =>
            {
                submitting = false;
                publishButton.Enabled.Value = true;
                publishButton.Label = "Publish to Torii";
                statusText.Text = $"Publish failed: {ex.Message}";
                statusText.Colour = ToriiCollectionsPalette.AccentDanger;
            });

            api.Queue(req);
        }
    }
}
