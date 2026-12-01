using System.Collections.ObjectModel;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using SweepKit.Core;
using SweepKit.Core.Cleaning;
using SweepKit.Core.History;
using SweepKit.Core.Rules;
using SweepKit.Core.Safety;
using SweepKit.Core.Scanning;
using SweepKit.Platform.Windows;

namespace Faxina.Gui;

public sealed class MainWindow : Window
{
    private readonly ObservableCollection<CleanRow> _cleanRows = [];
    private readonly ObservableCollection<OrphanRow> _orphanRows = [];
    private readonly ObservableCollection<HistoryRow> _historyRows = [];

    private readonly TextBlock _status = new()
    {
        Text = "Pronto. Clique em \"Escanear\".",
        VerticalAlignment = VerticalAlignment.Center,
        Margin = new Thickness(12, 4, 12, 8),
    };

    private readonly ComboBox _risk = new()
    {
        ItemsSource = new[] { "safe", "caution" },
        SelectedIndex = 0,
        Width = 130,
    };

    private readonly Button _scanButton = new() { Content = "Escanear" };
    private readonly Button _cleanButton = new() { Content = "Limpar selecionados" };
    private readonly Button _orphanButton = new() { Content = "Analisar órfãos" };
    private readonly Button _historyButton = new() { Content = "Atualizar histórico" };

    private ScanResult? _lastScan;

    public MainWindow()
    {
        Title = "Faxina — limpeza segura para Windows";
        Width = 1100;
        Height = 720;
        MinWidth = 820;
        MinHeight = 520;

        _scanButton.Click += async (_, _) => await ScanAsync();
        _cleanButton.Click += async (_, _) => await CleanAsync();
        _orphanButton.Click += async (_, _) => await OrphansAsync();
        _historyButton.Click += (_, _) => RefreshHistory();

        var cleanBar = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Margin = new Thickness(12),
        };
        cleanBar.Children.Add(_scanButton);
        cleanBar.Children.Add(new TextBlock
        {
            Text = "Risco máximo:",
            VerticalAlignment = VerticalAlignment.Center,
        });
        cleanBar.Children.Add(_risk);
        cleanBar.Children.Add(_cleanButton);

        var cleanList = new ListBox
        {
            ItemsSource = _cleanRows,
            ItemTemplate = new FuncDataTemplate<CleanRow>((row, _) =>
                CheckedRow(row.Display, selected => row.Selected = selected)),
        };

        var cleanTab = new TabItem
        {
            Header = "Limpeza",
            Content = Page(cleanBar, cleanList),
        };

        var orphanBar = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Margin = new Thickness(12),
        };
        orphanBar.Children.Add(_orphanButton);
        orphanBar.Children.Add(new TextBlock
        {
            Text = "Somente leitura: revise antes de apagar qualquer coisa.",
            VerticalAlignment = VerticalAlignment.Center,
            Opacity = 0.7,
        });

        var orphanList = new ListBox
        {
            ItemsSource = _orphanRows,
            ItemTemplate = new FuncDataTemplate<OrphanRow>((row, _) => TextRow(row.Display)),
        };

        var orphanTab = new TabItem
        {
            Header = "Órfãos",
            Content = Page(orphanBar, orphanList),
        };

        var openRecycle = new Button { Content = "Abrir Lixeira" };
        openRecycle.Click += (_, _) => OpenRecycleBin();

        var historyBar = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Margin = new Thickness(12),
        };
        historyBar.Children.Add(_historyButton);
        historyBar.Children.Add(openRecycle);

        var historyList = new ListBox
        {
            ItemsSource = _historyRows,
            ItemTemplate = new FuncDataTemplate<HistoryRow>((row, _) => TextRow(row.Display)),
        };

        var historyTab = new TabItem
        {
            Header = "Histórico",
            Content = Page(historyBar, historyList),
        };

        var tabs = new TabControl
        {
            ItemsSource = new Control[] { cleanTab, orphanTab, historyTab },
        };

        var root = new DockPanel();
        DockPanel.SetDock(_status, Dock.Bottom);
        root.Children.Add(_status);
        root.Children.Add(tabs);
        Content = root;

        RefreshHistory();
    }

    private async Task ScanAsync()
    {
        await BusyAsync(async () =>
        {
            var rules = LoadRules();
            var maxRisk = _risk.SelectedIndex == 1 ? RiskLevel.Caution : RiskLevel.Safe;

            var engine = CreateEngine();
            var result = await engine.ScanAsync(rules.Where(rule => rule.Risk <= maxRisk));

            _lastScan = result;
            _cleanRows.Clear();

            foreach (var candidate in result.Candidates)
            {
                _cleanRows.Add(new CleanRow(candidate));
            }

            _status.Text = $"Scan: {_cleanRows.Count} item(s), {Humanize.Bytes(result.TotalBytes)}.";
        });
    }

    private async Task CleanAsync()
    {
        var selected = _cleanRows.Where(row => row.Selected).Select(row => row.Candidate).ToList();

        if (_lastScan is null || selected.Count == 0)
        {
            _status.Text = "Selecione ao menos um item para limpar.";
            return;
        }

        var total = selected.Sum(candidate => candidate.SizeBytes);
        var confirmed = await ConfirmAsync(
            "Confirmar limpeza",
            $"Enviar {selected.Count} item(s) / {Humanize.Bytes(total)} para a Lixeira?\n\n" +
            "Itens com processo ativo ou sem permissão serão ignorados.");

        if (!confirmed)
        {
            _status.Text = "Limpeza cancelada.";
            return;
        }

        await BusyAsync(async () =>
        {
            var cleaner = new Cleaner(new ShellTrashService());
            var report = cleaner.Apply(_lastScan.Environment, selected, RiskLevel.Dangerous, dryRun: false);

            foreach (var outcome in report.Outcomes.Where(outcome => outcome.Success))
            {
                var row = _cleanRows.FirstOrDefault(item => ReferenceEquals(item.Candidate, outcome.Candidate));
                if (row is not null)
                {
                    _cleanRows.Remove(row);
                }
            }

            var succeeded = report.Outcomes.Count(outcome => outcome.Success);
            if (succeeded > 0)
            {
                var manifest = new ManifestStore().Save(
                    report,
                    typeof(Program).Assembly.GetName().Version?.ToString() ?? "0");

                _status.Text =
                    $"Limpou {succeeded} item(s), {Humanize.Bytes(report.FreedBytes)}. " +
                    $"Manifesto: {Path.GetFileName(manifest)}";
            }
            else
            {
                _status.Text = "Nada foi limpo (processo ativo, elevação ou permissão).";
            }

            await Task.CompletedTask;
        });
    }

    private async Task OrphansAsync()
    {
        await BusyAsync(async () =>
        {
            var detector = new OrphanDetector(new WindowsProcessProbe(), CreateApps());
            var findings = await Task.Run(() =>
                detector.Find(OrphanDetector.DefaultRoots(), OrphanConfidence.Medium, 200));

            _orphanRows.Clear();
            foreach (var finding in findings)
            {
                _orphanRows.Add(new OrphanRow(finding));
            }

            _status.Text =
                $"Órfãos: {findings.Count} pasta(s), {Humanize.Bytes(findings.Sum(finding => finding.SizeBytes))}.";
        });
    }

    private void RefreshHistory()
    {
        var manifests = new ManifestStore().LoadAll();

        _historyRows.Clear();
        foreach (var manifest in manifests)
        {
            _historyRows.Add(new HistoryRow(manifest));
        }

        _status.Text = $"Histórico: {manifests.Count} execução(ões) registrada(s).";
    }

    private void OpenRecycleBin()
    {
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", "shell:RecycleBinFolder")
            {
                UseShellExecute = true,
            });
        }
        catch (Exception ex)
        {
            _status.Text = "Erro ao abrir a Lixeira: " + ex.Message;
        }
    }

    private async Task BusyAsync(Func<Task> action)
    {
        SetInteractive(false);
        _status.Text = "Trabalhando...";

        try
        {
            await action();
        }
        catch (Exception ex)
        {
            _status.Text = "Erro: " + ex.Message;
        }
        finally
        {
            SetInteractive(true);
        }
    }

    private void SetInteractive(bool enabled)
    {
        _scanButton.IsEnabled = enabled;
        _cleanButton.IsEnabled = enabled;
        _orphanButton.IsEnabled = enabled;
        _historyButton.IsEnabled = enabled;
        _risk.IsEnabled = enabled;
    }

    private async Task<bool> ConfirmAsync(string title, string message)
    {
        var completion = new TaskCompletionSource<bool>();

        var dialog = new Window
        {
            Title = title,
            Width = 520,
            Height = 210,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };

        var confirm = new Button { Content = "Confirmar" };
        var cancel = new Button { Content = "Cancelar" };
        confirm.Click += (_, _) =>
        {
            completion.TrySetResult(true);
            dialog.Close();
        };
        cancel.Click += (_, _) =>
        {
            completion.TrySetResult(false);
            dialog.Close();
        };

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        buttons.Children.Add(cancel);
        buttons.Children.Add(confirm);

        var panel = new StackPanel { Margin = new Thickness(20), Spacing = 16 };
        panel.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(buttons);
        dialog.Content = panel;

        await dialog.ShowDialog(this);
        return await completion.Task;
    }

    private static ScanEngine CreateEngine()
        => new(
            new WindowsProcessProbe(),
            CreateApps(),
            new SafetyGuard(),
            WindowsElevation.IsElevated);

    private static CompositeInstalledAppProbe CreateApps()
        => new(new RegistryInstalledAppProbe(), new MsixInstalledAppProbe());

    private static IReadOnlyList<CleanupRule> LoadRules()
        => RuleLoader.LoadDirectory(ResolveRulesDirectory()).RuleSet.Rules;

    private static string ResolveRulesDirectory()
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

        return Path.Combine(Environment.CurrentDirectory, "rules", "windows");
    }

    private static Control Page(Control top, Control content)
    {
        var panel = new DockPanel();
        DockPanel.SetDock(top, Dock.Top);
        panel.Children.Add(top);
        panel.Children.Add(content);
        return panel;
    }

    private static Control CheckedRow(string text, Action<bool> onToggle)
    {
        var check = new CheckBox
        {
            IsChecked = false,
            Margin = new Thickness(0, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        check.IsCheckedChanged += (_, _) => onToggle(check.IsChecked == true);

        var label = new TextBlock
        {
            Text = text,
            VerticalAlignment = VerticalAlignment.Center,
        };

        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        panel.Children.Add(check);
        panel.Children.Add(label);
        return panel;
    }

    private static Control TextRow(string text)
        => new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center };

    private sealed class CleanRow
    {
        public CleanRow(Candidate candidate)
        {
            Candidate = candidate;
        }

        public Candidate Candidate { get; }
        public bool Selected { get; set; }

        public string Display =>
            $"[{Candidate.Rule.Risk.ToString().ToLowerInvariant()}] " +
            $"{Humanize.Bytes(Candidate.SizeBytes),9}  {Candidate.Path}";
    }

    private sealed class OrphanRow
    {
        public OrphanRow(OrphanFinding finding)
        {
            Finding = finding;
        }

        public OrphanFinding Finding { get; }

        public string Display =>
            $"[{Finding.Confidence.ToString().ToLowerInvariant()}] " +
            $"{Humanize.Bytes(Finding.SizeBytes),9}  {Finding.Path}";
    }

    private sealed class HistoryRow
    {
        public HistoryRow(CleanManifest manifest)
        {
            Manifest = manifest;
        }

        public CleanManifest Manifest { get; }

        public string Display =>
            $"{Manifest.CreatedAtUtc.ToLocalTime():yyyy-MM-dd HH:mm}  " +
            $"{Manifest.TrashedCount,3} item(s)  {Humanize.Bytes(Manifest.FreedBytes),9}  {Manifest.Id}";
    }
}
