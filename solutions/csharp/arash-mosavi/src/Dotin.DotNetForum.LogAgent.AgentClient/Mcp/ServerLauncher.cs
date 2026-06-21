namespace Dotin.DotNetForum.LogAgent.AgentClient.Mcp;

public static class ServerLauncher
{
    private const string ServerDllName = "Dotin.DotNetForum.LogAgent.McpServer.dll";
    private const string ServerProjectDir = "Dotin.DotNetForum.LogAgent.McpServer";

    public static ServerLaunchCommand Resolve(string? overridePath)
    {
        if (!string.IsNullOrWhiteSpace(overridePath))
            return BuildFromPath(overridePath);

        var candidates = new[]
        {
            Path.GetFullPath($"../{ServerProjectDir}/bin/Debug/net10.0/{ServerDllName}"),
            Path.GetFullPath($"../{ServerProjectDir}/bin/Release/net10.0/{ServerDllName}"),
            Path.GetFullPath($"src/{ServerProjectDir}/bin/Debug/net10.0/{ServerDllName}"),
            Path.GetFullPath($"src/{ServerProjectDir}/bin/Release/net10.0/{ServerDllName}"),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, $"../../../../{ServerProjectDir}/bin/Debug/net10.0/{ServerDllName}")),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, $"../../../../{ServerProjectDir}/bin/Release/net10.0/{ServerDllName}")),
        };

        foreach (var candidate in candidates)
        {
            if (File.Exists(candidate))
                return new ServerLaunchCommand("dotnet", [candidate]);
        }

        throw new InvalidOperationException(
            $"Could not locate {ServerDllName}. Build the solution first (`dotnet build`) " +
            "or pass the dll/csproj path as the first argument.");
    }

    private static ServerLaunchCommand BuildFromPath(string path)
    {
        var full = Path.GetFullPath(path);

        if (Directory.Exists(full))
        {
            var csproj = Directory.EnumerateFiles(full, "*.csproj").FirstOrDefault()
                ?? throw new InvalidOperationException($"No .csproj found in directory: {full}");
            return new ServerLaunchCommand("dotnet", ["run", "--project", csproj, "--no-build", "--verbosity", "quiet"]);
        }

        if (full.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
            return new ServerLaunchCommand("dotnet", ["run", "--project", full, "--no-build", "--verbosity", "quiet"]);

        if (full.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            return new ServerLaunchCommand("dotnet", [full]);

        throw new InvalidOperationException($"Unsupported server path: {path}");
    }
}

public sealed record ServerLaunchCommand(string Command, IReadOnlyList<string> Arguments);
