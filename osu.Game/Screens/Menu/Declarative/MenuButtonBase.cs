// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Components;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Declarative.Skins;
using osu.Framework.Graphics.Sprites;
using osuTK;
using osuTK.Input;

namespace osu.Game.Screens.Menu.Declarative
{
    public enum MenuButtonState
    {
        Contracted,

        /// <summary>
        /// Contracting while entering a mode (slower, like <see cref="MainMenuButton.ContractStyle"/> 1).
        /// </summary>
        ContractedSlow,
        Expanded,
        Exploded,
    }

    /// <summary>
    /// Behaviour of a main menu button (port of <see cref="MainMenuButton"/>), separate from its markup.
    /// <c>MenuButton.razor</c> inherits this and only declares markup; skins overriding <c>MenuButton</c> should
    /// <c>@inherits MenuButtonBase</c> too, which keeps them parameter-compatible.
    /// </summary>
    /// <remarks>
    /// Which buttons exist, in what order, with what label/icon/colour, in which menu states and what they do is decided by
    /// the view that renders them (<c>MainMenuView.razor</c>), not by the controller.
    /// </remarks>
    public abstract class MenuButtonBase : ComponentBase, IMenuButton, IRemovableBySkin, ISkinConfigurable, IDisposable
    {
        private const float bounce_compression = 0.9f;
        private const float hover_scale = 1.2f;
        private const float bounce_rotation = 8;

        [Inject]
        protected DeclarativeMenuController Controller { get; set; } = null!;

        [Inject]
        protected MenuBeatSource BeatSource { get; set; } = null!;

        /// <summary>Stable identifier (also the default <see cref="Variant"/>).</summary>
        [Parameter, EditorRequired]
        public string Id { get; set; } = string.Empty;

        /// <summary>Style variant exposed to CSS as <c>MenuButton[variant="..."]</c>. Defaults to <see cref="Id"/>.</summary>
        [Parameter]
        public string? Variant { get; set; }

        [Parameter]
        public string Label { get; set; } = string.Empty;

        [Parameter]
        public string? Sublabel { get; set; }

        [Parameter]
        public IconUsage Icon { get; set; }

        /// <summary>Accent colour, exposed to CSS as <c>--btn-accent</c>.</summary>
        [Parameter]
        public string Accent { get; set; } = "#555555";

        /// <summary>Sample played on trigger (<c>Menu/{Sample}</c>, or the default UI select sample when empty).</summary>
        [Parameter]
        public string? Sample { get; set; }

        [Parameter]
        public Key[] Keys { get; set; } = Array.Empty<Key>();

        /// <summary>First menu state in which the button is shown.</summary>
        [Parameter]
        public ButtonSystemState VisibleFrom { get; set; } = ButtonSystemState.TopLevel;

        /// <summary>Last menu state in which the button is shown.</summary>
        [Parameter]
        public ButtonSystemState VisibleTo { get; set; } = ButtonSystemState.TopLevel;

        /// <summary>Side carrying the extra wedge padding (<c>left</c>, <c>right</c> or <c>none</c>), exposed as <c>[wedge]</c>.</summary>
        [Parameter]
        public string Wedge { get; set; } = "none";

        /// <summary>Optional role: <c>primary</c> (triggered by the logo) or <c>back</c> (triggered by the back action).</summary>
        [Parameter]
        public string? Role { get; set; }

        [Parameter]
        public Action? Action { get; set; }

        /// <summary>
        /// Shown but inert: clicks, keyboard shortcuts and the logo / back roles do nothing. Exposed to CSS as <c>:disabled</c>.
        /// A skin can disable a default button with <c>&lt;skin-set selector="MenuButton#exit" Disabled="true" /&gt;</c>.
        /// </summary>
        [Parameter]
        public bool Disabled { get; set; }

        /// <summary>
        /// The menu state the view is currently displaying. The button derives its expanded / contracted / exploded state
        /// from this and <see cref="VisibleFrom"/>/<see cref="VisibleTo"/>.
        /// </summary>
        [Parameter]
        public ButtonSystemState MenuState { get; set; } = ButtonSystemState.Initial;

        /// <summary>Current animation state, derived from the menu's displayed state and <see cref="VisibleFrom"/>/<see cref="VisibleTo"/>.</summary>
        protected MenuButtonState State { get; private set; }

        protected string StateName => State switch
        {
            MenuButtonState.Expanded => "expanded",
            MenuButtonState.ContractedSlow => "contracted-slow",
            MenuButtonState.Exploded => "exploded",
            _ => "contracted",
        };

        protected string VariantName => Variant ?? Id;

        /// <summary>True once the button has been expanded for 500ms (hover-out then uses the elastic easing in CSS).</summary>
        protected bool Settled { get; private set; }

        /// <summary>Capture callbacks for the markup (<c>capture="@CaptureIcon"</c>, <c>capture="@CaptureHoverLayer"</c>).</summary>
        protected Action<Drawable> CaptureIcon => d => iconDrawable = d;

        protected Action<Drawable> CaptureHoverLayer => d => hoverLayerDrawable = d;

        /// <summary>Handlers for the markup (<c>onclick="@HandleClick"</c>, <c>onhover="@HandleHover"</c>).</summary>
        protected Action HandleClick => onClick;

        protected Action<bool> HandleHover => onHover;

        private Drawable? iconDrawable;
        private Drawable? hoverLayerDrawable;
        private IDisposable? registration;
        private bool hovered;
        private bool rightward;
        private bool hasState;
        private int settleVersion;

        protected override void OnInitialized()
        {
            registration = Controller.RegisterButton(this);
            BeatSource.Beat += onBeat;
        }

        protected override void OnParametersSet() => updateState();

        /// <summary>
        /// Mirrors <see cref="MainMenuButton.UpdateState"/>. Returns whether the state changed.
        /// </summary>
        private bool updateState()
        {
            var displayed = MenuState;

            var next = displayed switch
            {
                ButtonSystemState.Initial => MenuButtonState.Contracted,
                ButtonSystemState.EnteringMode => MenuButtonState.ContractedSlow,
                _ when IsAvailableIn(displayed) => MenuButtonState.Expanded,
                _ when displayed < VisibleFrom => MenuButtonState.Contracted,
                _ => MenuButtonState.Exploded,
            };

            if (hasState && next == State)
                return false;

            hasState = true;
            State = next;
            Settled = false;

            if (next == MenuButtonState.Expanded)
                _ = settleAfterExpand(++settleVersion);
            else
                settleVersion++;

            return true;
        }

        private async Task settleAfterExpand(int version)
        {
            await Task.Delay(500);

            if (version != settleVersion)
                return;

            Settled = true;
            await InvokeAsync(StateHasChanged);
        }

        #region IMenuButton

        string? IMenuButton.Role => Role;

        public bool IsAvailableIn(ButtonSystemState state) => state >= VisibleFrom && state <= VisibleTo;

        public bool HandlesKey(Key key) => !Disabled && Array.IndexOf(Keys, key) >= 0;

        /// <summary>
        /// Triggers the button (click, keyboard shortcut, logo or back role): sample, flash, action.
        /// </summary>
        public void Trigger()
        {
            if (Disabled)
                return;

            Controller.StopSamplePlayback();
            Controller.PlayButtonSample(Sample);

            if (hoverLayerDrawable != null)
            {
                // The same flash MainMenuButton plays on trigger.
                hoverLayerDrawable.ClearTransforms();
                hoverLayerDrawable.Alpha = 0.9f;
                hoverLayerDrawable.FadeOut(800, Easing.OutExpo);
            }

            Action?.Invoke();
        }

        #endregion

        private void onClick()
        {
            if (State == MenuButtonState.Expanded)
                Trigger();
        }

        private void onHover(bool isHovered)
        {
            hovered = isHovered;

            if (iconDrawable == null)
                return;

            if (isHovered)
            {
                if (State != MenuButtonState.Expanded || Disabled)
                    return;

                double duration = BeatSource.TimeUntilNextBeat();

                iconDrawable.ClearTransforms();
                iconDrawable.RotateTo(rightward ? -bounce_rotation : bounce_rotation, duration, Easing.InOutSine);
                iconDrawable.ScaleTo(new Vector2(hover_scale, hover_scale * bounce_compression), duration, Easing.Out);

                Controller.PlayHoverSample();
            }
            else
            {
                iconDrawable.ClearTransforms();
                iconDrawable.RotateTo(0, 500, Easing.Out);
                iconDrawable.MoveTo(Vector2.Zero, 500, Easing.Out);
                iconDrawable.ScaleTo(Vector2.One, 200, Easing.Out);
            }
        }

        private void onBeat(MenuBeat beat)
        {
            if (!hovered || iconDrawable == null || State != MenuButtonState.Expanded)
                return;

            double duration = beat.BeatLength / 2;

            iconDrawable.RotateTo(rightward ? bounce_rotation : -bounce_rotation, duration * 2, Easing.InOutSine);

            iconDrawable.Animate(
                i => i.MoveToY(-10, duration, Easing.Out),
                i => i.ScaleTo(hover_scale, duration, Easing.Out)
            ).Then(
                i => i.MoveToY(0, duration, Easing.In),
                i => i.ScaleTo(new Vector2(hover_scale, hover_scale * bounce_compression), duration, Easing.In)
            );

            rightward = !rightward;
        }

        /// <summary>
        /// Applies <c>&lt;skin-set&gt;</c> values on top of whatever the parent passes, every time it passes parameters.
        /// </summary>
        public override Task SetParametersAsync(ParameterView parameters)
        {
            parameters.SetParameterProperties(this);
            SkinParameters.ApplyTo(this);
            return base.SetParametersAsync(ParameterView.Empty);
        }

        /// <summary>
        /// Removed by a skin patch (<c>&lt;skin-remove selector="MenuButton#exit" /&gt;</c>): the button also stops
        /// answering its keyboard shortcuts and the logo / back roles.
        /// </summary>
        public virtual void OnRemovedBySkin()
        {
            registration?.Dispose();
            registration = null;
        }

        public virtual void Dispose()
        {
            settleVersion++;
            registration?.Dispose();
            BeatSource.Beat -= onBeat;
        }
    }
}
