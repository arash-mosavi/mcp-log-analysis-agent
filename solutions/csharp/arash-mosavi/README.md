# MCP Log Analysis Agent — arash-mosavi solution

Implementation of the *Intelligent Log Analyzer Agent* challenge with .NET 10 and the MCP protocol.

---

## Table of Contents

- [Architecture description](#architecture-description)
- [Instructions for running the MCP Server and Agent Client](#instructions-for-running-the-mcp-server-and-agent-client)
- [Instructions for running tests](#instructions-for-running-tests)
- [The type of Agent Provider used](#the-type-of-agent-provider-used)
- [Replacing the Mock implementation with a real LLM](#replacing-the-mock-implementation-with-a-real-llm)
- [Limitations and assumptions](#limitations-and-assumptions)
- [Sample execution output](#sample-execution-output)

---

## Architecture description

```text
User question
      │
      ▼
AgentClient (Console)
      │
      ├── IAgentModel  (Agent/)
      │      ├── MockAgentModel              ← default, offline, rule-based
      │      ├── AnthropicAgentModel
      │      ├── OpenAiCompatibleAgentModel  ← serves both OpenAI and DeepSeek
      │      └── LiaraAgentModel             ← override for the Liara Claude proxy
      │
      ▼
McpStdioClient (Mcp/)  ← JSON-RPC 2.0 over stdio, hand-rolled
      │
      ▼  stdin/stdout pipe
      │
McpServer (child process)
      │
      ├── ModelContextProtocol SDK  (stdio transport)
      │
      ▼
LogsTool (Tools/)
      │
      ▼
ILogProvider (Services/)
      └── SimulatedLogProvider   ← simulated Elasticsearch data
```

Five projects in the solution:

| Project | Role |
|---|---|
| `Dotin.DotNetForum.LogAgent.Contracts` | Shared model types (`LogEntry`, `LogLevel`) |
| `Dotin.DotNetForum.LogAgent.McpServer` | MCP server over stdio; `LogsTool` is a thin orchestrator that pulls data from `ILogProvider` |
| `Dotin.DotNetForum.LogAgent.AgentClient` | Console agent: factory → MCP child process → tool discovery → `IAgentModel.RunAsync` → final report |
| `Dotin.DotNetForum.LogAgent.McpServer.Tests` | Validation, DI, format, spec-required ERROR line tests |
| `Dotin.DotNetForum.LogAgent.AgentClient.Tests` | Mock parsing, tool selection, root-cause analysis, replaceability tests |

Separation principles:

- `Program.cs` in AgentClient has no knowledge of any concrete provider — it only sees `IAgentModel`.
- `LogsTool` has no data-generation logic — everything is sourced from `ILogProvider`.
- `McpStdioClient` is hand-written so the client side honours the spec preference: no heavy off-the-shelf MCP client package.

---

## Instructions for running the MCP Server and Agent Client

From the root of this folder (`solutions/csharp/arash-mosavi/`):

```bash
# Prerequisite
dotnet --version            # 10.x

# Build the whole solution
dotnet build Dotin.DotNetForum.LogAgent.slnx

# Run the Agent Client (default profile = Mock, no API key required)
dotnet run --project src/Dotin.DotNetForum.LogAgent.AgentClient

# The Agent Client automatically launches the MCP Server as a child process
# over stdio (ServerLauncher probes six likely paths for the server dll).

# Custom question (second positional arg; the first is an optional server-path override)
dotnet run --project src/Dotin.DotNetForum.LogAgent.AgentClient \
    -- "" "Why is the order service throwing errors in the last 30 minutes?"

# Run the MCP Server standalone (for debug / introspection)
dotnet run --project src/Dotin.DotNetForum.LogAgent.McpServer
```

---

## Instructions for running tests

```bash
dotnet test Dotin.DotNetForum.LogAgent.slnx
```

Current coverage:

| Project | Count | Scope |
|---|---:|---|
| `Dotin.DotNetForum.LogAgent.McpServer.Tests` | 13 | `GetLogs` input validation, `ILogProvider` DI, `LogEntry` formatting, spec-required ERROR line, time-window bounds |
| `Dotin.DotNetForum.LogAgent.AgentClient.Tests` | 8 | Persian/English service extraction, hour→minute conversion, documented-default announcement, log-grounded root-cause report, graceful handling of missing tool / unknown service, interface replaceability |

All tests are 100% offline — no network calls and no API keys required.

---

## The type of Agent Provider used

The default provider is **Mock** (offline, rule-based). It runs the full main scenario without any API key — which is consistent with the spec:

> Connecting to a real LLM is optional ... a correctly designed Mock Model can receive full points for this section.

### Abstraction

```csharp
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
```

### MockAgentModel — behaviour

1. **Tool selection**: looks up the available tools for one named `GetLogs` (case-insensitive). The name is not hard-coded into a call — if the server registers it under a different name, the agent reports the mismatch gracefully.
2. **Service-name extraction**: a configurable map `MockAgentSettings.ServiceAliases` provides **canonical → aliases**:
   ```csharp
   ["PaymentService"]      = ["payment", "پرداخت"]
   ["OrderService"]        = ["order", "سفارش"]
   ["UserService"]         = ["user", "کاربر"]
   ["AuthService"]         = ["auth", "احراز"]
   ["NotificationService"] = ["notification", "اعلان", "اطلاع‌رسانی"]
   ```
   This is the "Configuration / Metadata to map a human-readable service name to its technical service identifier" implementation listed as acceptable in the spec. Adding a new service is a single row in the map.
3. **Time-window extraction**: separate regexes for hours and minutes, with Persian/Arabic digit normalisation to ASCII, and Persian + English keywords (`hour|hr|h|ساعت|minute|min|m|دقیقه`). If neither matches, the agent falls back to `DefaultMinutesAgo` (= 15) **and announces this in the final report** (per Scenario 2 of the spec: "if a documented default value is used, that value must be clearly stated").
4. **Tool call construction**: builds a `Dictionary<string, JsonElement>` with `serviceName` and `minutesAgo`, then dispatches it via the `McpToolInvoker` delegate (which is wired to `McpStdioClient.CallToolAsync`). The call is logged to stdout as `[agent → tool]`.
5. **Log analysis**: collects `[ERROR]` and `[WARN]` lines, then extracts root-cause metadata using regexes `timeout after (\d+)ms on (\S+)` and `HTTP (5\d{2})`, **and injects those values into a Persian report template**. The final answer is not a fixed string — if the server returns different logs, the report adapts.

Alongside the Mock, four real `IAgentModel` implementations ship in `Models/`: `AnthropicAgentModel` (official Anthropic SDK), `OpenAiCompatibleAgentModel` (hand-rolled HTTP for OpenAI and DeepSeek), and `LiaraAgentModel : OpenAiCompatibleAgentModel` (small override for Liara-proxy quirks).

---

## Replacing the Mock implementation with a real LLM

No code change is required. Just set the `LLM_PROVIDER` environment variable:

| Provider | `LLM_PROVIDER` | Required env | Optional env |
|---|---|---|---|
| Mock | `mock` | — | — |
| Anthropic | `anthropic` | `ANTHROPIC_API_KEY` | `ANTHROPIC_MODEL`, `ANTHROPIC_BASE_URL` |
| OpenAI | `openai` | `OPENAI_API_KEY` | `OPENAI_MODEL`, `OPENAI_BASE_URL` |
| DeepSeek | `deepseek` | `DEEPSEEK_API_KEY` | `DEEPSEEK_MODEL`, `DEEPSEEK_BASE_URL` |
| Liara | `liara` | `LIARA_API_KEY`, `LIARA_BASE_URL` | `LIARA_MODEL` |

The convenient dev path: five profiles are defined in `src/Dotin.DotNetForum.LogAgent.AgentClient/Properties/launchSettings.json`:

```bash
dotnet run --project src/Dotin.DotNetForum.LogAgent.AgentClient --launch-profile mock      # default, offline
dotnet run --project src/Dotin.DotNetForum.LogAgent.AgentClient --launch-profile anthropic
dotnet run --project src/Dotin.DotNetForum.LogAgent.AgentClient --launch-profile openai
dotnet run --project src/Dotin.DotNetForum.LogAgent.AgentClient --launch-profile deepseek
dotnet run --project src/Dotin.DotNetForum.LogAgent.AgentClient --launch-profile liara
```

To add an entirely new provider:
1. Add a class in `Models/` implementing `IAgentModel` (or extending `OpenAiCompatibleAgentModel` for OpenAI-compatible APIs).
2. Add a `case` to `AgentModelFactory.Create`.
3. Add a profile to `launchSettings.json` for convenient switching.

`launchSettings.json` is gitignored — keep API keys local, never commit them.

---

## Limitations and assumptions

- **Simulated log data**: `SimulatedLogProvider` deterministically produces seven log lines spread across the requested time window. Pointing the tool at a real Elasticsearch (or any other source) only requires a new `ILogProvider` implementation and a one-line `AddSingleton` swap in `Program.cs` — no change to `LogsTool` is needed.
- **Mock service map** ships with five common services. Questions about a service outside this list cause the Mock to explicitly state that it does not recognise the name and to ask the user for an explicit name (no crash, no silent default).
- **Time-window parser** covers English and Persian, ASCII + Persian + Arabic digits, and the keywords `hour|hr|h|ساعت|minute|min|m|دقیقه`. Relative expressions such as "half an hour" or "a quarter of an hour" are not implemented in this revision (easy to add, but they widen the parser surface).
- **Iteration cap** for the LLM providers is set to six per query to avoid runaway tool-call loops when a model misbehaves.
- **MCP transport** is stdio only. HTTP transport is a server-side SDK concern; on the client side it would require a `McpHttpClient` with the same implicit interface as the current `McpStdioClient`.
- **API keys**: the default `mock` profile needs none, and `launchSettings.json` is gitignored. That is the only path that keeps keys out of source control by default.
- **Mock decision** is single-turn (one tool call, one report). The real-LLM providers loop turn-based and may issue more than one tool call if the model asks for it.

---

## Sample execution output

A run with the Mock provider (`--launch-profile mock`):

```text
[provider] Mock (offline rule-based agent) (mock-v1)
[server] launching: dotnet .../Dotin.DotNetForum.LogAgent.McpServer.dll
[server] info: ModelContextProtocol.Server.StdioServerTransport[857250842]
[server]       Server (stream) (Dotin.DotNetForum.LogAgent.McpServer) transport reading messages.
[server] info: Microsoft.Hosting.Lifetime[0]
[server]       Application started. Press Ctrl+C to shut down.
[server] tools: GetLogs

════════════════════════════════════════════════════════════════
[user] چرا سرویس پرداخت در ۱۵ دقیقه گذشته خطای ۵۰۰ می‌دهد؟
════════════════════════════════════════════════════════════════

[agent → tool] GetLogs({"serviceName":"PaymentService","minutesAgo":15})

[tool → agent]
Index: logs-paymentservice-2026.06.21
Window: 2026-06-21T12:27:27Z → 2026-06-21T12:42:27Z
--- entries ---
2026-06-21T12:27:27Z [INFO] - PaymentService - Service instance started, listening on :8080
2026-06-21T12:29:51Z [INFO] - PaymentService - Established pool to SQL-Server-01 (size=20)
2026-06-21T12:32:51Z [WARN] - PaymentService - Slow query on SQL-Server-01: SELECT * FROM transactions ... (1187ms)
2026-06-21T12:35:51Z [WARN] - PaymentService - Connection pool saturation: 19/20 in use on SQL-Server-01
2026-06-21T12:37:39Z [ERROR] - PaymentService - Database connection timeout after 30000ms on SQL-Server-01
2026-06-21T12:38:15Z [ERROR] - PaymentService - HTTP 500 returned to client: "upstream database unavailable"
2026-06-21T12:38:51Z [ERROR] - PaymentService - Database connection timeout after 30000ms on SQL-Server-01

════════════════════════════════════════════════════════════════
[agent → user]
════════════════════════════════════════════════════════════════
تحلیل لاگ‌های سرویس PaymentService در 15 دقیقه‌ی گذشته:

تعداد ERROR ها: 3 — تعداد WARN قبلی: 2

علت اصلی:
اتصال PaymentService به دیتابیس SQL-Server-01 بعد از 30 ثانیه با timeout مواجه شده؛ به همین دلیل سرویس به مشتری HTTP 500 برگردانده.

نشانه‌های اخطار قبل از بروز خطا:
  - 2026-06-21T12:32:51Z [WARN] - PaymentService - Slow query on SQL-Server-01: SELECT * FROM transactions ... (1187ms)
  - 2026-06-21T12:35:51Z [WARN] - PaymentService - Connection pool saturation: 19/20 in use on SQL-Server-01
```

The user-facing question and the final Persian report are kept verbatim because the spec example uses Persian on both ends; the rest of the README is English per project preference. The output above is real (captured from the last verification run), not a synthetic example.
