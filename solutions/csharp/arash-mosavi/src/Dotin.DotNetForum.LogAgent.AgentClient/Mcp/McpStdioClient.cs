using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace Dotin.DotNetForum.LogAgent.AgentClient.Mcp;

public sealed class McpStdioClient : IAsyncDisposable
{
    private const string ProtocolVersion = "2024-11-05";

    private readonly Process _process;
    private readonly StreamWriter _stdin;
    private readonly StreamReader _stdout;
    private readonly Task _stderrPump;
    private int _nextId;

    private McpStdioClient(Process process)
    {
        _process = process;
        _stdin = process.StandardInput;
        _stdout = process.StandardOutput;
        _stderrPump = PumpStderrAsync();
    }

    public static async Task<McpStdioClient> ConnectAsync(
        string command,
        IEnumerable<string> arguments,
        CancellationToken ct)
    {
        var psi = new ProcessStartInfo(command)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            StandardOutputEncoding = Encoding.UTF8,
            StandardInputEncoding = Encoding.UTF8,
        };
        foreach (var a in arguments) psi.ArgumentList.Add(a);

        var proc = Process.Start(psi)
            ?? throw new InvalidOperationException($"Failed to start MCP server: {command}");

        var client = new McpStdioClient(proc);
        try
        {
            await client.HandshakeAsync(ct);
            return client;
        }
        catch
        {
            await client.DisposeAsync();
            throw;
        }
    }

    public async Task<IReadOnlyList<McpToolDescriptor>> ListToolsAsync(CancellationToken ct)
    {
        var result = await SendRequestAsync("tools/list", new { }, ct);
        var tools = new List<McpToolDescriptor>();
        if (result.TryGetProperty("tools", out var arr) && arr.ValueKind == JsonValueKind.Array)
        {
            foreach (var t in arr.EnumerateArray())
            {
                var name = t.GetProperty("name").GetString() ?? "";
                var description = t.TryGetProperty("description", out var d) ? d.GetString() ?? "" : "";
                var schema = t.TryGetProperty("inputSchema", out var s) ? s.Clone() : default;
                tools.Add(new McpToolDescriptor(name, description, schema));
            }
        }
        return tools;
    }

    public async Task<string> CallToolAsync(
        string toolName,
        IReadOnlyDictionary<string, JsonElement> arguments,
        CancellationToken ct)
    {
        var result = await SendRequestAsync("tools/call", new
        {
            name = toolName,
            arguments,
        }, ct);

        if (result.TryGetProperty("isError", out var err) && err.ValueKind == JsonValueKind.True)
            throw new InvalidOperationException($"Tool '{toolName}' returned an error: {result.GetRawText()}");

        if (!result.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Array)
            return "";

        var sb = new StringBuilder();
        foreach (var item in content.EnumerateArray())
        {
            if (item.TryGetProperty("type", out var type) &&
                type.GetString() == "text" &&
                item.TryGetProperty("text", out var text))
            {
                if (sb.Length > 0) sb.AppendLine();
                sb.Append(text.GetString());
            }
        }
        return sb.ToString();
    }

    private async Task HandshakeAsync(CancellationToken ct)
    {
        await SendRequestAsync("initialize", new
        {
            protocolVersion = ProtocolVersion,
            capabilities = new { },
            clientInfo = new { name = "DotinChallenge.AgentClient", version = "1.0.0" },
        }, ct);

        await SendNotificationAsync("notifications/initialized", new { }, ct);
    }

    private async Task<JsonElement> SendRequestAsync(string method, object @params, CancellationToken ct)
    {
        var id = Interlocked.Increment(ref _nextId);
        var payload = new
        {
            jsonrpc = "2.0",
            id,
            method,
            @params,
        };
        await WriteLineAsync(JsonSerializer.Serialize(payload), ct);

        while (true)
        {
            var line = await _stdout.ReadLineAsync(ct);
            if (line is null)
                throw new InvalidOperationException("MCP server closed its stdout stream.");
            if (string.IsNullOrWhiteSpace(line)) continue;

            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;

            if (!root.TryGetProperty("id", out var idEl) ||
                idEl.ValueKind != JsonValueKind.Number ||
                idEl.GetInt32() != id)
            {
                continue;
            }

            if (root.TryGetProperty("error", out var error))
                throw new InvalidOperationException($"MCP error for '{method}': {error.GetRawText()}");

            return root.GetProperty("result").Clone();
        }
    }

    private Task SendNotificationAsync(string method, object @params, CancellationToken ct)
    {
        var payload = new
        {
            jsonrpc = "2.0",
            method,
            @params,
        };
        return WriteLineAsync(JsonSerializer.Serialize(payload), ct);
    }

    private async Task WriteLineAsync(string json, CancellationToken ct)
    {
        await _stdin.WriteLineAsync(json.AsMemory(), ct);
        await _stdin.FlushAsync(ct);
    }

    private async Task PumpStderrAsync()
    {
        try
        {
            string? line;
            while ((line = await _process.StandardError.ReadLineAsync()) != null)
                Console.Error.WriteLine($"[server] {line}");
        }
        catch
        {
        }
    }

    public async ValueTask DisposeAsync()
    {
        try { _stdin.Close(); } catch { }
        try
        {
            if (!_process.HasExited)
            {
                _process.WaitForExit(2000);
                if (!_process.HasExited) _process.Kill(entireProcessTree: true);
            }
        }
        catch
        {
        }
        try { await _stderrPump.WaitAsync(TimeSpan.FromSeconds(1)); } catch { }
        _process.Dispose();
    }
}

public sealed record McpToolDescriptor(string Name, string Description, JsonElement InputSchema);
