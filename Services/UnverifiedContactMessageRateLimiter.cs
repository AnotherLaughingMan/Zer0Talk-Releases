using System;
using System.Collections.Concurrent;
using System.Collections.Generic;

namespace Zer0Talk.Services;

public readonly record struct UnverifiedContactMessageRateLimitPolicy(
    int MaxMessagesPerWindow,
    int WindowMinutes,
    int MuteThreshold,
    int BaseMuteHours,
    int AdditionalMuteHours);

public readonly record struct InboundMessageRateLimitDecision(
    bool Accepted,
    bool NotifySender,
    bool MuteStarted,
    bool MuteExtended,
    bool MuteExpired,
    DateTime? MuteUntilUtc);

public sealed class UnverifiedContactMessageRateLimiter
{
    private const int MaximumSettingValue = 8760;

    private sealed class PeerState
    {
        public object Gate { get; } = new();
        public Queue<DateTime> AcceptedMessages { get; } = new();
        public Queue<DateTime> OverLimitAttempts { get; } = new();
        public DateTime MutedUntilUtc { get; set; }
        public bool SenderNotified { get; set; }
    }

    private readonly ConcurrentDictionary<string, PeerState> _peers = new(StringComparer.OrdinalIgnoreCase);

    public void RestoreMute(string peerUid, DateTime muteUntilUtc)
    {
        if (string.IsNullOrWhiteSpace(peerUid) || muteUntilUtc <= DateTime.UtcNow)
            return;

        var state = _peers.GetOrAdd(peerUid.Trim(), static _ => new PeerState());
        lock (state.Gate)
        {
            var normalized = muteUntilUtc.Kind == DateTimeKind.Utc ? muteUntilUtc : muteUntilUtc.ToUniversalTime();
            if (normalized > state.MutedUntilUtc)
                state.MutedUntilUtc = normalized;
        }
    }

    public InboundMessageRateLimitDecision Evaluate(
        string peerUid,
        DateTime nowUtc,
        UnverifiedContactMessageRateLimitPolicy policy)
    {
        if (string.IsNullOrWhiteSpace(peerUid))
            return new InboundMessageRateLimitDecision(false, false, false, false, false, null);

        var maxMessages = Math.Clamp(policy.MaxMessagesPerWindow, 1, 1000);
        var window = TimeSpan.FromMinutes(Math.Clamp(policy.WindowMinutes, 1, 60));
        var threshold = Math.Clamp(policy.MuteThreshold, 1, 1000);
        var baseMuteHours = Math.Clamp(policy.BaseMuteHours, 1, MaximumSettingValue);
        var additionalMuteHours = Math.Clamp(policy.AdditionalMuteHours, 0, MaximumSettingValue);
        var state = _peers.GetOrAdd(peerUid.Trim(), static _ => new PeerState());

        lock (state.Gate)
        {
            var cutoff = nowUtc - window;
            Prune(state.AcceptedMessages, cutoff);
            Prune(state.OverLimitAttempts, cutoff);
            if (state.OverLimitAttempts.Count == 0)
                state.SenderNotified = false;

            if (state.MutedUntilUtc > nowUtc)
            {
                var extendedUntil = state.MutedUntilUtc;
                if (additionalMuteHours > 0)
                    extendedUntil = AddHoursSaturating(state.MutedUntilUtc, additionalMuteHours);
                var extended = extendedUntil > state.MutedUntilUtc;
                if (extended)
                    state.MutedUntilUtc = extendedUntil;
                return new InboundMessageRateLimitDecision(false, false, false, extended, false, state.MutedUntilUtc);
            }

            var muteExpired = state.MutedUntilUtc != default && state.MutedUntilUtc <= nowUtc;
            if (muteExpired)
            {
                state.MutedUntilUtc = default;
                state.OverLimitAttempts.Clear();
                state.SenderNotified = false;
            }

            if (state.AcceptedMessages.Count < maxMessages)
            {
                state.AcceptedMessages.Enqueue(nowUtc);
                return new InboundMessageRateLimitDecision(true, false, false, false, muteExpired, null);
            }

            state.OverLimitAttempts.Enqueue(nowUtc);
            var notifySender = !state.SenderNotified;
            state.SenderNotified = true;
            if (state.OverLimitAttempts.Count >= threshold)
            {
                state.MutedUntilUtc = AddHoursSaturating(nowUtc, baseMuteHours);
                return new InboundMessageRateLimitDecision(false, notifySender, true, false, muteExpired, state.MutedUntilUtc);
            }

            return new InboundMessageRateLimitDecision(false, notifySender, false, false, muteExpired, null);
        }
    }

    private static DateTime AddHoursSaturating(DateTime value, int hours)
    {
        try
        {
            return value.AddHours(hours);
        }
        catch (ArgumentOutOfRangeException)
        {
            return DateTime.MaxValue;
        }
    }

    private static void Prune(Queue<DateTime> timestamps, DateTime cutoff)
    {
        while (timestamps.Count > 0 && timestamps.Peek() <= cutoff)
            timestamps.Dequeue();
    }
}
