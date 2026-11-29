// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Utils;
using osu.Game.Graphics.Backgrounds;
using osu.Game.Overlays;
using osuTK.Graphics;

namespace osu.Game.Screens.Menu.Declarative
{
    /// <summary>
    /// The logo's particle layer (Tier 3 procedural drawable for <c>&lt;CookieLogo&gt;</c>), with the same velocity behaviour as
    /// <see cref="OsuLogo"/>: eased towards a resting speed every frame, boosted on beats.
    /// </summary>
    public partial class LogoTriangles : TrianglesV2
    {
        private const float paused_velocity = 0.5f;

        /// <summary>
        /// Whether the current beat is in kiai time (set on each beat).
        /// </summary>
        public bool Kiai { get; set; }

        [Resolved(CanBeNull = true)]
        private MusicController? musicController { get; set; }

        public LogoTriangles()
        {
            Anchor = Anchor.Centre;
            Origin = Anchor.Centre;
            RelativeSizeAxes = Axes.Both;
            Thickness = 0.009f;
            ScaleAdjust = 3;
            SpawnRatio = 1.4f;
            Colour = Color4.White.Opacity(0.28f);
        }

        public void OnBeat(float amplitudeAdjust, bool kiai)
        {
            Kiai = kiai;
            Velocity += amplitudeAdjust * (kiai ? 6 : 3);
        }

        protected override void Update()
        {
            base.Update();

            if (musicController?.CurrentTrack.IsRunning == true)
                Velocity = (float)Interpolation.Damp(Velocity, paused_velocity * (Kiai ? 4 : 2), 0.995f, Time.Elapsed);
            else
                Velocity = (float)Interpolation.Damp(Velocity, paused_velocity, 0.9f, Time.Elapsed);
        }
    }
}
