// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using osu.Framework.Allocation;
using osu.Framework.Audio.Track;
using osu.Framework.Graphics.Declarative.Razor;
using osu.Framework.Utils;
using osu.Game.Beatmaps.ControlPoints;
using osu.Game.Graphics.Containers;
using osu.Game.Overlays;

namespace osu.Game.Graphics.Declarative
{
    /// <summary>
    /// <c>osu.Game</c>-specific <see cref="DeclarativeRootContainer"/> subclass wiring
    /// <see cref="OsuDeclarativePrimitiveFactory"/>, <see cref="OsuFont"/>, and beat-synced
    /// Tier 2 CSS variables (<c>--beat-kick</c>, <c>--kiai</c>) driven by <see cref="MusicController"/>.
    /// </summary>
    public partial class OsuDeclarativeRootContainer : DeclarativeRootContainer
    {
        [Resolved(CanBeNull = true)]
        private MusicController? musicController { get; set; }

        private float beatKick;
        private float trackAmplitude;
        private bool isKiai;

        public OsuDeclarativeRootContainer(Type rootComponentType, Dictionary<string, object?>? parameters = null)
            : base(rootComponentType, parameters, OsuDeclarativePrimitiveFactory.Instance, OsuDeclarativePrimitiveFactory.ResolveOsuFont)
        {
            // Registered up front so `var(--track-amplitude)` is treated as live from the first cascade.
            SetLiveEngineVariable("--track-amplitude", 0);

            AddInternal(new BeatPulseDriver((amp, kiai) =>
            {
                isKiai = kiai;
                beatKick = Math.Clamp(amp * (kiai ? 1.25f : 0.9f), 0f, 1.3f);
            }));
        }

        protected override void UpdateLiveEngineVariables(double elapsedMs)
        {
            beatKick = (float)Interpolation.Damp(beatKick, 0f, 0.008, elapsedMs);

            float trackBoost = 0f;
            if (musicController?.CurrentTrack.IsRunning == true)
            {
                float maxAmp = musicController.CurrentTrack.CurrentAmplitudes.Maximum;
                trackBoost = MathF.Max(0f, maxAmp - 0.35f) * 0.45f;

                // Damped like OsuLogo's amplitude container (Damp(..., 0.9, elapsed)).
                trackAmplitude = (float)Interpolation.Damp(trackAmplitude, maxAmp, 0.9, elapsedMs);
            }

            SetLiveEngineVariable("--track-amplitude", trackAmplitude);

            SetLiveEngineVariable("--beat-kick", MathF.Min(1.5f, beatKick + trackBoost));
            SetLiveEngineVariable("--kiai", isKiai ? 1f : 0f);
        }

        private sealed partial class BeatPulseDriver : BeatSyncedContainer
        {
            private readonly Action<float, bool> onBeat;

            public BeatPulseDriver(Action<float, bool> onBeat)
            {
                this.onBeat = onBeat;
            }

            protected override void OnNewBeat(int beatIndex, TimingControlPoint timingPoint, EffectControlPoint effectPoint, ChannelAmplitudes amplitudes)
            {
                base.OnNewBeat(beatIndex, timingPoint, effectPoint, amplitudes);
                float amp = Math.Clamp(0.45f + amplitudes.Maximum, 0.35f, 1f);
                onBeat(amp, effectPoint.KiaiMode);
            }
        }
    }
}
