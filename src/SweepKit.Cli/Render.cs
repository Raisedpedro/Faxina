using Spectre.Console;
using SweepKit.Core;
using SweepKit.Core.Scanning;

namespace SweepKit.Cli;

internal static class Render
{
    public static void Scan(ScanResult result, string rulesDirectory)
    {
        AnsiConsole.Write(new Rule("[bold]SweepKit scan[/]"));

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
        AnsiConsole.Write(new Rule("[bold]SweepKit clean (dry run)[/]"));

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
        AnsiConsole.Write(new Rule("[bold]SweepKit clean[/]"));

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
        AnsiConsole.Write(new Rule("[bold]SweepKit orphans[/]"));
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
                "SweepKit never deletes anything from this command.")
            .Header("Read-only")
            .Border(BoxBorder.Rounded));
    }

    public static void Rules(IReadOnlyList<CleanupRule> rules)
    {
        AnsiConsole.Write(new Rule($"[bold]SweepKit rules ({rules.Count})[/]"));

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
        AnsiConsole.Write(new Rule("[bold]SweepKit doctor[/]"));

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
