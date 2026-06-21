using System.Text;
using System.Text.Json;
using Anthropic;
using Anthropic.Core;
using Anthropic.Models.Messages;
using Dotin.DotNetForum.LogAgent.AgentClient.Agent;
using Dotin.DotNetForum.LogAgent.AgentClient.Mcp;

namespace Dotin.DotNetForum.LogAgent.AgentClient.Models;

public sealed class AnthropicAgentModel : IAgentModel
{
    private const int MaxIterations = 6;
    private const int MaxTokens = 4096;

    private readonly AnthropicClient _client;

    public string DisplayName => "Anthropic Claude";
    public string Model { get; }

    public AnthropicAgentModel(string apiKey, string model, string? baseUrl = null)
    {
        Model = model;
        var options = new ClientOptions { ApiKey = apiKey };
        if (!string.IsNullOrWhiteSpace(baseUrl))
            options.BaseUrl = baseUrl;
        _client = new AnthropicClient(options);
    }

    public async Task<string?> RunAsync(
        string systemPrompt,
        string userQuestion,
        IReadOnlyList<McpToolDescriptor> mcpTools,
        McpToolInvoker invokeTool,
        CancellationToken ct)
    {
        var tools = mcpTools.Select(t => new Tool
        {
            Name = t.Name,
            Description = t.Description,
            InputSchema = BuildInputSchema(t.InputSchema),
        }).ToList();

        var messages = new List<MessageParam>
        {
            new() { Role = Role.User, Content = userQuestion },
        };

        for (var iteration = 1; iteration <= MaxIterations; iteration++)
        {
            var response = await _client.Messages.Create(new MessageCreateParams
            {
                Model = Model,
                MaxTokens = MaxTokens,
                System = systemPrompt,
                Tools = [.. tools],
                Messages = [.. messages],
            });

            List<ContentBlockParam> assistantContent = [];
            List<ContentBlockParam> toolResults = [];
            var finalText = new StringBuilder();

            foreach (var block in response.Content)
            {
                if (block.TryPickText(out TextBlock? text))
                {
                    assistantContent.Add(new TextBlockParam { Text = text.Text });
                    if (finalText.Length > 0) finalText.AppendLine();
                    finalText.Append(text.Text);
                }
                else if (block.TryPickToolUse(out ToolUseBlock? toolUse))
                {
                    var arguments = ToArgumentsDictionary(toolUse.Input);

                    Console.WriteLine($"[agent → tool] {toolUse.Name}({JsonSerializer.Serialize(arguments)})");
                    Console.WriteLine();

                    assistantContent.Add(new ToolUseBlockParam
                    {
                        ID = toolUse.ID,
                        Name = toolUse.Name,
                        Input = toolUse.Input,
                    });

                    var toolOutput = await invokeTool(toolUse.Name, arguments, ct);

                    Console.WriteLine("[tool → agent]");
                    Console.WriteLine(toolOutput);
                    Console.WriteLine();

                    toolResults.Add(new ToolResultBlockParam
                    {
                        ToolUseID = toolUse.ID,
                        Content = toolOutput,
                    });
                }
            }

            if (toolResults.Count == 0)
                return finalText.Length > 0 ? finalText.ToString() : null;

            messages.Add(new MessageParam { Role = Role.Assistant, Content = assistantContent });
            messages.Add(new MessageParam { Role = Role.User, Content = toolResults });
        }

        return null;
    }

    private static InputSchema BuildInputSchema(JsonElement schemaElement)
    {
        Dictionary<string, JsonElement>? properties = null;
        List<string>? required = null;

        if (schemaElement.ValueKind == JsonValueKind.Object)
        {
            if (schemaElement.TryGetProperty("properties", out var props) &&
                props.ValueKind == JsonValueKind.Object)
            {
                properties = new Dictionary<string, JsonElement>();
                foreach (var prop in props.EnumerateObject())
                    properties[prop.Name] = prop.Value.Clone();
            }

            if (schemaElement.TryGetProperty("required", out var req) &&
                req.ValueKind == JsonValueKind.Array)
            {
                required = [.. req.EnumerateArray()
                    .Select(e => e.GetString() ?? "")
                    .Where(s => s.Length > 0)];
            }
        }

        return new InputSchema
        {
            Properties = properties ?? new Dictionary<string, JsonElement>(),
            Required = required ?? [],
        };
    }

    private static Dictionary<string, JsonElement> ToArgumentsDictionary(object? input)
    {
        var element = JsonSerializer.SerializeToElement(input);
        var result = new Dictionary<string, JsonElement>();
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in element.EnumerateObject())
                result[prop.Name] = prop.Value.Clone();
        }
        return result;
    }

    public void Dispose() { }
}
