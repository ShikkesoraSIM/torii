// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Diagnostics;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Extensions.LocalisationExtensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Graphics.Sprites;
using osu.Framework.Input.Events;
using osu.Framework.Localisation;
using osu.Game.Graphics;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osu.Game.Graphics.UserInterface;
using osu.Game.Online.API;
using osu.Game.Online.API.Requests;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Overlays;
using osu.Game.Overlays.Notifications;
using osu.Game.Resources.Localisation.Web;
using osuTK;
using osuTK.Graphics;

namespace osu.Game.Screens.Select
{
    public partial class BeatmapTitleWedge
    {
        public partial class FavouriteButton : OsuClickableContainer
        {
            private readonly BindableBool isFavourite = new BindableBool();
            private readonly bool iconOnly = OsuColour.UsesToriiSongSelect;

            private Box background = null!;
            private OsuSpriteText? valueText;
            private LoadingSpinner loadingSpinner = null!;
            private Box hoverLayer = null!;
            private HeartIcon icon = null!;

            private APIBeatmapSet? onlineBeatmapSet;
            private PostBeatmapFavouriteRequest? favouriteRequest;

            [Resolved]
            private OverlayColourProvider colourProvider { get; set; } = null!;

            [Resolved]
            private OsuColour colours { get; set; } = null!;

            [Resolved]
            private IAPIProvider api { get; set; } = null!;

            [Resolved]
            private INotificationOverlay? notifications { get; set; }

            internal LocalisableString Text => valueText?.Text ?? string.Empty;

            public FavouriteButton()
            {
                if (iconOnly)
                    Size = new Vector2(34f, 26f);
                else
                    AutoSizeAxes = Axes.Both;
            }

            [BackgroundDependencyLoader]
            private void load()
            {
                Masking = true;
                CornerRadius = 5;
                Shear = OsuGame.SHEAR;

                if (iconOnly)
                {
                    AddRange(new Drawable[]
                    {
                        background = new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = Color4.Black.Opacity(0.2f),
                        },
                        new Container
                        {
                            Anchor = Anchor.Centre,
                            Origin = Anchor.Centre,
                            RelativeSizeAxes = Axes.Both,
                            Shear = -OsuGame.SHEAR,
                            Children = new Drawable[]
                            {
                                icon = new HeartIcon
                                {
                                    Anchor = Anchor.Centre,
                                    Origin = Anchor.Centre,
                                    Size = new Vector2(15f),
                                    Alpha = 0,
                                },
                                loadingSpinner = new LoadingSpinner
                                {
                                    Anchor = Anchor.Centre,
                                    Origin = Anchor.Centre,
                                    Size = new Vector2(12f),
                                    State = { Value = Visibility.Visible },
                                },
                            },
                        },
                        hoverLayer = new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Alpha = 0,
                            Colour = Colour4.White.Opacity(0.1f),
                            Blending = BlendingParameters.Additive,
                        },
                    });
                }
                else
                {
                    AddRange(new Drawable[]
                    {
                        background = new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Colour = Color4.Black.Opacity(0.2f),
                        },
                        new FillFlowContainer
                        {
                            Anchor = Anchor.CentreLeft,
                            Origin = Anchor.CentreLeft,
                            AutoSizeAxes = Axes.Both,
                            Direction = FillDirection.Horizontal,
                            Margin = new MarginPadding { Left = 10, Right = 10, Vertical = 5f },
                            Spacing = new Vector2(4f, 0f),
                            Shear = -OsuGame.SHEAR,
                            Children = new Drawable[]
                            {
                                icon = new HeartIcon
                                {
                                    Anchor = Anchor.CentreLeft,
                                    Origin = Anchor.CentreLeft,
                                    Size = new Vector2(OsuFont.Style.Heading2.Size),
                                },
                                new Container
                                {
                                    Anchor = Anchor.CentreLeft,
                                    Origin = Anchor.CentreLeft,
                                    AutoSizeAxes = Axes.X,
                                    Height = 20,
                                    Children = new Drawable[]
                                    {
                                        loadingSpinner = new LoadingSpinner
                                        {
                                            Anchor = Anchor.Centre,
                                            Origin = Anchor.Centre,
                                            Size = new Vector2(12f),
                                            State = { Value = Visibility.Visible },
                                        },
                                        new GridContainer
                                        {
                                            Anchor = Anchor.CentreLeft,
                                            Origin = Anchor.CentreLeft,
                                            AutoSizeAxes = Axes.Both,
                                            RowDimensions = new[] { new Dimension(GridSizeMode.AutoSize) },
                                            ColumnDimensions = new[]
                                            {
                                                new Dimension(GridSizeMode.AutoSize, minSize: 25),
                                            },
                                            Content = new[]
                                            {
                                                new[]
                                                {
                                                    valueText = new OsuSpriteText
                                                    {
                                                        Anchor = Anchor.Centre,
                                                        Origin = Anchor.Centre,
                                                        Font = OsuFont.Style.Heading2,
                                                        Colour = colourProvider.Content2,
                                                        Margin = new MarginPadding { Bottom = 2f },
                                                        AlwaysPresent = true,
                                                    },
                                                }
                                            }
                                        },
                                    },
                                },
                            },
                        },
                        hoverLayer = new Box
                        {
                            RelativeSizeAxes = Axes.Both,
                            Alpha = 0,
                            Colour = Colour4.White.Opacity(0.1f),
                            Blending = BlendingParameters.Additive,
                        },
                    });
                }

                Action = () =>
                {
                    Online.ToriiUxTelemetry.Record("ss.title.favourite");
                    toggleFavourite();
                };
            }

            protected override void LoadComplete()
            {
                base.LoadComplete();

                colourProvider.ColoursChanged += onColoursChanged;
            }

            private void onColoursChanged() => updateFavouriteState();

            protected override void Dispose(bool isDisposing)
            {
                if (colourProvider != null)
                    colourProvider.ColoursChanged -= onColoursChanged;
                base.Dispose(isDisposing);
            }

            protected override bool OnHover(HoverEvent e)
            {
                hoverLayer.FadeIn(500, Easing.OutQuint);
                return true;
            }

            protected override void OnHoverLost(HoverLostEvent e)
            {
                base.OnHoverLost(e);
                hoverLayer.FadeOut(500, Easing.OutQuint);
            }

            public override LocalisableString TooltipText
            {
                get
                {
                    if (!Enabled.Value) return string.Empty;

                    return isFavourite.Value
                        ? BeatmapsetsStrings.ShowDetailsUnfavourite.ToSentence()
                        : BeatmapsetsStrings.ShowDetailsFavourite.ToSentence();
                }
            }

            public void SetLoading()
            {
                if (favouriteRequest?.CompletionState == APIRequestCompletionState.Waiting)
                    favouriteRequest.Cancel();
                setLoading();
            }

            private void setLoading()
            {
                loadingSpinner.State.Value = Visibility.Visible;
                if (iconOnly)
                    icon.FadeOut(120, Easing.OutQuint);
                else
                    valueText?.FadeOut(120, Easing.OutQuint);

                onlineBeatmapSet = null;
                updateFavouriteState();
            }

            public void SetBeatmapSet(APIBeatmapSet? beatmapSet)
            {
                if (favouriteRequest?.CompletionState == APIRequestCompletionState.Waiting)
                    favouriteRequest.Cancel();
                setBeatmapSet(beatmapSet);
            }

            private void setBeatmapSet(APIBeatmapSet? beatmapSet, bool withHeartAnimation = false)
            {
                loadingSpinner.State.Value = Visibility.Hidden;
                if (iconOnly)
                    icon.FadeIn(120, Easing.OutQuint);
                else
                    valueText?.FadeIn(120, Easing.OutQuint);

                onlineBeatmapSet = beatmapSet;
                updateFavouriteState(withHeartAnimation);
            }

            private void updateFavouriteState(bool withAnimation = false)
            {
                Enabled.Value = onlineBeatmapSet != null;

                if (!iconOnly && valueText != null && loadingSpinner.State.Value == Visibility.Hidden)
                    valueText.Text = onlineBeatmapSet?.FavouriteCount.ToLocalisableString(@"N0") ?? "-";

                isFavourite.Value = onlineBeatmapSet?.HasFavourited == true;

                background.FadeColour(isFavourite.Value ? colours.Pink4.Darken(1f).Opacity(0.5f) : Color4.Black.Opacity(0.2f), 500, Easing.OutQuint);
                valueText?.FadeColour(isFavourite.Value ? colours.Pink1 : colourProvider.Content2, 500, Easing.OutQuint);
                icon.SetActive(isFavourite.Value, withAnimation);
            }

            private void toggleFavourite()
            {
                Debug.Assert(onlineBeatmapSet != null);

                // having this copy locally is important to capture this particular beatmap set instance rather than the field in the request success callback,
                // because if it was captured via the field / `this`, it could change value due to an external `setLoading()` or `setBeatmapSet()` call.
                // there's also the part where we want to call `setLoading()` here to show the spinner, but that also sets `onlineBeatmapSet` to null.
                var beatmapSet = onlineBeatmapSet;

                favouriteRequest = new PostBeatmapFavouriteRequest(beatmapSet.OnlineID, isFavourite.Value ? BeatmapFavouriteAction.UnFavourite : BeatmapFavouriteAction.Favourite);
                favouriteRequest.Success += () =>
                {
                    bool hasFavourited = favouriteRequest.Action == BeatmapFavouriteAction.Favourite;
                    beatmapSet.HasFavourited = hasFavourited;
                    beatmapSet.FavouriteCount += hasFavourited ? 1 : -1;

                    // if the beatmap set reference changed under the callback, abort visual updates to avoid showing stale data
                    if (onlineBeatmapSet == null || ReferenceEquals(beatmapSet, onlineBeatmapSet))
                        setBeatmapSet(beatmapSet, withHeartAnimation: hasFavourited);

                    api.LocalUserState.UpdateFavouriteBeatmapSets();
                };
                favouriteRequest.Failure += e =>
                {
                    notifications?.Post(new SimpleNotification
                    {
                        Text = e.Message,
                        Icon = FontAwesome.Solid.Times,
                    });

                    // if the beatmap set reference changed under the callback, abort visual updates to avoid showing stale data
                    if (onlineBeatmapSet == null || ReferenceEquals(beatmapSet, onlineBeatmapSet))
                        setBeatmapSet(beatmapSet, withHeartAnimation: false);
                };
                api.Queue(favouriteRequest);
                setLoading();
            }

            private partial class HeartIcon : CompositeDrawable
            {
                private readonly SpriteIcon outline;
                private readonly SpriteIcon filled;

                [Resolved]
                private OverlayColourProvider colourProvider { get; set; } = null!;

                [Resolved]
                private OsuColour colours { get; set; } = null!;

                public HeartIcon()
                {
                    InternalChildren = new Drawable[]
                    {
                        outline = new SpriteIcon
                        {
                            Anchor = Anchor.Centre,
                            Origin = Anchor.Centre,
                            RelativeSizeAxes = Axes.Both,
                            Icon = FontAwesome.Regular.Heart,
                        },
                        filled = new SpriteIcon
                        {
                            Anchor = Anchor.Centre,
                            Origin = Anchor.Centre,
                            RelativeSizeAxes = Axes.Both,
                            Icon = FontAwesome.Solid.Heart,
                            Alpha = 0,
                        },
                    };
                }

                protected override void LoadComplete()
                {
                    base.LoadComplete();
                    colourProvider.ColoursChanged += updateColours;
                    updateColours();
                }

                private void updateColours()
                {
                    outline.Colour = colourProvider.Content2;
                    filled.Colour = colours.Pink1;
                }

                public void SetActive(bool active, bool animate)
                {
                    if (active)
                    {
                        filled.FadeIn(animate ? 200 : 0, Easing.OutQuint);

                        if (animate)
                        {
                            filled.ScaleTo(1.25f, 120, Easing.OutQuint)
                                  .Then()
                                  .ScaleTo(1f, 300, Easing.OutElastic);
                        }
                        else
                        {
                            filled.Scale = Vector2.One;
                        }
                    }
                    else
                    {
                        filled.FadeOut(animate ? 200 : 0, Easing.OutQuint);
                    }
                }

                protected override void Dispose(bool isDisposing)
                {
                    if (colourProvider != null)
                        colourProvider.ColoursChanged -= updateColours;
                    base.Dispose(isDisposing);
                }
            }
        }
    }
}
