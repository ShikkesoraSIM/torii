// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace osu.Game.Collections
{
    /// <summary>
    /// Portable beatmap entry used for .osdb / collection.db import & export.
    /// </summary>
    public sealed class ExternalCollectionBeatmap
    {
        public int BeatmapId { get; set; }
        public int BeatmapSetId { get; set; }
        public string Artist { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Version { get; set; } = string.Empty;
        public string Creator { get; set; } = string.Empty;
        public string Md5Hash { get; set; } = string.Empty;
        public double Stars { get; set; }
        public double Bpm { get; set; }
        public int RulesetId { get; set; }
    }

    public sealed class ExternalCollectionData
    {
        public string Name { get; set; } = string.Empty;
        public List<ExternalCollectionBeatmap> Beatmaps { get; set; } = new List<ExternalCollectionBeatmap>();
    }

    /// <summary>
    /// Clean-room binary reader/writer for portable community collection files (.osdb and collection.db).
    /// Supports GZip-compressed and uncompressed .osdb (versions o!dm through o!dm8) as well as standard collection.db.
    /// </summary>
    public static class ExternalCollectionSerializer
    {
        private const string osdb_write_version = "o!dm8";

        public static List<ExternalCollectionData> ReadFile(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
                throw new FileNotFoundException("Collection file not found.", filePath);

            string ext = Path.GetExtension(filePath).ToLowerInvariant();
            using var fs = File.OpenRead(filePath);

            if (ext == ".osdb")
                return ReadOsdb(fs);

            if (ext == ".db")
                return ReadCollectionDb(fs);

            throw new InvalidDataException($"Unsupported collection file extension: {ext}");
        }

        public static List<ExternalCollectionData> ReadCollectionDb(Stream stream)
        {
            using var reader = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);

            // Standard binary collection.db layout: Int32 version, Int32 count, [ULEB string name, Int32 hashCount, [ULEB string md5]]
            _ = reader.ReadInt32(); // version (e.g. 20240101)
            int collectionCount = reader.ReadInt32();

            if (collectionCount < 0 || collectionCount > 10000)
                throw new InvalidDataException($"Invalid collection count in collection.db: {collectionCount}");

            var results = new List<ExternalCollectionData>(collectionCount);

            for (int i = 0; i < collectionCount; i++)
            {
                string name = readOsuString(reader).Trim();
                int mapCount = reader.ReadInt32();

                if (mapCount < 0 || mapCount > 500000)
                    throw new InvalidDataException($"Invalid beatmap count ({mapCount}) in collection '{name}'.");

                var coll = new ExternalCollectionData
                {
                    Name = string.IsNullOrEmpty(name) ? $"Imported Collection {i + 1}" : name,
                };

                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                for (int j = 0; j < mapCount; j++)
                {
                    string md5 = readOsuString(reader).Trim().ToLowerInvariant();
                    if (string.IsNullOrEmpty(md5) || !seen.Add(md5))
                        continue;

                    coll.Beatmaps.Add(new ExternalCollectionBeatmap
                    {
                        Md5Hash = md5,
                    });
                }

                if (coll.Beatmaps.Count > 0)
                    results.Add(coll);
            }

            return results;
        }

        public static List<ExternalCollectionData> ReadOsdb(Stream stream)
        {
            // Detect GZip magic bytes (0x1F, 0x8B) vs raw uncompressed .osdb stream.
            byte[] header = new byte[2];
            int readBytes = stream.Read(header, 0, 2);
            if (readBytes < 2)
                throw new InvalidDataException("Empty or truncated .osdb file.");

            using var buffered = new MemoryStream();
            buffered.Write(header, 0, readBytes);
            stream.CopyTo(buffered);
            buffered.Position = 0;

            bool isGzip = header[0] == 0x1F && header[1] == 0x8B;

            Stream dataStream = buffered;
            GZipStream? gzip = null;

            try
            {
                if (isGzip)
                {
                    gzip = new GZipStream(buffered, CompressionMode.Decompress, leaveOpen: true);
                    dataStream = gzip;
                }

                using var reader = new BinaryReader(dataStream, Encoding.UTF8, leaveOpen: true);
                string versionStr = reader.ReadString();

                int version = parseOsdbVersion(versionStr);
                if (version <= 0)
                    throw new InvalidDataException($"Unrecognized .osdb header: '{versionStr}'.");

                // SaveDate (OADate double), LastEditor (string), CollectionCount (int)
                _ = reader.ReadDouble();
                _ = reader.ReadString();
                int collectionCount = reader.ReadInt32();

                if (collectionCount < 0 || collectionCount > 10000)
                    throw new InvalidDataException($"Invalid collection count in .osdb: {collectionCount}");

                var results = new List<ExternalCollectionData>(collectionCount);

                for (int i = 0; i < collectionCount; i++)
                {
                    string name = reader.ReadString().Trim();
                    if (version >= 7)
                        _ = reader.ReadInt32(); // onlineId

                    int beatmapCount = reader.ReadInt32();
                    if (beatmapCount < 0 || beatmapCount > 200000)
                        throw new InvalidDataException($"Invalid beatmap count ({beatmapCount}) in .osdb collection '{name}'.");

                    var coll = new ExternalCollectionData
                    {
                        Name = string.IsNullOrEmpty(name) ? $"Imported Collection {i + 1}" : name,
                    };

                    var seenMd5 = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                    for (int j = 0; j < beatmapCount; j++)
                    {
                        int beatmapId = reader.ReadInt32();
                        int beatmapSetId = version >= 2 ? reader.ReadInt32() : -1;
                        string artist = reader.ReadString();
                        string title = reader.ReadString();
                        string difficulty = reader.ReadString();
                        string md5 = reader.ReadString().Trim().ToLowerInvariant();
                        if (version >= 4)
                            _ = reader.ReadString(); // user comment

                        int mode = version >= 5 ? reader.ReadByte() : 0;
                        double stars = 0;

                        if (version >= 6)
                        {
                            // ModStarPair: Int32 mods (0 = nomod), Double stars
                            _ = reader.ReadInt32();
                            stars = reader.ReadDouble();
                        }

                        if (!string.IsNullOrEmpty(md5) && !seenMd5.Add(md5))
                            continue;

                        coll.Beatmaps.Add(new ExternalCollectionBeatmap
                        {
                            BeatmapId = Math.Max(0, beatmapId),
                            BeatmapSetId = Math.Max(0, beatmapSetId),
                            Artist = artist,
                            Title = title,
                            Version = difficulty,
                            Md5Hash = md5,
                            RulesetId = Math.Clamp(mode, 0, 3),
                            Stars = double.IsFinite(stars) && stars > 0 ? Math.Round(stars, 2) : 0,
                        });
                    }

                    // Hash-only entries (present in v3+)
                    if (version >= 3)
                    {
                        int hashOnlyCount = reader.ReadInt32();
                        if (hashOnlyCount < 0 || hashOnlyCount > 200000)
                            throw new InvalidDataException($"Invalid hash-only count ({hashOnlyCount}) in .osdb collection '{name}'.");

                        for (int k = 0; k < hashOnlyCount; k++)
                        {
                            string md5 = reader.ReadString().Trim().ToLowerInvariant();
                            if (string.IsNullOrEmpty(md5) || !seenMd5.Add(md5))
                                continue;

                            coll.Beatmaps.Add(new ExternalCollectionBeatmap
                            {
                                Md5Hash = md5,
                            });
                        }
                    }

                    if (coll.Beatmaps.Count > 0)
                        results.Add(coll);
                }

                return results;
            }
            finally
            {
                gzip?.Dispose();
            }
        }

        public static void WriteOsdb(Stream output, IReadOnlyList<ExternalCollectionData> collections, string editorName = "Torii")
        {
            using var gzip = new GZipStream(output, CompressionLevel.Optimal, leaveOpen: true);
            using var writer = new BinaryWriter(gzip, Encoding.UTF8, leaveOpen: true);

            writer.Write(osdb_write_version);
            writer.Write(DateTime.UtcNow.ToOADate());
            writer.Write(editorName);
            writer.Write(collections.Count);

            foreach (var coll in collections)
            {
                writer.Write(coll.Name);
                writer.Write(0); // onlineId

                var fullItems = coll.Beatmaps.Where(b => b.BeatmapId > 0 || b.BeatmapSetId > 0 || !string.IsNullOrEmpty(b.Title)).ToList();
                var hashOnlyItems = coll.Beatmaps.Where(b => b.BeatmapId <= 0 && b.BeatmapSetId <= 0 && string.IsNullOrEmpty(b.Title) && !string.IsNullOrEmpty(b.Md5Hash)).ToList();

                writer.Write(fullItems.Count);
                foreach (var b in fullItems)
                {
                    writer.Write(b.BeatmapId);
                    writer.Write(b.BeatmapSetId);
                    writer.Write(b.Artist ?? string.Empty);
                    writer.Write(b.Title ?? string.Empty);
                    writer.Write(b.Version ?? string.Empty);
                    writer.Write(b.Md5Hash ?? string.Empty);
                    writer.Write(string.Empty); // comment
                    writer.Write((byte)Math.Clamp(b.RulesetId, 0, 3));
                    writer.Write(0); // nomod flags
                    writer.Write(b.Stars);
                }

                writer.Write(hashOnlyItems.Count);
                foreach (var b in hashOnlyItems)
                    writer.Write(b.Md5Hash);
            }

            writer.Write("By Piotrekol"); // standard .osdb EOF sentinel expected by community readers
        }

        private static int parseOsdbVersion(string version)
        {
            if (string.IsNullOrEmpty(version) || !version.StartsWith("o!dm", StringComparison.Ordinal))
                return 0;

            string suffix = version.Substring(4);
            if (suffix.Length == 0)
                return 1;

            return int.TryParse(suffix, out int v) ? v : 0;
        }

        private static string readOsuString(BinaryReader reader)
        {
            byte indicator = reader.ReadByte();
            if (indicator == 0x00)
                return string.Empty;

            if (indicator != 0x0B)
                throw new InvalidDataException($"Unexpected string indicator byte 0x{indicator:X2} in collection.db.");

            int byteLength = readULEB128(reader);
            if (byteLength < 0 || byteLength > 65536)
                throw new InvalidDataException($"Invalid string length {byteLength} in collection.db.");

            byte[] bytes = reader.ReadBytes(byteLength);
            return Encoding.UTF8.GetString(bytes);
        }

        private static int readULEB128(BinaryReader reader)
        {
            int result = 0;
            int shift = 0;

            while (true)
            {
                byte b = reader.ReadByte();
                result |= (b & 0x7F) << shift;
                if ((b & 0x80) == 0)
                    break;
                shift += 7;
                if (shift > 35)
                    throw new InvalidDataException("Malformed ULEB128 integer.");
            }

            return result;
        }
    }
}
