// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using NUnit.Framework;
using osu.Framework;
using osu.Game.Configuration;
using osu.Game.Overlays.Settings.Sections.Torii;
using osu.Game.Screens.Play.HUD.HitErrorMeters;
using osu.Game.Screens.Play.Practice;
using osu.Game.Skinning;
using osu.Game.Torii.OpenFolders;

namespace osu.Game.Tests.Torii
{
    [TestFixture]
    public class ToriiFeatureGuardTest
    {
        [Test]
        public void TestLegacyBarHitErrorMeterPreservesExactTypeNameForSavedSkins()
        {
            // Existing user skin.json files serialize the exact full type name of LegacyBarHitErrorMeter.
            // If this class is ever removed or renamed, legacy skins render an empty UR bar slot.
            Assert.That(typeof(LegacyBarHitErrorMeter).FullName, Is.EqualTo("osu.Game.Screens.Play.HUD.HitErrorMeters.LegacyBarHitErrorMeter"));
            Assert.That(typeof(ISerialisableDrawable).IsAssignableFrom(typeof(LegacyBarHitErrorMeter)), Is.True);
        }

        [Test]
        public void TestOpenFoldersSettingsAndTypesArePresent()
        {
            Assert.That(typeof(OpenFoldersStore), Is.Not.Null);
            Assert.That(typeof(ToriiOpenFoldersSettings), Is.Not.Null);
            Assert.That(OpenFoldersStore.IsSupportedOnCurrentPlatform, Is.EqualTo(RuntimeInfo.IsDesktop));

            using var storage = new osu.Framework.Testing.TemporaryNativeStorage("torii-feature-guard-config");
            using var config = new OsuConfigManager(storage);

            Assert.That(config.Get<bool>(OsuSetting.ToriiOpenFoldersSkins), Is.EqualTo(RuntimeInfo.IsDesktop));
            Assert.That(config.Get<bool>(OsuSetting.ToriiOpenFoldersSongs), Is.EqualTo(RuntimeInfo.IsDesktop));
        }

        [Test]
        public void TestPracticeModeTypesArePresent()
        {
            Assert.That(typeof(PracticePlayer), Is.Not.Null);
            Assert.That(typeof(PracticeSectionConfig), Is.Not.Null);
            Assert.That(typeof(ToriiPracticeSettings), Is.Not.Null);

            using var storage = new osu.Framework.Testing.TemporaryNativeStorage("torii-feature-guard-practice");
            using var config = new OsuConfigManager(storage);
            Assert.That(config.Get<double>(OsuSetting.ToriiPracticeAutoWarmupSeconds), Is.EqualTo(1.5).Within(0.001));
            Assert.That(config.Get<double>(OsuSetting.ToriiPracticeWarmupNoteOpacity), Is.EqualTo(0.40).Within(0.001));
        }
    }
}
