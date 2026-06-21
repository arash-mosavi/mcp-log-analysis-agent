using Dotin.DotNetForum.LogAgent.Contracts;

namespace Dotin.DotNetForum.LogAgent.McpServer.Services;

public interface ILogProvider
{
    IReadOnlyList<LogEntry> GetEntries(string serviceName, int minutesAgo);
}
