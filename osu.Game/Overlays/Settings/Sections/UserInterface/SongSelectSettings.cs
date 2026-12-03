// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.UserInterface;
using osu.Framework.Localisation;
using osu.Game.Configuration;
using osu.Game.Graphics;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Localisation;
using osu.Game.Overlays.Mods.Input;
using osu.Game.Overlays.Settings.Entries;

namespace osu.Game.Overlays.Settings.Sections.UserInterface
{
    public partial class SongSelectSettings : SettingsSubsection
    {
        protected override LocalisableString Header => UserInterfaceStrings.SongSelectHeader;

        [BackgroundDependencyLoader]
        private void load(OsuConfigManager config)
        {
            Children = new Drawable[]
            {
                CreateItem(new CheckboxEntry
                {
                    Caption = UserInterfaceStrings.ShowConvertedBeatmaps,
                    Current = config.GetBindable<bool>(OsuSetting.ShowConvertedBeatmaps),
                    Keywords = new[] { "converts", "converted" }
                }),
                CreateItem(new EnumDropdownEntry<RandomSelectAlgorithm>
                {
                    Caption = UserInterfaceStrings.RandomSelectionAlgorithm,
                    Current = config.GetBindable<RandomSelectAlgorithm>(OsuSetting.RandomSelectAlgorithm),
                }),
                CreateItem(new EnumDropdownEntry<ModSelectHotkeyStyle>
                {
                    Caption = UserInterfaceStrings.ModSelectHotkeyStyle,
                    Current = config.GetBindable<ModSelectHotkeyStyle>(OsuSetting.ModSelectHotkeyStyle),
                    ClassicDefault = ModSelectHotkeyStyle.Classic,
                }),
                CreateItem(new CheckboxEntry
                {
                    Caption = UserInterfaceStrings.ModSelectTextSearchStartsActive,
                    Current = config.GetBindable<bool>(OsuSetting.ModSelectTextSearchStartsActive),
                    ClassicDefault = false,
                }),
                CreateItem(new CheckboxEntry
                {
                    Caption = GameplaySettingsStrings.BackgroundBlur,
                    Current = config.GetBindable<bool>(OsuSetting.SongSelectBackgroundBlur),
                }),
            };

            if (OsuColour.UsesToriiSongSelect)
            {
                AddRange(new Drawable[]
                {
                    new SettingsItemV2(new FormCheckBox
                    {
                        Caption = UserInterfaceStrings.SlantedSongSelectUI,
                        HintText = UserInterfaceStrings.SlantedSongSelectUIDescription,
                        Current = config.GetBindable<bool>(OsuSetting.SlantedSongSelectUI),
                    })
                    {
                        Keywords = new[] { "slant", "slanted", "shear", "vertical", "rectangular", "diagonal" },
                    },
                    new SettingsItemV2(new FormCheckBox
                    {
                        Caption = UserInterfaceStrings.SongSelectShowPerformanceProjection,
                        HintText = UserInterfaceStrings.SongSelectShowPerformanceProjectionDescription,
                        Current = config.GetBindable<bool>(OsuSetting.SongSelectShowPerformanceProjection),
                    })
                    {
                        Keywords = new[] { "pp", "performance", "projection", "stats", "accuracy" },
                    },
                });
            }
            else
            {
                Add(new SettingsItemV2(new FormCheckBox
                {
                    Caption = UserInterfaceStrings.UnslantedSongSelectUI,
                    HintText = UserInterfaceStrings.UnslantedSongSelectUIDescription,
                    Current = config.GetBindable<bool>(OsuSetting.UnslantedSongSelectUI),
                })
                {
                    Keywords = new[] { "slant", "slanted", "unslant", "shear", "vertical", "rectangular" },
                });
            }
        }
    }
}
