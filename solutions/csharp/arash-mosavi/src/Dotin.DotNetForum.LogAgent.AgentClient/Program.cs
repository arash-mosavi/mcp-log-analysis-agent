using Dotin.DotNetForum.LogAgent.AgentClient.Agent;
using Dotin.DotNetForum.LogAgent.AgentClient.Mcp;

const string DefaultQuestion = "چرا سرویس پرداخت در ۱۵ دقیقه گذشته خطای ۵۰۰ می‌دهد؟";

const string SystemPrompt = """
    You are a senior DevOps engineer triaging a production incident. You have access
    to a single MCP tool, GetLogs(serviceName, minutesAgo), that returns raw log
    lines from Elasticsearch for the given service over the last N minutes.

    Workflow:
      1. Parse the user's natural-language question (it may be in Persian or English).
      2. Decide whether you need logs. If yes, call GetLogs with the inferred parameters
         exactly once (you can call it again only if the first result is insufficient).
      3. Analyse the returned log lines. Identify the root cause by quoting the most
         relevant ERROR line and supporting WARN lines.
      4. Produce the final answer to the user in Persian (Farsi). Be concise, factual,
         and ground every claim in a specific log line. Do not invent details that are
         not present in the logs.

    The user's question:
    """;

IAgentModel agent;
try
{
    agent = AgentModelFactory.Create();
}
catch (ProviderConfigurationException ex)
{
    Console.Error.WriteLine($"خطا: پیکربندی Agent ناقص است — {ex.Message}");
    Console.Error.WriteLine();
    Console.Error.WriteLine("یکی از مقادیر زیر را برای LLM_PROVIDER ست کن (پیش‌فرض mock، بدون نیاز به API key اجرا می‌شود):");
    Console.Error.WriteLine("  mock      -> بدون نیاز به هیچ کلید");
    Console.Error.WriteLine("  anthropic -> ANTHROPIC_API_KEY  (اختیاری: ANTHROPIC_MODEL, ANTHROPIC_BASE_URL)");
    Console.Error.WriteLine("  openai    -> OPENAI_API_KEY     (اختیاری: OPENAI_MODEL, OPENAI_BASE_URL)");
    Console.Error.WriteLine("  deepseek  -> DEEPSEEK_API_KEY   (اختیاری: DEEPSEEK_MODEL, DEEPSEEK_BASE_URL)");
    Console.Error.WriteLine("  liara     -> LIARA_API_KEY + LIARA_BASE_URL (اختیاری: LIARA_MODEL)");
    return 1;
}

using (agent)
{
    var question = args.Length > 1 ? args[1] : DefaultQuestion;

    ServerLaunchCommand serverLaunch;
    try
    {
        serverLaunch = ServerLauncher.Resolve(args.Length > 0 ? args[0] : null);
    }
    catch (InvalidOperationException ex)
    {
        Console.Error.WriteLine($"خطا: MCP Server پیدا نشد — {ex.Message}");
        return 3;
    }

    using var cts = new CancellationTokenSource();
    Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

    Console.WriteLine($"[provider] {agent.DisplayName} ({agent.Model})");
    Console.WriteLine($"[server] launching: {serverLaunch.Command} {string.Join(' ', serverLaunch.Arguments)}");

    McpStdioClient mcp;
    try
    {
        mcp = await McpStdioClient.ConnectAsync(serverLaunch.Command, serverLaunch.Arguments, cts.Token);
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine();
        Console.Error.WriteLine("خطا: اتصال به MCP Server برقرار نشد — بررسی لاگ‌ها امکان‌پذیر نیست.");
        Console.Error.WriteLine($"دلیل فنی: {ex.GetType().Name}: {ex.Message}");
        return 4;
    }

    await using (mcp)
    {
        IReadOnlyList<McpToolDescriptor> tools;
        try
        {
            tools = await mcp.ListToolsAsync(cts.Token);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine();
            Console.Error.WriteLine("خطا: MCP Server به درخواست tools/list پاسخ نداد. تحلیل ممکن نیست.");
            Console.Error.WriteLine($"دلیل فنی: {ex.GetType().Name}: {ex.Message}");
            return 5;
        }

        Console.WriteLine($"[server] tools: {string.Join(", ", tools.Select(t => t.Name))}");
        Console.WriteLine();

        Console.WriteLine("════════════════════════════════════════════════════════════════");
        Console.WriteLine($"[user] {question}");
        Console.WriteLine("════════════════════════════════════════════════════════════════");
        Console.WriteLine();

        string? finalAnswer;
        try
        {
            finalAnswer = await agent.RunAsync(
                SystemPrompt,
                question,
                tools,
                mcp.CallToolAsync,
                cts.Token);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine();
            Console.Error.WriteLine("خطا: Agent در حین تحلیل با مشکل مواجه شد.");
            Console.Error.WriteLine($"دلیل فنی: {ex.GetType().Name}: {ex.Message}");
            return 6;
        }

        if (finalAnswer is null)
        {
            Console.Error.WriteLine("Agent به مرز iteration رسید یا پاسخ نهایی تولید نکرد.");
            return 2;
        }

        Console.WriteLine("════════════════════════════════════════════════════════════════");
        Console.WriteLine("[agent → user]");
        Console.WriteLine("════════════════════════════════════════════════════════════════");
        Console.WriteLine(finalAnswer);
    }
}

return 0;
