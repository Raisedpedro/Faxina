using System.Runtime.InteropServices;
using SweepKit.Core.Paths;
using SweepKit.Core.Probes;
using SweepKit.Core.Safety;

namespace SweepKit.Core.Scanning;

/// <summary>Resolves rules into concrete, measured candidates. Read-only.</summary>
public sealed class ScanEngine
{
    private readonly IProcessProbe _processes;
    private readonly IInstalledAppProbe _apps;
    private readonly SafetyGuard _guard;
    private readonly bool _isElevated;

    public ScanEngine(
        IProcessProbe processes,
        IInstalledAppProbe apps,
        SafetyGuard? guard = null,
        bool isElevated = false)
    {
        _processes = processes;
        _apps = apps;
        _guard = guard ?? new SafetyGuard();
        _isElevated = isElevated;
    }

    public ScanResult Scan(IEnumerable<CleanupRule> rules, CancellationToken cancellationToken = default)
    {
        var warnings = new List<string>();
        var candidates = new List<Candidate>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var rule in rules)
        {
            foreach (var rawPath in rule.Paths)
            {
                cancellationToken.ThrowIfCancellationRequested();

                IReadOnlyList<string> resolved;
                try
                {
                    resolved = PathResolver.Resolve(rawPath);
                }
                catch (Exception ex)
                {
                    warnings.Add($"{rule.Id}: cannot resolve '{rawPath}': {ex.Message}");
                    continue;
                }

                foreach (var path in resolved)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    if (!seen.Add(path))
                    {
                        continue;
                    }

                    // Rules are meant to apply on some machines and not others;
                    // a missing path is not a warning.
                    if (!File.Exists(path) && !Directory.Exists(path))
                    {
                        continue;
                    }

                    var verdict = _guard.Check(path);
                    if (!verdict.Allowed)
                    {
                        warnings.Add($"{rule.Id}: skipped {path} ({verdict.Reason})");
                        continue;
                    }

                    var kind = Directory.Exists(path) ? EntryKind.Directory : EntryKind.File;
                    var (size, lastWrite) = SizeCalculator.Measure(path, cancellationToken);

                    var processRunning = rule.Detect?.Processes.Count > 0 &&
                                         _processes.IsAnyRunning(rule.Detect.Processes);

                    bool? appInstalled = rule.Detect?.InstalledAppPatterns.Count > 0
                        ? _apps.IsAnyInstalled(rule.Detect.InstalledAppPatterns)
                        : null;

                    candidates.Add(new Candidate(
                        rule,
                        path,
                        kind,
                        size,
                        lastWrite,
                        processRunning,
                        appInstalled,
                        BuildEvidence(rule, processRunning, appInstalled)));
                }
            }
        }

        var environment = new ScanEnvironment(
            RuntimeInformation.OSDescription,
            Environment.MachineName,
            _isElevated,
            _apps.Count,
            _processes.Count,
            DateTime.UtcNow);

        return new ScanResult(
            environment,
            candidates.OrderByDescending(c => c.SizeBytes).ToList(),
            warnings);
    }

    public Task<ScanResult> ScanAsync(IEnumerable<CleanupRule> rules, CancellationToken cancellationToken = default)
        => Task.Run(() => Scan(rules, cancellationToken), cancellationToken);

    private static string BuildEvidence(CleanupRule rule, bool processRunning, bool? appInstalled)
    {
        var parts = new List<string>();

        if (rule.Detect?.Processes.Count > 0)
        {
            parts.Add(processRunning ? "process active" : "process not running");
        }

        if (appInstalled.HasValue)
        {
            parts.Add(appInstalled.Value ? "app installed" : "app not found");
        }

        return parts.Count == 0 ? "path-only rule" : string.Join("; ", parts);
    }
}
