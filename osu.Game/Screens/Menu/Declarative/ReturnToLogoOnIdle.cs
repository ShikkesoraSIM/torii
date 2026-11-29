// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using Microsoft.AspNetCore.Components;
using osu.Framework.Bindables;
using osu.Framework.Graphics.Declarative.Skins;

namespace osu.Game.Screens.Menu.Declarative
{
    /// <summary>
    /// Behaviour-only component (renders nothing): collapses the menu back to the logo when the user goes idle,
    /// like the original <see cref="ButtonSystem"/>. Placed in <c>MainMenuView.razor</c> as <c>&lt;ReturnToLogoOnIdle /&gt;</c>.
    /// A skin can disable it with <c>&lt;skin-remove selector="ReturnToLogoOnIdle" /&gt;</c>.
    /// </summary>
    public class ReturnToLogoOnIdle : ComponentBase, IRemovableBySkin, IDisposable
    {
        [Inject]
        private DeclarativeMenuController controller { get; set; } = null!;

        private bool enabled = true;

        protected override void OnInitialized()
        {
            controller.IsIdle.BindValueChanged(onIdleChanged);
        }

        private void onIdleChanged(ValueChangedEvent<bool> idle)
        {
            if (!enabled || !idle.NewValue || !controller.ReturnToTopOnIdle)
                return;

            if (controller.State is not (ButtonSystemState.Exit or ButtonSystemState.EnteringMode))
                controller.State = ButtonSystemState.Initial;
        }

        public void OnRemovedBySkin() => enabled = false;

        public void Dispose()
        {
            controller.IsIdle.ValueChanged -= onIdleChanged;
        }
    }
}
