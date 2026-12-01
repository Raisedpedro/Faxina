namespace SweepKit.Core.Probes;

/// <summary>Shared, accent/case-insensitive matching used by every installed-app probe.</summary>
public static class InstalledAppMatcher
{
    public static string Normalize(string value)
        => new(value.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    public static bool Matches(IEnumerable<string> displayNames, IEnumerable<string> patterns)
    {
        var normalizedPatterns = patterns
            .Where(pattern => !string.IsNullOrWhiteSpace(pattern))
            .Select(Normalize)
            .Where(pattern => pattern.Length > 0)
            .Distinct()
            .ToArray();

        if (normalizedPatterns.Length == 0)
        {
            return false;
        }

        foreach (var name in displayNames)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                continue;
            }

            var normalizedName = Normalize(name);
            if (normalizedName.Length == 0)
            {
                continue;
            }

            foreach (var pattern in normalizedPatterns)
            {
                if (normalizedName.Contains(pattern, StringComparison.Ordinal) ||
                    pattern.Contains(normalizedName, StringComparison.Ordinal))
                {
                    return true;
                }
            }
        }

        return false;
    }
}
