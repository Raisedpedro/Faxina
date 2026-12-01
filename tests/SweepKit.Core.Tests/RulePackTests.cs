using SweepKit.Core.Rules;

namespace SweepKit.Core.Tests;

public sealed class RulePackTests
{
    [Fact]
    public void Repository_rule_packs_load_without_errors()
    {
        var directory = FindRulesDirectory();
        Assert.NotNull(directory);

        var loaded = RuleLoader.LoadDirectory(directory!);

        Assert.Empty(loaded.Errors);
        Assert.True(loaded.RuleSet.Rules.Count >= 40, $"expected 40+ rules, found {loaded.RuleSet.Rules.Count}");

        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rule in loaded.RuleSet.Rules)
        {
            Assert.False(string.IsNullOrWhiteSpace(rule.Id));
            Assert.False(string.IsNullOrWhiteSpace(rule.Title));
            Assert.NotEmpty(rule.Paths);
            Assert.True(ids.Add(rule.Id), $"duplicate rule id: {rule.Id}");
        }
    }

    private static string? FindRulesDirectory()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        for (var depth = 0; depth < 10 && directory is not null; depth++, directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, "rules", "windows");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }
}
