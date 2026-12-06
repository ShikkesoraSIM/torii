// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace osu.Game.Overlays.ToriiBriefing
{
    internal enum BriefingUpdateKind
    {
        Messages,
        Recalculation,
        Radar,
    }

    internal record BriefingUpdate(
        BriefingUpdateKind Kind,
        string Title,
        string Detail,
        string Value,
        bool IsLoss = false,
        int? BeatmapId = null,
        IReadOnlyList<BriefingUpdate> Children = null);

    internal sealed class BriefingDigest
    {
        public string Heading { get; }
        public string Summary { get; }
        public IReadOnlyList<BriefingUpdate> Updates { get; }
        public IReadOnlyList<BriefingUpdate> Details { get; }
        public int? RankDelta { get; }
        public double? PpDelta { get; }
        public bool HasStatChanges => RankDelta.HasValue || PpDelta.HasValue;
        public bool IsQuiet => Updates.Count == 0;
        public bool ShouldAutoShow => Updates.Count > 0 || HasStatChanges;

        public BriefingDigest(BriefingPayload payload)
        {
            var updates = new List<BriefingUpdate>();
            var details = new List<BriefingUpdate>();
            var messages = payload.UnreadMessages ?? new List<BriefingMessage>();
            var changes = (payload.DataIncomplete ? new List<BriefingScoreChange>() : payload.ScoreChanges ?? new List<BriefingScoreChange>())
                          .Where(c => Math.Abs(c.Delta) >= 0.01).OrderByDescending(c => Math.Abs(c.Delta)).ToList();
            var radar = payload.RadarEvents ?? new List<BriefingRadarEvent>();
            string username = payload.User?.Username ?? payload.Current?.Username ?? "player";

            if (messages.Count > 0)
            {
                updates.Add(new BriefingUpdate(BriefingUpdateKind.Messages,
                    $"{messages.Count} unread {(messages.Count == 1 ? "message" : "messages")}",
                    $"{messages[0].Sender}: {messages[0].Preview}", string.Empty));
                details.AddRange(messages.Select(m => new BriefingUpdate(BriefingUpdateKind.Messages,
                    $"{m.Sender} / {m.Channel}", m.Preview, string.Empty)));
            }

            if (changes.Count > 0)
            {
                updates.Add(new BriefingUpdate(BriefingUpdateKind.Recalculation,
                    $"{changes.Count} {(changes.Count == 1 ? "score has" : "scores have")} new pp values",
                    changes[0].Title, string.Empty));
                details.AddRange(changes.Select(c => new BriefingUpdate(BriefingUpdateKind.Recalculation,
                    c.Title, $"{c.OldPP.ToString("N2", CultureInfo.InvariantCulture)}pp -> {c.NewPP.ToString("N2", CultureInfo.InvariantCulture)}pp",
                    signed(c.Delta, "pp"), c.Delta < 0)));
            }

            var previous = payload.Previous;
            var current = payload.Current;
            if (!payload.DataIncomplete && previous != null && current != null)
            {
                if (previous.GlobalRank > 0 && current.GlobalRank > 0 && previous.GlobalRank != current.GlobalRank)
                    RankDelta = previous.GlobalRank.Value - current.GlobalRank.Value;
                if (previous.PP.HasValue && current.PP.HasValue && Math.Abs(current.PP.Value - previous.PP.Value) >= 0.01)
                    PpDelta = current.PP.Value - previous.PP.Value;
            }

            if (radar.Count > 0)
            {
                var lostFirst = radar.Where(e => e.LostFirstPlace).ToList();
                var otherRadar = radar.Where(e => !e.LostFirstPlace).ToList();

                if (lostFirst.Count == 1)
                {
                    var single = lostFirst[0];
                    var singleUpdate = new BriefingUpdate(
                        BriefingUpdateKind.Radar,
                        !string.IsNullOrEmpty(single.BeatmapTitle) ? $"You lost #1 on {single.BeatmapTitle}" : single.Title,
                        single.Detail,
                        string.Empty,
                        true,
                        single.BeatmapId);
                    updates.Add(singleUpdate);
                    details.Add(singleUpdate);
                }
                else if (lostFirst.Count > 1)
                {
                    var children = lostFirst.Select(e => new BriefingUpdate(
                        BriefingUpdateKind.Radar,
                        !string.IsNullOrEmpty(e.BeatmapTitle) ? e.BeatmapTitle : e.Title,
                        e.Detail,
                        string.Empty,
                        true,
                        e.BeatmapId)).ToList();

                    string firstMap = children[0].Title;
                    updates.Add(new BriefingUpdate(
                        BriefingUpdateKind.Radar,
                        $"You lost #1 on {lostFirst.Count} maps",
                        $"{firstMap} and {lostFirst.Count - 1} more",
                        string.Empty,
                        true,
                        null,
                        children));

                    details.AddRange(lostFirst.Select(e => new BriefingUpdate(
                        BriefingUpdateKind.Radar,
                        !string.IsNullOrEmpty(e.BeatmapTitle) ? $"You lost #1 on {e.BeatmapTitle}" : e.Title,
                        e.Detail,
                        string.Empty,
                        true,
                        e.BeatmapId)));
                }

                var otherUpdates = otherRadar.Select(e => new BriefingUpdate(
                    BriefingUpdateKind.Radar,
                    e.Title,
                    e.Detail,
                    string.Empty,
                    e.Severity == "bad",
                    e.BeatmapId)).ToList();
                updates.AddRange(otherUpdates);
                details.AddRange(otherUpdates);
            }

            Updates = updates;
            Details = details;
            Heading = previous == null ? $"Welcome, {username}." : $"Welcome back, {username}.";
            Summary = payload.DataIncomplete ? "Couldn't check all your updates. You can refresh the briefing in Settings."
                : messages.Count > 0 ? "You have messages to catch up on."
                : changes.Count > 0 ? "Some of your scores were recalculated."
                : updates.Count > 0 || HasStatChanges ? "Here's what changed since your last visit."
                : previous == null ? "Your changes will show up here next time."
                : "Nothing new since your last visit. You're all caught up.";
        }

        private static string signed(double value, string suffix) => value.ToString("+0.##;-0.##;0", CultureInfo.InvariantCulture) + suffix;
    }
}
