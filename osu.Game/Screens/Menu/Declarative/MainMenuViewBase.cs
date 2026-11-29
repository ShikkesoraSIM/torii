// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Components;
using osuTK.Input;

namespace osu.Game.Screens.Menu.Declarative
{
    /// <summary>
    /// The standard main menu behaviour (a port of <see cref="ButtonSystem"/>), separate from any layout:
    /// navigation between menu states, what the logo / back / keys do, the 150ms delay before the buttons follow the logo,
    /// toolbar timing and menu sounds.
    /// </summary>
    /// <remarks>
    /// <c>MainMenuView.razor</c> inherits this and only declares markup. A skin overriding <c>MainMenuView</c> can
    /// <c>@inherits MainMenuViewBase</c> to keep the standard behaviour with its own layout, override individual members,
    /// or implement <see cref="IMenuInputHandler"/> itself for completely different behaviour.
    /// </remarks>
    public abstract class MainMenuViewBase : ComponentBase, IMenuInputHandler, IDisposable
    {
        [Inject]
        protected DeclarativeMenuController Controller { get; set; } = null!;

        /// <summary>The current menu state.</summary>
        protected ButtonSystemState State => Controller.State;

        /// <summary>
        /// The state the buttons should show: follows <see cref="State"/>, but 150ms late when leaving Initial so the logo moves first.
        /// Pass it to buttons as <c>MenuState</c>.
        /// </summary>
        protected ButtonSystemState DisplayedState { get; private set; }

        /// <summary>Whether a button area is showing (any state with buttons).</summary>
        protected bool ButtonsShown => DisplayedState is ButtonSystemState.TopLevel or ButtonSystemState.Play or ButtonSystemState.Multi or ButtonSystemState.Edit;

        /// <summary>Whether the logo has left the centre (anything but Initial / Exit).</summary>
        protected bool LogoTracked => State is not (ButtonSystemState.Initial or ButtonSystemState.Exit);

        protected bool LogoHovered { get; private set; }

        private int displayVersion;
        private int toolbarVersion;
        private IDisposable? inputRegistration;

        protected override void OnInitialized()
        {
            // Mounting (or re-mounting after a hot reload / skin switch) shows the current state immediately.
            DisplayedState = Controller.State;

            inputRegistration = Controller.SetInputHandler(this);
            Controller.StateTransitioned += OnStateTransitioned;
            Controller.ViewDataChanged += onViewDataChanged;
        }

        #region Navigation

        protected void Navigate(ButtonSystemState target) => Controller.State = target;

        /// <summary>One level up: Multi → Play, other submenus → TopLevel.</summary>
        protected void NavigateBack() => Navigate(State == ButtonSystemState.Multi ? ButtonSystemState.Play : ButtonSystemState.TopLevel);

        /// <summary>Triggers the first button with the given role that is shown in the current state.</summary>
        protected bool TriggerRole(string role)
        {
            foreach (var button in Controller.Buttons)
            {
                if (button.Role == role && button.IsAvailableIn(State))
                {
                    button.Trigger();
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// The logo expands the menu from Initial; otherwise it triggers the shown group's <c>primary</c> button.
        /// Bind it to the logo: <c>&lt;CookieLogo Clicked="@OnLogoClicked" /&gt;</c>.
        /// </summary>
        protected virtual void OnLogoClicked()
        {
            bool playLogoSound = Controller.InterceptLogoClick(() =>
            {
                switch (State)
                {
                    case ButtonSystemState.Initial:
                        Navigate(ButtonSystemState.TopLevel);
                        return true;

                    case ButtonSystemState.TopLevel:
                    case ButtonSystemState.Play:
                    case ButtonSystemState.Multi:
                    case ButtonSystemState.Edit:
                        TriggerRole("primary");
                        return false;

                    default:
                        return false;
                }
            });

            if (playLogoSound)
            {
                Controller.StopSamplePlayback();
                Controller.PlayMenuSample("osu-logo-select");
            }
        }

        /// <summary>Bind to the logo: <c>&lt;CookieLogo HoverChanged="@OnLogoHoverChanged" /&gt;</c>.</summary>
        protected virtual void OnLogoHoverChanged(bool hovered)
        {
            LogoHovered = hovered;
            StateHasChanged();
        }

        public virtual bool OnSelect()
        {
            OnLogoClicked();
            return true;
        }

        public virtual bool OnBack()
        {
            switch (State)
            {
                case ButtonSystemState.TopLevel:
                    Navigate(ButtonSystemState.Initial);
                    Controller.StopSamplePlayback();
                    Controller.PlayMenuSample("back-to-logo");
                    return true;

                case ButtonSystemState.Play:
                case ButtonSystemState.Multi:
                case ButtonSystemState.Edit:
                    Controller.StopSamplePlayback();
                    if (!TriggerRole("back"))
                        NavigateBack();
                    return true;

                default:
                    return false;
            }
        }

        public virtual bool OnKey(Key key)
        {
            if (State == ButtonSystemState.Initial)
            {
                Controller.StopSamplePlayback();
                OnLogoClicked();
                return true;
            }

            foreach (var button in Controller.Buttons)
            {
                if (button.IsAvailableIn(State) && button.HandlesKey(key))
                {
                    button.Trigger();
                    return true;
                }
            }

            return false;
        }

        #endregion

        #region Choreography (ButtonSystem.updateLogoState / State setter)

        protected virtual void OnStateTransitioned(ButtonSystemState previous, ButtonSystemState next)
        {
            if (previous == ButtonSystemState.TopLevel && next == ButtonSystemState.Initial)
                Controller.PlayMenuSample("osu-logo-swoosh");

            // The buttons follow 150ms late when leaving Initial.
            int version = ++displayVersion;
            if (previous == ButtonSystemState.Initial)
                _ = applyLater(150, version, () => DisplayedState = Controller.State, () => displayVersion);
            else
                DisplayedState = next;

            // Toolbar: hidden once the logo returns to the centre, shown when it leaves it.
            int toolbar = ++toolbarVersion;

            switch (next)
            {
                case ButtonSystemState.Initial:
                case ButtonSystemState.Exit:
                    _ = applyLater(previous == ButtonSystemState.Initial ? 0 : 150, toolbar, Controller.HideToolbar, () => toolbarVersion);
                    break;

                case ButtonSystemState.TopLevel:
                case ButtonSystemState.Play:
                    if (previous == ButtonSystemState.Initial)
                        _ = applyLater(200, toolbar, Controller.ShowToolbar, () => toolbarVersion);
                    break;
            }
        }

        private async Task applyLater(int delayMs, int version, Action action, Func<int> currentVersion)
        {
            if (delayMs > 0)
                await Task.Delay(delayMs);

            if (version != currentVersion())
                return;

            action();
            await InvokeAsync(StateHasChanged);
        }

        #endregion

        private void onViewDataChanged()
        {
            _ = InvokeAsync(StateHasChanged);
        }

        public virtual void Dispose()
        {
            displayVersion++;
            toolbarVersion++;
            inputRegistration?.Dispose();
            Controller.StateTransitioned -= OnStateTransitioned;
            Controller.ViewDataChanged -= onViewDataChanged;
        }
    }
}
