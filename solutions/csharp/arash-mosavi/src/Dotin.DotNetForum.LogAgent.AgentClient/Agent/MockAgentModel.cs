using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Dotin.DotNetForum.LogAgent.AgentClient.Mcp;

namespace Dotin.DotNetForum.LogAgent.AgentClient.Agent;

public sealed class MockAgentModel : IAgentModel
{
    private const string LogsToolName = "GetLogs";

    private static readonly Regex HourPattern = new(@"(\d+)\s*(hours?|hrs?|h\b|ساعت)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex MinutePattern = new(@"(\d+)\s*(minutes?|mins?|m\b|دقیقه)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex ErrorLinePattern = new(@"\[ERROR\]", RegexOptions.Compiled);
    private static readonly Regex WarnLinePattern = new(@"\[WARN\]", RegexOptions.Compiled);
    private static readonly Regex TimeoutPattern = new(@"timeout after (\d+)ms on (\S+)", RegexOptions.Compiled);
    private static readonly Regex Http5xxPattern = new(@"HTTP (5\d{2})", RegexOptions.Compiled);

    private readonly MockAgentSettings _settings;

    public string DisplayName => "Mock (offline rule-based agent)";
    public string Model => "mock-v1";

    public MockAgentModel(MockAgentSettings settings)
    {
        _settings = settings;
    }

    public async Task<string?> RunAsync(
        string systemPrompt,
        string userQuestion,
        IReadOnlyList<McpToolDescriptor> mcpTools,
        McpToolInvoker invokeTool,
        CancellationToken ct)
    {
        var tool = mcpTools.FirstOrDefault(t => t.Name.Equals(LogsToolName, StringComparison.OrdinalIgnoreCase));
        if (tool is null)
            return $"خطا: ابزار '{LogsToolName}' روی MCP server در دسترس نیست. ابزارهای موجود: {string.Join(", ", mcpTools.Select(t => t.Name))}";

        var serviceName = ResolveServiceName(userQuestion);
        if (serviceName is null)
            return "نتوانستم نام سرویس را از سؤال استخراج کنم. لطفاً نام سرویس را صریح ذکر کنید (مثلاً «PaymentService» یا «سرویس پرداخت»).";

        var (minutesAgo, usedDefault) = ResolveMinutesAgo(userQuestion);

        var arguments = new Dictionary<string, JsonElement>
        {
            ["serviceName"] = JsonSerializer.SerializeToElement(serviceName),
            ["minutesAgo"] = JsonSerializer.SerializeToElement(minutesAgo),
        };

        Console.WriteLine($"[agent → tool] {tool.Name}({JsonSerializer.Serialize(arguments)})");
        Console.WriteLine();

        var toolOutput = await invokeTool(tool.Name, arguments, ct);

        Console.WriteLine("[tool → agent]");
        Console.WriteLine(toolOutput);
        Console.WriteLine();

        return BuildReport(toolOutput, serviceName, minutesAgo, usedDefault);
    }

    private string? ResolveServiceName(string message)
    {
        var lower = message.ToLowerInvariant();
        foreach (var (canonical, aliases) in _settings.ServiceAliases)
        {
            foreach (var alias in aliases)
            {
                if (lower.Contains(alias.ToLowerInvariant()))
                    return canonical;
            }
        }
        return null;
    }

    private (int minutes, bool usedDefault) ResolveMinutesAgo(string message)
    {
        var normalized = NormalizeDigits(message);

        var hour = HourPattern.Match(normalized);
        if (hour.Success && int.TryParse(hour.Groups[1].Value, out var h))
            return (h * 60, false);

        var minute = MinutePattern.Match(normalized);
        if (minute.Success && int.TryParse(minute.Groups[1].Value, out var m))
            return (m, false);

        return (_settings.DefaultMinutesAgo, true);
    }

    private static string NormalizeDigits(string input)
    {
        var sb = new StringBuilder(input.Length);
        foreach (var c in input)
        {
            if (c >= '۰' && c <= '۹') sb.Append((char)('0' + (c - '۰')));
            else if (c >= '٠' && c <= '٩') sb.Append((char)('0' + (c - '٠')));
            else sb.Append(c);
        }
        return sb.ToString();
    }

    private static string BuildReport(string toolOutput, string service, int minutes, bool usedDefault)
    {
        var lines = toolOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var errors = lines.Where(l => ErrorLinePattern.IsMatch(l)).ToList();
        var warns = lines.Where(l => WarnLinePattern.IsMatch(l)).ToList();

        var sb = new StringBuilder();
        sb.Append("تحلیل لاگ‌های سرویس ").Append(service)
          .Append(" در ").Append(minutes).AppendLine(" دقیقه‌ی گذشته:");
        sb.AppendLine();

        if (usedDefault)
        {
            sb.Append("نکته: چون پنجره‌ی زمانی در سؤال صریح ذکر نشده بود، مقدار پیش‌فرض ")
              .Append(minutes).AppendLine(" دقیقه استفاده شد.");
            sb.AppendLine();
        }

        if (errors.Count == 0)
        {
            sb.AppendLine("هیچ خط [ERROR] ای در این بازه پیدا نشد. سرویس از نظر لاگ پاک به نظر می‌رسد.");
            return sb.ToString();
        }

        sb.Append("تعداد ERROR ها: ").Append(errors.Count);
        if (warns.Count > 0) sb.Append(" — تعداد WARN قبلی: ").Append(warns.Count);
        sb.AppendLine();
        sb.AppendLine();

        var joined = string.Join('\n', errors);
        var timeout = TimeoutPattern.Match(joined);
        var http5xx = Http5xxPattern.Match(joined);

        sb.AppendLine("علت اصلی:");
        if (timeout.Success)
        {
            var ms = int.Parse(timeout.Groups[1].Value);
            var server = timeout.Groups[2].Value;
            sb.Append("اتصال ").Append(service)
              .Append(" به دیتابیس ").Append(server)
              .Append(" بعد از ").Append(ms / 1000)
              .Append(" ثانیه با timeout مواجه شده");
            if (http5xx.Success)
                sb.Append("؛ به همین دلیل سرویس به مشتری HTTP ")
                  .Append(http5xx.Groups[1].Value)
                  .Append(" برگردانده");
            sb.AppendLine(".");
        }
        else
        {
            sb.AppendLine("الگوی استاندارد timeout/HTTP در خطاها شناسایی نشد. خطاهای موجود:");
            foreach (var err in errors.Take(3))
                sb.Append("  - ").AppendLine(err.Trim());
        }

        if (warns.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("نشانه‌های اخطار قبل از بروز خطا:");
            foreach (var w in warns.Take(3))
                sb.Append("  - ").AppendLine(w.Trim());
        }

        return sb.ToString();
    }

    public void Dispose() { }
}

public sealed record MockAgentSettings(
    IReadOnlyDictionary<string, IReadOnlyList<string>> ServiceAliases,
    int DefaultMinutesAgo)
{
    public static MockAgentSettings Default { get; } = new(
        new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase)
        {
            ["PaymentService"]      = ["payment", "پرداخت"],
            ["OrderService"]        = ["order", "سفارش"],
            ["UserService"]         = ["user", "کاربر"],
            ["AuthService"]         = ["auth", "احراز"],
            ["NotificationService"] = ["notification", "اعلان", "اطلاع‌رسانی"],
        },
        DefaultMinutesAgo: 15);
}
