using System.Text.Json;
using Dotin.DotNetForum.LogAgent.AgentClient.Mcp;

namespace Dotin.DotNetForum.LogAgent.AgentClient.Agent;

public delegate Task<string> McpToolInvoker(
    string toolName,
    IReadOnlyDictionary<string, JsonElement> arguments,
    CancellationToken ct);

public interface IAgentModel : IDisposable
{
    string DisplayName { get; }
    string Model { get; }

    Task<string?> RunAsync(
        string systemPrompt,
        string userQuestion,
        IReadOnlyList<McpToolDescriptor> mcpTools,
        McpToolInvoker invokeTool,
        CancellationToken ct);
}
