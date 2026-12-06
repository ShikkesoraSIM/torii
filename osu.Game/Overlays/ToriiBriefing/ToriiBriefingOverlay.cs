// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

#nullable disable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using osu.Framework.Allocation;
using osu.Framework.Bindables;
using osu.Framework.Extensions.Color4Extensions;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Input.Events;
using osu.Framework.Logging;
using osu.Framework.Platform;
using osu.Game.Configuration;
using osu.Game.Graphics.Containers;
using osu.Game.IO.Serialization;
using osu.Game.Online.API;
using osu.Game.Online.API.Requests;
using osu.Game.Online.API.Requests.Responses;
using osu.Game.Online.Chat;
using osu.Game.Rulesets;
using osuTK.Graphics;

namespace osu.Game.Overlays.ToriiBriefing
{
    /// <summary>
    /// Post-login welcome overlay that summarises the changes the user
    /// missed since their previous session: rank/pp movement, recalcs,
    /// unread chat, dojo radar events.
    /// </summary>
    public partial class ToriiBriefingOverlay : OsuFocusedOverlayContainer
    {
        private const string snapshot_filename = @"briefing-state.json";
        private const string last_briefing_filename = @"last-briefing.json";

        private readonly ChannelManager channelManager;
        private readonly HashSet<string> shownThisSession = new HashSet<string>();
        private readonly HashSet<string> pendingThisSession = new HashSet<string>();
        private readonly IBindable<APIState> apiState = new Bindable<APIState>();
        private readonly IBindable<APIUser> localUser = new Bindable<APIUser>();
        private int latestBriefingRequestId;

        private IAPIProvider api;
        private RulesetStore rulesets;
        private Storage briefingStorage;
        private BriefingWelcomePanel panel;
        private BriefingPayload displayedPayload;

        [Resolved(canBeNull: true)]
        private OsuConfigManager config { get; set; }

        private bool reducedMotion => config?.Get<bool>(OsuSetting.CosmeticsReducedMotion) ?? false;

        protected override string PopInSampleName => @"UI/overlay-big-pop-in";
        protected override string PopOutSampleName => @"UI/overlay-big-pop-out";

        public override bool BlockScreenWideMouse => true;

        public ToriiBriefingOverlay(ChannelManager channelManager)
        {
            this.channelManager = channelManager;
            RelativeSizeAxes = Axes.Both;
            Alpha = 0;
        }

        [BackgroundDependencyLoader]
        private void load(IAPIProvider api, RulesetStore rulesets, Storage storage, OsuGame game)
        {
            this.api = api;
            this.rulesets = rulesets;
            briefingStorage = storage.GetStorageForDirectory(@"torii");
            InternalChildren = new Drawable[]
            {
                new DismissBackdrop(Hide),
                panel = new BriefingWelcomePanel(Hide, beatmapId =>
                {
                    Hide();
                    game.ShowBeatmap(beatmapId);
                }),
            };
        }

        protected override void LoadComplete()
        {
            base.LoadComplete();

            apiState.BindTo(api.State);
            localUser.BindTo(api.LocalUser);

            apiState.BindValueChanged(_ => queueBriefingIfReady(), true);
            localUser.BindValueChanged(_ => queueBriefingIfReady(), true);

            // Login restoration can complete before this overlay is fully loaded, depending on startup timing.
            // A few cheap retries make the briefing resilient without polling forever.
            Scheduler.AddDelayed(queueBriefingIfReady, 500);
            Scheduler.AddDelayed(queueBriefingIfReady, 2500);
            Scheduler.AddDelayed(queueBriefingIfReady, 7000);
        }

        private void queueBriefingIfReady()
        {
            if (!api.IsLoggedIn || apiState.Value != APIState.Online || localUser.Value?.Id <= 1)
                return;

            var user = localUser.Value;
            var ruleset = getCurrentRuleset(user);
            string variant = ToriiPpVariantState.UsePpDevVariant ? "pp_dev" : "stable";
            string sessionKey = $"{user.Id}:{ruleset.ShortName}:{variant}";

            if (shownThisSession.Contains(sessionKey) || !pendingThisSession.Add(sessionKey))
                return;

            Logger.Log($"Torii briefing queued for {sessionKey}.");
            fetchBriefingData(sessionKey, user.Id, ruleset.ShortName, ToriiPpVariantState.UsePpDevVariant);
        }

        private RulesetInfo getCurrentRuleset(APIUser user)
        {
            if (!string.IsNullOrEmpty(user.PlayMode))
            {
                var userRuleset = rulesets.GetRuleset(user.PlayMode);

                if (userRuleset != null)
                    return userRuleset;
            }

            return rulesets.GetRuleset("osu") ?? rulesets.GetRuleset(0) ?? rulesets.AvailableRulesets.First();
        }

        private void fetchBriefingData(string sessionKey, int userId, string rulesetName, bool usePpDev)
        {
            if (!api.IsLoggedIn || apiState.Value != APIState.Online || localUser.Value?.Id <= 1)
            {
                Logger.Log($"Torii briefing fetch skipped for {sessionKey} (loggedIn={api.IsLoggedIn}, state={apiState.Value}, localUser={localUser.Value?.Id}).");
                pendingThisSession.Remove(sessionKey);
                return;
            }

            var ruleset = rulesets.GetRuleset(rulesetName) ?? rulesets.GetRuleset("osu") ?? rulesets.GetRuleset(0) ?? rulesets.AvailableRulesets.First();
            var pending = new PendingBriefing(++latestBriefingRequestId, sessionKey, localUser.Value, ruleset, usePpDev);

            Logger.Log($"Torii briefing fetching for {sessionKey}.");

            var userRequest = new GetUserRequest(userId, ruleset);
            userRequest.Success += response =>
            {
                pending.User = response;
                pending.MarkBlockingComplete();
                showWhenComplete(pending);
            };
            userRequest.Failure += _ =>
            {
                pending.MarkBlockingComplete();
                showWhenComplete(pending);
            };

            var scoresRequest = new GetUserScoresRequest(userId, ScoreType.Best, new PaginationParameters(20), ruleset);
            scoresRequest.Success += response =>
            {
                pending.TopScores = response;
                pending.MarkBlockingComplete();
                showWhenComplete(pending);
            };
            scoresRequest.Failure += _ =>
            {
                pending.MarkBlockingComplete();
                showWhenComplete(pending);
            };

            // Radar is an enhancement: if it's slow or unavailable (older server), the briefing
            // still has plenty to show. Fire-and-forget so it never delays the overlay appearing.
            var radarRequest = new GetToriiBriefingRadarRequest(ruleset);
            radarRequest.Success += response =>
            {
                pending.Radar = response;
                applyLateRadar(pending);
            };
            radarRequest.Failure += _ =>
            {
                // Older servers won't have this endpoint yet. Keep the briefing useful using local fallback cards.
            };

            try
            {
                api.Queue(userRequest);
                api.Queue(scoresRequest);
                api.Queue(radarRequest);
            }
            catch
            {
                pendingThisSession.Remove(sessionKey);
            }
        }

        private void showWhenComplete(PendingBriefing pending)
        {
            if (!pending.IsComplete || pending.DisplayedPayload != null)
                return;

            if (pending.RequestId != latestBriefingRequestId)
            {
                pendingThisSession.Remove(pending.SessionKey);
                Logger.Log($"Torii briefing ignored stale request {pending.RequestId} for {pending.SessionKey} (latest={latestBriefingRequestId}).");
                return;
            }

            var payload = createPayload(pending);

            if (payload == null)
            {
                pendingThisSession.Remove(pending.SessionKey);
                return;
            }

            var digest = new BriefingDigest(payload);
            pending.DisplayedPayload = payload;
            displayPayload(payload);
            pendingThisSession.Remove(pending.SessionKey);
            shownThisSession.Add(pending.SessionKey);

            if (digest.ShouldAutoShow)
            {
                pending.WasAutoShown = true;
                Logger.Log($"Torii briefing shown for {pending.SessionKey}.");
                Show();
            }
            else
            {
                Logger.Log($"Torii briefing skipped auto-show for {pending.SessionKey} (nothing new to notify).");
            }
        }

        private void applyLateRadar(PendingBriefing pending)
        {
            var payload = pending.DisplayedPayload;
            if (!pending.CanApplyRadar(latestBriefingRequestId, api.LocalUser.Value?.Id, displayedPayload))
                return;
            payload.RadarEvents = getRadarEvents(pending.Radar);
            payload.RadarFirstSnapshot = pending.Radar.FirstSnapshot;
            payload.RadarTrackedCount = pending.Radar.TrackedCount;
            panel.SetPayload(payload, preserveDetails: true);
            Task.Run(() => saveLastBriefing(payload));

            if (!pending.WasAutoShown && new BriefingDigest(payload).ShouldAutoShow)
            {
                pending.WasAutoShown = true;
                Logger.Log($"Torii briefing shown after late radar for {pending.SessionKey}.");
                Show();
            }
        }

        private BriefingPayload createPayload(PendingBriefing pending)
        {
            var user = pending.User ?? pending.LocalUser;

            if (user == null)
                return null;

            var scores = pending.TopScores ?? new List<SoloScoreInfo>();
            string variant = pending.UsePpDev ? "pp_dev" : "stable";
            string rulesetShortName = pending.Ruleset?.ShortName ?? "osu";
            string snapshotKey = $"{user.Id}:{rulesetShortName}:{variant}";
            string stableSnapshotKey = $"{user.Id}:{rulesetShortName}:stable";
            string promotionMigrationKey = $"{user.Id}:{rulesetShortName}:ppdev-promotion";

            var currentSnapshot = new BriefingSnapshot
            {
                UserId = user.Id,
                Username = user.Username,
                Ruleset = rulesetShortName,
                Variant = variant,
                CapturedAt = DateTimeOffset.UtcNow,
                GlobalRank = user.Statistics?.GlobalRank,
                CountryRank = user.Statistics?.CountryRank,
                PP = toDouble(user.Statistics?.PP),
                TopScores = scores.Where(s => s != null).Select(createScoreSnapshot).Where(s => s.ScoreId > 0).ToList(),
            };

            var state = loadSnapshotState();
            state.Users.TryGetValue(snapshotKey, out var previousSnapshot);

            if (pending.UsePpDev
                && !state.ConsumedPromotionMigrations.Contains(promotionMigrationKey)
                && state.Users.TryGetValue(stableSnapshotKey, out var stableSnapshot))
            {
                // The first pp-dev briefing after Torii promoted pp-dev to the main Torii variant
                // should compare against the user's last stable snapshot, even if a blank/partial
                // pp-dev snapshot was already written earlier in the same update window.
                previousSnapshot = stableSnapshot;
                state.ConsumedPromotionMigrations.Add(promotionMigrationKey);
            }

            state.Users[snapshotKey] = currentSnapshot;
            bool dataIncomplete = pending.User == null || pending.TopScores == null;
            if (!dataIncomplete)
                saveSnapshotState(state);

            return new BriefingPayload
            {
                DataIncomplete = dataIncomplete,
                User = user,
                Ruleset = pending.Ruleset,
                Variant = variant,
                Current = currentSnapshot,
                Previous = previousSnapshot,
                ScoreChanges = getScoreChanges(previousSnapshot, currentSnapshot),
                UnreadMessages = getUnreadMessages(user.Id),
                RadarFirstSnapshot = pending.Radar?.FirstSnapshot ?? false,
                RadarTrackedCount = pending.Radar?.TrackedCount ?? 0,
                RadarEvents = getRadarEvents(pending.Radar),
            };
        }

        private BriefingScoreSnapshot createScoreSnapshot(SoloScoreInfo score)
        {
            return new BriefingScoreSnapshot
            {
                ScoreId = score.ID ?? 0,
                Title = getScoreTitle(score),
                Rank = score.Rank.ToString(),
                PP = score.PP,
                Accuracy = score.Accuracy,
            };
        }

        private string getScoreTitle(SoloScoreInfo score)
        {
            string artist = score.Beatmap?.BeatmapSet?.Artist ?? "Unknown artist";
            string title = score.Beatmap?.BeatmapSet?.Title ?? "Unknown title";
            string difficulty = score.Beatmap?.DifficultyName ?? "Unknown difficulty";

            return $"{artist} - {title} [{difficulty}]";
        }

        private List<BriefingScoreChange> getScoreChanges(BriefingSnapshot previous, BriefingSnapshot current)
        {
            if (previous?.TopScores == null || previous.TopScores.Count == 0)
                return new List<BriefingScoreChange>();

            var previousById = previous.TopScores.ToDictionary(s => s.ScoreId);
            var changes = new List<BriefingScoreChange>();

            foreach (var score in current.TopScores)
            {
                if (!score.PP.HasValue || !previousById.TryGetValue(score.ScoreId, out var oldScore) || !oldScore.PP.HasValue)
                    continue;

                double delta = score.PP.Value - oldScore.PP.Value;

                if (Math.Abs(delta) < 0.05)
                    continue;

                changes.Add(new BriefingScoreChange
                {
                    Title = score.Title,
                    OldPP = oldScore.PP.Value,
                    NewPP = score.PP.Value,
                    Delta = delta,
                });
            }

            return changes.OrderByDescending(c => Math.Abs(c.Delta)).ToList();
        }

        private List<BriefingMessage> getUnreadMessages(int localUserId)
        {
            return channelManager.JoinedChannels
                                 .SelectMany(c => c.UnreadMessages.Select(m => new { Channel = c, Message = m }))
                                 .Where(m => m.Message.Sender?.Id != localUserId)
                                 .OrderByDescending(m => m.Message.Timestamp)
                                 .Take(4)
                                 .Select(m => new BriefingMessage
                                 {
                                     Sender = m.Message.Sender?.Username ?? m.Channel.Name ?? "someone",
                                     Channel = m.Channel.Name ?? "chat",
                                     Preview = !string.IsNullOrEmpty(m.Message.DisplayContent) ? m.Message.DisplayContent : m.Message.Content ?? string.Empty,
                                 })
                                 .ToList();
        }

        internal static List<BriefingRadarEvent> getRadarEvents(ToriiBriefingRadarResponse serverRadar)
            => serverRadar?.Events?
                          .Where(e => !string.IsNullOrEmpty(e.Headline) || !string.IsNullOrEmpty(e.Detail))
                          .Select(BriefingRadarEvent.FromApi)
                          .ToList() ?? new List<BriefingRadarEvent>();

        private void displayPayload(BriefingPayload payload, bool persist = true)
        {
            displayedPayload = payload;
            if (persist)
                Task.Run(() => saveLastBriefing(payload));
            panel.SetPayload(payload);
        }

        public void ForceBriefingRefresh()
        {
            if (!api.IsLoggedIn || localUser.Value?.Id <= 1)
                return;

            var user = localUser.Value;
            var ruleset = getCurrentRuleset(user);
            string variant = ToriiPpVariantState.UsePpDevVariant ? "pp_dev" : "stable";
            string sessionKey = $"{user.Id}:{ruleset.ShortName}:{variant}";

            latestBriefingRequestId++;
            shownThisSession.Remove(sessionKey);
            pendingThisSession.Remove(sessionKey);
            queueBriefingIfReady();
        }

        public void ShowLastBriefing()
        {
            var stored = loadLastBriefing();

            var payload = stored != null
                ? restoreStoredBriefing(stored)
                : restoreBriefingFromSnapshots();

            if (payload == null)
                return;

            displayPayload(payload);
            Show();
        }

        private BriefingPayload restoreBriefingFromSnapshots()
        {
            if (localUser.Value?.Id <= 1)
                return null;

            var user = localUser.Value;
            var ruleset = getCurrentRuleset(user);
            var state = loadSnapshotState();
            string preferredVariant = ToriiPpVariantState.UsePpDevVariant ? "pp_dev" : "stable";

            BriefingSnapshot current = null;
            BriefingSnapshot previous = null;
            string selectedVariant = preferredVariant;

            string currentKey = $"{user.Id}:{ruleset.ShortName}:{preferredVariant}";

            if (state.Users.TryGetValue(currentKey, out current))
            {
                if (preferredVariant == "pp_dev")
                    state.Users.TryGetValue($"{user.Id}:{ruleset.ShortName}:stable", out previous);
            }
            else if (preferredVariant == "pp_dev"
                     && state.Users.TryGetValue($"{user.Id}:{ruleset.ShortName}:pp_dev", out current))
            {
                selectedVariant = "pp_dev";
                state.Users.TryGetValue($"{user.Id}:{ruleset.ShortName}:stable", out previous);
            }
            else if (state.Users.TryGetValue($"{user.Id}:{ruleset.ShortName}:stable", out current))
            {
                selectedVariant = "stable";
            }

            if (current == null)
                return null;

            return new BriefingPayload
            {
                User = user,
                Ruleset = ruleset,
                Variant = selectedVariant,
                Current = current,
                Previous = previous,
                ScoreChanges = getScoreChanges(previous, current),
                UnreadMessages = getUnreadMessages(user.Id),
                RadarEvents = new List<BriefingRadarEvent>(),
                RadarFirstSnapshot = false,
                RadarTrackedCount = 0,
            };
        }

        /// <summary>
        /// Show the most recent briefing that has non-empty score changes â€” the
        /// "Replay last recalc" button surface in Torii Settings.
        ///
        /// History
        /// -------
        /// Originally this was <c>ShowPpDevPromotionBriefing</c>: a one-shot
        /// stable â†’ pp-dev migration view. Once pp-dev became the only PP
        /// system, the <c>:stable</c> snapshots stopped being captured and the
        /// view went stale (no rows to compare against). Repurposed to surface
        /// "the last time my top plays got mass-rebalanced" â€” the typical
        /// trigger now is a server-side recalc (e.g. after a pp-dev bump).
        ///
        /// Resolution order
        /// ----------------
        /// 1. Last stored briefing payload, IF it has score changes.
        /// 2. A briefing reconstructed from local snapshot history, IF it
        ///    produces score changes â€” this is what the user sees right after
        ///    a server recalc on first open, because the local <c>:pp_dev</c>
        ///    snapshot is still pre-recalc.
        /// 3. Last stored briefing payload regardless â€” better to show the
        ///    most recent briefing than nothing.
        /// 4. Snapshot reconstruction with empty changes â€” last resort.
        ///
        /// (1) wins when the user already opened a fresh briefing post-recalc;
        /// (2) wins on first open after a recalc before any explicit Generate
        /// click. Either path lands on the same <see cref="BriefingRecalcCard"/>
        /// rendering with TOP GAINS / TOP LOSSES sections.
        /// </summary>
        public void ShowLastRecalcBriefing()
        {
            // Prefer a stored briefing that actually has score changes â€” that's
            // the one most likely to represent a real recalc event.
            var stored = loadLastBriefing();
            BriefingPayload payload = null;

            if (stored != null)
            {
                var restored = restoreStoredBriefing(stored);
                if (restored?.ScoreChanges != null && restored.ScoreChanges.Count > 0)
                    payload = restored;
            }

            // Fall back to reconstructing from snapshots if the stored one has
            // no changes (e.g. a quiet daily briefing overwrote the recalc one).
            if (payload == null)
            {
                var fromSnapshots = restoreBriefingFromSnapshots();
                if (fromSnapshots?.ScoreChanges != null && fromSnapshots.ScoreChanges.Count > 0)
                    payload = fromSnapshots;
            }

            // Last resort: show *something* even if no diff is available, so
            // the click isn't a silent no-op.
            if (payload == null && stored != null)
                payload = restoreStoredBriefing(stored);

            if (payload == null)
                payload = restoreBriefingFromSnapshots();

            if (payload == null)
                return;

            displayPayload(payload);
            Show();
        }

        public void ShowSampleBriefing()
        {
            var ruleset = rulesets?.GetRuleset("osu") ?? rulesets?.GetRuleset(0);

            if (ruleset == null)
                return;

            var sampleUser = new APIUser
            {
                Id = 19,
                Username = "Shikkesora",
            };

            displayPayload(new BriefingPayload
            {
                User = sampleUser,
                Ruleset = ruleset,
                Variant = "pp_dev",
                Previous = new BriefingSnapshot
                {
                    UserId = sampleUser.Id,
                    Username = sampleUser.Username,
                    Ruleset = ruleset.ShortName,
                    Variant = "pp_dev",
                    CapturedAt = DateTimeOffset.UtcNow.AddDays(-1),
                    GlobalRank = 24,
                    CountryRank = 3,
                    PP = 2301.42,
                    TopScores = new List<BriefingScoreSnapshot>
                    {
                        new BriefingScoreSnapshot { ScoreId = 1001, Title = "FAIRY FORE - Vivid [Insane]", PP = 83.28 },
                        new BriefingScoreSnapshot { ScoreId = 1002, Title = "Will Stetson - Of Our Time [Clipfarm Edit]", PP = 348.10 },
                    },
                },
                Current = new BriefingSnapshot
                {
                    UserId = sampleUser.Id,
                    Username = sampleUser.Username,
                    Ruleset = ruleset.ShortName,
                    Variant = "pp_dev",
                    CapturedAt = DateTimeOffset.UtcNow,
                    GlobalRank = 19,
                    CountryRank = 2,
                    PP = 2325.13,
                    TopScores = new List<BriefingScoreSnapshot>
                    {
                        new BriefingScoreSnapshot { ScoreId = 1001, Title = "FAIRY FORE - Vivid [Insane]", PP = 53.60 },
                        new BriefingScoreSnapshot { ScoreId = 1002, Title = "Will Stetson - Of Our Time [Clipfarm Edit]", PP = 351.30 },
                    },
                },
                ScoreChanges = new List<BriefingScoreChange>
                {
                    new BriefingScoreChange { Title = "FAIRY FORE - Vivid [Insane]", OldPP = 83.28, NewPP = 53.60, Delta = -29.68 },
                    new BriefingScoreChange { Title = "Will Stetson - Of Our Time [Clipfarm Edit]", OldPP = 348.10, NewPP = 351.30, Delta = 3.20 },
                },
                UnreadMessages = new List<BriefingMessage>
                {
                    new BriefingMessage { Channel = "general", Sender = "Seba", Preview = "that pp-dev thing actually works now?" },
                    new BriefingMessage { Channel = "staff", Sender = "ToriiHalo", Preview = "2 scores were recalculated overnight." },
                },
                RadarEvents = new List<BriefingRadarEvent>
                {
                    new BriefingRadarEvent { Title = "Shoujo A (Cut Ver.) [gwb's Extreme]", Detail = "MommyAcheron pushed you from #1 to #2." },
                },
            });

            Show();
        }

        private BriefingState loadSnapshotState()
        {
            try
            {
                if (!briefingStorage.Exists(snapshot_filename))
                    return normaliseState(new BriefingState());

                using (var stream = briefingStorage.GetStream(snapshot_filename, FileAccess.Read, FileMode.Open))
                using (var reader = new StreamReader(stream))
                    return normaliseState(reader.ReadToEnd().Deserialize<BriefingState>() ?? new BriefingState());
            }
            catch
            {
                return normaliseState(new BriefingState());
            }
        }

        private StoredBriefing loadLastBriefing()
        {
            try
            {
                if (!briefingStorage.Exists(last_briefing_filename))
                    return null;

                using (var stream = briefingStorage.GetStream(last_briefing_filename, FileAccess.Read, FileMode.Open))
                using (var reader = new StreamReader(stream))
                    return reader.ReadToEnd().Deserialize<StoredBriefing>();
            }
            catch
            {
                return null;
            }
        }

        private void saveSnapshotState(BriefingState state)
        {
            try
            {
                state = normaliseState(state);

                using (var stream = briefingStorage.GetStream(snapshot_filename, FileAccess.Write, FileMode.Create))
                using (var writer = new StreamWriter(stream))
                    writer.Write(state.Serialize());
            }
            catch
            {
                // Briefing snapshots are a convenience feature; never break login if local storage is unavailable.
            }
        }

        private static BriefingState normaliseState(BriefingState state)
        {
            state ??= new BriefingState();
            state.Users ??= new Dictionary<string, BriefingSnapshot>();
            state.ConsumedPromotionMigrations ??= new HashSet<string>();
            return state;
        }

        private void saveLastBriefing(BriefingPayload payload)
        {
            try
            {
                var stored = new StoredBriefing
                {
                    DataIncomplete = payload.DataIncomplete,
                    UserId = payload.User?.Id ?? 0,
                    Username = payload.User?.Username ?? payload.Current?.Username ?? "player",
                    Ruleset = payload.Ruleset?.ShortName ?? payload.Current?.Ruleset ?? "osu",
                    Variant = payload.Variant ?? payload.Current?.Variant ?? "stable",
                    Current = payload.Current,
                    Previous = payload.Previous,
                    ScoreChanges = payload.ScoreChanges ?? new List<BriefingScoreChange>(),
                    UnreadMessages = payload.UnreadMessages ?? new List<BriefingMessage>(),
                    RadarEvents = payload.RadarEvents ?? new List<BriefingRadarEvent>(),
                    RadarFirstSnapshot = payload.RadarFirstSnapshot,
                    RadarTrackedCount = payload.RadarTrackedCount,
                };

                using (var stream = briefingStorage.GetStream(last_briefing_filename, FileAccess.Write, FileMode.Create))
                using (var writer = new StreamWriter(stream))
                    writer.Write(stored.Serialize());
            }
            catch
            {
                // Re-showing the last briefing is a convenience feature; never break the live overlay.
            }
        }

        private BriefingPayload restoreStoredBriefing(StoredBriefing stored)
        {
            var ruleset = rulesets?.GetRuleset(stored.Ruleset) ?? rulesets?.GetRuleset("osu") ?? rulesets?.GetRuleset(0);

            if (ruleset == null)
                return null;

            return new BriefingPayload
            {
                DataIncomplete = stored.DataIncomplete,
                User = new APIUser
                {
                    Id = stored.UserId,
                    Username = stored.Username,
                },
                Ruleset = ruleset,
                Variant = stored.Variant,
                Current = stored.Current,
                Previous = stored.Previous,
                ScoreChanges = stored.ScoreChanges ?? new List<BriefingScoreChange>(),
                UnreadMessages = stored.UnreadMessages ?? new List<BriefingMessage>(),
                RadarEvents = stored.RadarEvents ?? new List<BriefingRadarEvent>(),
                RadarFirstSnapshot = stored.RadarFirstSnapshot,
                RadarTrackedCount = stored.RadarTrackedCount,
            };
        }

        protected override void PopIn()
        {
            this.FadeIn(reducedMotion ? 80 : 200, Easing.OutQuint);
            panel.ClearTransforms();
            panel.ScaleTo(reducedMotion ? 1 : 0.975f).ScaleTo(1, reducedMotion ? 0 : 340, Easing.OutQuint);
            panel.MoveToY(reducedMotion ? 0 : 10).MoveToY(0, reducedMotion ? 0 : 340, Easing.OutQuint);
        }

        protected override void PopOut()
        {
            base.PopOut();
            this.FadeOut(reducedMotion ? 80 : 160, Easing.OutQuint);
            panel.ScaleTo(reducedMotion ? 1 : 0.985f, reducedMotion ? 0 : 160, Easing.OutQuint);
        }

        private static double? toDouble(decimal? value) => value.HasValue ? (double)value.Value : null;

        private partial class DismissBackdrop : CompositeDrawable
        {
            private readonly Action onDismiss;

            public DismissBackdrop(Action onDismiss)
            {
                this.onDismiss = onDismiss;
                RelativeSizeAxes = Axes.Both;
                InternalChild = new Box
                {
                    RelativeSizeAxes = Axes.Both,
                    Colour = ColourInfo.GradientVertical(Color4.Black.Opacity(0.48f), Color4.Black.Opacity(0.66f)),
                };
            }

            protected override bool OnClick(ClickEvent e)
            {
                onDismiss();
                return true;
            }

            protected override bool OnMouseDown(MouseDownEvent e) => true;
        }
    }
}
