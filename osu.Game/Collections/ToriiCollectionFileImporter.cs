// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using osu.Framework.Logging;
using osu.Game.Database;
using osu.Game.Online.API.Requests;
using osu.Game.Overlays.Notifications;

namespace osu.Game.Collections
{
    /// <summary>
    /// Handles drag-and-drop import of portable .osdb and collection.db files straight into Torii Collections.
    /// </summary>
    public sealed class ToriiCollectionFileImporter : ICanAcceptFiles
    {
        public IEnumerable<string> HandledExtensions => new[] { ".osdb", ".db" };

        private readonly Func<ToriiCollectionDownloadManager?> getDownloadManager;
        private readonly Action<List<APIToriiCollection>> onImportedCollections;
        private readonly Action<Notification>? postNotification;

        public ToriiCollectionFileImporter(
            Func<ToriiCollectionDownloadManager?> getDownloadManager,
            Action<List<APIToriiCollection>> onImportedCollections,
            Action<Notification>? postNotification)
        {
            this.getDownloadManager = getDownloadManager;
            this.onImportedCollections = onImportedCollections;
            this.postNotification = postNotification;
        }

        public Task Import(params string[] paths) => Import(paths.Select(p => new ImportTask(p)).ToArray());

        public Task Import(ImportTask[] tasks, ImportParameters parameters = default)
        {
            var imported = new List<APIToriiCollection>();
            var manager = getDownloadManager();

            foreach (var task in tasks)
            {
                string path = task.Path;
                if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                    continue;

                string ext = Path.GetExtension(path).ToLowerInvariant();
                string fileName = Path.GetFileName(path);

                // For generic .db files, only claim collection databases so unrelated .db files are never hijacked.
                if (ext == ".db" && !fileName.Contains("collection", StringComparison.OrdinalIgnoreCase))
                    continue;

                try
                {
                    var collections = ExternalCollectionSerializer.ReadFile(path);

                    foreach (var extColl in collections)
                    {
                        var apiItems = extColl.Beatmaps.Select(b => new APIToriiCollectionItem
                        {
                            BeatmapId = b.BeatmapId,
                            BeatmapSetId = b.BeatmapSetId,
                            Md5Hash = b.Md5Hash,
                            Artist = b.Artist,
                            Title = b.Title,
                            Version = b.Version,
                            Creator = b.Creator,
                            Stars = b.Stars,
                            Bpm = b.Bpm,
                            RulesetId = b.RulesetId,
                        }).ToList();

                        manager?.AddOrMergeLocalCollection(extColl.Name, apiItems.Select(i => i.Md5Hash));
                        manager?.EnrichItemsFromLocalRealm(apiItems);
                        manager?.EnrichItemsFromCache(apiItems);

                        var collDto = new APIToriiCollection
                        {
                            Id = 0,
                            Name = extColl.Name,
                            Description = $"Imported from {fileName}",
                            AuthorUsername = "Local Import",
                            Ruleset = "osu",
                            Items = apiItems,
                        };
                        ToriiCollectionDownloadManager.RecomputeCollectionStats(collDto, apiItems);
                        imported.Add(collDto);
                    }
                }
                catch (Exception ex)
                {
                    Logger.Error(ex, $"Failed to import collection file '{fileName}'.");
                    postNotification?.Invoke(new SimpleErrorNotification
                    {
                        Text = $"Could not read collection file '{fileName}': {ex.Message}",
                    });
                }
            }

            if (imported.Count > 0)
            {
                postNotification?.Invoke(new SimpleNotification
                {
                    Text = imported.Count == 1
                        ? $"Imported collection '{imported[0].Name}' ({imported[0].BeatmapCount} maps). Ready to download missing beatmaps!"
                        : $"Imported {imported.Count} collections. Ready to download missing beatmaps!",
                });

                onImportedCollections(imported);
            }
            else if (tasks.Length > 0)
            {
                postNotification?.Invoke(new SimpleNotification
                {
                    Text = "No collections were found inside that file.",
                });
            }

            return Task.CompletedTask;
        }
    }
}
