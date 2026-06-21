using System.Text.Json.Nodes;

namespace Dotin.DotNetForum.LogAgent.AgentClient.Models;

public sealed class LiaraAgentModel : OpenAiCompatibleAgentModel
{
    public LiaraAgentModel(string baseUrl, string apiKey, string model)
        : base("Liara (Claude via OpenAI-compatible)", baseUrl, apiKey, model)
    {
    }

    protected override JsonObject BuildAssistantEcho(JsonObject responseMessage, string? contentText, JsonArray? toolCalls)
    {
        var echo = new JsonObject { ["role"] = "assistant" };
        if (contentText is not null)
            echo["content"] = contentText;
        if (toolCalls is not null && toolCalls.Count > 0)
            echo["tool_calls"] = SanitizeToolCalls(toolCalls);
        return echo;
    }

    private static JsonArray SanitizeToolCalls(JsonArray toolCalls)
    {
        var clean = new JsonArray();
        foreach (var tc in toolCalls)
        {
            if (tc is not JsonObject obj) continue;
            var entry = new JsonObject();
            if (obj["id"] is JsonNode id) entry["id"] = id.DeepClone();
            if (obj["type"] is JsonNode type) entry["type"] = type.DeepClone();
            if (obj["function"] is JsonNode fn) entry["function"] = fn.DeepClone();
            clean.Add(entry);
        }
        return clean;
    }
}
