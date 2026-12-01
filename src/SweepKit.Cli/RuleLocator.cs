using SweepKit.Core.Paths;

namespace SweepKit.Cli;

/// <summary>Finds the rule pack both from the repo and from a published build.</summary>
internal static class RuleLocator
{
    public static string Resolve(string? explicitPath)
    {
        if (!string.IsNullOrWhiteSpace(explicitPath))
        {
            return Path.GetFullPath(PathResolver.ExpandVariables(explicitPath));
        }

        var candidates = new List<string>();
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        for (var depth = 0; depth < 8 && directory is not null; depth++, directory = directory.Parent)
        {
            candidates.Add(Path.Combine(directory.FullName, "rules", "windows"));
        }

        candidates.Add(Path.Combine(Environment.CurrentDirectory, "rules", "windows"));

        return candidates.FirstOrDefault(Directory.Exists) ?? candidates[0];
    }
}
