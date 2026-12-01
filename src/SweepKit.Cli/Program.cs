using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Spectre.Console;
using SweepKit.Cli;
using SweepKit.Core;
using SweepKit.Core.Cleaning;
using SweepKit.Core.Drivers;
using SweepKit.Core.History;
using SweepKit.Core.Paths;
using SweepKit.Core.Probes;
using SweepKit.Core.Reporting;
using SweepKit.Core.Rules;
using SweepKit.Core.Safety;
using SweepKit.Core.Scanning;
using SweepKit.Platform.Windows;
using SweepKit.Platform.Windows.Drivers;
using SweepKit.Platform.Windows.WinSxS;

return await App.RunAsync(args);

internal static class App
{
    public static async Task<int> RunAsync(string[] argv)
    {
        var args = Arguments.Parse(argv);

        if (args.Command is null || args.Flag("help") || args.Flag("h"))
        {
            Help();
            return 0;
        }

        try
        {
            return args.Command switch
            {
                "scan" => await RunScanAsync(args),
                "orphans" => await RunOrphansAsync(args),
                "clean" => await RunCleanAsync(args),
                "drivers" => await RunDriversAsync(args),
                "winsxs" => await RunWinsxsAsync(args),
                "history" => RunHistory(args),
                "restore" => RunRestore(args),
                "rules" => RunRules(args),
                "doctor" => RunDoctor(args),
                _ => Unknown(args.Command),
            };
        }
        catch (OperationCanceledException)
        {
            AnsiConsole.MarkupLine("[yellow]Cancelled.[/]");
            return 130;
        }
        catch (Exception ex)
        {
            AnsiConsole.MarkupLine("[red]error:[/] " + Markup.Escape(ex.Message));
            return 1;
        }
    }

    private static async Task<int> RunScanAsync(Arguments args)
    {
        var (ruleSet, rulesDirectory, _) = LoadRules(args);
        var maxRisk = ParseRisk(args.Get("risk"), RiskLevel.Dangerous);
        var rules = Filter(ruleSet.Rules, maxRisk, args.Get("only"), args.Get("exclude"));

        var runtime = CreateRuntime();
        var result = await runtime.Engine.ScanAsync(rules);

        Render.Scan(result, rulesDirectory);
        WriteJson(args, path => ReportWriter.WriteScan(result, path));

        return 0;
    }

    private static async Task<int> RunOrphansAsync(Arguments args)
    {
        var runtime = CreateRuntime();
        var detector = new OrphanDetector(runtime.Processes, runtime.Apps);

        var roots = args.Get("root") is { } custom
            ? new[] { PathResolver.ExpandVariables(custom) }
            : OrphanDetector.DefaultRoots().ToArray();

        var minimum = ParseConfidence(args.Get("min-confidence"), OrphanConfidence.Medium);
        var top = int.TryParse(args.Get("top"), out var parsed) && parsed > 0 ? parsed : 60;

        var findings = await Task.Run(() => detector.Find(roots, minimum, top));

        Render.Orphans(findings, roots);
        WriteJson(args, path => ReportWriter.WriteOrphans(findings, path));

        return 0;
    }

    private static async Task<int> RunCleanAsync(Arguments args)
    {
        var (ruleSet, _, _) = LoadRules(args);
        var maxRisk = args.Flag("include-dangerous")
            ? RiskLevel.Dangerous
            : ParseRisk(args.Get("risk"), RiskLevel.Safe);

        var rules = Filter(ruleSet.Rules, maxRisk, args.Get("only"), args.Get("exclude"));
        var runtime = CreateRuntime();
        var result = await runtime.Engine.ScanAsync(rules);
        var eligible = result.Candidates.Where(c => c.Rule.Risk <= maxRisk).ToList();
        var actionable = eligible
            .Where(c => !c.ProcessRunning && !(c.Rule.RequiresElevation && !runtime.IsElevated))
            .ToList();
        var skipped = eligible.Count - actionable.Count;

        if (!args.Flag("apply"))
        {
            Render.CleanPlan(actionable, maxRisk);
            if (skipped > 0)
            {
                AnsiConsole.MarkupLine(
                    "[grey]" + skipped + " item(s) skipped (process running or requires elevation).[/]");
            }

            WriteJson(args, path =>
            {
                var cleaner = new Cleaner(new ShellTrashService());
                ReportWriter.WriteClean(cleaner.Apply(result.Environment, eligible, maxRisk, dryRun: true), path);
            });
            return 0;
        }

        if (actionable.Count == 0)
        {
            AnsiConsole.MarkupLine("[green]Nothing to clean.[/]");
            if (skipped > 0)
            {
                AnsiConsole.MarkupLine("[grey]" + skipped + " item(s) were skipped (process running or requires elevation).[/]");
            }

            return 0;
        }

        var total = actionable.Sum(c => c.SizeBytes);
        if (!args.Flag("yes") &&
            !AnsiConsole.Confirm(
                $"Send {actionable.Count} item(s) / {Humanize.Bytes(total)} to the Recycle Bin?",
                defaultValue: false))
        {
            AnsiConsole.MarkupLine("[yellow]Aborted.[/]");
            return 1;
        }

        var cleaner2 = new Cleaner(new ShellTrashService());
        var report = cleaner2.Apply(result.Environment, eligible, maxRisk, dryRun: false);
        Render.CleanReport(report);
        WriteJson(args, path => ReportWriter.WriteClean(report, path));

        if (report.Outcomes.Any(outcome => outcome.Success))
        {
            var manifestPath = new ManifestStore().Save(
                report,
                typeof(ReportWriter).Assembly.GetName().Version?.ToString() ?? "0");

            AnsiConsole.MarkupLine("[grey]History:[/] " + Markup.Escape(manifestPath));
            AnsiConsole.MarkupLine("[grey]Review/restore later:[/] faxina history | faxina restore --open");
        }

        return report.Outcomes.Any(o => o.Success) ? 0 : 1;
    }

    private static int RunHistory(Arguments args)
    {
        var store = new ManifestStore();
        var limit = int.TryParse(args.Get("limit"), out var parsed) && parsed > 0 ? parsed : 20;
        var manifests = store.LoadAll().Take(limit).ToList();

        Render.History(manifests, store.Directory);
        WriteJsonObject(args, new
        {
            tool = "Faxina",
            kind = "history",
            directory = store.Directory,
            manifests,
        });

        return 0;
    }

    private static int RunRestore(Arguments args)
    {
        var store = new ManifestStore();
        var requested = args.Positionals.FirstOrDefault() ?? args.Get("id");

        var manifest = string.IsNullOrWhiteSpace(requested) ||
                       requested.Equals("latest", StringComparison.OrdinalIgnoreCase)
            ? store.LoadAll().FirstOrDefault()
            : store.Load(requested);

        if (manifest is null)
        {
            AnsiConsole.MarkupLine("[red]No clean manifest found.[/]");
            AnsiConsole.MarkupLine("[grey]Run 'faxina history' to list recorded runs.[/]");
            return 1;
        }

        Render.RestorePlan(manifest);

        if (args.Flag("open"))
        {
            try
            {
                Process.Start(new ProcessStartInfo("explorer.exe", "shell:RecycleBinFolder")
                {
                    UseShellExecute = true,
                });
                AnsiConsole.MarkupLine("[grey]Recycle Bin opened. Select the item(s) and choose Restore.[/]");
            }
            catch (Exception ex)
            {
                AnsiConsole.MarkupLine("[red]Could not open Recycle Bin:[/] " + Markup.Escape(ex.Message));
                return 1;
            }
        }

        return 0;
    }

    private static async Task<int> RunDriversAsync(Arguments args)
    {
        var inspector = new PnputilDriverInspector();
        var report = await inspector.InspectAsync(args.Get("provider"));

        Render.Drivers(report, args.Flag("all"));
        WriteJsonObject(args, new
        {
            tool = "Faxina",
            kind = "drivers",
            version = typeof(ReportWriter).Assembly.GetName().Version?.ToString(),
            driverStoreBytes = report.DriverStoreBytes,
            reclaimableBytes = report.ReclaimableBytes,
            packages = report.Packages,
            superseded = report.Superseded,
            error = report.Error,
        });

        return report.Error is null ? 0 : 1;
    }

    private static async Task<int> RunWinsxsAsync(Arguments args)
    {
        if (!WindowsElevation.IsElevated)
        {
            AnsiConsole.MarkupLine("[yellow]winsxs requires administrator.[/]");
            AnsiConsole.MarkupLine("Open an elevated terminal (Run as administrator) and run:");
            AnsiConsole.MarkupLine("  faxina winsxs");
            return 3;
        }

        var analyzer = new ComponentStoreAnalyzer();
        var report = await analyzer.AnalyzeAsync();

        Render.ComponentStore(report);
        WriteJsonObject(args, new
        {
            tool = "Faxina",
            kind = "winsxs",
            version = typeof(ReportWriter).Assembly.GetName().Version?.ToString(),
            explorerReportedMb = report.ExplorerReportedMb,
            actualMb = report.ActualMb,
            sharedMb = report.SharedMb,
            backupsMb = report.BackupsMb,
            cacheMb = report.CacheMb,
            reclaimablePackages = report.ReclaimablePackages,
            cleanupRecommended = report.CleanupRecommended,
            parsed = report.Parsed,
            exitCode = report.ExitCode,
        });

        return report.ExitCode == 0 && report.Parsed ? 0 : 1;
    }

    private static int RunRules(Arguments args)
    {
        var (ruleSet, _, _) = LoadRules(args);
        Render.Rules(ruleSet.Rules);
        return 0;
    }

    private static int RunDoctor(Arguments args)
    {
        var (ruleSet, rulesDirectory, errors) = LoadRules(args);
        var runtime = CreateRuntime();
        var guard = new SafetyGuard();

        Render.Doctor(new EnvironmentInfo(
            RuntimeInformation.OSDescription,
            Environment.MachineName,
            runtime.IsElevated,
            rulesDirectory,
            ruleSet.Rules.Count,
            errors.Count,
            runtime.Apps.Count,
            runtime.Processes.Count,
            "Windows Recycle Bin (SHFileOperation)",
            guard.ProtectedRoots));

        return 0;
    }

    private static Runtime CreateRuntime()
    {
        var processes = new WindowsProcessProbe();
        var apps = new CompositeInstalledAppProbe(new RegistryInstalledAppProbe(), new MsixInstalledAppProbe());
        var guard = new SafetyGuard();
        var elevated = WindowsElevation.IsElevated;
        return new Runtime(processes, apps, guard, elevated);
    }

    private static (RuleSet Rules, string Directory, IReadOnlyList<string> Errors) LoadRules(Arguments args)
    {
        var directory = RuleLocator.Resolve(args.Get("rules"));
        var loaded = RuleLoader.LoadDirectory(directory);

        foreach (var error in loaded.Errors)
        {
            AnsiConsole.MarkupLine("[yellow]rule warning:[/] " + Markup.Escape(error));
        }

        return (loaded.RuleSet, directory, loaded.Errors);
    }

    private static List<CleanupRule> Filter(
        IEnumerable<CleanupRule> rules,
        RiskLevel maxRisk,
        string? only,
        string? exclude)
    {
        var query = rules.Where(rule => rule.Risk <= maxRisk);

        if (!string.IsNullOrWhiteSpace(only))
        {
            query = query.Where(rule =>
                Contains(rule.Category, only) || Contains(rule.Id, only) || Contains(rule.Title, only));
        }

        if (!string.IsNullOrWhiteSpace(exclude))
        {
            query = query.Where(rule => !Contains(rule.Id, exclude));
        }

        return query.ToList();
    }

    private static bool Contains(string value, string needle)
        => value.Contains(needle, StringComparison.OrdinalIgnoreCase);

    private static void WriteJson(Arguments args, Action<string> write)
    {
        var path = args.Get("json");
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        write(path);
        AnsiConsole.MarkupLine("[green]JSON:[/] " + Markup.Escape(Path.GetFullPath(path)));
    }

    private static void WriteJsonObject(Arguments args, object value)
    {
        var path = args.Get("json");
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        var full = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(full);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllText(full, JsonSerializer.Serialize(value, ReportWriter.Options));
        AnsiConsole.MarkupLine("[green]JSON:[/] " + Markup.Escape(full));
    }

    private static RiskLevel ParseRisk(string? value, RiskLevel fallback) => value?.Trim().ToLowerInvariant() switch
    {
        null or "" => fallback,
        "safe" => RiskLevel.Safe,
        "caution" or "medium" => RiskLevel.Caution,
        "dangerous" or "all" => RiskLevel.Dangerous,
        _ => throw new ArgumentException($"unknown risk '{value}' (use safe, caution or dangerous)"),
    };

    private static OrphanConfidence ParseConfidence(string? value, OrphanConfidence fallback)
        => value?.Trim().ToLowerInvariant() switch
        {
            null or "" => fallback,
            "low" => OrphanConfidence.Low,
            "medium" or "med" => OrphanConfidence.Medium,
            "high" => OrphanConfidence.High,
            _ => throw new ArgumentException($"unknown confidence '{value}' (use low, medium or high)"),
        };

    private static int Unknown(string command)
    {
        AnsiConsole.MarkupLine("[red]unknown command:[/] " + Markup.Escape(command));
        Help();
        return 2;
    }

    private static void Help()
    {
        AnsiConsole.Write(new Rule("[bold]Faxina[/]"));
        AnsiConsole.WriteLine("Safe, rule-based cleanup for Windows (portable core).");
        AnsiConsole.WriteLine();
        AnsiConsole.WriteLine("Usage:");
        AnsiConsole.WriteLine("  faxina scan    [--rules DIR] [--risk safe|caution|dangerous] [--only TEXT] [--json FILE]");
        AnsiConsole.WriteLine("  faxina orphans [--root PATH] [--min-confidence low|medium|high] [--top N] [--json FILE]");
        AnsiConsole.WriteLine("  faxina clean   [--rules DIR] [--risk LEVEL] [--only TEXT] [--apply] [--yes] [--json FILE]");
        AnsiConsole.WriteLine("  faxina drivers [--all] [--provider TEXT] [--json FILE]");
        AnsiConsole.WriteLine("  faxina winsxs  [--json FILE]              (requires administrator)");
        AnsiConsole.WriteLine("  faxina history [--limit N] [--json FILE]");
        AnsiConsole.WriteLine("  faxina restore [ID] [--open]");
        AnsiConsole.WriteLine("  faxina rules   [--rules DIR]");
        AnsiConsole.WriteLine("  faxina doctor  [--rules DIR]");
        AnsiConsole.WriteLine();
        AnsiConsole.WriteLine("Safety:");
        AnsiConsole.WriteLine("  - scan and orphans are read-only.");
        AnsiConsole.WriteLine("  - drivers and winsxs are read-only reports.");
        AnsiConsole.WriteLine("  - clean is a dry run unless --apply is passed.");
        AnsiConsole.WriteLine("  - every applied clean writes an audit manifest under %LOCALAPPDATA%\\Faxina\\history.");
        AnsiConsole.WriteLine("  - deleted items go to the Recycle Bin, never permanent delete.");
        AnsiConsole.WriteLine("  - system folders, documents and reparse points are always blocked.");
    }

    private sealed record Runtime(
        WindowsProcessProbe Processes,
        IInstalledAppProbe Apps,
        SafetyGuard Guard,
        bool IsElevated)
    {
        public ScanEngine Engine => new(Processes, Apps, Guard, IsElevated);
    }
}
