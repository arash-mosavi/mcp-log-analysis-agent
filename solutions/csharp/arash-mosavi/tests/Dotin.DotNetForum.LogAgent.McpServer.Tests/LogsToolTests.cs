using Dotin.DotNetForum.LogAgent.Contracts;
using Dotin.DotNetForum.LogAgent.McpServer.Services;
using Dotin.DotNetForum.LogAgent.McpServer.Tools;
using Xunit;

namespace Dotin.DotNetForum.LogAgent.McpServer.Tests;

public sealed class LogsToolTests
{
    private static LogsTool Subject() => new(new SimulatedLogProvider());

    [Fact]
    public void GetLogs_RejectsEmptyServiceName()
    {
        var tool = Subject();
        var ex = Assert.Throws<ArgumentException>(() => tool.GetLogs("", 15));
        Assert.Equal("serviceName", ex.ParamName);
    }

    [Fact]
    public void GetLogs_RejectsWhitespaceServiceName()
    {
        var tool = Subject();
        Assert.Throws<ArgumentException>(() => tool.GetLogs("   ", 15));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(-30)]
    public void GetLogs_RejectsNonPositiveMinutesAgo(int minutesAgo)
    {
        var tool = Subject();
        var ex = Assert.Throws<ArgumentOutOfRangeException>(() => tool.GetLogs("PaymentService", minutesAgo));
        Assert.Equal("minutesAgo", ex.ParamName);
    }

    [Fact]
    public void GetLogs_ContainsSpecRequiredErrorLine()
    {
        var output = Subject().GetLogs("PaymentService", 15);
        Assert.Contains("[ERROR] - PaymentService - Database connection timeout after 30000ms on SQL-Server-01", output);
    }

    [Fact]
    public void GetLogs_IncludesWindowMetadata()
    {
        var output = Subject().GetLogs("PaymentService", 15);
        Assert.Contains("Index: logs-paymentservice-", output);
        Assert.Contains("Window: ", output);
        Assert.Contains("--- entries ---", output);
    }

    [Fact]
    public void GetLogs_UsesInjectedLogProvider()
    {
        var fake = new StubLogProvider(
        [
            new(DateTime.UtcNow, LogLevel.Error, "PaymentService", "fake-error-from-stub"),
        ]);
        var tool = new LogsTool(fake);

        var output = tool.GetLogs("PaymentService", 5);

        Assert.Contains("fake-error-from-stub", output);
        Assert.Equal(1, fake.CallCount);
    }

    private sealed class StubLogProvider : ILogProvider
    {
        private readonly IReadOnlyList<LogEntry> _entries;
        public int CallCount { get; private set; }

        public StubLogProvider(IReadOnlyList<LogEntry> entries) => _entries = entries;

        public IReadOnlyList<LogEntry> GetEntries(string serviceName, int minutesAgo)
        {
            CallCount++;
            return _entries;
        }
    }
}
