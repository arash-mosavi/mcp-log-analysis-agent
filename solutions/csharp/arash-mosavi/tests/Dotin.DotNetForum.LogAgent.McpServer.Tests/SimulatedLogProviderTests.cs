using Dotin.DotNetForum.LogAgent.Contracts;
using Dotin.DotNetForum.LogAgent.McpServer.Services;
using Xunit;

namespace Dotin.DotNetForum.LogAgent.McpServer.Tests;

public sealed class SimulatedLogProviderTests
{
    [Fact]
    public void GetEntries_ContainsExpectedRootCauseError()
    {
        var entries = new SimulatedLogProvider().GetEntries("PaymentService", 15);
        Assert.Contains(entries, e =>
            e.Level == LogLevel.Error &&
            e.Service == "PaymentService" &&
            e.Message == "Database connection timeout after 30000ms on SQL-Server-01");
    }

    [Fact]
    public void GetEntries_IncludesPrecedingWarnings()
    {
        var entries = new SimulatedLogProvider().GetEntries("PaymentService", 15);
        Assert.Contains(entries, e => e.Level == LogLevel.Warn && e.Message.Contains("Slow query"));
        Assert.Contains(entries, e => e.Level == LogLevel.Warn && e.Message.Contains("pool saturation"));
    }

    [Fact]
    public void GetEntries_TimestampsAreWithinRequestedWindow()
    {
        var minutesAgo = 15;
        var entries = new SimulatedLogProvider().GetEntries("PaymentService", minutesAgo);

        var earliestAllowed = DateTime.UtcNow.AddMinutes(-minutesAgo).AddSeconds(-1);
        var latestAllowed = DateTime.UtcNow.AddSeconds(1);
        Assert.All(entries, e =>
        {
            Assert.InRange(e.TimestampUtc, earliestAllowed, latestAllowed);
        });
    }

    [Fact]
    public void GetEntries_HonorsRequestedServiceName()
    {
        var entries = new SimulatedLogProvider().GetEntries("OrderService", 10);
        Assert.All(entries, e => Assert.Equal("OrderService", e.Service));
    }

    [Fact]
    public void Format_ProducesExpectedShape()
    {
        var entry = new LogEntry(
            new DateTime(2026, 6, 21, 11, 4, 41, DateTimeKind.Utc),
            LogLevel.Error,
            "PaymentService",
            "Database connection timeout after 30000ms on SQL-Server-01");
        Assert.Equal(
            "2026-06-21T11:04:41Z [ERROR] - PaymentService - Database connection timeout after 30000ms on SQL-Server-01",
            entry.Format());
    }
}
