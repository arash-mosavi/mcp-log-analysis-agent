using System.Text.Json;
using Dotin.DotNetForum.LogAgent.AgentClient.Agent;
using Dotin.DotNetForum.LogAgent.AgentClient.Mcp;
using Xunit;

namespace Dotin.DotNetForum.LogAgent.AgentClient.Tests;

public sealed class MockAgentModelTests
{
    private const string SampleLogPayload = """
        Index: logs-paymentservice-2026.06.21
        Window: 2026-06-21T11:04:41Z → 2026-06-21T11:19:41Z
        --- entries ---
        2026-06-21T11:04:41Z [INFO] - PaymentService - Service instance started, listening on :8080
        2026-06-21T11:10:05Z [WARN] - PaymentService - Slow query on SQL-Server-01: SELECT * FROM transactions ... (1187ms)
        2026-06-21T11:13:05Z [WARN] - PaymentService - Connection pool saturation: 19/20 in use on SQL-Server-01
        2026-06-21T11:14:53Z [ERROR] - PaymentService - Database connection timeout after 30000ms on SQL-Server-01
        2026-06-21T11:15:29Z [ERROR] - PaymentService - HTTP 500 returned to client: "upstream database unavailable"
        """;

    private static readonly IReadOnlyList<McpToolDescriptor> ToolList =
    [
        new("GetLogs", "Fetch logs", default),
    ];

    private static McpToolInvoker InvokerReturning(string payload, IDictionary<string, JsonElement>? captured = null) =>
        (name, args, _) =>
        {
            if (captured is not null)
                foreach (var kv in args) captured[kv.Key] = kv.Value;
            return Task.FromResult(payload);
        };

    [Fact]
    public async Task RunAsync_ExtractsPaymentServiceFromPersianMessage()
    {
        var captured = new Dictionary<string, JsonElement>();
        var agent = new MockAgentModel(MockAgentSettings.Default);

        await agent.RunAsync(
            systemPrompt: "",
            userQuestion: "چرا سرویس پرداخت در ۱۵ دقیقه گذشته خطای ۵۰۰ می‌دهد؟",
            mcpTools: ToolList,
            invokeTool: InvokerReturning(SampleLogPayload, captured),
            ct: CancellationToken.None);

        Assert.Equal("PaymentService", captured["serviceName"].GetString());
        Assert.Equal(15, captured["minutesAgo"].GetInt32());
    }

    [Fact]
    public async Task RunAsync_ExtractsServiceFromEnglishMessage()
    {
        var captured = new Dictionary<string, JsonElement>();
        var agent = new MockAgentModel(MockAgentSettings.Default);

        await agent.RunAsync(
            systemPrompt: "",
            userQuestion: "Why is the payment service throwing HTTP 500 errors in the last 30 minutes?",
            mcpTools: ToolList,
            invokeTool: InvokerReturning(SampleLogPayload, captured),
            ct: CancellationToken.None);

        Assert.Equal("PaymentService", captured["serviceName"].GetString());
        Assert.Equal(30, captured["minutesAgo"].GetInt32());
    }

    [Fact]
    public async Task RunAsync_ConvertsHoursToMinutes()
    {
        var captured = new Dictionary<string, JsonElement>();
        var agent = new MockAgentModel(MockAgentSettings.Default);

        await agent.RunAsync(
            systemPrompt: "",
            userQuestion: "Errors in payment service for the last 2 hours",
            mcpTools: ToolList,
            invokeTool: InvokerReturning(SampleLogPayload, captured),
            ct: CancellationToken.None);

        Assert.Equal(120, captured["minutesAgo"].GetInt32());
    }

    [Fact]
    public async Task RunAsync_UsesDocumentedDefaultWhenTimeMissing_AndAnnouncesIt()
    {
        var captured = new Dictionary<string, JsonElement>();
        var settings = new MockAgentSettings(
            new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase)
            {
                ["PaymentService"] = ["payment", "پرداخت"],
            },
            DefaultMinutesAgo: 20);
        var agent = new MockAgentModel(settings);

        var report = await agent.RunAsync(
            systemPrompt: "",
            userQuestion: "چرا سرویس پرداخت خطا می‌دهد؟",
            mcpTools: ToolList,
            invokeTool: InvokerReturning(SampleLogPayload, captured),
            ct: CancellationToken.None);

        Assert.Equal(20, captured["minutesAgo"].GetInt32());
        Assert.NotNull(report);
        Assert.Contains("پیش‌فرض", report!);
        Assert.Contains("20", report);
    }

    [Fact]
    public async Task RunAsync_ProducesGroundedRootCauseReport()
    {
        var agent = new MockAgentModel(MockAgentSettings.Default);

        var report = await agent.RunAsync(
            systemPrompt: "",
            userQuestion: "چرا سرویس پرداخت در ۱۵ دقیقه گذشته خطای ۵۰۰ می‌دهد؟",
            mcpTools: ToolList,
            invokeTool: InvokerReturning(SampleLogPayload),
            ct: CancellationToken.None);

        Assert.NotNull(report);
        Assert.Contains("PaymentService", report!);
        Assert.Contains("SQL-Server-01", report);
        Assert.Contains("30 ثانیه", report);
        Assert.Contains("HTTP", report);
        Assert.Contains("500", report);
    }

    [Fact]
    public async Task RunAsync_ReportsMissingToolGracefully()
    {
        var agent = new MockAgentModel(MockAgentSettings.Default);

        var report = await agent.RunAsync(
            systemPrompt: "",
            userQuestion: "چرا سرویس پرداخت در ۱۵ دقیقه گذشته خطای ۵۰۰ می‌دهد؟",
            mcpTools: [],
            invokeTool: InvokerReturning(SampleLogPayload),
            ct: CancellationToken.None);

        Assert.NotNull(report);
        Assert.Contains("GetLogs", report!);
    }

    [Fact]
    public async Task RunAsync_ReportsUnknownServiceGracefully()
    {
        var agent = new MockAgentModel(MockAgentSettings.Default);

        var report = await agent.RunAsync(
            systemPrompt: "",
            userQuestion: "چرا سرویس فلان خطا می‌دهد؟",
            mcpTools: ToolList,
            invokeTool: InvokerReturning(SampleLogPayload),
            ct: CancellationToken.None);

        Assert.NotNull(report);
        Assert.Contains("نام سرویس", report!);
    }

    [Fact]
    public void Implements_IAgentModel_ContractAndIsReplaceable()
    {
        IAgentModel asInterface = new MockAgentModel(MockAgentSettings.Default);
        Assert.NotNull(asInterface.DisplayName);
        Assert.NotNull(asInterface.Model);
        asInterface.Dispose();
    }
}
