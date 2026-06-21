using System.ComponentModel;
using System.Globalization;
using System.Text;
using Dotin.DotNetForum.LogAgent.McpServer.Services;
using ModelContextProtocol.Server;

namespace Dotin.DotNetForum.LogAgent.McpServer.Tools;

[McpServerToolType]
public sealed class LogsTool
{
    private readonly ILogProvider _logProvider;

    public LogsTool(ILogProvider logProvider)
    {
        _logProvider = logProvider;
    }

    [McpServerTool(Name = "GetLogs"), Description(
        "Fetches simulated Elasticsearch logs for the given service over the last N minutes. " +
        "Use this to investigate production errors and identify the root cause.")]
    public string GetLogs(
        [Description("Name of the service to inspect (e.g. PaymentService).")] string serviceName,
        [Description("How many minutes back from now to scan the logs (e.g. 15).")] int minutesAgo)
    {
        if (string.IsNullOrWhiteSpace(serviceName))
            throw new ArgumentException("serviceName must not be empty.", nameof(serviceName));
        if (minutesAgo <= 0)
            throw new ArgumentOutOfRangeException(nameof(minutesAgo), "minutesAgo must be positive.");

        var nowUtc = DateTime.UtcNow;
        var windowStart = nowUtc.AddMinutes(-minutesAgo);
        var entries = _logProvider.GetEntries(serviceName, minutesAgo);

        var sb = new StringBuilder();
        sb.Append("Index: logs-").Append(serviceName.ToLowerInvariant()).Append('-')
          .Append(nowUtc.ToString("yyyy.MM.dd", CultureInfo.InvariantCulture)).AppendLine();
        sb.Append("Window: ").Append(Iso(windowStart)).Append(" → ").Append(Iso(nowUtc)).AppendLine();
        sb.AppendLine("--- entries ---");
        foreach (var entry in entries)
            sb.AppendLine(entry.Format());

        return sb.ToString();
    }

    private static string Iso(DateTime t) =>
        t.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
}
