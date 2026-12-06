// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using osu.Game.Collections;
using osu.Game.Online.API.Requests;
using osu.Game.Overlays.Collections;

namespace osu.Game.Tests.Torii
{
    [TestFixture]
    public class ToriiCollectionsTest
    {
        [Test]
        public void TestOsdbRoundTripFullAndHashOnlyEntries()
        {
            var input = new List<ExternalCollectionData>
            {
                new ExternalCollectionData
                {
                    Name = "6* Tech & Streams",
                    Beatmaps = new List<ExternalCollectionBeatmap>
                    {
                        new ExternalCollectionBeatmap
                        {
                            BeatmapId = 123456,
                            BeatmapSetId = 65432,
                            Artist = "Camellia",
                            Title = "Exit This Earth's Atomosphere",
                            Version = "Evolution",
                            Md5Hash = "0123456789abcdef0123456789abcdef",
                            Stars = 6.45,
                            RulesetId = 0,
                        },
                        new ExternalCollectionBeatmap
                        {
                            Md5Hash = "fedcba9876543210fedcba9876543210",
                        },
                    },
                },
            };

            using var ms = new MemoryStream();
            ExternalCollectionSerializer.WriteOsdb(ms, input);
            ms.Position = 0;

            var parsed = ExternalCollectionSerializer.ReadOsdb(ms);

            Assert.That(parsed, Has.Count.EqualTo(1));
            Assert.That(parsed[0].Name, Is.EqualTo("6* Tech & Streams"));
            Assert.That(parsed[0].Beatmaps, Has.Count.EqualTo(2));

            Assert.That(parsed[0].Beatmaps[0].BeatmapId, Is.EqualTo(123456));
            Assert.That(parsed[0].Beatmaps[0].BeatmapSetId, Is.EqualTo(65432));
            Assert.That(parsed[0].Beatmaps[0].Artist, Is.EqualTo("Camellia"));
            Assert.That(parsed[0].Beatmaps[0].Version, Is.EqualTo("Evolution"));
            Assert.That(parsed[0].Beatmaps[0].Stars, Is.EqualTo(6.45).Within(0.01));
            Assert.That(parsed[0].Beatmaps[0].Md5Hash, Is.EqualTo("0123456789abcdef0123456789abcdef"));

            Assert.That(parsed[0].Beatmaps[1].Md5Hash, Is.EqualTo("fedcba9876543210fedcba9876543210"));
        }

        [Test]
        public void TestCollectionDbBinaryParsingAndDeduplication()
        {
            using var ms = new MemoryStream();
            using (var writer = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true))
            {
                writer.Write(20240101); // version
                writer.Write(1); // 1 collection
                writeOsuString(writer, "Warmup Pack");
                writer.Write(3); // 3 entries (2 unique, 1 duplicate)
                writeOsuString(writer, "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA");
                writeOsuString(writer, "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"); // duplicate (case-insensitive)
                writeOsuString(writer, "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb");
            }

            ms.Position = 0;
            var parsed = ExternalCollectionSerializer.ReadCollectionDb(ms);

            Assert.That(parsed, Has.Count.EqualTo(1));
            Assert.That(parsed[0].Name, Is.EqualTo("Warmup Pack"));
            Assert.That(parsed[0].Beatmaps, Has.Count.EqualTo(2));
            Assert.That(parsed[0].Beatmaps[0].Md5Hash, Is.EqualTo("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"));
            Assert.That(parsed[0].Beatmaps[1].Md5Hash, Is.EqualTo("bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb"));
        }

        [Test]
        public void TestLocalOwnedIndexMatchesByMd5OrBeatmapSetId()
        {
            var owned = new LocalOwnedIndex(
                new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "abc123" },
                new HashSet<int> { 7777 });

            Assert.That(owned.Owns(new APIToriiCollectionItem { Md5Hash = "ABC123", BeatmapSetId = 0 }), Is.True);
            Assert.That(owned.Owns(new APIToriiCollectionItem { Md5Hash = "other", BeatmapSetId = 7777 }), Is.True);
            Assert.That(owned.Owns(new APIToriiCollectionItem { Md5Hash = "missing", BeatmapSetId = 9999 }), Is.False);
        }

        [Test]
        public void TestBeatmapSetGroupingCollapsesMultiDiffSetsAndComputesStarRange()
        {
            var items = new List<APIToriiCollectionItem>
            {
                new APIToriiCollectionItem { BeatmapSetId = 931452, Artist = "HAG", Title = "Colorful", Version = "Extra", Stars = 5.39, Bpm = 192 },
                new APIToriiCollectionItem { BeatmapSetId = 931452, Artist = "HAG", Title = "Colorful", Version = "Muzukashii", Stars = 3.20, Bpm = 192 },
                new APIToriiCollectionItem { BeatmapSetId = 931452, Artist = "HAG", Title = "Colorful", Version = "Extreme", Stars = 6.05, Bpm = 192 },
                new APIToriiCollectionItem { BeatmapSetId = 1073074, Artist = "xi", Title = "Freedom Dive", Version = "4D", Stars = 7.45, Bpm = 222 },
                new APIToriiCollectionItem { BeatmapSetId = 0, Md5Hash = "deadbeef", Title = "", Stars = 0 },
            };

            var groups = ToriiBeatmapSetGroup.GroupItemsBySet(items);

            Assert.That(groups, Has.Count.EqualTo(3));
            Assert.That(groups[0].BeatmapSetId, Is.EqualTo(931452));
            Assert.That(groups[0].Items, Has.Count.EqualTo(3));
            Assert.That(groups[0].MinStars, Is.EqualTo(3.20).Within(0.01));
            Assert.That(groups[0].MaxStars, Is.EqualTo(6.05).Within(0.01));

            Assert.That(groups[1].BeatmapSetId, Is.EqualTo(1073074));
            Assert.That(groups[1].Items, Has.Count.EqualTo(1));
            Assert.That(groups[1].MinStars, Is.EqualTo(7.45).Within(0.01));
            Assert.That(groups[1].MaxStars, Is.EqualTo(7.45).Within(0.01));

            Assert.That(groups[2].BeatmapSetId, Is.EqualTo(0));
            Assert.That(groups[2].Items, Has.Count.EqualTo(1));
        }

        private static void writeOsuString(BinaryWriter writer, string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                writer.Write((byte)0x00);
                return;
            }

            writer.Write((byte)0x0B);
            byte[] utf8 = Encoding.UTF8.GetBytes(value);
            uint len = (uint)utf8.Length;
            while (len >= 0x80)
            {
                writer.Write((byte)((len & 0x7F) | 0x80));
                len >>= 7;
            }
            writer.Write((byte)len);
            writer.Write(utf8);
        }
    }
}
