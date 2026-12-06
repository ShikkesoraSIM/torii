// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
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
    /// - Caches MD5 -> beatmap metadata in <c>Collections/Cache/hash-metadata.json</c>.
    /// - Caches square list cover thumbnails on disk in <c>Collections/Cache/covers/{setId}.jpg</c>.
    /// - Caches widescreen collection banners (both beatmapset <c>cover.jpg</c> and custom uploaded banners)
    ///   in <c>Collections/Cache/banners/</c> and serves everything through the framework's <see cref="LargeTextureStore"/>.
    /// </summary>
    internal sealed class ToriiCollectionAssetCache : IDisposable
    {
        private const int max_cached_metadata_entries = 20000;
        private const int max_concurrent_fetches = 6;
        private const string metadata_file_name = "hash-metadata.json";

        private static readonly HttpClient shared_http = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(8),
        };

        private readonly Storage cacheStorage;
        private readonly Storage coversStorage;
        private readonly Storage bannersStorage;
        private readonly string apiRoot;
        private readonly LargeTextureStore coverTextureStore;
        private readonly DiskCachedCoverResourceStore coverResourceStore;
        private readonly LargeTextureStore bannerTextureStore;
        private readonly DiskCachedBannerResourceStore bannerResourceStore;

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
            bannersStorage = cacheStorage.GetStorageForDirectory("banners");

            var renderer = host?.Renderer ?? new DummyRenderer();

            coverResourceStore = new DiskCachedCoverResourceStore(coversStorage, this.apiRoot);
            var coverLoader = host?.CreateTextureLoaderStore(coverResourceStore) ?? new TextureLoaderStore(coverResourceStore);
            coverTextureStore = new LargeTextureStore(renderer, coverLoader);

            bannerResourceStore = new DiskCachedBannerResourceStore(bannersStorage, this.apiRoot);
            var bannerLoader = host?.CreateTextureLoaderStore(bannerResourceStore) ?? new TextureLoaderStore(bannerResourceStore);
            bannerTextureStore = new LargeTextureStore(renderer, bannerLoader);
        }

        public Texture? GetCoverTexture(int beatmapSetId)
        {
            if (disposed || beatmapSetId <= 0)
                return null;

            return coverTextureStore.Get(beatmapSetId.ToString());
        }

        public Texture? GetBannerTexture(string? bannerUrl, int fallbackBeatmapSetId, string? localFilePath = null)
        {
            if (disposed)
                return null;

            if (!string.IsNullOrWhiteSpace(localFilePath) && File.Exists(localFilePath))
            {
                long ticks = 0;
                try { ticks = File.GetLastWriteTimeUtc(localFilePath).Ticks; }
                catch { }
                return bannerTextureStore.Get($"f:{ticks}:{localFilePath}");
            }

            if (!string.IsNullOrWhiteSpace(bannerUrl))
            {
                string trimmed = bannerUrl.Trim();
                if (trimmed.StartsWith("/", StringComparison.Ordinal))
                    trimmed = apiRoot + trimmed;
                return bannerTextureStore.Get("u:" + trimmed);
            }

            if (fallbackBeatmapSetId > 0)
                return bannerTextureStore.Get("s:" + fallbackBeatmapSetId);

            return null;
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

                if (item.BeatmapId <= 0 && cached.BeatmapId > 0) { item.BeatmapId = cached.BeatmapId; changed = true; }
                if (item.BeatmapSetId <= 0 && cached.BeatmapSetId > 0) { item.BeatmapSetId = cached.BeatmapSetId; changed = true; }
                if (string.IsNullOrWhiteSpace(item.Artist) && !string.IsNullOrWhiteSpace(cached.Artist)) { item.Artist = cached.Artist; changed = true; }
                if (string.IsNullOrWhiteSpace(item.Title) && !string.IsNullOrWhiteSpace(cached.Title)) { item.Title = cached.Title; changed = true; }
                if (string.IsNullOrWhiteSpace(item.Version) && !string.IsNullOrWhiteSpace(cached.Version)) { item.Version = cached.Version; changed = true; }
                if (string.IsNullOrWhiteSpace(item.Creator) && !string.IsNullOrWhiteSpace(cached.Creator)) { item.Creator = cached.Creator; changed = true; }
                if (item.Stars <= 0 && cached.Stars > 0) { item.Stars = cached.Stars; changed = true; }
                if (item.Bpm <= 0 && cached.Bpm > 0) { item.Bpm = cached.Bpm; changed = true; }
                if (item.LengthSeconds <= 0 && cached.LengthSeconds > 0) item.LengthSeconds = cached.LengthSeconds;
                if (item.RulesetId == 0 && cached.RulesetId > 0) item.RulesetId = cached.RulesetId;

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

                metadataByMd5[key] = new APIToriiCollectionItem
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
            bannerTextureStore.Dispose();
            bannerResourceStore.Dispose();
        }

        private sealed class DiskCachedCoverResourceStore : IResourceStore<byte[]>
        {
            private static readonly TimeSpan retry_cooldown = TimeSpan.FromSeconds(30);

            private readonly Storage coversStorage;
            private readonly string apiRoot;
            private readonly SemaphoreSlim fetchGate = new SemaphoreSlim(max_concurrent_fetches, max_concurrent_fetches);
            private readonly ConcurrentDictionary<int, DateTime> failedSetCooldown = new ConcurrentDictionary<int, DateTime>();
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

                if (failedSetCooldown.TryGetValue(setId, out var retryAfter) && DateTime.UtcNow < retryAfter)
                    return null;

                bool acquired = false;
                try
                {
                    await fetchGate.WaitAsync(cancellationToken).ConfigureAwait(false);
                    acquired = true;

                    if (disposed || (failedSetCooldown.TryGetValue(setId, out retryAfter) && DateTime.UtcNow < retryAfter))
                        return null;

                    string url = $"{apiRoot}/api/v2/beatmapsets/{setId}/covers/list.jpg";
                    using var resp = await shared_http.GetAsync(url, cancellationToken).ConfigureAwait(false);
                    if (!resp.IsSuccessStatusCode)
                    {
                        failedSetCooldown[setId] = DateTime.UtcNow + retry_cooldown;
                        return null;
                    }

                    byte[] bytes = await resp.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
                    if (bytes.Length <= 256)
                    {
                        failedSetCooldown[setId] = DateTime.UtcNow + retry_cooldown;
                        return null;
                    }

                    failedSetCooldown.TryRemove(setId, out _);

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
                    failedSetCooldown[setId] = DateTime.UtcNow + retry_cooldown;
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

        private sealed class DiskCachedBannerResourceStore : IResourceStore<byte[]>
        {
            private static readonly TimeSpan retry_cooldown = TimeSpan.FromSeconds(30);

            private readonly Storage bannersStorage;
            private readonly string apiRoot;
            private readonly SemaphoreSlim fetchGate = new SemaphoreSlim(max_concurrent_fetches, max_concurrent_fetches);
            private readonly ConcurrentDictionary<string, DateTime> failedKeyCooldown = new ConcurrentDictionary<string, DateTime>(StringComparer.Ordinal);
            private bool disposed;

            public DiskCachedBannerResourceStore(Storage bannersStorage, string apiRoot)
            {
                this.bannersStorage = bannersStorage;
                this.apiRoot = apiRoot;
            }

            public byte[]? Get(string name) => GetAsync(name).GetAwaiter().GetResult();

            public async Task<byte[]?> GetAsync(string name, CancellationToken cancellationToken = default)
            {
                if (disposed || string.IsNullOrWhiteSpace(name))
                    return null;

                // Local file preview (before uploading custom banner). Format: "f:{ticks}:{fullPath}"
                if (name.StartsWith("f:", StringComparison.Ordinal))
                {
                    int sep = name.IndexOf(':', 2);
                    string localPath = sep > 2 ? name.Substring(sep + 1) : name.Substring(2);
                    try
                    {
                        if (File.Exists(localPath))
                            return await File.ReadAllBytesAsync(localPath, cancellationToken).ConfigureAwait(false);
                    }
                    catch
                    {
                    }

                    return null;
                }

                string url;
                string cacheFileName;

                if (name.StartsWith("s:", StringComparison.Ordinal))
                {
                    if (!int.TryParse(name.Substring(2), out int setId) || setId <= 0)
                        return null;
                    url = $"{apiRoot}/api/v2/beatmapsets/{setId}/covers/cover.jpg";
                    cacheFileName = $"set_{setId}.jpg";
                }
                else if (name.StartsWith("u:", StringComparison.Ordinal))
                {
                    url = name.Substring(2);
                    byte[] hashBytes = SHA256.HashData(Encoding.UTF8.GetBytes(url));
                    string hex = Convert.ToHexString(hashBytes).Substring(0, 16).ToLowerInvariant();
                    cacheFileName = $"custom_{hex}.img";
                }
                else
                {
                    return null;
                }

                try
                {
                    string fullPath = bannersStorage.GetFullPath(cacheFileName);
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

                if (failedKeyCooldown.TryGetValue(name, out var retryAfter) && DateTime.UtcNow < retryAfter)
                    return null;

                bool acquired = false;
                try
                {
                    await fetchGate.WaitAsync(cancellationToken).ConfigureAwait(false);
                    acquired = true;

                    if (disposed || (failedKeyCooldown.TryGetValue(name, out retryAfter) && DateTime.UtcNow < retryAfter))
                        return null;

                    using var resp = await shared_http.GetAsync(url, cancellationToken).ConfigureAwait(false);
                    if (!resp.IsSuccessStatusCode)
                    {
                        failedKeyCooldown[name] = DateTime.UtcNow + retry_cooldown;
                        return null;
                    }

                    byte[] bytes = await resp.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
                    if (bytes.Length <= 256)
                    {
                        failedKeyCooldown[name] = DateTime.UtcNow + retry_cooldown;
                        return null;
                    }

                    failedKeyCooldown.TryRemove(name, out _);

                    try
                    {
                        string targetPath = bannersStorage.GetFullPath(cacheFileName, createIfNotExisting: true);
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
                    failedKeyCooldown[name] = DateTime.UtcNow + retry_cooldown;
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
