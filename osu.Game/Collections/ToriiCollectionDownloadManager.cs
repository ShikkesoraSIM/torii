// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Textures;
using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Game.Beatmaps;
using osu.Game.Database;
using osu.Game.Online.API;
using osu.Game.Online.API.Requests;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Overlays;
using osu.Game.Overlays.Notifications;

namespace osu.Game.Collections
{
    public enum CollectionSetDownloadState
    {
        Missing,
        Owned,
        Queued,
        Downloading,
        Importing,
        Completed,
        Failed,
    }

    public readonly record struct LocalOwnedIndex(
        HashSet<string> Md5Hashes,
        HashSet<int> BeatmapSetIds
    )
    {
        public bool Owns(APIToriiCollectionItem item) =>
            (!string.IsNullOrEmpty(item.Md5Hash) && Md5Hashes.Contains(item.Md5Hash))
            || (item.BeatmapSetId > 0 && BeatmapSetIds.Contains(item.BeatmapSetId));
    }

    public readonly record struct LocalCollectionSummary(
        Guid Id,
        string Name,
        int TotalHashes,
        int OwnedCount,
        int MissingCount,
        DateTimeOffset LastModified,
        int[] SampleCoverSetIds
    );

    /// <summary>
    /// Singleton background manager for Torii Collections:
    /// - Creates/merges local Realm <see cref="BeatmapCollection"/>s cleanly.
    /// - Deduplicates missing beatmapsets and downloads them in a polite, resumable background queue
    ///   without flooding the notification tray.
    /// - Builds rich publish payloads from local Realm collections and exports portable .osdb files.
    /// </summary>
    public partial class ToriiCollectionDownloadManager : Component
    {
        private const int max_concurrent_downloads = 2;
        private const int pacing_delay_ms = 350;

        [Resolved]
        private RealmAccess realm { get; set; } = null!;

        [Resolved]
        private BeatmapManager beatmapManager { get; set; } = null!;

        [Resolved]
        private IAPIProvider api { get; set; } = null!;

        [Resolved]
        private Storage storage { get; set; } = null!;

        [Resolved(CanBeNull = true)]
        private GameHost? host { get; set; }

        [Resolved(CanBeNull = true)]
        private INotificationOverlay? notifications { get; set; }

        private ToriiCollectionAssetCache? assetCache;
        private readonly object assetCacheLock = new object();

        public event Action? StateChanged;

        public bool IsActive { get; private set; }
        public bool IsPaused { get; private set; }
        public bool NoVideo { get; private set; } = true;
        public string ActiveCollectionName { get; private set; } = string.Empty;
        public int TotalSets { get; private set; }
        public int CompletedSets { get; private set; }
        public int FailedSets { get; private set; }
        public int SkippedOwnedSets { get; private set; }
        public string CurrentStatusText { get; private set; } = string.Empty;
        public string? LastFailedReportRelativePath { get; private set; }
        public string? LastFailedReportFullPath { get; private set; }

        public float Progress => TotalSets > 0 ? Math.Clamp((float)(CompletedSets + FailedSets) / TotalSets, 0f, 1f) : 0f;

        private readonly ConcurrentDictionary<int, CollectionSetDownloadState> setStates = new ConcurrentDictionary<int, CollectionSetDownloadState>();
        private readonly ConcurrentDictionary<string, CollectionSetDownloadState> hashStates = new ConcurrentDictionary<string, CollectionSetDownloadState>(StringComparer.OrdinalIgnoreCase);
        private readonly ConcurrentDictionary<int, float> setProgress = new ConcurrentDictionary<int, float>();
        private readonly List<QueuedSetWork> failedWork = new List<QueuedSetWork>();

        private CancellationTokenSource? queueCts;
        private int queueGeneration;
        private ManualResetEventSlim pauseGate = new ManualResetEventSlim(true);

        private sealed class QueuedSetWork
        {
            public int BeatmapSetId { get; set; }
            public int BeatmapId { get; set; }
            public string Md5Hash { get; set; } = string.Empty;
            public string DisplayTitle { get; set; } = string.Empty;
            public string? TargetCollectionName { get; set; }
            public string FailureReason { get; set; } = string.Empty;
        }

        public CollectionSetDownloadState GetSetState(int beatmapSetId) =>
            beatmapSetId > 0 && setStates.TryGetValue(beatmapSetId, out var s) ? s : CollectionSetDownloadState.Missing;

        public CollectionSetDownloadState GetItemState(APIToriiCollectionItem item)
        {
            if (item.BeatmapSetId > 0 && setStates.TryGetValue(item.BeatmapSetId, out var s))
                return s;

            if (!string.IsNullOrEmpty(item.Md5Hash) && hashStates.TryGetValue(item.Md5Hash, out var hs))
                return hs;

            return CollectionSetDownloadState.Missing;
        }

        public float GetSetProgress(int beatmapSetId) =>
            beatmapSetId > 0 && setProgress.TryGetValue(beatmapSetId, out float p) ? p : 0f;

        public bool HasFailedSets
        {
            get
            {
                lock (failedWork)
                    return failedWork.Count > 0;
            }
        }

        private ToriiCollectionAssetCache? getAssetCache()
        {
            if (assetCache != null)
                return assetCache;

            if (storage == null)
                return null;

            lock (assetCacheLock)
            {
                if (assetCache != null)
                    return assetCache;

                string apiRoot = api?.Endpoints.APIUrl ?? "https://api.toriinova.com";
                assetCache = new ToriiCollectionAssetCache(storage, host, apiRoot);
                return assetCache;
            }
        }

        public Texture? GetCachedCoverTexture(int beatmapSetId) =>
            getAssetCache()?.GetCoverTexture(beatmapSetId);

        public Texture? GetCachedBannerTexture(string? bannerUrl, int fallbackBeatmapSetId, string? localFilePath = null) =>
            getAssetCache()?.GetBannerTexture(bannerUrl, fallbackBeatmapSetId, localFilePath);

        public int EnrichItemsFromCache(IList<APIToriiCollectionItem> items) =>
            getAssetCache()?.EnrichFromMetadataCache(items) ?? 0;

        public void StoreResolvedMetadata(IEnumerable<APIToriiCollectionItem> items) =>
            getAssetCache()?.StoreMetadata(items);

        public void OpenLastFailedReport()
        {
            if (string.IsNullOrEmpty(LastFailedReportRelativePath) || string.IsNullOrEmpty(LastFailedReportFullPath) || !File.Exists(LastFailedReportFullPath))
                return;

            storage.PresentFileExternally(LastFailedReportRelativePath);
        }

        public void DismissFinishedBanner()
        {
            if (IsActive)
                return;

            lock (failedWork)
                failedWork.Clear();

            FailedSets = 0;
            LastFailedReportRelativePath = null;
            LastFailedReportFullPath = null;
            CurrentStatusText = string.Empty;
            notifyStateChanged();
        }

        /// <summary>
        /// Snapshot of all locally installed beatmap MD5 hashes and beatmapset IDs for O(1) ownership checks.
        /// </summary>
        public LocalOwnedIndex BuildOwnedIndex()
        {
            var md5s = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var setIds = new HashSet<int>();

            realm.Run(r =>
            {
                foreach (var set in r.All<BeatmapSetInfo>().Where(s => !s.DeletePending))
                {
                    if (set.OnlineID > 0)
                        setIds.Add(set.OnlineID);

                    foreach (var bm in set.Beatmaps)
                    {
                        if (!string.IsNullOrEmpty(bm.MD5Hash))
                            md5s.Add(bm.MD5Hash);
                    }
                }
            });

            return new LocalOwnedIndex(md5s, setIds);
        }

        public List<LocalCollectionSummary> GetLocalCollectionSummaries()
        {
            var list = new List<LocalCollectionSummary>();

            realm.Run(r =>
            {
                var setIdByMd5 = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                foreach (var set in r.All<BeatmapSetInfo>().Where(s => !s.DeletePending))
                {
                    int setId = Math.Max(0, set.OnlineID);
                    foreach (var bm in set.Beatmaps)
                    {
                        if (!string.IsNullOrEmpty(bm.MD5Hash) && !setIdByMd5.ContainsKey(bm.MD5Hash))
                            setIdByMd5[bm.MD5Hash] = setId;
                    }
                }

                foreach (var c in r.All<BeatmapCollection>().OrderBy(c => c.Name))
                {
                    int total = c.BeatmapMD5Hashes.Count;
                    int ownedCount = 0;
                    var sampleCovers = new List<int>(3);
                    var seenCovers = new HashSet<int>();

                    foreach (string hash in c.BeatmapMD5Hashes)
                    {
                        if (!string.IsNullOrEmpty(hash) && setIdByMd5.TryGetValue(hash, out int setId))
                        {
                            ownedCount++;
                            if (setId > 0 && sampleCovers.Count < 3 && seenCovers.Add(setId))
                                sampleCovers.Add(setId);
                        }
                    }

                    list.Add(new LocalCollectionSummary(
                        c.ID,
                        c.Name,
                        total,
                        ownedCount,
                        Math.Max(0, total - ownedCount),
                        c.LastModified,
                        sampleCovers.ToArray()));
                }
            });

            return list;
        }

        /// <summary>
        /// Creates a new local Realm collection or merges new MD5 hashes into an existing one with the same name.
        /// </summary>
        public Guid AddOrMergeLocalCollection(string name, IEnumerable<string> md5Hashes)
        {
            string trimmed = string.IsNullOrWhiteSpace(name) ? "Torii Collection" : name.Trim();
            var incoming = md5Hashes
                .Where(h => !string.IsNullOrWhiteSpace(h))
                .Select(h => h.Trim().ToLowerInvariant())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            Guid id = Guid.Empty;

            realm.Write(r =>
            {
                var existing = r.All<BeatmapCollection>()
                                .AsEnumerable()
                                .FirstOrDefault(c => string.Equals(c.Name, trimmed, StringComparison.OrdinalIgnoreCase));

                if (existing == null)
                {
                    var created = new BeatmapCollection(trimmed, incoming);
                    r.Add(created);
                    id = created.ID;
                }
                else
                {
                    var present = new HashSet<string>(existing.BeatmapMD5Hashes, StringComparer.OrdinalIgnoreCase);
                    foreach (string h in incoming)
                    {
                        if (present.Add(h))
                            existing.BeatmapMD5Hashes.Add(h);
                    }

                    existing.LastModified = DateTimeOffset.UtcNow;
                    id = existing.ID;
                }
            });

            return id;
        }

        /// <summary>
        /// Creates a new empty local collection (or optionally seeds it with the currently selected beatmap MD5).
        /// </summary>
        public Guid CreateQuickLocalCollection(string name, string? initialBeatmapMd5 = null)
        {
            var hashes = string.IsNullOrWhiteSpace(initialBeatmapMd5)
                ? Array.Empty<string>()
                : new[] { initialBeatmapMd5 };
            return AddOrMergeLocalCollection(name, hashes);
        }

        /// <summary>
        /// Enriches hash-only or incomplete collection items in-place using metadata from locally installed Realm beatmaps.
        /// Returns the number of items that gained new metadata (title, set ID, or stars).
        /// </summary>
        public int EnrichItemsFromLocalRealm(IList<APIToriiCollectionItem> items)
        {
            if (items.Count == 0)
                return 0;

            bool anyNeedsEnrichment = items.Any(i =>
                !string.IsNullOrWhiteSpace(i.Md5Hash)
                && (string.IsNullOrWhiteSpace(i.Title) || i.BeatmapSetId <= 0 || i.Stars <= 0));

            if (!anyNeedsEnrichment)
                return 0;

            int enrichedCount = 0;

            realm.Run(r =>
            {
                var byMd5 = new Dictionary<string, BeatmapInfo>(StringComparer.OrdinalIgnoreCase);
                foreach (var set in r.All<BeatmapSetInfo>().Where(s => !s.DeletePending))
                {
                    foreach (var bm in set.Beatmaps)
                    {
                        if (!string.IsNullOrEmpty(bm.MD5Hash) && !byMd5.ContainsKey(bm.MD5Hash))
                            byMd5[bm.MD5Hash] = bm;
                    }
                }

                foreach (var item in items)
                {
                    if (string.IsNullOrWhiteSpace(item.Md5Hash))
                        continue;

                    if (!byMd5.TryGetValue(item.Md5Hash, out var bm))
                        continue;

                    bool changed = false;

                    if (item.BeatmapId <= 0 && bm.OnlineID > 0)
                    {
                        item.BeatmapId = bm.OnlineID;
                        changed = true;
                    }

                    int setId = bm.BeatmapSet?.OnlineID ?? 0;
                    if (item.BeatmapSetId <= 0 && setId > 0)
                    {
                        item.BeatmapSetId = setId;
                        changed = true;
                    }

                    if (string.IsNullOrWhiteSpace(item.Artist) && !string.IsNullOrWhiteSpace(bm.Metadata.Artist))
                    {
                        item.Artist = bm.Metadata.Artist;
                        changed = true;
                    }

                    if (string.IsNullOrWhiteSpace(item.Title) && !string.IsNullOrWhiteSpace(bm.Metadata.Title))
                    {
                        item.Title = bm.Metadata.Title;
                        changed = true;
                    }

                    if (string.IsNullOrWhiteSpace(item.Version) && !string.IsNullOrWhiteSpace(bm.DifficultyName))
                    {
                        item.Version = bm.DifficultyName;
                        changed = true;
                    }

                    if (string.IsNullOrWhiteSpace(item.Creator) && !string.IsNullOrWhiteSpace(bm.Metadata.Author.Username))
                    {
                        item.Creator = bm.Metadata.Author.Username;
                        changed = true;
                    }

                    if (item.Stars <= 0 && double.IsFinite(bm.StarRating) && bm.StarRating > 0)
                    {
                        item.Stars = Math.Round(bm.StarRating, 2);
                        changed = true;
                    }

                    if (item.Bpm <= 0 && double.IsFinite(bm.BPM) && bm.BPM > 0)
                    {
                        item.Bpm = Math.Round(bm.BPM, 1);
                        changed = true;
                    }

                    if (item.LengthSeconds <= 0 && bm.Length > 0)
                        item.LengthSeconds = (int)Math.Max(0, bm.Length / 1000.0);

                    if (item.RulesetId == 0 && bm.Ruleset.OnlineID is >= 0 and <= 3)
                        item.RulesetId = bm.Ruleset.OnlineID;

                    if (changed)
                        enrichedCount++;
                }
            });

            return enrichedCount;
        }

        /// <summary>
        /// Recomputes star range, BPM range, 10-bucket SR histogram, and set counts on a collection DTO from its items.
        /// </summary>
        public static void RecomputeCollectionStats(APIToriiCollection collection, IReadOnlyList<APIToriiCollectionItem> items)
        {
            var setIds = items.Where(i => i.BeatmapSetId > 0).Select(i => i.BeatmapSetId).Distinct().ToList();
            var stars = items.Where(i => i.Stars > 0).Select(i => i.Stars).ToList();
            var bpms = items.Where(i => i.Bpm >= 20 && i.Bpm <= 1000).Select(i => i.Bpm).ToList();

            var histogram = new int[10];
            foreach (double sr in stars)
                histogram[Math.Clamp((int)sr, 0, 9)]++;

            collection.BeatmapCount = items.Count;
            collection.BeatmapSetCount = setIds.Count > 0 ? setIds.Count : items.Count;
            collection.MinStars = stars.Count > 0 ? Math.Round(stars.Min(), 2) : 0;
            collection.MaxStars = stars.Count > 0 ? Math.Round(stars.Max(), 2) : 0;
            collection.AvgStars = stars.Count > 0 ? Math.Round(stars.Average(), 2) : 0;
            collection.MinBpm = bpms.Count > 0 ? Math.Round(bpms.Min(), 1) : 0;
            collection.MaxBpm = bpms.Count > 0 ? Math.Round(bpms.Max(), 1) : 0;
            collection.AvgBpm = bpms.Count > 0 ? Math.Round(bpms.Average(), 1) : 0;
            collection.StarHistogram = histogram;
            collection.CoverSetIds = setIds.Take(4).ToArray();
        }

        /// <summary>
        /// Builds a rich list of <see cref="APIToriiCollectionItem"/>s from a local Realm collection for publishing or downloading missing maps.
        /// </summary>
        public List<APIToriiCollectionItem> BuildItemsFromLocalCollection(Guid collectionId, out string collectionName)
        {
            string name = string.Empty;
            var items = new List<APIToriiCollectionItem>();

            realm.Run(r =>
            {
                var coll = r.Find<BeatmapCollection>(collectionId);
                if (coll == null)
                    return;

                name = coll.Name;

                var byMd5 = new Dictionary<string, BeatmapInfo>(StringComparer.OrdinalIgnoreCase);
                foreach (var set in r.All<BeatmapSetInfo>().Where(s => !s.DeletePending))
                {
                    foreach (var bm in set.Beatmaps)
                    {
                        if (!string.IsNullOrEmpty(bm.MD5Hash) && !byMd5.ContainsKey(bm.MD5Hash))
                            byMd5[bm.MD5Hash] = bm;
                    }
                }

                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (string rawHash in coll.BeatmapMD5Hashes)
                {
                    string md5 = (rawHash ?? string.Empty).Trim().ToLowerInvariant();
                    if (string.IsNullOrEmpty(md5) || !seen.Add(md5))
                        continue;

                    if (byMd5.TryGetValue(md5, out var bm))
                    {
                        items.Add(new APIToriiCollectionItem
                        {
                            BeatmapId = Math.Max(0, bm.OnlineID),
                            BeatmapSetId = Math.Max(0, bm.BeatmapSet?.OnlineID ?? 0),
                            Md5Hash = md5,
                            Artist = bm.Metadata.Artist ?? string.Empty,
                            Title = bm.Metadata.Title ?? string.Empty,
                            Version = bm.DifficultyName ?? string.Empty,
                            Creator = bm.Metadata.Author.Username ?? string.Empty,
                            Stars = double.IsFinite(bm.StarRating) && bm.StarRating > 0 ? Math.Round(bm.StarRating, 2) : 0,
                            Bpm = double.IsFinite(bm.BPM) && bm.BPM > 0 ? Math.Round(bm.BPM, 1) : 0,
                            LengthSeconds = (int)Math.Max(0, bm.Length / 1000.0),
                            RulesetId = Math.Clamp(bm.Ruleset.OnlineID, 0, 3),
                        });
                    }
                    else
                    {
                        items.Add(new APIToriiCollectionItem
                        {
                            Md5Hash = md5,
                        });
                    }
                }
            });

            collectionName = name;
            return items;
        }

        /// <summary>
        /// Exports a local collection (or a given collection DTO) to a portable .osdb file inside <c>exports/</c>.
        /// </summary>
        public string ExportCollectionToOsdb(string name, IReadOnlyList<APIToriiCollectionItem> items)
        {
            string safeFile = sanitizeFileName(name);
            if (string.IsNullOrWhiteSpace(safeFile))
                safeFile = "torii-collection";

            var exports = storage.GetStorageForDirectory("exports");
            string fileName = $"{safeFile}.osdb";
            string fullPath = exports.GetFullPath(fileName, createIfNotExisting: true);

            var data = new ExternalCollectionData
            {
                Name = name,
                Beatmaps = items.Select(i => new ExternalCollectionBeatmap
                {
                    BeatmapId = i.BeatmapId,
                    BeatmapSetId = i.BeatmapSetId,
                    Artist = i.Artist,
                    Title = i.Title,
                    Version = i.Version,
                    Creator = i.Creator,
                    Md5Hash = i.Md5Hash,
                    Stars = i.Stars,
                    Bpm = i.Bpm,
                    RulesetId = i.RulesetId,
                }).ToList(),
            };

            using (var fs = File.Create(fullPath))
                ExternalCollectionSerializer.WriteOsdb(fs, new[] { data });

            notifications?.Post(new SimpleNotification
            {
                Text = $"Exported '{name}' ({items.Count} maps) to exports/{fileName} (click to show).",
                Activated = () =>
                {
                    exports.PresentFileExternally(fileName);
                    return true;
                },
            });

            return fullPath;
        }

        /// <summary>
        /// Adds/merges the collection locally in Realm and queues all missing beatmapsets for polite background download.
        /// </summary>
        public void AcquireCollection(string name, IReadOnlyList<APIToriiCollectionItem> items, bool noVideo, long? onlineCollectionId = null)
        {
            // 1. Always add/merge into local Realm immediately so the collection appears in Song Select right away.
            AddOrMergeLocalCollection(name, items.Select(i => i.Md5Hash));

            if (onlineCollectionId.HasValue && onlineCollectionId.Value > 0 && api.IsLoggedIn)
                api.Queue(new RecordToriiCollectionDownloadRequest(onlineCollectionId.Value));

            var owned = BuildOwnedIndex();
            var work = new List<QueuedSetWork>();
            var queuedSetIds = new HashSet<int>();
            var queuedMd5s = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int skippedOwned = 0;

            foreach (var item in items)
            {
                if (owned.Owns(item))
                {
                    skippedOwned++;
                    if (item.BeatmapSetId > 0)
                        setStates[item.BeatmapSetId] = CollectionSetDownloadState.Owned;
                    if (!string.IsNullOrEmpty(item.Md5Hash))
                        hashStates[item.Md5Hash] = CollectionSetDownloadState.Owned;
                    continue;
                }

                if (item.BeatmapSetId > 0)
                {
                    if (!queuedSetIds.Add(item.BeatmapSetId))
                        continue;

                    setStates[item.BeatmapSetId] = CollectionSetDownloadState.Queued;
                    if (!string.IsNullOrEmpty(item.Md5Hash))
                        hashStates[item.Md5Hash] = CollectionSetDownloadState.Queued;
                    setProgress[item.BeatmapSetId] = 0f;
                    work.Add(new QueuedSetWork
                    {
                        BeatmapSetId = item.BeatmapSetId,
                        BeatmapId = item.BeatmapId,
                        Md5Hash = item.Md5Hash,
                        DisplayTitle = formatTitle(item),
                        TargetCollectionName = name,
                    });
                }
                else if (!string.IsNullOrEmpty(item.Md5Hash) || item.BeatmapId > 0)
                {
                    string key = !string.IsNullOrEmpty(item.Md5Hash) ? item.Md5Hash : item.BeatmapId.ToString();
                    if (!queuedMd5s.Add(key))
                        continue;

                    if (!string.IsNullOrEmpty(item.Md5Hash))
                        hashStates[item.Md5Hash] = CollectionSetDownloadState.Queued;

                    work.Add(new QueuedSetWork
                    {
                        BeatmapSetId = 0,
                        BeatmapId = item.BeatmapId,
                        Md5Hash = item.Md5Hash,
                        DisplayTitle = formatTitle(item),
                        TargetCollectionName = name,
                    });
                }
            }

            if (work.Count == 0)
            {
                notifications?.Post(new SimpleNotification
                {
                    Text = $"Added '{name}' to your collections (all {skippedOwned} maps already owned!).",
                });
                notifyStateChanged();
                return;
            }

            startQueue(name, work, noVideo, skippedOwned);
        }

        public void RetryFailed()
        {
            List<QueuedSetWork> retryList;
            lock (failedWork)
            {
                if (failedWork.Count == 0)
                    return;

                retryList = new List<QueuedSetWork>(failedWork);
                failedWork.Clear();
            }

            foreach (var w in retryList)
            {
                w.FailureReason = string.Empty;
                if (w.BeatmapSetId > 0)
                {
                    setStates[w.BeatmapSetId] = CollectionSetDownloadState.Queued;
                    setProgress[w.BeatmapSetId] = 0f;
                }
                if (!string.IsNullOrEmpty(w.Md5Hash))
                    hashStates[w.Md5Hash] = CollectionSetDownloadState.Queued;
            }

            startQueue(ActiveCollectionName, retryList, NoVideo, SkippedOwnedSets);
        }

        public void TogglePause()
        {
            if (!IsActive)
                return;

            IsPaused = !IsPaused;
            if (IsPaused)
                pauseGate.Reset();
            else
                pauseGate.Set();

            CurrentStatusText = IsPaused ? "Paused" : "Resuming...";
            notifyStateChanged();
        }

        public void CancelQueue()
        {
            Interlocked.Increment(ref queueGeneration);
            queueCts?.Cancel();
            pauseGate.Set();
            IsActive = false;
            IsPaused = false;
            CurrentStatusText = "Cancelled";
            notifyStateChanged();
        }

        private void startQueue(string name, List<QueuedSetWork> work, bool noVideo, int skippedOwned)
        {
            int gen = Interlocked.Increment(ref queueGeneration);
            var previousCts = queueCts;
            var cts = queueCts = new CancellationTokenSource();
            previousCts?.Cancel();
            previousCts?.Dispose();
            pauseGate.Set();

            lock (failedWork)
                failedWork.Clear();

            ActiveCollectionName = name;
            NoVideo = noVideo;
            IsActive = true;
            IsPaused = false;
            TotalSets = work.Count;
            CompletedSets = 0;
            FailedSets = 0;
            SkippedOwnedSets = skippedOwned;
            LastFailedReportRelativePath = null;
            LastFailedReportFullPath = null;
            CurrentStatusText = $"Starting {work.Count} beatmapset{(work.Count == 1 ? "" : "s")}...";
            notifyStateChanged();

            var ownedAtStart = BuildOwnedIndex();
            Task.Run(() => runQueueAsync(gen, work, noVideo, ownedAtStart.BeatmapSetIds, cts.Token), cts.Token);
        }

        private async Task runQueueAsync(int gen, List<QueuedSetWork> work, bool noVideo, HashSet<int> ownedSetIds, CancellationToken ct)
        {
            using var semaphore = new SemaphoreSlim(max_concurrent_downloads, max_concurrent_downloads);
            var tasks = new List<Task>();
            var resolvedSetIds = new ConcurrentDictionary<int, byte>();

            try
            {
                foreach (var item in work)
                {
                    if (ct.IsCancellationRequested)
                        break;

                    waitIfPaused(ct);
                    await semaphore.WaitAsync(ct).ConfigureAwait(false);

                    if (ct.IsCancellationRequested)
                    {
                        semaphore.Release();
                        break;
                    }

                    tasks.Add(Task.Run(async () =>
                    {
                        try
                        {
                            await processOneSetAsync(item, noVideo, ownedSetIds, resolvedSetIds, ct).ConfigureAwait(false);
                        }
                        finally
                        {
                            semaphore.Release();
                        }
                    }, ct));

                    await Task.Delay(pacing_delay_ms, ct).ConfigureAwait(false);
                }

                await Task.WhenAll(tasks).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }
            catch (ObjectDisposedException)
            {
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Torii collection download queue encountered an unexpected error.");
            }
            finally
            {
                string? reportRelPath = null;
                string? reportFullPath = null;
                List<QueuedSetWork> failedSnapshot;

                lock (failedWork)
                    failedSnapshot = new List<QueuedSetWork>(failedWork);

                if (!ct.IsCancellationRequested && failedSnapshot.Count > 0)
                    writeFailedReport(ActiveCollectionName, CompletedSets, failedSnapshot, out reportRelPath, out reportFullPath);

                Schedule(() =>
                {
                    if (Volatile.Read(ref queueGeneration) != gen)
                        return;

                    IsActive = false;
                    IsPaused = false;
                    LastFailedReportRelativePath = reportRelPath;
                    LastFailedReportFullPath = reportFullPath;

                    if (!ct.IsCancellationRequested)
                    {
                        CurrentStatusText = FailedSets > 0
                            ? $"Finished: {CompletedSets} downloaded, {FailedSets} unavailable"
                            : $"Completed: {CompletedSets} downloaded";

                        if (FailedSets > 0)
                        {
                            string reportHint = !string.IsNullOrEmpty(reportRelPath)
                                ? $" Saved missing list to {reportRelPath} (click to open)."
                                : string.Empty;

                            string? relPathToOpen = reportRelPath;
                            string? fullPathToCheck = reportFullPath;
                            notifications?.Post(new SimpleNotification
                            {
                                Text = $"Collection '{ActiveCollectionName}': {CompletedSets} downloaded, {FailedSets} unavailable (unsubmitted or removed).{reportHint}",
                                Activated = () =>
                                {
                                    if (!string.IsNullOrEmpty(relPathToOpen) && !string.IsNullOrEmpty(fullPathToCheck) && File.Exists(fullPathToCheck))
                                        storage.PresentFileExternally(relPathToOpen);
                                    return true;
                                },
                            });
                        }
                        else
                        {
                            notifications?.Post(new SimpleNotification
                            {
                                Text = $"Collection '{ActiveCollectionName}': downloaded {CompletedSets} beatmapset{(CompletedSets == 1 ? "" : "s")}!",
                            });
                        }
                    }

                    notifyStateChanged();
                });
            }
        }

        private void writeFailedReport(
            string collectionName,
            int downloadedCount,
            List<QueuedSetWork> failedItems,
            out string? relativePath,
            out string? fullPath)
        {
            relativePath = null;
            fullPath = null;

            try
            {
                string safeName = sanitizeFileName(collectionName);
                if (string.IsNullOrWhiteSpace(safeName))
                    safeName = "Collection";

                var failedDir = storage.GetStorageForDirectory(Path.Combine("Collections", "Failed"));
                string fileName = $"{safeName}_failed.txt";
                string targetFullPath = failedDir.GetFullPath(fileName, createIfNotExisting: true);

                var sb = new System.Text.StringBuilder();
                sb.AppendLine($"Torii Collections - Unavailable Beatmaps Report");
                sb.AppendLine($"Collection: {collectionName}");
                sb.AppendLine($"Generated:  {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
                sb.AppendLine($"Summary:    {downloadedCount} downloaded, {failedItems.Count} unavailable");
                sb.AppendLine(new string('-', 64));
                sb.AppendLine();

                foreach (var group in failedItems.GroupBy(f => string.IsNullOrEmpty(f.FailureReason) ? "Unavailable" : f.FailureReason))
                {
                    sb.AppendLine($"[{group.Key}] ({group.Count()})");
                    foreach (var entry in group)
                    {
                        var parts = new List<string>();
                        if (entry.BeatmapSetId > 0)
                            parts.Add($"set:{entry.BeatmapSetId}");
                        if (entry.BeatmapId > 0)
                            parts.Add($"map:{entry.BeatmapId}");
                        if (!string.IsNullOrWhiteSpace(entry.DisplayTitle))
                            parts.Add(entry.DisplayTitle);
                        if (!string.IsNullOrWhiteSpace(entry.Md5Hash))
                            parts.Add($"md5:{entry.Md5Hash}");

                        sb.AppendLine("  - " + string.Join(" | ", parts));
                    }

                    sb.AppendLine();
                }

                File.WriteAllText(targetFullPath, sb.ToString());
                relativePath = $"Collections/Failed/{fileName}";
                fullPath = targetFullPath;
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Failed to write Torii collection failed beatmaps report.");
            }
        }

        private async Task processOneSetAsync(
            QueuedSetWork item,
            bool noVideo,
            HashSet<int> ownedSetIds,
            ConcurrentDictionary<int, byte> resolvedSetIds,
            CancellationToken ct)
        {
            waitIfPaused(ct);

            // Resolve BeatmapSetId from MD5 / BeatmapId if missing (e.g. imported from collection.db)
            if (item.BeatmapSetId <= 0)
            {
                var lookedUp = await lookupBeatmapAsync(item.BeatmapId, item.Md5Hash, ct).ConfigureAwait(false);
                if (lookedUp != null && lookedUp.OnlineBeatmapSetID > 0)
                {
                    item.BeatmapSetId = lookedUp.OnlineBeatmapSetID;
                    if (lookedUp.BeatmapSet != null && !string.IsNullOrWhiteSpace(lookedUp.BeatmapSet.Title))
                    {
                        item.DisplayTitle = string.IsNullOrWhiteSpace(lookedUp.BeatmapSet.Artist)
                            ? lookedUp.BeatmapSet.Title
                            : $"{lookedUp.BeatmapSet.Artist} - {lookedUp.BeatmapSet.Title}";
                    }
                }
            }

            if (item.BeatmapSetId <= 0)
            {
                item.FailureReason = "Not found on server / unsubmitted";
                recordFailure(item);
                return;
            }

            // Skip if hash lookup resolved to a beatmapset already installed locally or already queued in this batch.
            if (ownedSetIds.Contains(item.BeatmapSetId) || !resolvedSetIds.TryAdd(item.BeatmapSetId, 0))
            {
                setStates[item.BeatmapSetId] = CollectionSetDownloadState.Completed;
                if (!string.IsNullOrEmpty(item.Md5Hash))
                    hashStates[item.Md5Hash] = CollectionSetDownloadState.Completed;

                Schedule(() =>
                {
                    CompletedSets++;
                    notifyStateChanged();
                });
                return;
            }

            setStates[item.BeatmapSetId] = CollectionSetDownloadState.Downloading;
            if (!string.IsNullOrEmpty(item.Md5Hash))
                hashStates[item.Md5Hash] = CollectionSetDownloadState.Downloading;
            setProgress[item.BeatmapSetId] = 0f;

            Schedule(() =>
            {
                CurrentStatusText = $"Downloading {item.DisplayTitle}";
                notifyStateChanged();
            });

            string? downloadedPath = null;
            bool succeeded = false;
            bool importAttempted = false;

            for (int attempt = 0; attempt < 2 && !ct.IsCancellationRequested; attempt++)
            {
                waitIfPaused(ct);
                downloadedPath = await downloadSetArchiveAsync(item.BeatmapSetId, noVideo, ct).ConfigureAwait(false);
                if (!string.IsNullOrEmpty(downloadedPath) && File.Exists(downloadedPath))
                    break;

                if (attempt == 0 && !ct.IsCancellationRequested)
                    await Task.Delay(1800, ct).ConfigureAwait(false);
            }

            if (!string.IsNullOrEmpty(downloadedPath) && File.Exists(downloadedPath) && !ct.IsCancellationRequested)
            {
                importAttempted = true;
                setStates[item.BeatmapSetId] = CollectionSetDownloadState.Importing;
                if (!string.IsNullOrEmpty(item.Md5Hash))
                    hashStates[item.Md5Hash] = CollectionSetDownloadState.Importing;
                setProgress[item.BeatmapSetId] = 0.95f;
                notifyStateChanged();

                try
                {
                    var imported = await beatmapManager.Import(new ImportTask(downloadedPath), cancellationToken: ct).ConfigureAwait(false);
                    if (imported != null)
                    {
                        succeeded = true;

                        // If an item had no MD5 hash initially (only beatmapset_id), bind its imported diffs to the collection.
                        if (string.IsNullOrEmpty(item.Md5Hash) && !string.IsNullOrEmpty(item.TargetCollectionName))
                        {
                            var importedHashes = new List<string>();
                            imported.PerformRead(s =>
                            {
                                foreach (var bm in s.Beatmaps)
                                {
                                    if (!string.IsNullOrEmpty(bm.MD5Hash))
                                        importedHashes.Add(bm.MD5Hash);
                                }
                            });

                            if (importedHashes.Count > 0)
                                AddOrMergeLocalCollection(item.TargetCollectionName, importedHashes);
                        }
                    }
                }
                catch (Exception ex)
                {
                    Logger.Error(ex, $"Failed to import downloaded beatmapset {item.BeatmapSetId} for collection.");
                }
                finally
                {
                    try
                    {
                        if (File.Exists(downloadedPath))
                            File.Delete(downloadedPath);
                    }
                    catch
                    {
                    }
                }
            }

            if (succeeded)
            {
                setStates[item.BeatmapSetId] = CollectionSetDownloadState.Completed;
                if (!string.IsNullOrEmpty(item.Md5Hash))
                    hashStates[item.Md5Hash] = CollectionSetDownloadState.Completed;
                setProgress[item.BeatmapSetId] = 1f;
                Schedule(() =>
                {
                    CompletedSets++;
                    notifyStateChanged();
                });
            }
            else if (!ct.IsCancellationRequested)
            {
                item.FailureReason = importAttempted
                    ? "Import failed (corrupt or unsupported archive)"
                    : "Download unavailable (removed, DMCA, or mirror offline)";
                recordFailure(item);
            }
        }

        private void recordFailure(QueuedSetWork item)
        {
            if (item.BeatmapSetId > 0)
                setStates[item.BeatmapSetId] = CollectionSetDownloadState.Failed;
            if (!string.IsNullOrEmpty(item.Md5Hash))
                hashStates[item.Md5Hash] = CollectionSetDownloadState.Failed;

            lock (failedWork)
                failedWork.Add(item);

            Schedule(() =>
            {
                FailedSets++;
                notifyStateChanged();
            });
        }

        private Task<APIBeatmap?> lookupBeatmapAsync(int beatmapId, string md5Hash, CancellationToken ct)
        {
            var tcs = new TaskCompletionSource<APIBeatmap?>(TaskCreationOptions.RunContinuationsAsynchronously);
            var req = new GetBeatmapRequest(onlineId: beatmapId > 0 ? beatmapId : -1, md5Hash: string.IsNullOrEmpty(md5Hash) ? null : md5Hash);

            using var reg = ct.Register(() =>
            {
                req.Cancel();
                tcs.TrySetResult(null);
            });

            req.Success += res => tcs.TrySetResult(res);
            req.Failure += _ => tcs.TrySetResult(null);
            api.PerformAsync(req);

            return tcs.Task;
        }

        private Task<string?> downloadSetArchiveAsync(int beatmapSetId, bool noVideo, CancellationToken ct)
        {
            var tcs = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
            var stubSet = new APIBeatmapSet { OnlineID = beatmapSetId };
            var req = new DownloadBeatmapSetRequest(stubSet, noVideo);

            using var reg = ct.Register(() =>
            {
                req.Cancel();
                tcs.TrySetResult(null);
            });

            req.DownloadProgressed += p =>
            {
                setProgress[beatmapSetId] = Math.Clamp(p * 0.90f, 0f, 0.90f);
                notifyStateChanged();
            };

            req.Success += filename => tcs.TrySetResult(filename);
            req.Failure += _ => tcs.TrySetResult(null);

            api.PerformAsync(req);
            return tcs.Task;
        }

        private void waitIfPaused(CancellationToken ct)
        {
            try
            {
                if (!pauseGate.IsSet)
                    pauseGate.Wait(ct);
            }
            catch (ObjectDisposedException)
            {
            }
        }

        private void notifyStateChanged() => Schedule(() => StateChanged?.Invoke());

        private static string formatTitle(APIToriiCollectionItem item)
        {
            if (!string.IsNullOrWhiteSpace(item.Artist) && !string.IsNullOrWhiteSpace(item.Title))
                return $"{item.Artist} - {item.Title}";
            if (!string.IsNullOrWhiteSpace(item.Title))
                return item.Title;
            if (item.BeatmapSetId > 0)
                return $"Beatmapset #{item.BeatmapSetId}";
            return !string.IsNullOrEmpty(item.Md5Hash) ? item.Md5Hash.Substring(0, Math.Min(8, item.Md5Hash.Length)) : "Beatmap";
        }

        private static string sanitizeFileName(string raw)
        {
            var invalid = Path.GetInvalidFileNameChars();
            var sb = new System.Text.StringBuilder(raw.Length);
            foreach (char c in raw.Trim())
                sb.Append(invalid.Contains(c) ? '_' : c);
            return sb.ToString().Trim('_', ' ');
        }

        protected override void Dispose(bool isDisposing)
        {
            queueCts?.Cancel();
            queueCts?.Dispose();
            pauseGate.Set();
            pauseGate.Dispose();
            assetCache?.Dispose();
            base.Dispose(isDisposing);
        }
    }
}
