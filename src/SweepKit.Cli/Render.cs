using Spectre.Console;
using SweepKit.Core;
using SweepKit.Core.Drivers;
using SweepKit.Core.History;
using SweepKit.Core.Scanning;
using SweepKit.Core.WinSxS;

namespace SweepKit.Cli;

internal static class Render
{
    public static void Scan(ScanResult result, string rulesDirectory)
    {
        AnsiConsole.Write(new Rule("[bold]Faxina scan[/]"));

        AnsiConsole.MarkupLine(
            "OS: [grey]" + Markup.Escape(result.Environment.OsDescription) + "[/]  |  " +
            "elevated: " + (result.Environment.IsElevated ? "[green]yes[/]" : "[yellow]no[/]") + "  |  " +
            "rules: [grey]" + Markup.Escape(rulesDirectory) + "[/]");

        if (result.Candidates.Count == 0)
        {
            AnsiConsole.MarkupLine("[green]Nothing found.[/]");
            RenderWarnings(result.Warnings);
            return;
        }

        var table = NewCandidateTable();
        foreach (var candidate in result.Candidates.Take(300))
        {
            AddCandidateRow(table, candidate);
        }

        AnsiConsole.Write(table);
        AnsiConsole.MarkupLine(
            "Total: [bold]" + Humanize.Bytes(result.TotalBytes) + "[/] in [bold]" +
            result.Candidates.Count + "[/] item(s).");

        RenderWarnings(result.Warnings);
    }

    public static void CleanPlan(IReadOnlyList<Candidate> candidates, RiskLevel maxRisk)
    {
        AnsiConsole.Write(new Rule("[bold]Faxina clean (dry run)[/]"));

        if (candidates.Count == 0)
        {
            AnsiConsole.MarkupLine($"[green]No candidates up to '{maxRisk.RiskLabel()}' risk.[/]");
            return;
        }

        var table = NewCandidateTable();
        foreach (var candidate in candidates)
        {
            AddCandidateRow(table, candidate);
        }

        AnsiConsole.Write(table);
        var total = candidates.Sum(c => c.SizeBytes);
        AnsiConsole.MarkupLine(
            "Would send [bold]" + candidates.Count + "[/] item(s) / [bold]" +
            Humanize.Bytes(total) + "[/] to the Recycle Bin.");
        AnsiConsole.MarkupLine("[yellow]Dry run:[/] nothing was deleted. Re-run with [bold]--apply[/] (and review with [bold]scan[/]).");
    }

    public static void CleanReport(CleanReport report)
    {
        AnsiConsole.Write(new Rule("[bold]Faxina clean[/]"));

        var table = new Table().Border(TableBorder.Rounded).Expand();
        table.AddColumn(new TableColumn("Result"));
        table.AddColumn(new TableColumn("Size"));
        table.AddColumn(new TableColumn("Path"));
        table.AddColumn(new TableColumn("Detail"));

        foreach (var outcome in report.Outcomes)
        {
            var result = outcome.Success
                ? (report.DryRun ? "[yellow]dry[/]" : "[green]trashed[/]")
                : "[red]skipped[/]";

            table.AddRow(
                result,
                Humanize.Bytes(outcome.Candidate.SizeBytes),
                Markup.Escape(outcome.Candidate.Path),
                Markup.Escape(outcome.Message));
        }

        AnsiConsole.Write(table);

        var trashed = report.Outcomes.Count(o => o.Success);
        AnsiConsole.MarkupLine(
            (report.DryRun ? "Would free: " : "Freed: ") +
            "[bold]" + Humanize.Bytes(report.FreedBytes) + "[/] across [bold]" + trashed + "[/] item(s).");

        if (report.DryRun)
        {
            AnsiConsole.MarkupLine("[yellow]Dry run:[/] nothing was deleted.");
        }
    }

    public static void Orphans(IReadOnlyList<OrphanFinding> findings, IReadOnlyList<string> roots)
    {
        AnsiConsole.Write(new Rule("[bold]Faxina orphans[/]"));
        AnsiConsole.MarkupLine(
            "Roots: [grey]" + Markup.Escape(string.Join(", ", roots)) + "[/]");

        if (findings.Count == 0)
        {
            AnsiConsole.MarkupLine("[green]No orphan candidates above the confidence threshold.[/]");
        }
        else
        {
            var table = new Table().Border(TableBorder.Rounded).Expand();
            table.AddColumn(new TableColumn("Confidence"));
            table.AddColumn(new TableColumn("Size"));
            table.AddColumn(new TableColumn("Last write"));
            table.AddColumn(new TableColumn("Folder"));
            table.AddColumn(new TableColumn("Why"));

            foreach (var finding in findings)
            {
                var confidence = finding.Confidence switch
                {
                    OrphanConfidence.High => "[red]high[/]",
                    OrphanConfidence.Medium => "[yellow]medium[/]",
                    _ => "[grey]low[/]",
                };

                table.AddRow(
                    confidence,
                    Humanize.Bytes(finding.SizeBytes),
                    finding.LastWriteUtc?.ToString("yyyy-MM-dd") ?? "?",
                    Markup.Escape(finding.Path),
                    Markup.Escape(finding.Reason));
            }

            AnsiConsole.Write(table);
            AnsiConsole.MarkupLine(
                "Total: [bold]" + Humanize.Bytes(findings.Sum(f => f.SizeBytes)) + "[/] across " +
                findings.Count + " folder(s).");
        }

        AnsiConsole.Write(new Panel(
                "This is a heuristic. A folder with no installed app or running process may still be\n" +
                "your own data, a game save or a tool you use. Verify each path before deleting.\n" +
                "Faxina never deletes anything from this command.")
            .Header("Read-only")
            .Border(BoxBorder.Rounded));
    }

    public static void Drivers(DriverReport report, bool showAll)
    {
        AnsiConsole.Write(new Rule("[bold]Faxina drivers[/]"));

        if (!string.IsNullOrWhiteSpace(report.Error))
        {
            AnsiConsole.MarkupLine("[yellow]warning:[/] " + Markup.Escape(report.Error));
        }

        var providers = report.Packages
            .Select(package => package.Provider)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count();

        var summary = new Table().Border(TableBorder.Rounded);
        summary.AddColumn(new TableColumn("Metric"));
        summary.AddColumn(new TableColumn("Value"));
        summary.AddRow("Driver packages", report.Packages.Count.ToString());
        summary.AddRow("Providers", providers.ToString());
        summary.AddRow("DriverStore size", Humanize.Bytes(report.DriverStoreBytes));
        summary.AddRow("Superseded groups", report.Superseded.Count.ToString());
        summary.AddRow("Estimated reclaimable", "[bold]" + Humanize.Bytes(report.ReclaimableBytes) + "[/]");
        AnsiConsole.Write(summary);

        if (report.Superseded.Count == 0)
        {
            AnsiConsole.MarkupLine("[green]No superseded driver duplicates found.[/]");
        }
        else
        {
            var table = new Table().Border(TableBorder.Rounded).Expand();
            table.AddColumn(new TableColumn("Provider"));
            table.AddColumn(new TableColumn("Driver"));
            table.AddColumn(new TableColumn("Keep"));
            table.AddColumn(new TableColumn("Old versions"));
            table.AddColumn(new TableColumn("Reclaimable"));

            foreach (var group in report.Superseded)
            {
                table.AddRow(
                    Markup.Escape(group.Provider),
                    Markup.Escape(group.OriginalName),
                    "[green]" + Markup.Escape(group.KeepPublishedName + " " + group.KeepVersion) + "[/]",
                    Markup.Escape(string.Join(", ", group.OldPackages.Select(package => package.PublishedName + " " + package.Version))),
                    Humanize.Bytes(group.ReclaimableBytes));
            }

            AnsiConsole.Write(table);
        }

        if (showAll)
        {
            var all = new Table().Border(TableBorder.Rounded).Expand();
            all.AddColumn(new TableColumn("Published"));
            all.AddColumn(new TableColumn("Original"));
            all.AddColumn(new TableColumn("Provider"));
            all.AddColumn(new TableColumn("Class"));
            all.AddColumn(new TableColumn("Version"));
            all.AddColumn(new TableColumn("Size"));

            foreach (var package in report.Packages.OrderBy(p => p.Provider).ThenBy(p => p.OriginalName))
            {
                all.AddRow(
                    Markup.Escape(package.PublishedName),
                    Markup.Escape(package.OriginalName),
                    Markup.Escape(package.Provider),
                    Markup.Escape(package.ClassName),
                    Markup.Escape(package.Version),
                    Humanize.Bytes(package.SizeBytes));
            }

            AnsiConsole.Write(all);
        }

        AnsiConsole.Write(new Panel(
                "Report only: Faxina never removes drivers automatically.\n" +
                "If you decide to remove a superseded package, run an elevated terminal:\n" +
                "  pnputil /delete-driver oemXX.inf /uninstall\n" +
                "Never delete folders under DriverStore\\FileRepository by hand.")
            .Header("Read-only")
            .Border(BoxBorder.Rounded));
    }

    public static void ComponentStore(ComponentStoreReport report)
    {
        AnsiConsole.Write(new Rule("[bold]Faxina winsxs[/]"));

        if (!report.Parsed)
        {
            AnsiConsole.MarkupLine("[yellow]Could not parse the DISM output.[/]");
            if (report.ExitCode != 0)
            {
                AnsiConsole.MarkupLine("[red]DISM exit code:[/] " + report.ExitCode);
            }

            var raw = string.Join(Environment.NewLine, report.RawOutput
                .Split('\n')
                .Select(line => line.TrimEnd())
                .Take(60));

            AnsiConsole.Write(new Panel(Markup.Escape(raw))
                .Header("DISM output")
                .Border(BoxBorder.Rounded));

            return;
        }

        var table = new Table().Border(TableBorder.Rounded);
        table.AddColumn(new TableColumn("Metric"));
        table.AddColumn(new TableColumn("Value"));

        AddMbRow(table, "Explorer reported size", report.ExplorerReportedMb);
        AddMbRow(table, "Actual component store size", report.ActualMb);
        AddMbRow(table, "Shared with Windows", report.SharedMb);
        AddMbRow(table, "Backups and disabled features", report.BackupsMb);
        AddMbRow(table, "Cache and temporary data", report.CacheMb);

        table.AddRow("Reclaimable packages", report.ReclaimablePackages?.ToString() ?? "unknown");
        table.AddRow(
            "Cleanup recommended",
            report.CleanupRecommended switch
            {
                true => "[yellow]Yes[/]",
                false => "[green]No[/]",
                _ => "unknown",
            });

        AnsiConsole.Write(table);

        AnsiConsole.Write(new Panel(
                "WinSxS is part of Windows. Never delete it manually.\n" +
                "DISM /StartComponentCleanup /ResetBase can shrink backups, but it also removes\n" +
                "the ability to uninstall Windows updates. Faxina only reports; it never cleans WinSxS.")
            .Header("Read-only")
            .Border(BoxBorder.Rounded));
    }

    private static void AddMbRow(Table table, string label, long? megabytes)
    {
        table.AddRow(
            label,
            megabytes.HasValue ? Humanize.Bytes(megabytes.Value * 1024L * 1024L) : "unknown");
    }

    public static void History(IReadOnlyList<CleanManifest> manifests, string directory)
    {
        AnsiConsole.Write(new Rule("[bold]Faxina history[/]"));
        AnsiConsole.MarkupLine("Directory: [grey]" + Markup.Escape(directory) + "[/]");

        if (manifests.Count == 0)
        {
            AnsiConsole.MarkupLine("[green]No clean runs recorded yet.[/]");
            return;
        }

        var table = new Table().Border(TableBorder.Rounded).Expand();
        table.AddColumn(new TableColumn("Id"));
        table.AddColumn(new TableColumn("Date"));
        table.AddColumn(new TableColumn("Trashed"));
        table.AddColumn(new TableColumn("Freed"));

        foreach (var manifest in manifests)
        {
            table.AddRow(
                Markup.Escape(manifest.Id),
                manifest.CreatedAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
                manifest.TrashedCount.ToString(),
                Humanize.Bytes(manifest.FreedBytes));
        }

        AnsiConsole.Write(table);
        AnsiConsole.MarkupLine("[grey]Guided restore:[/] faxina restore <id> --open");
    }

    public static void RestorePlan(CleanManifest manifest)
    {
        AnsiConsole.Write(new Rule("[bold]Faxina restore[/]"));

        var items = manifest.Items.Where(item => item.Success).ToList();

        var summary = new Table().Border(TableBorder.Rounded);
        summary.AddColumn(new TableColumn("Run"));
        summary.AddColumn(new TableColumn("Value"));
        summary.AddRow("Id", Markup.Escape(manifest.Id));
        summary.AddRow("Date", manifest.CreatedAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm"));
        summary.AddRow("Machine", Markup.Escape(manifest.MachineName));
        summary.AddRow("Trashed items", items.Count.ToString());
        summary.AddRow("Freed", Humanize.Bytes(manifest.FreedBytes));
        AnsiConsole.Write(summary);

        if (items.Count == 0)
        {
            AnsiConsole.MarkupLine("[yellow]This run has no successfully trashed items.[/]");
        }
        else
        {
            var table = new Table().Border(TableBorder.Rounded).Expand();
            table.AddColumn(new TableColumn("Size"));
            table.AddColumn(new TableColumn("Original path"));

            foreach (var item in items)
            {
                table.AddRow(Humanize.Bytes(item.SizeBytes), Markup.Escape(item.Path));
            }

            AnsiConsole.Write(table);
        }

        AnsiConsole.Write(new Panel(
                "Automatic restore is intentionally not performed: Windows exposes localized,\n" +
                "modal Recycle Bin verbs that can block the CLI (we tested it).\n\n" +
                "Run `faxina restore <id> --open` to open the Recycle Bin and choose Restore.\n" +
                "Items are matched by the original paths recorded in this manifest.")
            .Header("Guided restore")
            .Border(BoxBorder.Rounded));
    }

    public static void Rules(IReadOnlyList<CleanupRule> rules)
    {
        AnsiConsole.Write(new Rule($"[bold]Faxina rules ({rules.Count})[/]"));

        var table = new Table().Border(TableBorder.Rounded).Expand();
        table.AddColumn(new TableColumn("Id"));
        table.AddColumn(new TableColumn("Risk"));
        table.AddColumn(new TableColumn("Category"));
        table.AddColumn(new TableColumn("Paths"));

        foreach (var rule in rules.OrderBy(r => r.Risk).ThenBy(r => r.Id, StringComparer.OrdinalIgnoreCase))
        {
            table.AddRow(
                Markup.Escape(rule.Id),
                RiskMarkup(rule.Risk),
                Markup.Escape(rule.Category),
                Markup.Escape(string.Join(", ", rule.Paths)));
        }

        AnsiConsole.Write(table);
    }

    public static void Doctor(EnvironmentInfo info)
    {
        AnsiConsole.Write(new Rule("[bold]Faxina doctor[/]"));

        var table = new Table().Border(TableBorder.Rounded);
        table.AddColumn(new TableColumn("Check"));
        table.AddColumn(new TableColumn("Value"));

        table.AddRow("OS", Markup.Escape(info.OsDescription));
        table.AddRow("Machine", Markup.Escape(info.MachineName));
        table.AddRow("Elevated", info.IsElevated ? "[green]yes[/]" : "[yellow]no[/]");
        table.AddRow("Rules directory", Markup.Escape(info.RulesDirectory));
        table.AddRow("Rules loaded", info.RuleCount.ToString());
        table.AddRow("Rule errors", info.RuleErrorCount == 0 ? "[green]0[/]" : $"[red]{info.RuleErrorCount}[/]");
        table.AddRow("Installed apps indexed", info.InstalledAppCount.ToString());
        table.AddRow("Processes indexed", info.ProcessCount.ToString());
        table.AddRow("Trash backend", Markup.Escape(info.TrashBackend));

        AnsiConsole.Write(table);
        AnsiConsole.MarkupLine("[grey]Protected roots: " + Markup.Escape(string.Join(", ", info.ProtectedRoots)) + "[/]");
    }

    private static Table NewCandidateTable()
    {
        var table = new Table().Border(TableBorder.Rounded).Expand();
        table.AddColumn(new TableColumn("Risk"));
        table.AddColumn(new TableColumn("Category"));
        table.AddColumn(new TableColumn("Size"));
        table.AddColumn(new TableColumn("Active"));
        table.AddColumn(new TableColumn("Path"));
        return table;
    }

    private static void AddCandidateRow(Table table, Candidate candidate)
    {
        var active = string.Empty;
        if (candidate.ProcessRunning)
        {
            active += "[red]proc[/] ";
        }

        if (candidate.AppInstalled == true)
        {
            active += "[yellow]app[/]";
        }

        if (string.IsNullOrWhiteSpace(active))
        {
            active = "[grey]-[/]";
        }

        table.AddRow(
            RiskMarkup(candidate.Rule.Risk),
            Markup.Escape(candidate.Rule.Category),
            Humanize.Bytes(candidate.SizeBytes),
            active,
            Markup.Escape(candidate.Path));
    }

    private static string RiskMarkup(RiskLevel risk) => risk switch
    {
        RiskLevel.Safe => "[green]safe[/]",
        RiskLevel.Caution => "[yellow]caution[/]",
        _ => "[red]dangerous[/]",
    };

    private static void RenderWarnings(IReadOnlyList<string> warnings)
    {
        if (warnings.Count == 0)
        {
            return;
        }

        var text = string.Join(Environment.NewLine, warnings.Take(15).Select(w => "- " + w));
        if (warnings.Count > 15)
        {
            text += Environment.NewLine + $"... and {warnings.Count - 15} more";
        }

        AnsiConsole.Write(new Panel(Markup.Escape(text))
            .Header($"Warnings ({warnings.Count})")
            .Border(BoxBorder.Rounded));
    }
}

internal sealed record EnvironmentInfo(
    string OsDescription,
    string MachineName,
    bool IsElevated,
    string RulesDirectory,
    int RuleCount,
    int RuleErrorCount,
    int InstalledAppCount,
    int ProcessCount,
    string TrashBackend,
    IReadOnlyList<string> ProtectedRoots);
