// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using NUnit.Framework;
using osu.Framework.Graphics.Containers;
using osu.Game.Overlays.ToriiBriefing;
using osu.Game.Tests.Overlays;

namespace osu.Game.Tests.Visual.UserInterface
{
    [TestFixture]
    public partial class TestSceneBriefingWelcomePanel : OsuTestScene
    {
        [TestCase(1280, 720)]
        [TestCase(360, 640)]
        public void TestQuietAndBusyLayout(int width, int height)
        {
            BriefingWelcomePanel panel = null;
            var payload = BriefingDigestTest.CreatePayload();
            AddStep("show quiet briefing", () =>
            {
                panel = new BriefingWelcomePanel(() => { }, _ => { });
                panel.SetPayload(payload);
                Child = new Container { Width = width, Height = height, Child = panel };
            });
            AddUntilStep("loaded and sized", () => panel.IsLoaded && panel.Width <= width);
            AddAssert("quiet has no filler", () => panel.IsQuiet && panel.VisibleUpdateCount == 0);
            AddStep("receive updates", () =>
            {
                payload.Current.GlobalRank = 97;
                for (int i = 0; i < 8; i++)
                    payload.UnreadMessages.Add(new BriefingMessage { Sender = "Long player name", Channel = "general", Preview = new string('x', 200) });
                payload.RadarEvents.Add(new BriefingRadarEvent { Title = "Map", Detail = "A map position changed" });
                panel.SetPayload(payload);
            });
            AddAssert("summary limited", () => !panel.IsQuiet && panel.VisibleUpdateCount <= 3);
            AddStep("expand details", () => panel.ToggleDetails());
            AddAssert("all updates retained", () => panel.DetailsExpanded && panel.VisibleUpdateCount == 9);
            AddWaitStep("settle layout", 3);
            AddAssert("fits viewport", () => panel.Width <= width && panel.Height <= height);
            AddStep("collapse details", () => panel.ToggleDetails());
            AddAssert("summary restored", () => !panel.DetailsExpanded && panel.VisibleUpdateCount <= 3);
        }

        [Test]
        public void TestMapActionUsesExactDifficulty()
        {
            int openedMap = 0;
            var panel = new BriefingWelcomePanel(() => { }, id => openedMap = id);
            var update = new BriefingUpdate(BriefingUpdateKind.Radar, "Lost #1", "", "", true, 12345);
            AddStep("show map action", () => Child = panel);
            AddStep("open map", () => panel.TryOpenMap(update));
            AddAssert("correct map opened", () => openedMap == 12345);
            AddStep("reject invalid map", () => panel.TryOpenMap(update with { BeatmapId = -1 }));
            AddAssert("invalid map ignored", () => openedMap == 12345);
        }

        [Test]
        public void TestGroupedFirstPlaceSnipesExpandAndNavigate()
        {
            int openedMap = 0;
            BriefingWelcomePanel panel = null;
            var payload = BriefingDigestTest.CreatePayload();
            for (int i = 0; i < 4; i++)
            {
                payload.RadarEvents.Add(new BriefingRadarEvent
                {
                    Type = "sniped",
                    PreviousPosition = 1,
                    CurrentPosition = 2,
                    BeatmapId = 2000 + i,
                    BeatmapTitle = $"Sniped Map {i + 1} [Extra]",
                    Detail = "Your new position is #2.",
                    Severity = "bad",
                });
            }

            AddStep("show grouped snipes", () =>
            {
                panel = new BriefingWelcomePanel(() => { }, id => openedMap = id);
                panel.SetPayload(payload);
                Child = new Container { Width = 1280, Height = 720, Child = panel };
            });
            AddUntilStep("loaded", () => panel.IsLoaded);
            AddAssert("grouped into one summary row", () => panel.VisibleUpdateCount == 1 && !panel.IsGroupExpanded("You lost #1 on 4 maps"));
            AddStep("expand grouped snipes", () => panel.ToggleGroup("You lost #1 on 4 maps"));
            AddWaitStep("settle expanded height", 3);
            AddAssert("group expanded and fits viewport", () => panel.IsGroupExpanded("You lost #1 on 4 maps") && panel.Height <= 720);
            AddStep("open third sniped map", () =>
            {
                var digest = new BriefingDigest(payload);
                panel.TryOpenMap(digest.Updates[0].Children[2]);
            });
            AddAssert("opened exact child beatmap", () => openedMap == 2002);
        }
    }
}
