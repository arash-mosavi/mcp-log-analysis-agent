using Dotin.DotNetForum.LogAgent.Contracts;

namespace Dotin.DotNetForum.LogAgent.McpServer.Services;

public sealed class SimulatedLogProvider : ILogProvider
{
    private const int MaxOffsetMinutes = 12;

    public IReadOnlyList<LogEntry> GetEntries(string serviceName, int minutesAgo)
    {
        var nowUtc = DateTime.UtcNow;
        var windowStart = nowUtc.AddMinutes(-minutesAgo);
        var offset = Math.Min(minutesAgo, MaxOffsetMinutes);

        return
        [
            new(windowStart, LogLevel.Info, serviceName, "Service instance started, listening on :8080"),
            new(windowStart.AddMinutes(offset * 0.20), LogLevel.Info, serviceName, "Established pool to SQL-Server-01 (size=20)"),
            new(windowStart.AddMinutes(offset * 0.45), LogLevel.Warn, serviceName, "Slow query on SQL-Server-01: SELECT * FROM transactions ... (1187ms)"),
            new(windowStart.AddMinutes(offset * 0.70), LogLevel.Warn, serviceName, "Connection pool saturation: 19/20 in use on SQL-Server-01"),
            new(windowStart.AddMinutes(offset * 0.85), LogLevel.Error, serviceName, "Database connection timeout after 30000ms on SQL-Server-01"),
            new(windowStart.AddMinutes(offset * 0.90), LogLevel.Error, serviceName, "HTTP 500 returned to client: \"upstream database unavailable\""),
            new(windowStart.AddMinutes(offset * 0.95), LogLevel.Error, serviceName, "Database connection timeout after 30000ms on SQL-Server-01"),
        ];
    }
}
