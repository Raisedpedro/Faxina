using SweepKit.Core;
using SweepKit.Core.Paths;
using SweepKit.Core.Probes;
using SweepKit.Core.Rules;
using SweepKit.Core.Safety;
using SweepKit.Core.Scanning;

namespace SweepKit.Core.Tests;

public sealed class PathResolverTests
{
    [Fact]
    public void Expands_percent_and_dollar_variables()
    {
        Environment.SetEnvironmentVariable("SWEEPKIT_TEST_VAR", "hello");

        Assert.Equal("a/hello/b", PathResolver.ExpandVariables("a/%SWEEPKIT_TEST_VAR%/b"));
        Assert.Equal("a/hello/b", PathResolver.ExpandVariables("a/$SWEEPKIT_TEST_VAR/b"));
    }

    [Fact]
    public void Expands_wildcard_directories()
    {
        var root = Path.Combine(Path.GetTempPath(), "sweepkit-wild-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "app-1"));
        Directory.CreateDirectory(Path.Combine(root, "app-2"));

        try
        {
            var resolved = PathResolver.Resolve(Path.Combine(root, "app-*"));
            Assert.Equal(2, resolved.Count);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}

public sealed class SafetyGuardTests
{
    [Fact]
    public void Blocks_windows_directory()
    {
        var guard = new SafetyGuard();
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var target = Path.Combine(windows, "System32");

        var verdict = guard.Check(target);

        Assert.False(verdict.Allowed);
    }

    [Fact]
    public void Allows_a_subfolder_of_temp()
    {
        var guard = new SafetyGuard();
        var directory = Path.Combine(Path.GetTempPath(), "sweepkit-ok-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);

        try
        {
            Assert.True(guard.Check(directory).Allowed);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Denies_documents_folder()
    {
        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        if (string.IsNullOrWhiteSpace(documents) || !Directory.Exists(documents))
        {
            return;
        }

        var guard = new SafetyGuard();
        var directory = Path.Combine(documents, "sweepkit-deny-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);

        try
        {
            Assert.False(guard.Check(directory).Allowed);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}

public sealed class RuleLoaderTests
{
    [Fact]
    public void Loads_rules_and_rejects_duplicates()
    {
        var directory = Path.Combine(Path.GetTempPath(), "sweepkit-rules-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);

        File.WriteAllText(
            Path.Combine(directory, "a.json"),
            """{"version":1,"rules":[{"id":"a","title":"A","category":"Cat","risk":"safe","paths":["%TEMP%\\a"]}]}""");

        File.WriteAllText(
            Path.Combine(directory, "b.json"),
            """{"version":1,"rules":[{"id":"a","title":"A2","category":"Cat","risk":"safe","paths":["%TEMP%\\b"]}]}""");

        try
        {
            var loaded = RuleLoader.LoadDirectory(directory);

            Assert.Single(loaded.RuleSet.Rules);
            Assert.Equal(RiskLevel.Safe, loaded.RuleSet.Rules[0].Risk);
            Assert.Contains(loaded.Errors, error => error.Contains("duplicate", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}

public sealed class OrphanDetectorTests
{
    [Fact]
    public void Flags_an_old_empty_folder_that_matches_nothing()
    {
        var root = Path.Combine(Path.GetTempPath(), "sweepkit-orphan-" + Guid.NewGuid().ToString("N"));
        var orphan = Path.Combine(root, "TotallyUnusedProduct");
        var ignored = Path.Combine(root, "Microsoft");
        Directory.CreateDirectory(orphan);
        Directory.CreateDirectory(ignored);
        Directory.SetLastWriteTimeUtc(orphan, DateTime.UtcNow.AddDays(-200));

        try
        {
            var detector = new OrphanDetector(new EmptyProbe(), new EmptyProbe());
            var findings = detector.Find([root], OrphanConfidence.Medium);

            Assert.Contains(findings, finding => finding.Path.EndsWith("TotallyUnusedProduct", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(findings, finding => finding.Path.EndsWith("Microsoft", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Does_not_match_a_generic_word_against_an_unrelated_app()
    {
        var root = Path.Combine(Path.GetTempPath(), "sweepkit-orphan-generic-" + Guid.NewGuid().ToString("N"));
        var orphan = Path.Combine(root, "GameSave Manager");
        Directory.CreateDirectory(orphan);
        Directory.SetLastWriteTimeUtc(orphan, DateTime.UtcNow.AddDays(-120));

        try
        {
            var detector = new OrphanDetector(
                new NamedProbe("dotnet"),
                new NamedProbe("Game Bar", "Python Install Manager"));

            var findings = detector.Find([root], OrphanConfidence.Medium);

            Assert.Contains(findings, finding =>
                finding.Path.EndsWith("GameSave Manager", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private sealed class NamedProbe : IProcessProbe, IInstalledAppProbe
    {
        private readonly string[] _names;

        public NamedProbe(params string[] names)
        {
            _names = names;
        }

        public int Count => _names.Length;
        public IReadOnlyCollection<string> ProcessNames => _names;
        public IReadOnlyCollection<string> DisplayNames => _names;
        public bool IsAnyRunning(IEnumerable<string> names) => false;
        public bool IsAnyInstalled(IEnumerable<string> patterns) => false;
    }

    private sealed class EmptyProbe : IProcessProbe, IInstalledAppProbe
    {
        public int Count => 0;
        public IReadOnlyCollection<string> ProcessNames => [];
        public IReadOnlyCollection<string> DisplayNames => [];
        public bool IsAnyRunning(IEnumerable<string> names) => false;
        public bool IsAnyInstalled(IEnumerable<string> patterns) => false;
    }
}
