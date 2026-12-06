// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using osu.Framework.Allocation;
using osu.Framework.Graphics.Containers;
using osu.Framework.Testing;
using osu.Game.Collections;
using osu.Game.Graphics.UserInterfaceV2;
using osu.Game.Online.API.Requests;
using osu.Game.Overlays.Collections;
using osu.Game.Tests.Visual;

namespace osu.Game.Tests.Visual.UserInterface
{
    [TestFixture]
    public partial class TestSceneToriiCollectionsOverlay : OsuTestScene
    {
        [Cached]
        private ToriiCollectionDownloadManager downloadManager = new ToriiCollectionDownloadManager();

        private ToriiCollectionsOverlay overlay = null!;

        [BackgroundDependencyLoader]
        private void load()
        {
            Add(downloadManager);
            Add(overlay = new ToriiCollectionsOverlay());
        }

        [Test]
        public void TestOverlayLoadsAllViewsAndFilePickerWithoutCrash()
        {
            var sampleItems = new List<APIToriiCollectionItem>
            {
                new APIToriiCollectionItem
                {
                    BeatmapId = 1001,
                    BeatmapSetId = 500,
                    Md5Hash = "0123456789abcdef0123456789abcdef",
                    Artist = "Camellia",
                    Title = "Test Song",
                    Version = "Normal",
                    Stars = 3.20,
                    Bpm = 180,
                },
                new APIToriiCollectionItem
                {
                    BeatmapId = 1003,
                    BeatmapSetId = 500,
                    Md5Hash = "1123456789abcdef0123456789abcdef",
                    Artist = "Camellia",
                    Title = "Test Song",
                    Version = "Extreme",
                    Stars = 6.05,
                    Bpm = 180,
                },
                new APIToriiCollectionItem
                {
                    BeatmapId = 1002,
                    BeatmapSetId = 501,
                    Md5Hash = "fedcba9876543210fedcba9876543210",
                    Artist = "xi",
                    Title = "Freedom Dive",
                    Version = "Four Dimensions",
                    Stars = 6.8,
                    Bpm = 200,
                },
            };

            AddStep("show ToriiCollectionsOverlay", () => overlay.Show());
            AddUntilStep("overlay visible and loaded", () => overlay.IsLoaded && overlay.State.Value == Visibility.Visible);

            AddStep("open file picker modal (Import .osdb / .db)", () => overlay.OpenFilePickerModalForTest());
            AddUntilStep("OsuFileSelector loaded cleanly with OverlayColourProvider", () =>
                overlay.ChildrenOfType<OsuFileSelector>().Any(s => s.IsLoaded));

            AddStep("switch to My Collections tab", () => overlay.SwitchToMyCollectionsForTest());
            AddUntilStep("My Collections text box loaded", () =>
                overlay.ChildrenOfType<ToriiGlassTextBox>().Any(t => t.IsLoaded));
            AddAssert("My Collections text box height stays single-line", () =>
                overlay.ChildrenOfType<ToriiGlassTextBox>().All(t => t.DrawHeight > 20f && t.DrawHeight <= 44f));

            AddStep("open imported collection detail view", () =>
            {
                overlay.ShowImportedCollections(new List<APIToriiCollection>
                {
                    new APIToriiCollection
                    {
                        Id = 0,
                        Name = "Test Tech Pack",
                        Description = "Imported from unit test",
                        AuthorUsername = "Local Import",
                        Ruleset = "osu",
                        Tags = new List<string> { "tech", "streams" },
                        BeatmapCount = 2,
                        BeatmapSetCount = 2,
                        MinStars = 5.5,
                        MaxStars = 6.8,
                        AvgStars = 6.15,
                        MinBpm = 180,
                        MaxBpm = 200,
                        StarHistogram = new[] { 0, 0, 0, 0, 0, 1, 1, 0, 0, 0 },
                        Items = sampleItems,
                    },
                });
            });

            AddUntilStep("detail view mounted cleanly", () =>
                overlay.ChildrenOfType<ToriiCollectionDetailView>().Any(v => v.IsLoaded));
            AddAssert("multi-diff set collapsed into 2 grouped rows with dual-SR pill", () =>
                overlay.ChildrenOfType<ToriiStarRatingRangePill>().Count() == 2);

            AddStep("open publish view", () => overlay.OpenPublishViewForTest("Test Tech Pack", sampleItems));
            AddUntilStep("publish view mounted cleanly", () =>
                overlay.ChildrenOfType<ToriiCollectionPublishView>().Any(v => v.IsLoaded));

            AddStep("simulate publish success transitioning back to detail view", () =>
            {
                var pub = overlay.ChildrenOfType<ToriiCollectionPublishView>().First();
                pub.SimulatePublishSuccessForTest(new APIToriiCollection
                {
                    Id = 999,
                    Name = "Test Tech Pack",
                    AuthorUsername = "Tester",
                    Ruleset = "osu",
                    BeatmapCount = 2,
                    BeatmapSetCount = 2,
                    Items = sampleItems,
                });
            });
            AddUntilStep("detail view mounted after publish without ObjectDisposedException", () =>
                overlay.ChildrenOfType<ToriiCollectionDetailView>().Any(v => v.IsLoaded));
            AddWaitStep("advance frames after publish swap", 3);

            AddStep("switch to My Uploads tab", () => overlay.SwitchToMyUploadsForTest());
            AddStep("open edit view for uploaded collection", () => overlay.OpenEditViewForTest(new APIToriiCollection
            {
                Id = 999,
                Name = "Test Tech Pack",
                Description = "Editable metadata",
                AuthorUsername = "Tester",
                Ruleset = "osu",
                Tags = new List<string> { "tech" },
                BeatmapCount = 3,
                BeatmapSetCount = 2,
                CoverSetIds = new[] { 500, 501 },
                Items = sampleItems,
            }));
            AddUntilStep("edit view mounted cleanly", () =>
                overlay.ChildrenOfType<ToriiCollectionEditView>().Any(v => v.IsLoaded));

            AddStep("hide overlay cleanly", () => overlay.Hide());
            AddUntilStep("overlay hidden", () => overlay.State.Value == Visibility.Hidden);
        }
    }
}
