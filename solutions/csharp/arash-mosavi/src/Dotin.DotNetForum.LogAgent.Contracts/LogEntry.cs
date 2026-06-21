namespace Dotin.DotNetForum.LogAgent.Contracts;

public enum LogLevel
{
    Info,
    Warn,
    Error,
}

public sealed record LogEntry(DateTime TimestampUtc, LogLevel Level, string Service, string Message)
{
    public string Format() =>
        $"{TimestampUtc:yyyy-MM-ddTHH:mm:ssZ} [{Level.ToString().ToUpperInvariant()}] - {Service} - {Message}";
}
