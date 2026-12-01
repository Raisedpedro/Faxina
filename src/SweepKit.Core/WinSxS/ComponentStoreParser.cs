using System.Globalization;
using System.Text.RegularExpressions;

namespace SweepKit.Core.WinSxS;

public sealed record ComponentStoreReport(
    long? ExplorerReportedMb,
    long? ActualMb,
    long? SharedMb,
    long? BackupsMb,
    long? CacheMb,
    int? ReclaimablePackages,
    bool? CleanupRecommended,
    bool Parsed,
    int ExitCode,
    string RawOutput);

/// <summary>
/// Parses English DISM output from
/// <c>DISM /Online /Cleanup-Image /AnalyzeComponentStore /English</c>.
/// </summary>
public static class ComponentStoreParser
{
    private static readonly Regex ExplorerSize = new(
        @"Windows Explorer Reported Size of Component Store\s*:\s*(?<value>[\d.,]+)\s*(?<unit>GB|MB|TB|bytes)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex ActualSize = new(
        @"Actual Size of Component Store\s*:\s*(?<value>[\d.,]+)\s*(?<unit>GB|MB|TB|bytes)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex SharedSize = new(
        @"Shared with Windows\s*:\s*(?<value>[\d.,]+)\s*(?<unit>GB|MB|TB|bytes)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex BackupsSize = new(
        @"Backups and Disabled Features\s*:\s*(?<value>[\d.,]+)\s*(?<unit>GB|MB|TB|bytes)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex CacheSize = new(
        @"Cache and Temporary Data\s*:\s*(?<value>[\d.,]+)\s*(?<unit>GB|MB|TB|bytes)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex Reclaimable = new(
        @"Number of Reclaimable Packages\s*:\s*(?<value>\d+)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex Recommended = new(
        @"Component Store Cleanup Recommended\s*:\s*(?<value>Yes|No)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static ComponentStoreReport Parse(string output, int exitCode = 0)
    {
        var explorer = MatchMb(ExplorerSize, output);
        var actual = MatchMb(ActualSize, output);
        var shared = MatchMb(SharedSize, output);
        var backups = MatchMb(BackupsSize, output);
        var cache = MatchMb(CacheSize, output);

        var reclaimable = Reclaimable.Match(output);
        var recommended = Recommended.Match(output);

        var parsed = actual.HasValue || backups.HasValue || reclaimable.Success;

        return new ComponentStoreReport(
            explorer,
            actual,
            shared,
            backups,
            cache,
            reclaimable.Success && int.TryParse(reclaimable.Groups["value"].Value, out var packages) ? packages : null,
            recommended.Success
                ? string.Equals(recommended.Groups["value"].Value, "Yes", StringComparison.OrdinalIgnoreCase)
                : null,
            parsed,
            exitCode,
            output);
    }

    private static long? MatchMb(Regex regex, string output)
    {
        var match = regex.Match(output);
        if (!match.Success)
        {
            return null;
        }

        var raw = match.Groups["value"].Value.Replace(",", ".");
        if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
        {
            return null;
        }

        var unit = match.Groups["unit"].Value.ToLowerInvariant();
        var megabytes = unit switch
        {
            "b" or "byte" or "bytes" => value / 1024d / 1024d,
            "kb" => value / 1024d,
            "gb" => value * 1024d,
            "tb" => value * 1024d * 1024d,
            _ => value,
        };

        return (long)Math.Round(megabytes);
    }
}
