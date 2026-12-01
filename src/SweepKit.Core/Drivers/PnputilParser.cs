namespace SweepKit.Core.Drivers;

public sealed record DriverPackage(
    string PublishedName,
    string OriginalName,
    string Provider,
    string ClassName,
    string Version,
    DateTime? VersionDate,
    long SizeBytes = 0);

public sealed record SupersededDriver(
    string Provider,
    string OriginalName,
    string KeepPublishedName,
    string KeepVersion,
    IReadOnlyList<DriverPackage> OldPackages,
    long ReclaimableBytes);

public sealed record DriverReport(
    IReadOnlyList<DriverPackage> Packages,
    IReadOnlyList<SupersededDriver> Superseded,
    long DriverStoreBytes,
    string? Error)
{
    public long ReclaimableBytes => Superseded.Sum(group => group.ReclaimableBytes);
}

/// <summary>
/// Parses <c>pnputil /enum-drivers</c> without depending on localized labels.
/// The output is a sequence of blocks separated by blank lines; each block has a
/// published INF, an original INF, a provider, a class and a dated version.
/// </summary>
public static class PnputilParser
{
    public static IReadOnlyList<DriverPackage> Parse(string output)
    {
        if (string.IsNullOrWhiteSpace(output))
        {
            return [];
        }

        var normalized = output.Replace("\r\n", "\n").Replace('\r', '\n');
        var blocks = normalized.Split("\n\n", StringSplitOptions.RemoveEmptyEntries);
        var packages = new List<DriverPackage>();

        foreach (var block in blocks)
        {
            var parsed = ParseBlock(block);
            if (parsed is not null)
            {
                packages.Add(parsed);
            }
        }

        return packages;
    }

    public static IReadOnlyList<SupersededDriver> FindSuperseded(IEnumerable<DriverPackage> packages)
    {
        return packages
            .GroupBy(
                package => (Original: package.OriginalName.ToLowerInvariant(), Provider: package.Provider.ToLowerInvariant()))
            .Where(group => group.Count() > 1)
            .Select(group =>
            {
                var ordered = group.OrderByDescending(package => package, DriverPackageComparer.Instance).ToList();
                var keep = ordered[0];
                var old = ordered.Skip(1).ToList();

                return new SupersededDriver(
                    keep.Provider,
                    keep.OriginalName,
                    keep.PublishedName,
                    keep.Version,
                    old,
                    old.Sum(package => package.SizeBytes));
            })
            .OrderByDescending(group => group.ReclaimableBytes)
            .ThenBy(group => group.Provider, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static DriverPackage? ParseBlock(string block)
    {
        var lines = block
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Trim())
            .Where(line => line.Length > 0)
            .ToList();

        string? published = null;
        string? original = null;
        var infLines = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        for (var index = 0; index < lines.Count; index++)
        {
            var match = System.Text.RegularExpressions.Regex.Match(
                lines[index],
                @"\b(?<name>[A-Za-z0-9_.-]+\.inf)\b",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase);

            if (!match.Success)
            {
                continue;
            }

            var name = match.Groups["name"].Value;
            if (name.StartsWith("oem", StringComparison.OrdinalIgnoreCase) && published is null)
            {
                published = name;
            }
            else if (original is null)
            {
                original = name;
            }

            infLines[name] = index;
        }

        if (published is null || original is null)
        {
            return null;
        }

        var provider = ValueAfterLabel(lines, infLines[original] + 1);
        var className = ValueAfterLabel(lines, infLines[original] + 2);

        var versionMatch = System.Text.RegularExpressions.Regex.Match(
            block,
            @"(?<date>\d{1,2}/\d{1,2}/\d{4})\s+(?<version>\d+(?:\.\d+)+)");

        string version;
        DateTime? versionDate = null;

        if (versionMatch.Success)
        {
            version = versionMatch.Groups["version"].Value;
            versionDate = ParseDate(versionMatch.Groups["date"].Value);
        }
        else
        {
            version = ExtractVersion(block) ?? "unknown";
        }

        return new DriverPackage(
            published,
            original,
            provider ?? "unknown",
            className ?? "unknown",
            version,
            versionDate);
    }

    private static string? ValueAfterLabel(IReadOnlyList<string> lines, int index)
    {
        for (var i = index; i < lines.Count; i++)
        {
            var line = lines[i];
            var colon = line.IndexOf(':');
            if (colon >= 0 && colon < line.Length - 1)
            {
                var value = line[(colon + 1)..].Trim();
                if (value.Length > 0)
                {
                    return value;
                }
            }
        }

        return null;
    }

    private static string? ExtractVersion(string block)
    {
        var match = System.Text.RegularExpressions.Regex.Match(block, @"\b\d+(?:\.\d+){2,}\b");
        return match.Success ? match.Value : null;
    }

    private static DateTime? ParseDate(string value)
    {
        string[] formats = ["M/d/yyyy", "d/M/yyyy", "yyyy-MM-dd"];
        return DateTime.TryParseExact(value, formats, System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.None, out var date)
            ? date
            : null;
    }

    private sealed class DriverPackageComparer : IComparer<DriverPackage>
    {
        public static readonly DriverPackageComparer Instance = new();

        public int Compare(DriverPackage? x, DriverPackage? y)
        {
            if (ReferenceEquals(x, y))
            {
                return 0;
            }

            if (x is null)
            {
                return -1;
            }

            if (y is null)
            {
                return 1;
            }

            var version = CompareVersions(x.Version, y.Version);
            if (version != 0)
            {
                return version;
            }

            return Nullable.Compare(x.VersionDate, y.VersionDate);
        }

        private static int CompareVersions(string left, string right)
        {
            var leftParts = left.Split('.');
            var rightParts = right.Split('.');
            var length = Math.Max(leftParts.Length, rightParts.Length);

            for (var index = 0; index < length; index++)
            {
                var leftPart = index < leftParts.Length && int.TryParse(leftParts[index], out var l) ? l : 0;
                var rightPart = index < rightParts.Length && int.TryParse(rightParts[index], out var r) ? r : 0;

                if (leftPart != rightPart)
                {
                    return leftPart.CompareTo(rightPart);
                }
            }

            return 0;
        }
    }
}
