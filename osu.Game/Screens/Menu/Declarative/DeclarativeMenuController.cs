// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Framework.Audio;
using osu.Framework.Audio.Sample;
using osu.Framework.Bindables;
using osu.Framework.Input.Events;
using osu.Game.Online.API;
using osu.Game.Online.Metadata;
using osu.Game.Online.Rooms;
using osu.Game.Overlays;
using osuTK.Input;

namespace osu.Game.Screens.Menu.Declarative
{
    /// <summary>
    /// A menu button as seen by input routing: something that can be triggered and may respond to keys.
    /// </summary>
    public interface IMenuButton
    {
        /// <summary>
        /// Optional role the view can trigger by name (e.g. <c>"primary"</c> for the logo, <c>"back"</c> for the back action).
        /// </summary>
        string? Role { get; }

        bool IsAvailableIn(ButtonSystemState state);

        bool HandlesKey(Key key);

        void Trigger();
    }

    /// <summary>
    /// Implemented by the mounted menu view (e.g. <c>MainMenuView.razor</c>), which owns the menu's behaviour.
    /// The host forwards input to it through the controller.
    /// </summary>
    public interface IMenuInputHandler
    {
        bool OnKey(Key key);

        /// <summary>The back action (Escape / back binding).</summary>
        bool OnBack();

        /// <summary>The select action (Enter / select binding), which activates the logo.</summary>
        bool OnSelect();
    }

    /// <summary>
    /// Thin service layer between the game and the declarative main menu.
    /// <list type="bullet">
    /// <item>Idle detection (<see cref="IsIdle"/>) and the menu's current <see cref="State"/> as a shared value — the game's
    /// <see cref="MainMenu"/> reads and sets it, and it survives component remounts (hot reload, skin switches).</item>
    /// <item>Game commands (open settings, start solo, ...), daily challenge data and audio.</item>
    /// <item>Input forwarding to the mounted view and a registry of buttons.</item>
    /// </list>
    /// It contains no navigation rules and no layout: what the logo does, how back navigation works, which buttons exist and
    /// in which states they show, and how the menu reacts to idling are all decided by the view (and therefore the skin).
    /// </summary>
    public sealed class DeclarativeMenuController : IDisposable
    {
        /// <summary>Raised when <see cref="State"/> changes.</summary>
        public event Action<ButtonSystemState>? StateChanged;

        /// <summary>Raised with (previous, new) whenever <see cref="State"/> changes.</summary>
        public event Action<ButtonSystemState, ButtonSystemState>? StateTransitioned;

        /// <summary>Raised whenever displayable data changes (state, daily challenge countdown).</summary>
        public event Action? ViewDataChanged;

        private ButtonSystemState state = ButtonSystemState.Initial;

        /// <summary>
        /// The menu's current state. Set by the view as it navigates, and by the game screen (entering a mode, exiting, resuming).
        /// </summary>
        public ButtonSystemState State
        {
            get => state;
            set
            {
                if (state == value)
                    return;

                ButtonSystemState previous = state;
                state = value;

                StateChanged?.Invoke(state);
                StateTransitioned?.Invoke(previous, state);
                ViewDataChanged?.Invoke();
            }
        }

        /// <summary>Whether the user is idle (bound to the game's idle tracker by the host).</summary>
        public readonly IBindable<bool> IsIdle = new BindableBool();

        /// <summary>Whether the screen allows the menu to collapse when idle (the view decides what to do with it).</summary>
        public bool ReturnToTopOnIdle { get; set; } = true;

        public bool CanExit { get; set; } = true;

        public Room? DailyChallengeRoom { get; private set; }
        public string? DailyChallengeCountdown { get; private set; }

        #region Game hooks (set by MainMenu through the host)

        public Action? OnEditBeatmap;
        public Action? OnEditSkin;
        public Action? OnMapperatorinator;
        public Action? OnMapperatorinatorPresets;
        public Action<UIEvent?>? OnExit;
        public Action? OnBeatmapListing;
        public Action? OnSolo;
        public Action? OnSettings;
        public Action? OnMultiplayer;
        public Action? OnQuickPlay;
        public Action? OnRankedPlay;
        public Action? OnPlaylists;
        public Action<Room>? OnDailyChallenge;

        /// <summary>
        /// Optional hook invoked by <see cref="MainMenu"/> on logo click (for mobile disclaimer / login prompt).
        /// </summary>
        public Func<Func<bool>, bool>? LogoClickInterceptor;

        #endregion

        private readonly IAPIProvider? api;
        private readonly LoginOverlay? loginOverlay;
        private readonly OsuGame? game;
        private readonly AudioManager? audio;
        private readonly Dictionary<string, Sample?> sampleCache = new(StringComparer.Ordinal);
        private readonly List<SampleChannel> activeChannels = new();
        private readonly List<IMenuButton> buttons = new();
        private readonly IBindable<DailyChallengeInfo?>? dailyChallengeInfo;
        private IMenuInputHandler? inputHandler;

        public DeclarativeMenuController(
            IAPIProvider? api,
            LoginOverlay? loginOverlay,
            OsuGame? game,
            AudioManager? audio,
            MetadataClient? metadataClient,
            bool canExit)
        {
            this.api = api;
            this.loginOverlay = loginOverlay;
            this.game = game;
            this.audio = audio;
            CanExit = canExit;

            if (metadataClient != null)
            {
                dailyChallengeInfo = metadataClient.DailyChallengeInfo.GetBoundCopy();
                dailyChallengeInfo.BindValueChanged(onDailyChallengeInfoChanged, true);
            }
        }

        #region Input forwarding

        /// <summary>
        /// Sets the view that receives forwarded input. Dispose the result to unset it.
        /// </summary>
        public IDisposable SetInputHandler(IMenuInputHandler handler)
        {
            inputHandler = handler;
            return new Registration(() =>
            {
                if (inputHandler == handler)
                    inputHandler = null;
            });
        }

        public bool RouteKey(Key key) => inputHandler?.OnKey(key) ?? false;
        public bool RouteBack() => inputHandler?.OnBack() ?? false;
        public bool RouteSelect() => inputHandler?.OnSelect() ?? false;

        /// <summary>
        /// Registers a button so the view can route keys and roles to it. Dispose the result to unregister.
        /// Buttons are kept in registration (i.e. render) order.
        /// </summary>
        public IDisposable RegisterButton(IMenuButton button)
        {
            buttons.Add(button);
            return new Registration(() => buttons.Remove(button));
        }

        public IReadOnlyList<IMenuButton> Buttons => buttons;

        private sealed class Registration : IDisposable
        {
            private Action? onDispose;

            public Registration(Action onDispose)
            {
                this.onDispose = onDispose;
            }

            public void Dispose()
            {
                onDispose?.Invoke();
                onDispose = null;
            }
        }

        #endregion

        #region Game commands

        public void OpenSettings() => OnSettings?.Invoke();
        public void ShowBeatmapListing() => OnBeatmapListing?.Invoke();
        public void StartSolo() => OnSolo?.Invoke();
        public void OpenMultiplayer() => invokeOnlineOnly(() => OnMultiplayer?.Invoke());
        public void OpenRankedPlay() => invokeOnlineOnly(() => OnRankedPlay?.Invoke());
        public void OpenQuickPlay() => invokeOnlineOnly(() => OnQuickPlay?.Invoke());
        public void OpenPlaylists() => invokeOnlineOnly(() => OnPlaylists?.Invoke());

        public void OpenDailyChallenge() => invokeOnlineOnly(() =>
        {
            if (DailyChallengeRoom != null)
                OnDailyChallenge?.Invoke(DailyChallengeRoom);
        });

        public void EditBeatmap() => OnEditBeatmap?.Invoke();
        public void EditSkin() => OnEditSkin?.Invoke();
        public void OpenMapperatorinator() => OnMapperatorinator?.Invoke();
        public void OpenMapperatorinatorPresets() => OnMapperatorinatorPresets?.Invoke();
        public void Exit() => OnExit?.Invoke(null);

        public void ShowToolbar() => game?.Toolbar.Show();
        public void HideToolbar() => game?.Toolbar.Hide();

        /// <summary>
        /// Runs a logo activation through the game's interceptor (which may show a login prompt or disclaimer first).
        /// </summary>
        public bool InterceptLogoClick(Func<bool> action) => LogoClickInterceptor != null ? LogoClickInterceptor(action) : action();

        private void invokeOnlineOnly(Action action)
        {
            if (api != null && api.State.Value != APIState.Online)
            {
                loginOverlay?.Show();
                return;
            }

            action();
        }

        #endregion

        #region Daily challenge

        private void onDailyChallengeInfoChanged(ValueChangedEvent<DailyChallengeInfo?> e)
        {
            if (e.NewValue == null || api == null)
            {
                DailyChallengeRoom = null;
                DailyChallengeCountdown = null;
                ViewDataChanged?.Invoke();
                return;
            }

            var req = new GetRoomRequest(e.NewValue.Value.RoomID);
            req.Success += room =>
            {
                DailyChallengeRoom = room;
                UpdateDailyChallengeCountdown();
            };
            api.Queue(req);
        }

        public void UpdateDailyChallengeCountdown()
        {
            if (DailyChallengeRoom == null)
            {
                if (DailyChallengeCountdown != null)
                {
                    DailyChallengeCountdown = null;
                    ViewDataChanged?.Invoke();
                }

                return;
            }

            var remaining = (DailyChallengeRoom.EndDate - DateTimeOffset.Now) ?? TimeSpan.Zero;
            string? countdown = remaining > TimeSpan.Zero ? remaining.ToString(@"hh\:mm\:ss") : null;

            // Called every second: only re-render the menu when the visible value actually changes.
            if (countdown == DailyChallengeCountdown)
                return;

            DailyChallengeCountdown = countdown;
            ViewDataChanged?.Invoke();
        }

        #endregion

        #region Audio

        public void PlayHoverSample() => PlayMenuSample(@"button-hover");

        /// <summary>
        /// Plays a button's trigger sample (<c>Menu/{name}</c>, or the default UI select sample when empty).
        /// </summary>
        public void PlayButtonSample(string? sampleName)
        {
            if (string.IsNullOrEmpty(sampleName))
                playSample(getSample(@"UI/button-select"));
            else
                PlayMenuSample(sampleName);
        }

        /// <summary>
        /// Plays <c>Menu/{name}</c> (e.g. <c>osu-logo-select</c>, <c>back-to-logo</c>, <c>osu-logo-swoosh</c>).
        /// </summary>
        public void PlayMenuSample(string name) => playSample(getSample($@"Menu/{name}"));

        /// <summary>
        /// Plays the logo heartbeat (with slight pitch variance) or downbeat sample.
        /// </summary>
        public void PlayLogoBeatSample(bool downbeat)
        {
            var sample = getSample(downbeat ? @"Menu/osu-logo-downbeat" : @"Menu/osu-logo-heartbeat");
            if (sample == null) return;

            var channel = sample.GetChannel();

            if (!downbeat)
            {
                const double variance = 0.1;
                channel.Frequency.Value = 1 - variance / 2 + osu.Framework.Utils.RNG.NextDouble(variance);
            }

            channel.Play();
        }

        private Sample? getSample(string path)
        {
            if (audio == null) return null;

            if (!sampleCache.TryGetValue(path, out var sample))
                sampleCache[path] = sample = audio.Samples.Get(path);

            return sample;
        }

        private void playSample(Sample? sample)
        {
            if (sample == null) return;

            var channel = sample.GetChannel();
            channel.Play();
            activeChannels.Add(channel);
        }

        public void StopSamplePlayback()
        {
            foreach (var ch in activeChannels)
                ch.Stop();
            activeChannels.Clear();
        }

        #endregion

        public void Dispose()
        {
            StopSamplePlayback();
            dailyChallengeInfo?.UnbindAll();
        }
    }
}
