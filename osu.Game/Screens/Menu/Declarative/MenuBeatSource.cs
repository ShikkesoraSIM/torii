// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;

namespace osu.Game.Screens.Menu.Declarative
{
    public readonly record struct MenuBeat(int BeatIndex, double BeatLength, bool Kiai, float Amplitude, int TimeSignatureNumerator);

    /// <summary>
    /// Beat feed for menu components' Tier 3 animations (logo pulse, button icon bounce). Injected into components as a
    /// service; fed by the host's beat-synced driver (60ms early, like <see cref="OsuLogo"/>).
    /// </summary>
    public sealed class MenuBeatSource
    {
        public event Action<MenuBeat>? Beat;

        /// <summary>
        /// Time until the next beat, in milliseconds.
        /// </summary>
        public Func<double> TimeUntilNextBeat { get; set; } = () => 0;

        public void Raise(MenuBeat beat) => Beat?.Invoke(beat);
    }
}
