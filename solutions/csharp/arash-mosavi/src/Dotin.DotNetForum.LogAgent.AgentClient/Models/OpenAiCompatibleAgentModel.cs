using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Dotin.DotNetForum.LogAgent.AgentClient.Agent;
using Dotin.DotNetForum.LogAgent.AgentClient.Mcp;

namespace Dotin.DotNetForum.LogAgent.AgentClient.Models;

public class OpenAiCompatibleAgentModel : IAgentModel
{
    private const int MaxIterations = 6;
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromMinutes(2);

    private readonly HttpClient _http;
    private readonly Uri _endpoint;

    public string DisplayName { get; }
    public string Model { get; }

    public OpenAiCompatibleAgentModel(string displayName, string baseUrl, string apiKey, string model)
    {
        DisplayName = displayName;
        Model = model;
        _endpoint = new Uri(baseUrl.TrimEnd('/') + "/chat/completions");
        _http = new HttpClient { Timeout = RequestTimeout };
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
    }

    public async Task<string?> RunAsync(
        string systemPrompt,
        string userQuestion,
        IReadOnlyList<McpToolDescriptor> mcpTools,
        McpToolInvoker invokeTool,
        CancellationToken ct)
    {
        var toolsTemplate = new JsonArray();
        foreach (var t in mcpTools)
            toolsTemplate.Add(BuildToolNode(t));

        var messages = new JsonArray
        {
            new JsonObject { ["role"] = "system", ["content"] = systemPrompt },
            new JsonObject { ["role"] = "user", ["content"] = userQuestion },
        };

        for (var iteration = 1; iteration <= MaxIterations; iteration++)
        {
            var requestBody = new JsonObject
            {
                ["model"] = Model,
                ["messages"] = messages.DeepClone(),
                ["tools"] = toolsTemplate.DeepClone(),
                ["tool_choice"] = "auto",
            };

            using var req = new HttpRequestMessage(HttpMethod.Post, _endpoint)
            {
                Content = new StringContent(requestBody.ToJsonString(), Encoding.UTF8, "application/json"),
            };

            using var resp = await _http.SendAsync(req, ct);
            var bodyText = await resp.Content.ReadAsStringAsync(ct);
            if (!resp.IsSuccessStatusCode)
                throw new InvalidOperationException($"{DisplayName} API returned {(int)resp.StatusCode}: {bodyText}");

            var root = JsonNode.Parse(bodyText)
                ?? throw new InvalidOperationException($"{DisplayName} returned an empty body.");

            if (root["choices"] is not JsonArray choices || choices.Count == 0)
                throw new InvalidOperationException($"{DisplayName} returned no choices: {bodyText}");

            var message = choices[0]?["message"]?.AsObject()
                ?? throw new InvalidOperationException($"{DisplayName} returned a choice without a message: {bodyText}");

            var contentText = message["content"] is JsonValue cv && cv.TryGetValue<string>(out var s) ? s : null;
            var toolCalls = message["tool_calls"] as JsonArray;

            messages.Add(BuildAssistantEcho(message, contentText, toolCalls));

            if (toolCalls is null || toolCalls.Count == 0)
                return contentText;

            foreach (var call in toolCalls)
            {
                if (call is null) continue;
                var id = call["id"]?.GetValue<string>()
                    ?? throw new InvalidOperationException($"{DisplayName} returned a tool call without an id: {call}");
                var fn = call["function"]?.AsObject()
                    ?? throw new InvalidOperationException($"{DisplayName} returned a tool call without a function: {call}");
                var name = fn["name"]?.GetValue<string>()
                    ?? throw new InvalidOperationException($"{DisplayName} returned a function without a name: {fn}");
                var argsJson = fn["arguments"]?.GetValue<string>() ?? "{}";
                var argsDict = ParseArguments(argsJson);

                Console.WriteLine($"[agent → tool] {name}({argsJson})");
                Console.WriteLine();

                var output = await invokeTool(name, argsDict, ct);

                Console.WriteLine("[tool → agent]");
                Console.WriteLine(output);
                Console.WriteLine();

                messages.Add(new JsonObject
                {
                    ["role"] = "tool",
                    ["tool_call_id"] = id,
                    ["content"] = output,
                });
            }
        }

        return null;
    }

    protected virtual JsonObject BuildAssistantEcho(JsonObject responseMessage, string? contentText, JsonArray? toolCalls)
        => (JsonObject)responseMessage.DeepClone();

    private static JsonObject BuildToolNode(McpToolDescriptor t)
    {
        var parameters = t.InputSchema.ValueKind == JsonValueKind.Object
            ? JsonNode.Parse(t.InputSchema.GetRawText())!
            : new JsonObject { ["type"] = "object", ["properties"] = new JsonObject() };

        return new JsonObject
        {
            ["type"] = "function",
            ["function"] = new JsonObject
            {
                ["name"] = t.Name,
                ["description"] = t.Description,
                ["parameters"] = parameters,
            },
        };
    }

    private static Dictionary<string, JsonElement> ParseArguments(string argsJson)
    {
        var dict = new Dictionary<string, JsonElement>();
        if (string.IsNullOrWhiteSpace(argsJson)) return dict;

        using var doc = JsonDocument.Parse(argsJson);
        if (doc.RootElement.ValueKind != JsonValueKind.Object) return dict;
        foreach (var prop in doc.RootElement.EnumerateObject())
            dict[prop.Name] = prop.Value.Clone();
        return dict;
    }

    public void Dispose() => _http.Dispose();
}
