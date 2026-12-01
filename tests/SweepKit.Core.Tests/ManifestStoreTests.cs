using SweepKit.Core;
using SweepKit.Core.History;

namespace SweepKit.Core.Tests;

public sealed class ManifestStoreTests
{
    [Fact]
    public void Saves_and_reloads_a_clean_manifest()
    {
        var directory = Path.Combine(Path.GetTempPath(), "faxina-manifest-" + Guid.NewGuid().ToString("N"));
        var rule = new CleanupRule
        {
            Id = "test-rule",
            Title = "Test rule",
            Category = "Test",
            Risk = RiskLevel.Safe,
        };

        var candidate = new Candidate(
            rule,
            Path.Combine(directory, "item"),
            EntryKind.Directory,
            4096,
            DateTime.UtcNow,
            false,
            false,
            "path-only rule");

        var report = new CleanReport(
            new ScanEnvironment("test-os", "test-machine", false, 1, 1, DateTime.UtcNow),
            RiskLevel.Safe,
            false,
            new[] { new CleanOutcome(candidate, true, "moved to Recycle Bin") },
            DateTime.UtcNow);

        try
        {
            var store = new ManifestStore(directory);
            var path = store.Save(report, "0.5.0");

            Assert.True(File.Exists(path));

            var all = store.LoadAll();
            var manifest = Assert.Single(all);

            Assert.Equal(4096, manifest.FreedBytes);
            Assert.Equal(1, manifest.TrashedCount);
            Assert.Equal("test-rule", manifest.Items[0].RuleId);

            var byId = store.Load(Path.GetFileNameWithoutExtension(path));
            Assert.NotNull(byId);
            Assert.Equal(manifest.Id, byId!.Id);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Fact]
    public void Returns_empty_when_directory_does_not_exist()
    {
        var store = new ManifestStore(Path.Combine(Path.GetTempPath(), "faxina-missing-" + Guid.NewGuid().ToString("N")));

        Assert.Empty(store.LoadAll());
        Assert.Null(store.Load("nope"));
    }
}
