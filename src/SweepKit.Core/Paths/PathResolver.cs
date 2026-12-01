using System.Text.RegularExpressions;

namespace SweepKit.Core.Paths;

/// <summary>
/// Expands environment variables and simple wildcards in rule paths without
/// relying on shell expansion. Works with both %WINDOWS% and $UNIX styles.
/// </summary>
public static partial class PathResolver
{
    [GeneratedRegex("%([A-Za-z_][A-Za-z0-9_]*)%")]
    private static partial Regex PercentVariable();

    [GeneratedRegex(@"\$\{?([A-Za-z_][A-Za-z0-9_]*)\}?")]
    private static partial Regex DollarVariable();

    public static string ExpandVariables(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return raw;
        }

        var expanded = PercentVariable().Replace(
            raw,
            match => Environment.GetEnvironmentVariable(match.Groups[1].Value) ?? match.Value);

        expanded = DollarVariable().Replace(
            expanded,
            match => Environment.GetEnvironmentVariable(match.Groups[1].Value) ?? match.Value);

        return Environment.ExpandEnvironmentVariables(expanded);
    }

    public static IReadOnlyList<string> Resolve(string raw)
    {
        var expanded = ExpandVariables(raw);
        if (string.IsNullOrWhiteSpace(expanded))
        {
            return [];
        }

        var results = new List<string>();
        if (!HasWildcard(expanded))
        {
            results.Add(Normalize(expanded));
            return results;
        }

        ExpandSegments(expanded, results);
        return results
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static string Normalize(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return path;
        }

        try
        {
            var full = Path.GetFullPath(path);
            var root = Path.GetPathRoot(full);
            if (!string.IsNullOrEmpty(root) && full.Length > root.Length)
            {
                full = full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            }

            return full;
        }
        catch
        {
            return path;
        }
    }

    public static bool IsSameOrUnder(string path, string root)
    {
        var p = Normalize(path);
        var r = Normalize(root);
        if (string.Equals(p, r, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var prefix = r.EndsWith(Path.DirectorySeparatorChar)
            ? r
            : r + Path.DirectorySeparatorChar;

        return p.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }

    private static bool HasWildcard(string path) => path.Contains('*') || path.Contains('?');

    private static void ExpandSegments(string path, List<string> results)
    {
        var root = Path.GetPathRoot(path);
        if (string.IsNullOrEmpty(root))
        {
            return;
        }

        var remainder = path[root.Length..];
        var segments = remainder.Split(
            new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar },
            StringSplitOptions.RemoveEmptyEntries);

        var queue = new List<string> { root };
        for (var index = 0; index < segments.Length; index++)
        {
            var segment = segments[index];
            var isLast = index == segments.Length - 1;
            var next = new List<string>();

            foreach (var basePath in queue)
            {
                if (!HasWildcard(segment))
                {
                    next.Add(Path.Combine(basePath, segment));
                    continue;
                }

                if (!Directory.Exists(basePath))
                {
                    continue;
                }

                try
                {
                    foreach (var dir in Directory.EnumerateDirectories(basePath, segment))
                    {
                        next.Add(dir);
                    }

                    if (isLast)
                    {
                        foreach (var file in Directory.EnumerateFiles(basePath, segment))
                        {
                            next.Add(file);
                        }
                    }
                }
                catch (UnauthorizedAccessException)
                {
                    // Ignore unreadable branches; the safety guard will also reject them.
                }
                catch (IOException)
                {
                }
            }

            queue = next;
        }

        results.AddRange(queue);
    }
}
