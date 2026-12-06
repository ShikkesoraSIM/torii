// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using osu.Framework.Graphics.Rendering.Dummy;
using osu.Framework.Graphics.Textures;
using osu.Framework.IO.Stores;
using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Game.Online.API.Requests;

namespace osu.Game.Collections
{
    /// <summary>
    /// Fast, lightweight disk + memory cache for Torii Collections:
    /// - Caches MD5 -> beatmap metadata in <c>Collections/Cache/hash-metadata.json</c> so reopening a <c>collection.db</c>
    ///   or switching to Publish needs zero repeated server lookups.
    /// - Caches beatmapset list cover thumbnails on disk in <c>Collections/Cache/covers/{setId}.jpg</c> and serves them
    ///   through the framework's <see cref="LargeTextureStore"/> for leak-free GPU memory management.
    /// </summary>
    internal sealed class ToriiCollectionAssetCache : IDisposable
    {
        private const int max_cached_metadata_entries = 20000;
        private const int max_concurrent_cover_fetches = 6;
        private const string metadata_file_name = "hash-metadata.json";

        private static readonly HttpClient shared_http = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(6),
        };

        private readonly Storage cacheStorage;
        private readonly Storage coversStorage;
        private readonly string apiRoot;
        private readonly LargeTextureStore coverTextureStore;
        private readonly DiskCachedCoverResourceStore coverResourceStore;

        private readonly ConcurrentDictionary<string, APIToriiCollectionItem> metadataByMd5 = new ConcurrentDictionary<string, APIToriiCollectionItem>(StringComparer.OrdinalIgnoreCase);
        private readonly object metadataSaveLock = new object();
        private bool metadataLoaded;
        private int saveScheduled;
        private bool disposed;

        public ToriiCollectionAssetCache(Storage rootStorage, GameHost? host, string apiRoot)
        {
            this.apiRoot = (apiRoot ?? "https://api.toriinova.com").TrimEnd('/');
            cacheStorage = rootStorage.GetStorageForDirectory(Path.Combine("Collections", "Cache"));
            coversStorage = cacheStorage.GetStorageForDirectory("covers");

            coverResourceStore = new DiskCachedCoverResourceStore(coversStorage, this.apiRoot);
            var renderer = host?.Renderer ?? new DummyRenderer();
            var loader = host?.CreateTextureLoaderStore(coverResourceStore) ?? new TextureLoaderStore(coverResourceStore);
            coverTextureStore = new LargeTextureStore(renderer, loader);
        }

        public Texture? GetCoverTexture(int beatmapSetId)
        {
            if (disposed || beatmapSetId <= 0)
                return null;

            return coverTextureStore.Get(beatmapSetId.ToString());
        }

        public int EnrichFromMetadataCache(IList<APIToriiCollectionItem> items)
        {
            if (disposed || items.Count == 0)
                return 0;

            ensureMetadataLoaded();
            if (metadataByMd5.IsEmpty)
                return 0;

            int enriched = 0;

            foreach (var item in items)
            {
                if (string.IsNullOrWhiteSpace(item.Md5Hash))
                    continue;

                if (!string.IsNullOrWhiteSpace(item.Title) && item.BeatmapSetId > 0 && item.Stars > 0)
                    continue;

                if (!metadataByMd5.TryGetValue(item.Md5Hash, out var cached))
                    continue;

                bool changed = false;

                if (item.BeatmapId <= 0 && cached.BeatmapId > 0)
                {
                    item.BeatmapId = cached.BeatmapId;
                    changed = true;
                }

                if (item.BeatmapSetId <= 0 && cached.BeatmapSetId > 0)
                {
                    item.BeatmapSetId = cached.BeatmapSetId;
                    changed = true;
                }

                if (string.IsNullOrWhiteSpace(item.Artist) && !string.IsNullOrWhiteSpace(cached.Artist))
                {
                    item.Artist = cached.Artist;
                    changed = true;
                }

                if (string.IsNullOrWhiteSpace(item.Title) && !string.IsNullOrWhiteSpace(cached.Title))
                {
                    item.Title = cached.Title;
                    changed = true;
                }

                if (string.IsNullOrWhiteSpace(item.Version) && !string.IsNullOrWhiteSpace(cached.Version))
                {
                    item.Version = cached.Version;
                    changed = true;
                }

                if (string.IsNullOrWhiteSpace(item.Creator) && !string.IsNullOrWhiteSpace(cached.Creator))
                {
                    item.Creator = cached.Creator;
                    changed = true;
                }

                if (item.Stars <= 0 && cached.Stars > 0)
                {
                    item.Stars = cached.Stars;
                    changed = true;
                }

                if (item.Bpm <= 0 && cached.Bpm > 0)
                {
                    item.Bpm = cached.Bpm;
                    changed = true;
                }

                if (item.LengthSeconds <= 0 && cached.LengthSeconds > 0)
                    item.LengthSeconds = cached.LengthSeconds;

                if (item.RulesetId == 0 && cached.RulesetId > 0)
                    item.RulesetId = cached.RulesetId;

                if (changed)
                    enriched++;
            }

            return enriched;
        }

        public void StoreMetadata(IEnumerable<APIToriiCollectionItem> items)
        {
            if (disposed)
                return;

            ensureMetadataLoaded();
            bool anyAdded = false;

            foreach (var item in items)
            {
                if (string.IsNullOrWhiteSpace(item.Md5Hash))
                    continue;

                if (string.IsNullOrWhiteSpace(item.Title) && item.BeatmapSetId <= 0)
                    continue;

                string key = item.Md5Hash.Trim().ToLowerInvariant();
                if (metadataByMd5.Count >= max_cached_metadata_entries && !metadataByMd5.ContainsKey(key))
                    continue;

                var copy = new APIToriiCollectionItem
                {
                    BeatmapId = item.BeatmapId,
                    BeatmapSetId = item.BeatmapSetId,
                    Md5Hash = key,
                    Artist = item.Artist,
                    Title = item.Title,
                    Version = item.Version,
                    Creator = item.Creator,
                    Stars = item.Stars,
                    Bpm = item.Bpm,
                    LengthSeconds = item.LengthSeconds,
                    RulesetId = item.RulesetId,
                };

                metadataByMd5[key] = copy;
                anyAdded = true;
            }

            if (anyAdded)
                scheduleMetadataFlush();
        }

        private void ensureMetadataLoaded()
        {
            if (metadataLoaded)
                return;

            lock (metadataSaveLock)
            {
                if (metadataLoaded)
                    return;

                metadataLoaded = true;

                try
                {
                    string path = cacheStorage.GetFullPath(metadata_file_name);
                    if (!File.Exists(path))
                        return;

                    string json = File.ReadAllText(path);
                    var list = JsonConvert.DeserializeObject<List<APIToriiCollectionItem>>(json);
                    if (list == null)
                        return;

                    foreach (var entry in list)
                    {
                        if (!string.IsNullOrWhiteSpace(entry.Md5Hash))
                            metadataByMd5[entry.Md5Hash.Trim().ToLowerInvariant()] = entry;
                    }
                }
                catch (Exception ex)
                {
                    Logger.Log($"Torii collection metadata cache could not be read (will rebuild): {ex.Message}");
                }
            }
        }

        private void scheduleMetadataFlush()
        {
            if (Interlocked.CompareExchange(ref saveScheduled, 1, 0) != 0)
                return;

            Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(1200).ConfigureAwait(false);
                    if (disposed)
                        return;

                    flushMetadataToDisk();
                }
                finally
                {
                    Interlocked.Exchange(ref saveScheduled, 0);
                }
            });
        }

        private void flushMetadataToDisk()
        {
            lock (metadataSaveLock)
            {
                try
                {
                    var snapshot = metadataByMd5.Values.Take(max_cached_metadata_entries).ToList();
                    string targetPath = cacheStorage.GetFullPath(metadata_file_name, createIfNotExisting: true);
                    string tmpPath = targetPath + ".tmp";
                    File.WriteAllText(tmpPath, JsonConvert.SerializeObject(snapshot));
                    File.Move(tmpPath, targetPath, overwrite: true);
                }
                catch (Exception ex)
                {
                    Logger.Log($"Torii collection metadata cache flush skipped: {ex.Message}");
                }
            }
        }

        public void Dispose()
        {
            if (disposed)
                return;

            disposed = true;
            coverTextureStore.Dispose();
            coverResourceStore.Dispose();
        }

        private sealed class DiskCachedCoverResourceStore : IResourceStore<byte[]>
        {
            private readonly Storage coversStorage;
            private readonly string apiRoot;
            private readonly SemaphoreSlim fetchGate = new SemaphoreSlim(max_concurrent_cover_fetches, max_concurrent_cover_fetches);
            private readonly ConcurrentDictionary<int, byte> failedSetIds = new ConcurrentDictionary<int, byte>();
            private bool disposed;

            public DiskCachedCoverResourceStore(Storage coversStorage, string apiRoot)
            {
                this.coversStorage = coversStorage;
                this.apiRoot = apiRoot;
            }

            public byte[]? Get(string name) => GetAsync(name).GetAwaiter().GetResult();

            public async Task<byte[]?> GetAsync(string name, CancellationToken cancellationToken = default)
            {
                if (disposed || !int.TryParse(name, out int setId) || setId <= 0)
                    return null;

                string fileName = $"{setId}.jpg";

                try
                {
                    string fullPath = coversStorage.GetFullPath(fileName);
                    if (File.Exists(fullPath))
                    {
                        byte[] diskBytes = await File.ReadAllBytesAsync(fullPath, cancellationToken).ConfigureAwait(false);
                        if (diskBytes.Length > 256)
                            return diskBytes;
                    }
                }
                catch
                {
                }

                if (failedSetIds.ContainsKey(setId))
                    return null;

                bool acquired = false;
                try
                {
                    await fetchGate.WaitAsync(cancellationToken).ConfigureAwait(false);
                    acquired = true;

                    if (disposed || failedSetIds.ContainsKey(setId))
                        return null;

                    string url = $"{apiRoot}/api/v2/beatmapsets/{setId}/covers/list.jpg";
                    using var resp = await shared_http.GetAsync(url, cancellationToken).ConfigureAwait(false);
                    if (!resp.IsSuccessStatusCode)
                    {
                        failedSetIds[setId] = 0;
                        return null;
                    }

                    byte[] bytes = await resp.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
                    if (bytes.Length <= 256)
                    {
                        failedSetIds[setId] = 0;
                        return null;
                    }

                    try
                    {
                        string targetPath = coversStorage.GetFullPath(fileName, createIfNotExisting: true);
                        string tmpPath = targetPath + "." + Environment.CurrentManagedThreadId + ".tmp";
                        await File.WriteAllBytesAsync(tmpPath, bytes, cancellationToken).ConfigureAwait(false);
                        File.Move(tmpPath, targetPath, overwrite: true);
                    }
                    catch
                    {
                    }

                    return bytes;
                }
                catch
                {
                    failedSetIds[setId] = 0;
                    return null;
                }
                finally
                {
                    if (acquired)
                        fetchGate.Release();
                }
            }

            public Stream? GetStream(string name)
            {
                byte[]? data = Get(name);
                return data != null ? new MemoryStream(data, writable: false) : null;
            }

            public IEnumerable<string> GetAvailableResources() => Enumerable.Empty<string>();

            public void Dispose()
            {
                if (disposed)
                    return;

                disposed = true;
                fetchGate.Dispose();
            }
        }
    }
}
