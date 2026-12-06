// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System.Collections.Generic;
using NUnit.Framework;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Online.API.Requests;
using osu.Game.Overlays.ToriiBriefing;

namespace osu.Game.Tests.Overlays
{
    [TestFixture]
    public class BriefingDigestTest
    {
        internal static BriefingPayload CreatePayload() => new BriefingPayload
        {
            User = new APIUser { Id = 19, Username = "Test player" },
            Current = new BriefingSnapshot { PP = 1000, GlobalRank = 100 },
            Previous = new BriefingSnapshot { PP = 1000, GlobalRank = 100 },
            ScoreChanges = new List<BriefingScoreChange>(),
            UnreadMessages = new List<BriefingMessage>(),
            RadarEvents = new List<BriefingRadarEvent>(),
        };

        [Test]
        public void TestUnchangedSnapshotDoesNotCreateFiller()
        {
            var payload = CreatePayload();
            payload.RadarFirstSnapshot = true;
            payload.RadarTrackedCount = 40;
            var digest = new BriefingDigest(payload);
            Assert.That(digest.IsQuiet, Is.True);
            Assert.That(digest.Updates, Is.Empty);
            Assert.That(digest.Details, Is.Empty);
        }

        [Test]
        public void TestFirstVisitDoesNotInventChanges()
        {
            var payload = CreatePayload();
            payload.Previous = null;
            var digest = new BriefingDigest(payload);
            Assert.That(digest.IsQuiet, Is.True);
            Assert.That(digest.Heading, Does.StartWith("Welcome,"));
            Assert.That(digest.Summary, Does.Not.Contain("Nothing new"));
        }

        [TestCase(98, 2)]
        [TestCase(102, -2)]
        public void TestRankDirection(int rank, int expected)
        {
            var payload = CreatePayload();
            payload.Current.GlobalRank = rank;
            var digest = new BriefingDigest(payload);
            Assert.That(digest.RankDelta, Is.EqualTo(expected));
            Assert.That(digest.Updates, Is.Empty);
            Assert.That(digest.HasStatChanges, Is.True);
        }

        [Test]
        public void TestPpRoundingNoiseDoesNotCreateUpdate()
        {
            var payload = CreatePayload();
            payload.Current.PP += 0.001;
            payload.ScoreChanges.Add(new BriefingScoreChange { Delta = 0.001 });
            Assert.That(new BriefingDigest(payload).IsQuiet, Is.True);
        }

        [Test]
        public void TestMessagesTakePriorityAndRetainDetails()
        {
            var payload = CreatePayload();
            payload.Current.PP += 20;
            payload.UnreadMessages.Add(new BriefingMessage { Sender = "Remi", Preview = "hello" });
            payload.RadarEvents.Add(new BriefingRadarEvent { Title = "Map", Detail = "Position changed" });
            var digest = new BriefingDigest(payload);
            Assert.That(digest.Updates[0].Kind, Is.EqualTo(BriefingUpdateKind.Messages));
            Assert.That(digest.Details.Count, Is.EqualTo(2));
        }

        [Test]
        public void TestIncompleteDataDoesNotClaimNoChangesOrInventRankLoss()
        {
            var payload = CreatePayload();
            payload.DataIncomplete = true;
            payload.Current.GlobalRank = 900;
            payload.Current.PP = 0;
            var digest = new BriefingDigest(payload);
            Assert.That(digest.IsQuiet, Is.True);
            Assert.That(digest.Summary, Does.Contain("Couldn't check"));
        }

        [Test]
        public void TestMissingOptionalListsAreSafe()
        {
            var digest = new BriefingDigest(new BriefingPayload());
            Assert.That(digest.IsQuiet, Is.True);
        }

        [Test]
        public void TestPpDeltaStaysInStatistics()
        {
            var payload = CreatePayload();
            payload.Current.PP += 29;
            var digest = new BriefingDigest(payload);
            Assert.That(digest.PpDelta, Is.EqualTo(29));
            Assert.That(digest.Updates, Is.Empty);
            Assert.That(digest.Summary, Does.Not.Contain("Nothing new"));
        }

        [Test]
        public void TestFirstPlaceLossKeepsMapActionAndExactTitle()
        {
            var payload = CreatePayload();
            payload.RadarEvents.Add(BriefingRadarEvent.FromApi(new ToriiBriefingRadarEvent
            {
                Type = "sniped", PreviousPosition = 1, CurrentPosition = 2, BeatmapId = 123,
                BeatmapTitle = "Renatus [Insane]", Severity = "bad", Detail = "Now #2",
            }));
            var update = new BriefingDigest(payload).Updates[0];
            Assert.That(update.Title, Is.EqualTo("You lost #1 on Renatus [Insane]"));
            Assert.That(update.BeatmapId, Is.EqualTo(123));
            Assert.That(update.IsLoss, Is.True);
        }

        [TestCase(null)]
        [TestCase(0L)]
        [TestCase(-1L)]
        [TestCase(2147483648L)]
        public void TestInvalidMapIdDoesNotBecomeNavigationTarget(long? id)
        {
            var entry = BriefingRadarEvent.FromApi(new ToriiBriefingRadarEvent { BeatmapId = id });
            Assert.That(entry.BeatmapId, Is.Null);
        }

        [Test]
        public void TestMissingScoreIsNotReportedAsSnipedFirstPlace()
        {
            var entry = BriefingRadarEvent.FromApi(new ToriiBriefingRadarEvent { Type = "lost_watch", PreviousPosition = 1 });
            Assert.That(entry.LostFirstPlace, Is.False);
        }

        [Test]
        public void TestLateRadarMustMatchDisplayedRequestAndAccount()
        {
            var payload = CreatePayload();
            var request = new PendingBriefing(3, "session", payload.User, null!, false) { DisplayedPayload = payload };
            Assert.That(request.CanApplyRadar(3, payload.User.Id, payload), Is.True);
            Assert.That(request.CanApplyRadar(4, payload.User.Id, payload), Is.False);
            Assert.That(request.CanApplyRadar(3, 500, payload), Is.False);
            Assert.That(request.CanApplyRadar(3, payload.User.Id, CreatePayload()), Is.False);
            Assert.That(request.CanApplyRadar(3, null, payload), Is.False);
        }

        [Test]
        public void TestEmptyOrMissingRadarDoesNotInventSnipeEvents()
        {
            Assert.That(ToriiBriefingOverlay.getRadarEvents(null!), Is.Empty);
            Assert.That(ToriiBriefingOverlay.getRadarEvents(new ToriiBriefingRadarResponse()), Is.Empty);
        }

        [Test]
        public void TestShouldAutoShowSkipsQuietAndFirstVisitPayloads()
        {
            var quiet = CreatePayload();
            Assert.That(new BriefingDigest(quiet).ShouldAutoShow, Is.False);

            var firstVisit = CreatePayload();
            firstVisit.Previous = null;
            Assert.That(new BriefingDigest(firstVisit).ShouldAutoShow, Is.False);

            var incomplete = CreatePayload();
            incomplete.DataIncomplete = true;
            incomplete.Current.GlobalRank = 999;
            Assert.That(new BriefingDigest(incomplete).ShouldAutoShow, Is.False);

            var rankOnly = CreatePayload();
            rankOnly.Current.GlobalRank = 97;
            Assert.That(new BriefingDigest(rankOnly).ShouldAutoShow, Is.True);

            var ppOnly = CreatePayload();
            ppOnly.Current.PP += 12.5;
            Assert.That(new BriefingDigest(ppOnly).ShouldAutoShow, Is.True);
        }

        [Test]
        public void TestMultipleFirstPlaceLossesAreGroupedWithIndividualMapChildren()
        {
            var payload = CreatePayload();
            for (int i = 0; i < 4; i++)
            {
                payload.RadarEvents.Add(BriefingRadarEvent.FromApi(new ToriiBriefingRadarEvent
                {
                    Type = "sniped",
                    PreviousPosition = 1,
                    CurrentPosition = 2,
                    BeatmapId = 1000 + i,
                    BeatmapTitle = $"Map {i + 1} [Insane]",
                    Severity = "bad",
                    Detail = $"Your new position is #2. Rival{i + 1} has the top score.",
                }));
            }

            var digest = new BriefingDigest(payload);
            Assert.That(digest.ShouldAutoShow, Is.True);
            Assert.That(digest.Updates.Count, Is.EqualTo(1));
            Assert.That(digest.Updates[0].Title, Is.EqualTo("You lost #1 on 4 maps"));
            Assert.That(digest.Updates[0].Detail, Is.EqualTo("Map 1 [Insane] and 3 more"));
            Assert.That(digest.Updates[0].BeatmapId, Is.Null);
            Assert.That(digest.Updates[0].Children, Is.Not.Null);
            Assert.That(digest.Updates[0].Children!.Count, Is.EqualTo(4));
            Assert.That(digest.Updates[0].Children[2].Title, Is.EqualTo("Map 3 [Insane]"));
            Assert.That(digest.Updates[0].Children[2].BeatmapId, Is.EqualTo(1002));
            Assert.That(digest.Details.Count, Is.EqualTo(4));
            Assert.That(digest.Details[2].BeatmapId, Is.EqualTo(1002));
        }
    }
}
