// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using System.Linq;
using System.Reflection;
using osu.Framework;
using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Audio.Track;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Declarative.DevTools;
using osu.Framework.Graphics.Declarative.Razor;
using osu.Framework.Graphics.Declarative.Skins;
using osu.Framework.Input.Bindings;
using osu.Framework.Input.Events;
using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Framework.Threading;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Graphics.Containers;
using osu.Game.Configuration;
using osu.Game.Graphics.Declarative;
using osu.Game.Input;
using osu.Game.Input.Bindings;
using osu.Game.Online.API;
using osu.Game.Online.Metadata;
using osu.Game.Online.Rooms;
using osu.Game.Overlays;
using osu.Game.Skinning;
using osuTK.Input;

namespace osu.Game.Screens.Menu.Declarative
{
    /// <summary>
    /// Drop-in host replacing <see cref="ButtonSystem"/> + <see cref="OsuLogo"/> inside <see cref="MainMenu"/>.
    /// Owns the declarative Razor + CSS root (<see cref="MainMenuView"/>), keyboard navigation,
    /// idle tracking, declarative skin loading, live CSS/Razor/Skin hot-reload, and automatically opens
    /// <c>osu.Framework</c>'s built-in <c>DrawVisualiser</c> (<c>Ctrl+F1</c>) with DOM/CSS inspection
    /// in Skin Dev Mode (<c>--skin-dev</c>).
    /// </summary>
    public partial class DeclarativeMainMenuHost : CompositeDrawable, IStateful<ButtonSystemState>, IKeyBindingHandler<GlobalAction>
    {
        public event Action<ButtonSystemState>? StateChanged;

        public Action? OnEditBeatmap { get => controller?.OnEditBeatmap; set => configure(c => c.OnEditBeatmap = value); }
        public Action? OnEditSkin { get => controller?.OnEditSkin; set => configure(c => c.OnEditSkin = value); }
        public Action? OnMapperatorinator { get => controller?.OnMapperatorinator; set => configure(c => c.OnMapperatorinator = value); }
        public Action? OnMapperatorinatorPresets { get => controller?.OnMapperatorinatorPresets; set => configure(c => c.OnMapperatorinatorPresets = value); }
        public Action<UIEvent?>? OnExit { get => controller?.OnExit; set => configure(c => c.OnExit = value); }
        public Action? OnBeatmapListing { get => controller?.OnBeatmapListing; set => configure(c => c.OnBeatmapListing = value); }
        public Action? OnSolo { get => controller?.OnSolo; set => configure(c => c.OnSolo = value); }
        public Action? OnSettings { get => controller?.OnSettings; set => configure(c => c.OnSettings = value); }
        public Action? OnMultiplayer { get => controller?.OnMultiplayer; set => configure(c => c.OnMultiplayer = value); }
        public Action? OnQuickPlay { get => controller?.OnQuickPlay; set => configure(c => c.OnQuickPlay = value); }
        public Action? OnRankedPlay { get => controller?.OnRankedPlay; set => configure(c => c.OnRankedPlay = value); }
        public Action? OnPlaylists { get => controller?.OnPlaylists; set => configure(c => c.OnPlaylists = value); }
        public Action<Room>? OnDailyChallenge { get => controller?.OnDailyChallenge; set => configure(c => c.OnDailyChallenge = value); }
        public Func<Func<bool>, bool>? LogoClickInterceptor { get => controller?.LogoClickInterceptor; set => configure(c => c.LogoClickInterceptor = value); }

        public bool ReturnToTopOnIdle
        {
            get => controller?.ReturnToTopOnIdle ?? true;
            set => configure(c => c.ReturnToTopOnIdle = value);
        }

        public ButtonSystemState State
        {
            get => controller?.State ?? pendingState;
            set
            {
                pendingState = value;
                if (controller != null)
                    controller.State = value;
            }
        }

        public DeclarativeRootContainer? RootContainer { get; private set; }
        public DeclarativeHotReloadSession? HotReloadSession { get; private set; }
        public System.Threading.Tasks.Task? InitialSkinLoadTask { get; private set; }

        private DeclarativeMenuController? controller;
        private ButtonSystemState pendingState = ButtonSystemState.Initial;
        private readonly System.Collections.Generic.List<Action<DeclarativeMenuController>> pendingConfig = new();
        private IBindable<Skin>? currentSkin;

        [Resolved(CanBeNull = true)]
        private SkinManager? skinManager { get; set; }

        [Resolved(CanBeNull = true)]
        private IAPIProvider? api { get; set; }

        [Resolved(CanBeNull = true)]
        private LoginOverlay? loginOverlay { get; set; }

        [Resolved(CanBeNull = true)]
        private OsuGame? game { get; set; }

        [Resolved(CanBeNull = true)]
        private MetadataClient? metadataClient { get; set; }

        [Resolved(CanBeNull = true)]
        private OsuConfigManager? config { get; set; }

        public override bool HandleNonPositionalInput => State != ButtonSystemState.Exit;
        public override bool HandlePositionalInput => State != ButtonSystemState.Exit;

        public DeclarativeMainMenuHost()
        {
            RelativeSizeAxes = Axes.Both;
        }

        private void configure(Action<DeclarativeMenuController> action)
        {
            if (controller != null)
                action(controller);
            else
                pendingConfig.Add(action);
        }

        [BackgroundDependencyLoader(true)]
        private void load(AudioManager? audio, IdleTracker? idleTracker, GameHost? host)
        {
            controller = new DeclarativeMenuController(
                api,
                loginOverlay,
                game,
                audio,
                metadataClient,
                canExit: host?.CanExit ?? true);

            foreach (var cfg in pendingConfig)
                cfg(controller);
            pendingConfig.Clear();

            controller.State = pendingState;
            controller.StateChanged += s => StateChanged?.Invoke(s);

            if (idleTracker != null)
                controller.IsIdle.BindTo(idleTracker.IsIdle);

            // Beat feed for Tier 3 animations (logo pulse/ripple/heartbeat, button icon bounce).
            var beatDriver = new MenuBeatDriver(beatSource);
            AddInternal(beatDriver);
            beatSource.TimeUntilNextBeat = () => beatDriver.TimeUntilNextBeat;

            RootContainer = new OsuDeclarativeRootContainer(typeof(MainMenuView));
            RootContainer.Services.Register(controller);
            RootContainer.Services.Register(beatSource);

            // Supply Torii/osu.Game namespaces for skin .razor compilation
            RootContainer.SkinRuntime.ExtraRazorImports.AddRange(new[]
            {
                "@using osu.Game.Graphics",
                "@using osu.Game.Graphics.Backgrounds",
                "@using osu.Game.Screens.Menu",
                "@using osu.Game.Localisation",
                "@using osuTK.Input",
            });
            RootContainer.SkinRuntime.ExtraRazorImports.AddRange(menu_type_aliases.Select(t => $"@using {t} = osu.Game.Screens.Menu.Declarative.{t}"));

            string? menuSourceDir = DeclarativeDevMode.LocateSourceDirectory(
                "TORII_UI_SOURCE_DIR",
                Path.Combine("osu.Game", "Screens", "Menu", "Declarative"),
                Path.Combine("torii", "osu.Game", "Screens", "Menu", "Declarative"));

            string? initialSkinDir = resolveActiveDeclarativeSkinDirectory();

            HotReloadSession = new DeclarativeHotReloadSession(
                RootContainer,
                nameof(MainMenuView),
                loadEmbeddedStylesheet,
                sourceDirectory: menuSourceDir,
                skinDirectory: initialSkinDir,
                hotReloadImportsRewriter: static (imports, hotNamespace) => imports.Replace(
                    "@using osu.Game.Screens.Menu.Declarative",
                    $"@using {hotNamespace}\n" + string.Join("\n", menu_type_aliases.Select(t => $"@using {t} = osu.Game.Screens.Menu.Declarative.{t}"))));

            HotReloadSession.StatusChanged += onHotReloadStatusChanged;

            // base.css (the faithful port of the original menu) + the active skin's stylesheets.
            HotReloadSession.ReloadCssFromSourceOrEmbedded();

            AddInternal(RootContainer);

            // Skin Dev Mode (--skin-dev / TORII_SKIN_DEV=1): start live file watchers!
            if (DeclarativeDevMode.IsEnabled)
                HotReloadSession.StartWatching();
        }

        /// <summary>
        /// Non-component types from this namespace that hot-reloaded and skin <c>.razor</c> files may use (aliased so that
        /// recompiled components don't collide with the built-in ones).
        /// </summary>
        private static readonly string[] menu_type_aliases =
        {
            nameof(DeclarativeMenuController), nameof(IMenuButton), nameof(IMenuInputHandler), nameof(MenuButtonBase), nameof(MainMenuViewBase),
            nameof(MenuButtonState), nameof(MenuBeat), nameof(MenuBeatSource), nameof(LogoTriangles),
        };

        private readonly MenuBeatSource beatSource = new MenuBeatSource();

        private string? resolveActiveDeclarativeSkinDirectory()
        {
            if (skinManager != null)
                return (skinManager.CurrentSkin.Value as DeclarativeSkin)?.SkinDirectory;

            if (!string.IsNullOrWhiteSpace(DeclarativeDevMode.ActiveSkinNameOrPath)
                && Directory.Exists(DeclarativeDevMode.ActiveSkinNameOrPath))
            {
                return DeclarativeDevMode.ActiveSkinNameOrPath;
            }

            return null;
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();
            Scheduler.AddDelayed(() => controller?.UpdateDailyChallengeCountdown(), 1000, repeat: true);

            if (skinManager != null)
            {
                currentSkin = skinManager.CurrentSkin.GetBoundCopy();
                currentSkin.BindValueChanged(onSkinChanged, runOnceImmediately: true);
            }
            else if (HotReloadSession != null && HotReloadSession.SkinDirectory != null)
            {
                InitialSkinLoadTask = HotReloadSession.LoadActiveSkinAsync();
            }

            // In --skin-dev mode, automatically open osu.Framework's built-in DrawVisualiser (Ctrl+F1)
            // targeted directly at the declarative Main Menu root!
            if (DeclarativeDevMode.IsEnabled)
                OpenDrawVisualiser();
        }

        private void onSkinChanged(ValueChangedEvent<Skin> change)
        {
            if (HotReloadSession == null)
                return;

            string? skinDir = (change.NewValue as DeclarativeSkin)?.SkinDirectory;
            InitialSkinLoadTask = HotReloadSession.SetSkinDirectoryAsync(skinDir);
        }

        public void OpenDrawVisualiser()
        {
            if (RootContainer == null)
                return;

            DeclarativeDevMode.IsEnabled = true;
            HotReloadSession?.StartWatching();
            game?.ShowDrawVisualiser(RootContainer, expandAll: true);
        }

        private void onHotReloadStatusChanged()
        {
            if (HotReloadSession == null)
                return;

            if (!string.IsNullOrEmpty(HotReloadSession.LastError))
                Logger.Log($"[SkinDev] {HotReloadSession.StatusMessage}: {HotReloadSession.LastError}", LoggingTarget.Runtime, LogLevel.Important);
            else if (DeclarativeDevMode.IsEnabled)
                Logger.Log($"[SkinDev] {HotReloadSession.StatusMessage}", LoggingTarget.Runtime, LogLevel.Verbose);
        }

        public void StopSamplePlayback() => controller?.StopSamplePlayback();

        /// <summary>
        /// Forwards beats to the controller, activating 60ms early like <see cref="OsuLogo"/>.
        /// </summary>
        private partial class MenuBeatDriver : BeatSyncedContainer
        {
            private readonly MenuBeatSource source;

            public MenuBeatDriver(MenuBeatSource source)
            {
                this.source = source;
                EarlyActivationMilliseconds = 60;
            }

            protected override void OnNewBeat(int beatIndex, TimingControlPoint timingPoint, EffectControlPoint effectPoint, ChannelAmplitudes amplitudes)
            {
                base.OnNewBeat(beatIndex, timingPoint, effectPoint, amplitudes);
                source.Raise(new MenuBeat(beatIndex, timingPoint.BeatLength, effectPoint.KiaiMode, amplitudes.Maximum, timingPoint.TimeSignature.Numerator));
            }
        }

        protected override bool OnKeyDown(KeyDownEvent e)
        {
            // Skin Dev shortcuts (Ctrl+F1 natively toggles DrawVisualiser via osu.Framework)
            if (!e.Repeat && e.ControlPressed && e.ShiftPressed)
            {
                if (DeclarativeDevMode.IsEnabled && e.Key == Key.F9)
                {
                    game?.ToggleDrawVisualiser(RootContainer);
                    return true;
                }

                if (DeclarativeDevMode.IsEnabled && e.Key == Key.S)
                {
                    HotReloadSession?.ToggleSkinEnabled();
                    return true;
                }

                if (DeclarativeDevMode.IsEnabled && e.Key == Key.R)
                {
                    HotReloadSession?.TriggerSkinReload();
                    return true;
                }
            }

            if (e.Repeat || e.ControlPressed || e.ShiftPressed || e.AltPressed || e.SuperPressed)
                return false;

            if (e.Key >= Key.F1 && e.Key <= Key.F35)
                return false;

            if (e.Key >= Key.Mute && e.Key <= Key.TrackNext)
                return false;

            if (e.Key == Key.Escape)
                return false;

            return controller?.RouteKey(e.Key) == true || base.OnKeyDown(e);
        }

        public bool OnPressed(KeyBindingPressEvent<GlobalAction> e)
        {
            if (e.Repeat || controller == null)
                return false;

            switch (e.Action)
            {
                case GlobalAction.Back:
                    return controller.RouteBack();

                case GlobalAction.Select:
                    return controller.RouteSelect();

                default:
                    return false;
            }
        }

        public void OnReleased(KeyBindingReleaseEvent<GlobalAction> e)
        {
        }

        private static string loadEmbeddedStylesheet(string fileName)
        {
            var asm = typeof(DeclarativeMainMenuHost).Assembly;
            string suffix = $"Screens.Menu.Declarative.Styles.{fileName}";

            foreach (string resName in asm.GetManifestResourceNames())
            {
                if (resName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                {
                    using var stream = asm.GetManifestResourceStream(resName);
                    if (stream == null) continue;
                    using var reader = new StreamReader(stream);
                    return reader.ReadToEnd();
                }
            }

            return string.Empty;
        }

        protected override void Dispose(bool isDisposing)
        {
            if (HotReloadSession != null)
                HotReloadSession.StatusChanged -= onHotReloadStatusChanged;
            HotReloadSession?.Dispose();
            controller?.Dispose();
            base.Dispose(isDisposing);
        }
    }
}
