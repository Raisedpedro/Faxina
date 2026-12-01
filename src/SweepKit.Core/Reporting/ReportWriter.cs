using System.Text.Json;
using System.Text.Json.Serialization;

namespace SweepKit.Core.Reporting;

/// <summary>Stable JSON output for automation, CI and future GUI clients.</summary>
public static class ReportWriter
{
    public static JsonSerializerOptions Options { get; } = CreateOptions();

    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            WriteIndented = true,
        };
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
        return options;
    }

    public static void WriteScan(ScanResult result, string path)
        => Write(new
        {
            tool = "SweepKit",
            kind = "scan",
            version = typeof(ReportWriter).Assembly.GetName().Version?.ToString(),
            result.Environment,
            totalBytes = result.TotalBytes,
            candidates = result.Candidates,
            result.Warnings,
        }, path);

    public static void WriteClean(CleanReport report, string path)
        => Write(new
        {
            tool = "SweepKit",
            kind = "clean",
            version = typeof(ReportWriter).Assembly.GetName().Version?.ToString(),
            report.Environment,
            report.MaxRisk,
            report.DryRun,
            report.FinishedAtUtc,
            freedBytes = report.FreedBytes,
            outcomes = report.Outcomes,
        }, path);

    public static void WriteOrphans(IEnumerable<OrphanFinding> findings, string path)
        => Write(new
        {
            tool = "SweepKit",
            kind = "orphans",
            version = typeof(ReportWriter).Assembly.GetName().Version?.ToString(),
            findings,
        }, path);

    private static void Write<T>(T value, string path)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllText(path, JsonSerializer.Serialize(value, Options));
    }
}
