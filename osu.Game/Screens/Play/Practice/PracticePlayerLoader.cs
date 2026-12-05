// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Game.Screens.Footer;

namespace osu.Game.Screens.Play.Practice
{
    /// <summary>
    /// Dedicated loader for Torii Practice Mode.
    /// Holds the shared <see cref="PracticeSectionConfig"/> across instant restarts and loops
    /// so fine-tuning made in the pause menu takes effect immediately without returning to song select.
    /// </summary>
    public partial class PracticePlayerLoader : PlayerLoader
    {
        public PracticeSectionConfig Config { get; }

        public PracticePlayerLoader(PracticeSectionConfig config)
            : base(() => new PracticePlayer(config))
        {
            Config = config ?? throw new ArgumentNullException(nameof(config));
            FooterContent.Value = ScreenFooterContent.Argon();
        }
    }
}
