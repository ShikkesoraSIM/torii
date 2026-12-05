// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Localisation;
using osu.Game.Configuration;
using osu.Game.Overlays.Settings.Entries;

namespace osu.Game.Overlays.Settings.Sections.Torii
{
    /// <summary>
    /// Torii Practice Mode defaults: Auto-warmup duration (default 1.5s), warmup note opacity,
    /// countdown visibility, lead-in buffer, and default toggles.
    /// </summary>
    public partial class ToriiPracticeSettings : SettingsSubsection
    {
        protected override LocalisableString Header => "Practice";

        [BackgroundDependencyLoader]
        private void load(OsuConfigManager config)
        {
            Children = new Drawable[]
            {
                CreateItem(new NoteEntry
                {
                    AttachedToPrevious = true,
                    Note =
                    {
                        Value = new SettingsNote.Data(
                            "Drag any range on the Song Select stats graph to start a Practice session. Practice runs never submit online and save local replays with Rank P.",
                            SettingsNote.Type.Informational),
                    },
                }),
                CreateItem(new SliderEntry<double>
                {
                    Caption = "Auto warmup duration",
                    HintText = "How long leading notes auto-play before manual control starts when Auto is enabled (default 1.5s).",
                    Current = config.GetBindable<double>(OsuSetting.ToriiPracticeAutoWarmupSeconds),
                    KeyboardStep = 0.5f,
                    LabelFormat = v => $"{v:0.#}s",
                    TooltipFormat = v => $"{v:0.#}s",
                    Keywords = new[] { @"practice", @"auto", @"warmup", @"lead", @"duration", @"seconds", @"torii" },
                }),
                CreateItem(new CheckboxEntry
                {
                    Caption = "Enable Auto warmup by default",
                    HintText = "Automatically turn on the Auto warmup toggle whenever you start a new Practice selection.",
                    Current = config.GetBindable<bool>(OsuSetting.ToriiPracticeDefaultAutoWarmup),
                    Keywords = new[] { @"practice", @"auto", @"warmup", @"default", @"torii" },
                }),
                CreateItem(new SliderEntry<double>
                {
                    Caption = "Auto warmup note opacity",
                    HintText = "Opacity of dimmed auto-played warmup notes while manual notes stay at full brightness.",
                    Current = config.GetBindable<double>(OsuSetting.ToriiPracticeWarmupNoteOpacity),
                    KeyboardStep = 0.05f,
                    DisplayAsPercentage = true,
                    Keywords = new[] { @"practice", @"auto", @"warmup", @"opacity", @"dim", @"alpha", @"notes", @"torii" },
                }),
                CreateItem(new CheckboxEntry
                {
                    Caption = "Show 3-2-1 countdown overlay",
                    HintText = "Display the 3-2-1-GO countdown and handoff bar leading into manual control.",
                    Current = config.GetBindable<bool>(OsuSetting.ToriiPracticeShowCountdown),
                    Keywords = new[] { @"practice", @"countdown", @"overlay", @"hud", @"torii" },
                }),
                CreateItem(new SliderEntry<double>
                {
                    Caption = "Section lead-in buffer",
                    HintText = "Breathing room before the first note when starting or looping a Practice section.",
                    Current = config.GetBindable<double>(OsuSetting.ToriiPracticeLeadInSeconds),
                    KeyboardStep = 0.25f,
                    LabelFormat = v => $"{v:0.##}s",
                    TooltipFormat = v => $"{v:0.##}s",
                    Keywords = new[] { @"practice", @"lead", @"buffer", @"start", @"loop", @"torii" },
                }),
                CreateItem(new CheckboxEntry
                {
                    Caption = "Enable No Fail by default",
                    HintText = "Keep No Fail active for new Practice sessions so HP drain does not interrupt repetition.",
                    Current = config.GetBindable<bool>(OsuSetting.ToriiPracticeDefaultNoFail),
                    Keywords = new[] { @"practice", @"nofail", @"fail", @"hp", @"default", @"torii" },
                }),
            };
        }
    }
}
