namespace SweepKit.Core;

/// <summary>How risky it is to delete a candidate.</summary>
public enum RiskLevel
{
    Safe = 0,
    Caution = 1,
    Dangerous = 2,
}

public enum EntryKind
{
    Directory,
    File,
}

/// <summary>A declarative cleanup rule loaded from a JSON rule pack.</summary>
public sealed class CleanupRule
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string Category { get; set; } = "General";
    public RiskLevel Risk { get; set; } = RiskLevel.Caution;
    public string Description { get; set; } = "";

    /// <summary>Paths to inspect. Supports %VARS%, $VARS and * / ? wildcards.</summary>
    public List<string> Paths { get; set; } = new();

    public DetectSpec? Detect { get; set; }

    /// <summary>True when removing the path normally requires an elevated process.</summary>
    public bool RequiresElevation { get; set; }

    /// <summary>Optional link to documentation or the upstream app.</summary>
    public string? Docs { get; set; }
}

/// <summary>Evidence used to decide whether leftovers still belong to a live app.</summary>
public sealed class DetectSpec
{
    public List<string> Processes { get; set; } = new();
    public List<string> InstalledAppPatterns { get; set; } = new();
}

public sealed class RuleSet
{
    public int Version { get; set; } = 1;
    public string? Name { get; set; }
    public List<CleanupRule> Rules { get; set; } = new();
}

public sealed record Candidate(
    CleanupRule Rule,
    string Path,
    EntryKind Kind,
    long SizeBytes,
    DateTime? LastWriteUtc,
    bool ProcessRunning,
    bool? AppInstalled,
    string Evidence);

public sealed record ScanEnvironment(
    string OsDescription,
    string MachineName,
    bool IsElevated,
    int InstalledAppCount,
    int ProcessCount,
    DateTime ScannedAtUtc);

public sealed record ScanResult(
    ScanEnvironment Environment,
    IReadOnlyList<Candidate> Candidates,
    IReadOnlyList<string> Warnings)
{
    public long TotalBytes => Candidates.Sum(c => c.SizeBytes);
}

public sealed record CleanOutcome(Candidate Candidate, bool Success, string Message);

public sealed record CleanReport(
    ScanEnvironment Environment,
    RiskLevel MaxRisk,
    bool DryRun,
    IReadOnlyList<CleanOutcome> Outcomes,
    DateTime FinishedAtUtc)
{
    public long FreedBytes => Outcomes.Where(o => o.Success).Sum(o => o.Candidate.SizeBytes);
}

public enum OrphanConfidence
{
    Low = 0,
    Medium = 1,
    High = 2,
}

public sealed record OrphanFinding(
    string Root,
    string Path,
    long SizeBytes,
    DateTime? LastWriteUtc,
    OrphanConfidence Confidence,
    string Reason);

public static class Humanize
{
    public static string Bytes(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double value = bytes;
        var unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        return unit == 0
            ? $"{bytes} {units[unit]}"
            : $"{value:0.#} {units[unit]}";
    }

    public static string RiskLabel(this RiskLevel risk) => risk switch
    {
        RiskLevel.Safe => "safe",
        RiskLevel.Caution => "caution",
        RiskLevel.Dangerous => "dangerous",
        _ => "unknown",
    };
}
