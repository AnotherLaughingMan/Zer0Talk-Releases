using System;
using Zer0Talk.Services;
using Xunit;

namespace Zer0Talk.Tests;

public sealed class UnverifiedContactMessageRateLimiterTests
{
    private static readonly UnverifiedContactMessageRateLimitPolicy DefaultPolicy = new(5, 1, 10, 1, 1);

    [Fact]
    public void Evaluate_AllowsFiveMessagesAndNotifiesOnceOnFirstDrop()
    {
        var limiter = new UnverifiedContactMessageRateLimiter();
        var start = DateTime.UtcNow;

        for (var index = 0; index < 5; index++)
            Assert.True(limiter.Evaluate("peer-a", start.AddSeconds(index), DefaultPolicy).Accepted);

        var firstDrop = limiter.Evaluate("peer-a", start.AddSeconds(5), DefaultPolicy);
        var secondDrop = limiter.Evaluate("peer-a", start.AddSeconds(6), DefaultPolicy);

        Assert.False(firstDrop.Accepted);
        Assert.True(firstDrop.NotifySender);
        Assert.False(firstDrop.MuteStarted);
        Assert.False(secondDrop.Accepted);
        Assert.False(secondDrop.NotifySender);
    }

    [Fact]
    public void Evaluate_MutesForOneHourAfterTenOverLimitAttemptsInTheWindow()
    {
        var limiter = new UnverifiedContactMessageRateLimiter();
        var start = DateTime.UtcNow;
        for (var index = 0; index < 5; index++)
            limiter.Evaluate("peer-b", start.AddSeconds(index), DefaultPolicy);

        for (var index = 0; index < 9; index++)
        {
            var decision = limiter.Evaluate("peer-b", start.AddSeconds(5 + index), DefaultPolicy);
            Assert.False(decision.Accepted);
            Assert.False(decision.MuteStarted);
        }

        var mute = limiter.Evaluate("peer-b", start.AddSeconds(14), DefaultPolicy);
        Assert.True(mute.MuteStarted);
        Assert.Equal(start.AddHours(1).AddSeconds(14), mute.MuteUntilUtc);

        var firstExtension = limiter.Evaluate("peer-b", start.AddSeconds(15), DefaultPolicy);
        Assert.True(firstExtension.MuteExtended);
        Assert.Equal(start.AddHours(2).AddSeconds(14), firstExtension.MuteUntilUtc);

        var restartedLimiter = new UnverifiedContactMessageRateLimiter();
        restartedLimiter.RestoreMute("peer-b", firstExtension.MuteUntilUtc!.Value);
        var postRestartAttempt = restartedLimiter.Evaluate("peer-b", start.AddMinutes(30), DefaultPolicy);
        Assert.False(postRestartAttempt.Accepted);
        Assert.True(postRestartAttempt.MuteExtended);
        Assert.Equal(start.AddHours(3).AddSeconds(14), postRestartAttempt.MuteUntilUtc);
        Assert.True(restartedLimiter.Evaluate("peer-b", start.AddHours(3).AddSeconds(15), DefaultPolicy).Accepted);
    }

    [Fact]
    public void Evaluate_UsesRollingOneMinuteWindow()
    {
        var limiter = new UnverifiedContactMessageRateLimiter();
        var start = DateTime.UtcNow;
        for (var index = 0; index < 5; index++)
            Assert.True(limiter.Evaluate("peer-c", start.AddSeconds(index), DefaultPolicy).Accepted);

        Assert.True(limiter.Evaluate("peer-c", start.AddMinutes(1).AddSeconds(1), DefaultPolicy).Accepted);
    }

    [Fact]
    public void Evaluate_ZeroAdditionalHoursKeepsMuteAtBaseDuration()
    {
        var limiter = new UnverifiedContactMessageRateLimiter();
        var start = DateTime.UtcNow;
        var noExtensionPolicy = new UnverifiedContactMessageRateLimitPolicy(5, 1, 1, 1, 0);
        for (var index = 0; index < 5; index++)
            limiter.Evaluate("peer-d", start.AddSeconds(index), noExtensionPolicy);

        var mute = limiter.Evaluate("peer-d", start.AddSeconds(5), noExtensionPolicy);
        var furtherAttempt = limiter.Evaluate("peer-d", start.AddSeconds(6), noExtensionPolicy);

        Assert.True(mute.MuteStarted);
        Assert.False(furtherAttempt.MuteExtended);
        Assert.Equal(mute.MuteUntilUtc, furtherAttempt.MuteUntilUtc);
    }
}
