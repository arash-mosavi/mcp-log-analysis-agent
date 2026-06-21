using Dotin.DotNetForum.LogAgent.AgentClient.Models;

namespace Dotin.DotNetForum.LogAgent.AgentClient.Agent;

public static class AgentModelFactory
{
    private const string DefaultProvider = "mock";

    private const string DefaultAnthropicModel = "claude-opus-4-8";
    private const string DefaultOpenAiModel = "gpt-4o";
    private const string DefaultOpenAiBaseUrl = "https://api.openai.com/v1";
    private const string DefaultDeepSeekModel = "deepseek-chat";
    private const string DefaultDeepSeekBaseUrl = "https://api.deepseek.com";
    private const string DefaultLiaraModel = "anthropic/claude-opus-4.8";

    public static IAgentModel Create()
    {
        var name = (Environment.GetEnvironmentVariable("LLM_PROVIDER") ?? DefaultProvider)
            .Trim()
            .ToLowerInvariant();

        return name switch
        {
            "mock" or "fake" => CreateMock(),
            "anthropic" or "claude" => CreateAnthropic(),
            "openai" or "gpt" => CreateOpenAi(),
            "deepseek" => CreateDeepSeek(),
            "liara" => CreateLiara(),
            _ => throw new ProviderConfigurationException(
                $"Unknown LLM_PROVIDER '{name}'. Expected one of: mock | anthropic | openai | deepseek | liara."),
        };
    }

    private static MockAgentModel CreateMock() => new(MockAgentSettings.Default);

    private static AnthropicAgentModel CreateAnthropic()
    {
        var apiKey = RequireEnv("ANTHROPIC_API_KEY");
        var model = NonEmpty(Environment.GetEnvironmentVariable("ANTHROPIC_MODEL")) ?? DefaultAnthropicModel;
        var baseUrl = NonEmpty(Environment.GetEnvironmentVariable("ANTHROPIC_BASE_URL"));
        return new AnthropicAgentModel(apiKey, model, baseUrl);
    }

    private static OpenAiCompatibleAgentModel CreateOpenAi()
    {
        var apiKey = RequireEnv("OPENAI_API_KEY");
        var model = NonEmpty(Environment.GetEnvironmentVariable("OPENAI_MODEL")) ?? DefaultOpenAiModel;
        var baseUrl = NonEmpty(Environment.GetEnvironmentVariable("OPENAI_BASE_URL")) ?? DefaultOpenAiBaseUrl;
        return new OpenAiCompatibleAgentModel("OpenAI GPT", baseUrl, apiKey, model);
    }

    private static OpenAiCompatibleAgentModel CreateDeepSeek()
    {
        var apiKey = RequireEnv("DEEPSEEK_API_KEY");
        var model = NonEmpty(Environment.GetEnvironmentVariable("DEEPSEEK_MODEL")) ?? DefaultDeepSeekModel;
        var baseUrl = NonEmpty(Environment.GetEnvironmentVariable("DEEPSEEK_BASE_URL")) ?? DefaultDeepSeekBaseUrl;
        return new OpenAiCompatibleAgentModel("DeepSeek", baseUrl, apiKey, model);
    }

    private static LiaraAgentModel CreateLiara()
    {
        var apiKey = RequireEnv("LIARA_API_KEY");
        var baseUrl = RequireEnv("LIARA_BASE_URL");
        var model = NonEmpty(Environment.GetEnvironmentVariable("LIARA_MODEL")) ?? DefaultLiaraModel;
        return new LiaraAgentModel(baseUrl, apiKey, model);
    }

    private static string RequireEnv(string name)
    {
        var value = Environment.GetEnvironmentVariable(name);
        if (string.IsNullOrWhiteSpace(value))
            throw new ProviderConfigurationException($"{name} environment variable is not set.");
        return value;
    }

    private static string? NonEmpty(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value;
}

public sealed class ProviderConfigurationException(string message) : Exception(message);
