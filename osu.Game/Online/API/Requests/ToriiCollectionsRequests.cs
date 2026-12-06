// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net.Http;
using Newtonsoft.Json;
using osu.Framework.IO.Network;

namespace osu.Game.Online.API.Requests
{
    public class APIToriiCollectionItem
    {
        [JsonProperty("beatmap_id")]
        public int BeatmapId { get; set; }

        [JsonProperty("beatmapset_id")]
        public int BeatmapSetId { get; set; }

        [JsonProperty("md5_hash")]
        public string Md5Hash { get; set; } = string.Empty;

        [JsonProperty("artist")]
        public string Artist { get; set; } = string.Empty;

        [JsonProperty("title")]
        public string Title { get; set; } = string.Empty;

        [JsonProperty("version")]
        public string Version { get; set; } = string.Empty;

        [JsonProperty("creator")]
        public string Creator { get; set; } = string.Empty;

        [JsonProperty("stars")]
        public double Stars { get; set; }

        [JsonProperty("bpm")]
        public double Bpm { get; set; }

        [JsonProperty("length_seconds")]
        public int LengthSeconds { get; set; }

        [JsonProperty("ruleset_id")]
        public int RulesetId { get; set; }
    }

    public class APIToriiCollection
    {
        [JsonProperty("id")]
        public long Id { get; set; }

        [JsonProperty("name")]
        public string Name { get; set; } = string.Empty;

        [JsonProperty("description")]
        public string Description { get; set; } = string.Empty;

        [JsonProperty("author_id")]
        public long AuthorId { get; set; }

        [JsonProperty("author_username")]
        public string AuthorUsername { get; set; } = string.Empty;

        [JsonProperty("ruleset")]
        public string Ruleset { get; set; } = "osu";

        [JsonProperty("tags")]
        public List<string> Tags { get; set; } = new List<string>();

        [JsonProperty("beatmap_count")]
        public int BeatmapCount { get; set; }

        [JsonProperty("beatmapset_count")]
        public int BeatmapSetCount { get; set; }

        [JsonProperty("min_stars")]
        public double MinStars { get; set; }

        [JsonProperty("max_stars")]
        public double MaxStars { get; set; }

        [JsonProperty("avg_stars")]
        public double AvgStars { get; set; }

        [JsonProperty("min_bpm")]
        public double MinBpm { get; set; }

        [JsonProperty("max_bpm")]
        public double MaxBpm { get; set; }

        [JsonProperty("avg_bpm")]
        public double AvgBpm { get; set; }

        [JsonProperty("star_histogram")]
        public int[] StarHistogram { get; set; } = Array.Empty<int>();

        [JsonProperty("cover_set_ids")]
        public int[] CoverSetIds { get; set; } = Array.Empty<int>();

        [JsonProperty("banner_url")]
        public string BannerUrl { get; set; } = string.Empty;

        [JsonProperty("downloads")]
        public int Downloads { get; set; }

        [JsonProperty("likes_count")]
        public int LikesCount { get; set; }

        [JsonProperty("liked_by_me")]
        public bool LikedByMe { get; set; }

        [JsonProperty("is_featured")]
        public bool IsFeatured { get; set; }

        [JsonProperty("created_at")]
        public string? CreatedAt { get; set; }

        [JsonProperty("updated_at")]
        public string? UpdatedAt { get; set; }

        [JsonProperty("items")]
        public List<APIToriiCollectionItem>? Items { get; set; }
    }

    public class APIToriiCollectionListResponse
    {
        [JsonProperty("collections")]
        public List<APIToriiCollection> Collections { get; set; } = new List<APIToriiCollection>();

        [JsonProperty("total")]
        public int Total { get; set; }

        [JsonProperty("page")]
        public int Page { get; set; }

        [JsonProperty("limit")]
        public int Limit { get; set; }

        [JsonProperty("preset_tags")]
        public List<string> PresetTags { get; set; } = new List<string>();
    }

    public class APIToriiCollectionLikeResponse
    {
        [JsonProperty("id")]
        public long Id { get; set; }

        [JsonProperty("liked")]
        public bool Liked { get; set; }

        [JsonProperty("likes_count")]
        public int LikesCount { get; set; }
    }

    public class APIToriiCollectionDownloadResponse
    {
        [JsonProperty("id")]
        public long Id { get; set; }

        [JsonProperty("downloads")]
        public int Downloads { get; set; }
    }

    public class APIToriiCollectionDeleteResponse
    {
        [JsonProperty("deleted")]
        public bool Deleted { get; set; }

        [JsonProperty("id")]
        public long Id { get; set; }
    }

    public class APIToriiResolveHashesResponse
    {
        [JsonProperty("items")]
        public List<APIToriiCollectionItem> Items { get; set; } = new List<APIToriiCollectionItem>();

        [JsonProperty("resolved")]
        public int Resolved { get; set; }

        [JsonProperty("requested")]
        public int Requested { get; set; }
    }

    public class APIToriiUploadBannerResponse
    {
        [JsonProperty("banner_url")]
        public string BannerUrl { get; set; } = string.Empty;
    }

    public class GetToriiCollectionsRequest : APIRequest<APIToriiCollectionListResponse>
    {
        public string? Query { get; init; }
        public string? Ruleset { get; init; }
        public string? Tag { get; init; }
        public string Sort { get; init; } = "popular";
        public bool Mine { get; init; }
        public int Page { get; init; } = 1;
        public int Limit { get; init; } = 24;

        protected override WebRequest CreateWebRequest()
        {
            var req = base.CreateWebRequest();
            if (!string.IsNullOrWhiteSpace(Query))
                req.AddParameter("q", Query.Trim());
            if (!string.IsNullOrWhiteSpace(Ruleset) && Ruleset != "all")
                req.AddParameter("ruleset", Ruleset);
            if (!string.IsNullOrWhiteSpace(Tag))
                req.AddParameter("tag", Tag);
            if (!string.IsNullOrWhiteSpace(Sort))
                req.AddParameter("sort", Sort);
            if (Mine)
                req.AddParameter("mine", "true");
            req.AddParameter("page", Page.ToString(CultureInfo.InvariantCulture));
            req.AddParameter("limit", Limit.ToString(CultureInfo.InvariantCulture));
            return req;
        }

        protected override string Target => @"torii/collections";
    }

    public class GetToriiCollectionDetailRequest : APIRequest<APIToriiCollection>
    {
        private readonly long collectionId;

        public GetToriiCollectionDetailRequest(long collectionId)
        {
            this.collectionId = collectionId;
        }

        protected override string Target => $@"torii/collections/{collectionId}";
    }

    public class CreateToriiCollectionRequest : APIRequest<APIToriiCollection>
    {
        private readonly string name;
        private readonly string description;
        private readonly string? ruleset;
        private readonly IReadOnlyList<string> tags;
        private readonly IReadOnlyList<APIToriiCollectionItem> items;
        private readonly string? bannerUrl;

        public override bool AllowConcurrentExecution => false;

        public CreateToriiCollectionRequest(
            string name,
            string description,
            IReadOnlyList<string> tags,
            IReadOnlyList<APIToriiCollectionItem> items,
            string? ruleset = null,
            string? bannerUrl = null)
        {
            this.name = name;
            this.description = description;
            this.tags = tags;
            this.items = items;
            this.ruleset = ruleset;
            this.bannerUrl = bannerUrl;
        }

        protected override WebRequest CreateWebRequest()
        {
            var req = base.CreateWebRequest();
            req.Method = HttpMethod.Post;
            req.ContentType = @"application/json";
            req.AddRaw(JsonConvert.SerializeObject(new
            {
                name,
                description,
                ruleset,
                tags,
                banner_url = bannerUrl,
                items,
            }));
            return req;
        }

        protected override string Target => @"torii/collections";
    }

    public class UpdateToriiCollectionRequest : APIRequest<APIToriiCollection>
    {
        private readonly long collectionId;
        private readonly string? name;
        private readonly string? description;
        private readonly IReadOnlyList<string>? tags;
        private readonly IReadOnlyList<APIToriiCollectionItem>? items;
        private readonly string? bannerUrl;

        public override bool AllowConcurrentExecution => false;

        public UpdateToriiCollectionRequest(
            long collectionId,
            string? name = null,
            string? description = null,
            IReadOnlyList<string>? tags = null,
            IReadOnlyList<APIToriiCollectionItem>? items = null,
            string? bannerUrl = null)
        {
            this.collectionId = collectionId;
            this.name = name;
            this.description = description;
            this.tags = tags;
            this.items = items;
            this.bannerUrl = bannerUrl;
        }

        protected override WebRequest CreateWebRequest()
        {
            var req = base.CreateWebRequest();
            req.Method = HttpMethod.Put;
            req.ContentType = @"application/json";
            req.AddRaw(JsonConvert.SerializeObject(new
            {
                name,
                description,
                tags,
                banner_url = bannerUrl,
                items,
            }));
            return req;
        }

        protected override string Target => $@"torii/collections/{collectionId}";
    }

    public class UploadToriiCollectionBannerRequest : APIRequest<APIToriiUploadBannerResponse>
    {
        private readonly string filePath;

        public override bool AllowConcurrentExecution => false;

        public UploadToriiCollectionBannerRequest(string filePath)
        {
            this.filePath = filePath;
        }

        protected override WebRequest CreateWebRequest()
        {
            var req = base.CreateWebRequest();
            req.Method = HttpMethod.Post;
            req.AddFile("file", File.ReadAllBytes(filePath), Path.GetFileName(filePath));
            return req;
        }

        protected override string Target => @"torii/collections/banner";
    }

    public class DeleteToriiCollectionRequest : APIRequest<APIToriiCollectionDeleteResponse>
    {
        private readonly long collectionId;

        public override bool AllowConcurrentExecution => false;

        public DeleteToriiCollectionRequest(long collectionId)
        {
            this.collectionId = collectionId;
        }

        protected override WebRequest CreateWebRequest()
        {
            var req = base.CreateWebRequest();
            req.Method = HttpMethod.Delete;
            return req;
        }

        protected override string Target => $@"torii/collections/{collectionId}";
    }

    public class ToggleToriiCollectionLikeRequest : APIRequest<APIToriiCollectionLikeResponse>
    {
        private readonly long collectionId;

        public ToggleToriiCollectionLikeRequest(long collectionId)
        {
            this.collectionId = collectionId;
        }

        protected override WebRequest CreateWebRequest()
        {
            var req = base.CreateWebRequest();
            req.Method = HttpMethod.Post;
            return req;
        }

        protected override string Target => $@"torii/collections/{collectionId}/like";
    }

    public class RecordToriiCollectionDownloadRequest : APIRequest<APIToriiCollectionDownloadResponse>
    {
        private readonly long collectionId;

        public RecordToriiCollectionDownloadRequest(long collectionId)
        {
            this.collectionId = collectionId;
        }

        protected override WebRequest CreateWebRequest()
        {
            var req = base.CreateWebRequest();
            req.Method = HttpMethod.Post;
            return req;
        }

        protected override string Target => $@"torii/collections/{collectionId}/download";
    }

    public class ResolveToriiCollectionHashesRequest : APIRequest<APIToriiResolveHashesResponse>
    {
        private readonly IReadOnlyList<string> hashes;

        public ResolveToriiCollectionHashesRequest(IReadOnlyList<string> hashes)
        {
            this.hashes = hashes;
        }

        protected override WebRequest CreateWebRequest()
        {
            var req = base.CreateWebRequest();
            req.Method = HttpMethod.Post;
            req.ContentType = @"application/json";
            req.AddRaw(JsonConvert.SerializeObject(new { hashes }));
            return req;
        }

        protected override string Target => @"torii/collections/resolve-hashes";
    }
}
