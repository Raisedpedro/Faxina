using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Data;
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
    private static readonly IBrush AppBg = Solid("#0E1116");
    private static readonly IBrush SidebarBg = Solid("#11161D");
    private static readonly IBrush Surface = Solid("#161C25");
    private static readonly IBrush Card = Solid("#1A2230");
    private static readonly IBrush Line = Solid("#283241");
    private static readonly IBrush TextPrimary = Solid("#E6EDF3");
    private static readonly IBrush TextMuted = Solid("#8B98A9");
    private static readonly IBrush Accent = Solid("#3DDC97");
    private static readonly IBrush AccentTint = Solid("#1F3DDC97");
    private static readonly IBrush WarningBrush = Solid("#F2B84B");
    private static readonly IBrush WarningTint = Solid("#1FF2B84B");
    private static readonly IBrush Danger = Solid("#FF6B6B");
    private static readonly IBrush DangerTint = Solid("#1FFF6B6B");

    private readonly ObservableCollection<CleanRow> _cleanRows = [];
    private readonly ObservableCollection<OrphanRow> _orphanRows = [];
    private readonly ObservableCollection<HistoryRow> _historyRows = [];
    private readonly List<(Button Button, Control Page)> _navButtons = [];

    private readonly ContentControl _content = new();
    private readonly ListBox _cleanList = new();
    private readonly ListBox _orphanList = new();
    private readonly ListBox _historyList = new();

    private readonly TextBlock _status = new()
    {
        Text = "Pronto. Clique em \"Escanear\".",
        VerticalAlignment = VerticalAlignment.Center,
        Foreground = TextMuted,
        FontSize = 12,
    };

    private readonly ComboBox _risk = new()
    {
        ItemsSource = new[] { "Recomendado (safe)", "Incluir cautelosos (+caution)" },
        SelectedIndex = 0,
        Width = 240,
    };

    private readonly TextBlock _gpuNote = new()
    {
        IsVisible = false,
        TextWrapping = TextWrapping.Wrap,
        Foreground = WarningBrush,
        FontSize = 12,
    };

    private readonly TextBlock _details = new()
    {
        Text = "Selecione um item da lista para ver os detalhes da regra.",
        TextWrapping = TextWrapping.Wrap,
        Foreground = TextMuted,
        FontSize = 12,
        MinHeight = 52,
    };

    private readonly TextBlock _selectedSummary = new()
    {
        Text = "0 item(ns) marcado(s).",
        Foreground = TextMuted,
        FontSize = 12,
    };

    private readonly TextBlock _orphanSummary = new()
    {
        Text = "Nenhum relatório ainda.",
        Foreground = TextMuted,
        FontSize = 12,
        VerticalAlignment = VerticalAlignment.Center,
    };

    private readonly TextBlock _historySummary = new()
    {
        Text = "Nenhuma execução registrada.",
        Foreground = TextMuted,
        FontSize = 12,
        VerticalAlignment = VerticalAlignment.Center,
    };

    private readonly TextBlock _statFoundValue = new();
    private readonly TextBlock _statFoundSub = new();
    private readonly TextBlock _statRecommendedValue = new();
    private readonly TextBlock _statRecommendedSub = new();
    private readonly TextBlock _statGpuValue = new();
    private readonly TextBlock _statGpuSub = new();
    private readonly TextBlock _statSelectedValue = new();
    private readonly TextBlock _statSelectedSub = new();

    private readonly Button _scanButton = new() { Content = "Escanear" };
    private readonly Button _cleanButton = new() { Content = "Limpar selecionados" };
    private readonly Button _recommendButton = new() { Content = "Marcar recomendados" };
    private readonly Button _clearButton = new() { Content = "Desmarcar tudo" };
    private readonly Button _openButton = new() { Content = "Abrir pasta" };
    private readonly Button _orphanButton = new() { Content = "Analisar órfãos" };
    private readonly Button _historyButton = new() { Content = "Atualizar histórico" };

    private ScanResult? _lastScan;

    public MainWindow()
    {
        Title = "Faxina — limpeza segura para Windows";
        Width = 1180;
        Height = 790;
        MinWidth = 920;
        MinHeight = 600;
        Background = AppBg;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        _scanButton.Click += async (_, _) => await SafeAsync(ScanAsync, "Scan");
        _cleanButton.Click += async (_, _) => await SafeAsync(CleanAsync, "Clean");
        _orphanButton.Click += async (_, _) => await SafeAsync(OrphansAsync, "Orphans");
        _historyButton.Click += (_, _) => Safe(RefreshHistory, "History");
        _recommendButton.Click += (_, _) => Safe(MarkRecommended, "Mark recommended");
        _clearButton.Click += (_, _) => Safe(ClearSelection, "Clear selection");
        _openButton.Click += (_, _) => Safe(OpenSelected, "Open selected");

        var cleanPage = BuildCleanPage();
        var orphanPage = BuildOrphanPage();
        var historyPage = BuildHistoryPage();

        var sidebarContent = new StackPanel { Spacing = 4 };
        sidebarContent.Children.Add(new TextBlock
        {
            Text = "Faxina",
            FontSize = 24,
            FontWeight = FontWeight.Bold,
            Foreground = TextPrimary,
        });
        sidebarContent.Children.Add(new TextBlock
        {
            Text = "limpeza segura",
            FontSize = 11,
            Foreground = TextMuted,
            Margin = new Thickness(0, 0, 0, 18),
        });

        var cleanNav = NavButton("Limpeza", cleanPage);
        var orphanNav = NavButton("Órfãos", orphanPage);
        var historyNav = NavButton("Histórico", historyPage);
        sidebarContent.Children.Add(cleanNav);
        sidebarContent.Children.Add(orphanNav);
        sidebarContent.Children.Add(historyNav);

        var version = typeof(Program).Assembly.GetName().Version?.ToString(3) ?? "0.9.0";
        sidebarContent.Children.Add(new TextBlock
        {
            Text = "v" + version,
            FontSize = 10,
            Foreground = TextMuted,
            Margin = new Thickness(12, 20, 0, 0),
        });

        var sidebar = new Border
        {
            Background = SidebarBg,
            BorderBrush = Line,
            BorderThickness = new Thickness(0, 0, 1, 0),
            Padding = new Thickness(14, 18, 14, 14),
            Child = sidebarContent,
        };

        var statusBar = new Border
        {
            Background = Surface,
            BorderBrush = Line,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(16, 8),
            Child = _status,
        };

        var main = new DockPanel();
        DockPanel.SetDock(statusBar, Dock.Bottom);
        main.Children.Add(statusBar);
        main.Children.Add(new Border
        {
            Background = AppBg,
            Padding = new Thickness(20, 16, 20, 8),
            Child = _content,
        });

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(210) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(sidebar, 0);
        Grid.SetColumn(main, 1);
        grid.Children.Add(sidebar);
        grid.Children.Add(main);
        Content = grid;

        SelectPage(cleanPage, cleanNav);
        Safe(RefreshHistory, "Initial history");
        UpdateSelectedSummary();
        GuiLog.Write("MainWindow initialized");
    }

    private Control BuildCleanPage()
    {
        _cleanList.ItemsSource = _cleanRows;
        _cleanList.Background = Brushes.Transparent;
        _cleanList.BorderThickness = new Thickness(0);
        _cleanList.ItemTemplate = new FuncDataTemplate<CleanRow>((row, _) => CleanTemplate(row));
        _cleanList.SelectionChanged += (_, _) =>
        {
            _details.Text = _cleanList.SelectedItem is CleanRow row
                ? row.Details
                : "Selecione um item da lista para ver os detalhes da regra.";
        };

        var toolbar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        toolbar.Children.Add(_scanButton);
        toolbar.Children.Add(new TextBlock
        {
            Text = "Risco:",
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = TextMuted,
        });
        toolbar.Children.Add(_risk);
        toolbar.Children.Add(_recommendButton);
        toolbar.Children.Add(_clearButton);
        toolbar.Children.Add(_openButton);
        toolbar.Children.Add(_cleanButton);

        var cards = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            Margin = new Thickness(0, 4, 0, 2),
        };
        cards.Children.Add(StatCard("ENCONTRADOS", _statFoundValue, _statFoundSub, Accent));
        cards.Children.Add(StatCard("RECOMENDADOS", _statRecommendedValue, _statRecommendedSub, Accent));
        cards.Children.Add(StatCard("SHADERS DE GPU", _statGpuValue, _statGpuSub, WarningBrush));
        cards.Children.Add(StatCard("SELECIONADOS", _statSelectedValue, _statSelectedSub, TextPrimary));

        var top = new StackPanel { Spacing = 10 };
        top.Children.Add(PageHeader(
            "Limpeza",
            "Escaneie, revise e envie para a Lixeira. Itens recomendados já vêm marcados; shaders de GPU ficam desmarcados."));
        top.Children.Add(toolbar);
        top.Children.Add(cards);
        top.Children.Add(_gpuNote);

        var detailsBorder = new Border
        {
            Background = Surface,
            BorderBrush = Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(12),
            Child = _details,
        };

        var bottom = new StackPanel { Spacing = 6, Margin = new Thickness(0, 8, 0, 0) };
        bottom.Children.Add(detailsBorder);
        bottom.Children.Add(_selectedSummary);

        return Page(top, bottom, _cleanList);
    }

    private Control BuildOrphanPage()
    {
        _orphanList.ItemsSource = _orphanRows;
        _orphanList.Background = Brushes.Transparent;
        _orphanList.BorderThickness = new Thickness(0);
        _orphanList.ItemTemplate = new FuncDataTemplate<OrphanRow>((row, _) => OrphanTemplate(row));

        var openFolder = new Button { Content = "Abrir pasta" };
        openFolder.Click += (_, _) => Safe(OpenOrphanSelected, "Open orphan folder");

        var toolbar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        toolbar.Children.Add(_orphanButton);
        toolbar.Children.Add(openFolder);
        toolbar.Children.Add(_orphanSummary);

        var top = new StackPanel { Spacing = 10 };
        top.Children.Add(PageHeader(
            "Órfãos",
            "Varredura heurística de AppData/ProgramData. Os resultados são pistas, não prova: pode haver falsos positivos. Nada é apagado por aqui."));
        top.Children.Add(toolbar);

        return Page(top, _orphanList);
    }

    private Control BuildHistoryPage()
    {
        _historyList.ItemsSource = _historyRows;
        _historyList.Background = Brushes.Transparent;
        _historyList.BorderThickness = new Thickness(0);
        _historyList.ItemTemplate = new FuncDataTemplate<HistoryRow>((row, _) => HistoryTemplate(row));

        var openRecycle = new Button { Content = "Abrir Lixeira" };
        openRecycle.Click += (_, _) => Safe(OpenRecycleBin, "Open recycle bin");

        var openLog = new Button { Content = "Abrir log" };
        openLog.Click += (_, _) => Safe(OpenLog, "Open log");

        var toolbar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        toolbar.Children.Add(_historyButton);
        toolbar.Children.Add(openRecycle);
        toolbar.Children.Add(openLog);
        toolbar.Children.Add(_historySummary);

        var top = new StackPanel { Spacing = 10 };
        top.Children.Add(PageHeader(
            "Histórico",
            "Cada limpeza aplicada grava um manifesto com o que foi para a Lixeira. Use a Lixeira para restaurar manualmente."));
        top.Children.Add(toolbar);

        return Page(top, _historyList);
    }

    private async Task ScanAsync()
    {
        await BusyAsync(async () =>
        {
            GuiLog.Write("Scan started");
            var rules = LoadRules();
            var maxRisk = _risk.SelectedIndex == 1 ? RiskLevel.Caution : RiskLevel.Safe;

            var engine = CreateEngine();
            var result = await engine.ScanAsync(rules.Where(rule => rule.Risk <= maxRisk));

            _lastScan = result;
            _cleanRows.Clear();

            foreach (var candidate in result.Candidates)
            {
                var row = new CleanRow(candidate);
                row.SelectionChanged += (_, _) => UpdateSelectedSummary();
                _cleanRows.Add(row);
            }

            MarkRecommended();
            UpdateGpuNote();
            UpdateStats();

            _status.Text =
                $"Scan: {_cleanRows.Count} item(s), {Humanize.Bytes(result.TotalBytes)}. " +
                $"{_cleanRows.Count(row => row.Selected)} recomendado(s) marcado(s).";
            GuiLog.Write($"Scan finished: {_cleanRows.Count} item(s)");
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
        var gpuSelected = _cleanRows.Count(row => row.Selected && row.IsGpuShader);

        var message =
            $"Enviar {selected.Count} item(s) / {Humanize.Bytes(total)} para a Lixeira?\n\n" +
            "Itens com processo ativo ou sem permissão serão ignorados.";

        if (gpuSelected > 0)
        {
            message += $"\n\nAtenção: {gpuSelected} cache(s) de shader de GPU estão marcados. " +
                       "Isso apaga os shaders compilados dos jogos; eles serão recompilados e a primeira " +
                       "execução pode ficar mais lenta.";
        }

        if (!await ConfirmAsync("Confirmar limpeza", message))
        {
            _status.Text = "Limpeza cancelada.";
            return;
        }

        await BusyAsync(async () =>
        {
            GuiLog.Write($"Clean started: {selected.Count} item(s)");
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

            UpdateSelectedSummary();
            UpdateGpuNote();
            UpdateStats();
            GuiLog.Write($"Clean finished: {succeeded} item(s), {report.FreedBytes} bytes");
            await Task.CompletedTask;
        });
    }

    private async Task OrphansAsync()
    {
        await BusyAsync(async () =>
        {
            GuiLog.Write("Orphans started");
            var detector = new OrphanDetector(new WindowsProcessProbe(), CreateApps());
            var findings = await Task.Run(() =>
                detector.Find(OrphanDetector.DefaultRoots(), OrphanConfidence.Medium, 200));

            _orphanRows.Clear();
            foreach (var finding in findings)
            {
                _orphanRows.Add(new OrphanRow(finding));
            }

            var total = findings.Sum(finding => finding.SizeBytes);
            _orphanSummary.Text = $"{findings.Count} pasta(s) · {Humanize.Bytes(total)}";
            _status.Text = $"Órfãos: {findings.Count} pasta(s), {Humanize.Bytes(total)}.";
            GuiLog.Write($"Orphans finished: {findings.Count} folder(s)");
        });
    }

    private void RefreshHistory()
    {
        try
        {
            var manifests = new ManifestStore().LoadAll();

            _historyRows.Clear();
            foreach (var manifest in manifests)
            {
                _historyRows.Add(new HistoryRow(manifest));
            }

            _historySummary.Text = $"{manifests.Count} execução(ões)";
            _status.Text = $"Histórico: {manifests.Count} execução(ões) registrada(s).";
        }
        catch (Exception exception)
        {
            GuiLog.Write("History failed", exception);
            _status.Text = "Erro ao ler o histórico: " + exception.Message;
        }
    }

    private void MarkRecommended()
    {
        foreach (var row in _cleanRows)
        {
            row.Selected = row.Recommended;
        }

        UpdateSelectedSummary();
    }

    private void ClearSelection()
    {
        foreach (var row in _cleanRows)
        {
            row.Selected = false;
        }

        UpdateSelectedSummary();
    }

    private void UpdateSelectedSummary()
    {
        var selected = _cleanRows.Where(row => row.Selected).ToList();
        _selectedSummary.Text =
            $"{selected.Count} item(ns) marcado(s) · {Humanize.Bytes(selected.Sum(row => row.Candidate.SizeBytes))}.";

        UpdateStats();
    }

    private void UpdateStats()
    {
        var recommended = _cleanRows.Where(row => row.Recommended).ToList();
        var gpu = _cleanRows.Where(row => row.IsGpuShader).ToList();
        var selected = _cleanRows.Where(row => row.Selected).ToList();

        _statFoundValue.Text = _cleanRows.Count.ToString();
        _statFoundSub.Text = Humanize.Bytes(_cleanRows.Sum(row => row.Candidate.SizeBytes));

        _statRecommendedValue.Text = recommended.Count.ToString();
        _statRecommendedSub.Text = Humanize.Bytes(recommended.Sum(row => row.Candidate.SizeBytes));

        _statGpuValue.Text = gpu.Count.ToString();
        _statGpuSub.Text = Humanize.Bytes(gpu.Sum(row => row.Candidate.SizeBytes));

        _statSelectedValue.Text = selected.Count.ToString();
        _statSelectedSub.Text = Humanize.Bytes(selected.Sum(row => row.Candidate.SizeBytes));
    }

    private void UpdateGpuNote()
    {
        var gpu = _cleanRows.Where(row => row.IsGpuShader).ToList();
        _gpuNote.IsVisible = gpu.Count > 0;

        if (gpu.Count > 0)
        {
            _gpuNote.Text =
                $"⚠ {gpu.Count} cache(s) de shader de GPU ({Humanize.Bytes(gpu.Sum(row => row.Candidate.SizeBytes))}) " +
                "ficaram desmarcados. Limpar shaders apaga os shaders compilados dos jogos; eles serão " +
                "recompilados e a primeira execução pode ficar mais lenta. Marque manualmente se quiser.";
        }
    }

    private void OpenSelected()
    {
        if (_cleanList.SelectedItem is not CleanRow row)
        {
            _status.Text = "Selecione um item na lista para abrir a pasta.";
            return;
        }

        OpenPath(row.Candidate.Path);
    }

    private void OpenOrphanSelected()
    {
        if (_orphanList.SelectedItem is not OrphanRow row)
        {
            _status.Text = "Selecione uma pasta na lista para abrir.";
            return;
        }

        OpenPath(row.Finding.Path);
    }

    private void OpenPath(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
            }
            else if (File.Exists(path))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
            }
            else
            {
                _status.Text = "O caminho não existe mais.";
            }
        }
        catch (Exception exception)
        {
            GuiLog.Write("Open path failed", exception);
            _status.Text = "Erro ao abrir a pasta: " + exception.Message;
        }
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
        catch (Exception exception)
        {
            GuiLog.Write("Open recycle bin failed", exception);
            _status.Text = "Erro ao abrir a Lixeira: " + exception.Message;
        }
    }

    private void OpenLog()
    {
        try
        {
            var directory = Path.GetDirectoryName(GuiLog.LogPath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            if (!File.Exists(GuiLog.LogPath))
            {
                File.WriteAllText(GuiLog.LogPath, string.Empty);
            }

            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{GuiLog.LogPath}\"")
            {
                UseShellExecute = true,
            });
        }
        catch (Exception exception)
        {
            GuiLog.Write("Open log failed", exception);
            _status.Text = "Erro ao abrir o log: " + exception.Message;
        }
    }

    private async Task SafeAsync(Func<Task> action, string operation)
    {
        try
        {
            await action();
        }
        catch (Exception exception)
        {
            GuiLog.Write($"{operation} failed", exception);
            _status.Text = $"{operation}: erro — {exception.Message}";
        }
    }

    private void Safe(Action action, string operation)
    {
        try
        {
            action();
        }
        catch (Exception exception)
        {
            GuiLog.Write($"{operation} failed", exception);
            _status.Text = $"{operation}: erro — {exception.Message}";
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
        catch (Exception exception)
        {
            GuiLog.Write("Busy operation failed", exception);
            _status.Text = "Erro: " + exception.Message;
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
        _recommendButton.IsEnabled = enabled;
        _clearButton.IsEnabled = enabled;
        _openButton.IsEnabled = enabled;
        _orphanButton.IsEnabled = enabled;
        _historyButton.IsEnabled = enabled;
        _risk.IsEnabled = enabled;
    }

    private async Task<bool> ConfirmAsync(string title, string message)
    {
        try
        {
            var completion = new TaskCompletionSource<bool>();

            var dialog = new Window
            {
                Title = title,
                Width = 560,
                Height = 260,
                CanResize = false,
                Background = Surface,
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
            panel.Children.Add(new TextBlock
            {
                Text = message,
                TextWrapping = TextWrapping.Wrap,
                Foreground = TextPrimary,
            });
            panel.Children.Add(buttons);
            dialog.Content = panel;

            await dialog.ShowDialog(this);
            return await completion.Task;
        }
        catch (Exception exception)
        {
            GuiLog.Write("Confirmation dialog failed", exception);
            return false;
        }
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

    private static IBrush Solid(string hex) => new SolidColorBrush(Color.Parse(hex));

    private static Control PageHeader(string title, string subtitle)
    {
        var stack = new StackPanel { Spacing = 2, Margin = new Thickness(0, 0, 0, 4) };
        stack.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 21,
            FontWeight = FontWeight.Bold,
            Foreground = TextPrimary,
        });
        stack.Children.Add(new TextBlock
        {
            Text = subtitle,
            FontSize = 12,
            Foreground = TextMuted,
            TextWrapping = TextWrapping.Wrap,
        });
        return stack;
    }

    private static Border StatCard(string title, TextBlock value, TextBlock sub, IBrush accent)
    {
        value.FontSize = 20;
        value.FontWeight = FontWeight.Bold;
        value.Foreground = accent;

        sub.FontSize = 11;
        sub.Foreground = TextMuted;

        var stack = new StackPanel { Spacing = 2 };
        stack.Children.Add(new TextBlock { Text = title, FontSize = 10, Foreground = TextMuted });
        stack.Children.Add(value);
        stack.Children.Add(sub);

        return new Border
        {
            Background = Card,
            BorderBrush = Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(12),
            Width = 190,
            Child = stack,
        };
    }

    private static Control Page(Control top, Control content)
    {
        var panel = new DockPanel();
        DockPanel.SetDock(top, Dock.Top);
        panel.Children.Add(top);
        panel.Children.Add(content);
        return panel;
    }

    private static Control Page(Control top, Control bottom, Control content)
    {
        var panel = new DockPanel();
        DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(bottom, Dock.Bottom);
        panel.Children.Add(top);
        panel.Children.Add(bottom);
        panel.Children.Add(content);
        return panel;
    }

    private static Control Badge(string text, IBrush foreground, IBrush background)
    {
        return new Border
        {
            Background = background,
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(7, 2),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = text,
                Foreground = foreground,
                FontSize = 10,
                FontWeight = FontWeight.Bold,
            },
        };
    }

    private static Control CleanTemplate(CleanRow? row)
    {
        if (row is null)
        {
            return new Panel();
        }

        var check = new CheckBox
        {
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 2, 10, 0),
        };
        check.Bind(CheckBox.IsCheckedProperty, new Binding(nameof(CleanRow.Selected))
        {
            Source = row,
            Mode = BindingMode.TwoWay,
        });

        var title = new TextBlock
        {
            Text = row.Title,
            FontWeight = FontWeight.SemiBold,
            Foreground = TextPrimary,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var size = new TextBlock
        {
            Text = row.SizeText,
            Foreground = TextMuted,
            FontSize = 11,
            VerticalAlignment = VerticalAlignment.Center,
        };

        var titleLine = new DockPanel();
        var badge = Badge(row.Risk.ToUpperInvariant(), row.RiskBrush, row.RiskTint);
        DockPanel.SetDock(badge, Dock.Left);
        DockPanel.SetDock(size, Dock.Right);
        titleLine.Children.Add(badge);
        titleLine.Children.Add(size);
        titleLine.Children.Add(title);

        var meta = new TextBlock
        {
            Text = $"{row.Category}  ·  {row.StateText}",
            FontSize = 11,
            Foreground = TextMuted,
            Margin = new Thickness(0, 2, 0, 0),
        };

        var path = new TextBlock
        {
            Text = row.PathText,
            FontSize = 11,
            Foreground = TextMuted,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };

        var stack = new StackPanel { Spacing = 2 };
        stack.Children.Add(titleLine);
        stack.Children.Add(meta);
        stack.Children.Add(path);

        if (row.Warning is not null)
        {
            stack.Children.Add(new TextBlock
            {
                Text = "⚠ " + row.Warning,
                Foreground = WarningBrush,
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap,
            });
        }

        stack.Children.Add(new TextBlock
        {
            Text = row.Description,
            FontSize = 12,
            Foreground = TextMuted,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 3, 0, 0),
        });

        var content = new DockPanel();
        DockPanel.SetDock(check, Dock.Left);
        content.Children.Add(check);
        content.Children.Add(stack);

        var card = new Border
        {
            Background = Card,
            BorderBrush = Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(12),
            Margin = new Thickness(0, 0, 0, 8),
            Child = content,
        };

        ToolTip.SetTip(card, row.Details);
        return card;
    }

    private static Control OrphanTemplate(OrphanRow? row)
    {
        if (row is null)
        {
            return new Panel();
        }

        var top = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        top.Children.Add(Badge(row.ConfidenceLabel, row.ConfidenceBrush, row.ConfidenceTint));
        top.Children.Add(new TextBlock
        {
            Text = row.SizeText,
            Foreground = TextMuted,
            FontSize = 11,
            VerticalAlignment = VerticalAlignment.Center,
        });

        var stack = new StackPanel { Spacing = 2 };
        stack.Children.Add(top);
        stack.Children.Add(new TextBlock
        {
            Text = row.Path,
            Foreground = TextPrimary,
            FontSize = 12,
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        stack.Children.Add(new TextBlock
        {
            Text = row.Reason,
            Foreground = TextMuted,
            FontSize = 11,
            TextWrapping = TextWrapping.Wrap,
        });

        return new Border
        {
            Background = Card,
            BorderBrush = Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(12),
            Margin = new Thickness(0, 0, 0, 8),
            Child = stack,
        };
    }

    private static Control HistoryTemplate(HistoryRow? row)
    {
        if (row is null)
        {
            return new Panel();
        }

        var stack = new StackPanel { Spacing = 2 };
        stack.Children.Add(new TextBlock
        {
            Text = row.DateText,
            Foreground = TextPrimary,
            FontWeight = FontWeight.SemiBold,
            FontSize = 13,
        });
        stack.Children.Add(new TextBlock
        {
            Text = $"{row.ItemsText}  ·  {row.FreedText}  ·  {row.Id}",
            Foreground = TextMuted,
            FontSize = 11,
        });

        return new Border
        {
            Background = Card,
            BorderBrush = Line,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(12),
            Margin = new Thickness(0, 0, 0, 8),
            Child = stack,
        };
    }

    private Button NavButton(string label, Control page)
    {
        var button = new Button
        {
            Content = label,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(12, 9),
            Background = Brushes.Transparent,
            Foreground = TextMuted,
            BorderThickness = new Thickness(0),
            FontSize = 13,
        };
        button.Click += (_, _) => SelectPage(page, button);
        _navButtons.Add((button, page));
        return button;
    }

    private void SelectPage(Control page, Button button)
    {
        _content.Content = page;

        foreach (var (nav, _) in _navButtons)
        {
            nav.Background = Brushes.Transparent;
            nav.Foreground = TextMuted;
        }

        button.Background = AccentTint;
        button.Foreground = Accent;
    }

    private sealed class CleanRow : INotifyPropertyChanged
    {
        private bool _selected;

        public CleanRow(Candidate candidate)
        {
            Candidate = candidate;
            IsGpuShader = IsGpuRule(candidate.Rule);
            Recommended = candidate.Rule.Risk == RiskLevel.Safe && !IsGpuShader && !candidate.ProcessRunning;
        }

        public Candidate Candidate { get; }
        public bool IsGpuShader { get; }
        public bool Recommended { get; }

        public bool Selected
        {
            get => _selected;
            set
            {
                if (_selected == value)
                {
                    return;
                }

                _selected = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Selected)));
                SelectionChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        public event EventHandler? SelectionChanged;

        public string Risk => Candidate.Rule.Risk.ToString().ToLowerInvariant();
        public string SizeText => Humanize.Bytes(Candidate.SizeBytes);
        public string Title => Candidate.Rule.Title ?? "";
        public string Category => Candidate.Rule.Category ?? "General";
        public string PathText => Candidate.Path ?? "";
        public string Description => Candidate.Rule.Description ?? "";

        public IBrush RiskBrush => Candidate.Rule.Risk switch
        {
            RiskLevel.Safe => Accent,
            RiskLevel.Caution => WarningBrush,
            _ => Danger,
        };

        public IBrush RiskTint => Candidate.Rule.Risk switch
        {
            RiskLevel.Safe => AccentTint,
            RiskLevel.Caution => WarningTint,
            _ => DangerTint,
        };

        public string StateText
        {
            get
            {
                var evidence = Candidate.ProcessRunning
                    ? "processo ativo"
                    : Candidate.AppInstalled switch
                    {
                        true => "app instalado",
                        false => "app não encontrado",
                        _ => "somente caminho",
                    };

                var recommendation = Candidate.ProcessRunning
                    ? "em uso: será ignorado"
                    : IsGpuShader
                        ? "shader de GPU: manual"
                        : Recommended
                            ? "recomendado"
                            : Candidate.Rule.Risk == RiskLevel.Caution
                                ? "cautela: revise"
                                : "pode marcar";

                return $"{evidence}  ·  {recommendation}";
            }
        }

        public string? Warning => IsGpuShader
            ? "Shader de GPU — desmarcado por padrão (os jogos recompilam)"
            : Candidate.ProcessRunning
                ? "Em uso agora — a limpeza ignora este item"
                : null;

        public string Details
        {
            get
            {
                var lastWrite = Candidate.LastWriteUtc?.ToLocalTime().ToString("yyyy-MM-dd HH:mm") ?? "desconhecido";
                var recommendation = IsGpuShader
                    ? "Desmarcado por padrão. Limpar força a recompilação dos shaders dos jogos."
                    : Recommended
                        ? "Marcado automaticamente por ser cache seguro."
                        : Candidate.ProcessRunning
                            ? "Há um processo usando este caminho; a limpeza ignora."
                            : Candidate.Rule.Risk == RiskLevel.Caution
                                ? "Risco cauteloso: revise a descrição antes de marcar."
                                : "Pode ser marcado com segurança.";

                return
                    $"Regra: {Candidate.Rule.Id}\n" +
                    $"Categoria: {Candidate.Rule.Category}\n" +
                    $"Risco: {Risk}\n" +
                    $"Tamanho: {SizeText}\n" +
                    $"Última alteração: {lastWrite}\n" +
                    $"Evidência: {StateText}\n\n" +
                    $"{Candidate.Rule.Description}\n\n{recommendation}";
            }
        }

        private static bool IsGpuRule(CleanupRule rule)
            => rule.Category.Contains("GPU", StringComparison.OrdinalIgnoreCase)
               || rule.Id.Contains("shader", StringComparison.OrdinalIgnoreCase)
               || rule.Id.Contains("dxcache", StringComparison.OrdinalIgnoreCase)
               || rule.Id.Contains("glcache", StringComparison.OrdinalIgnoreCase);
    }

    private sealed class OrphanRow
    {
        public OrphanRow(OrphanFinding finding)
        {
            Finding = finding;
        }

        public OrphanFinding Finding { get; }

        public string ConfidenceLabel => Finding.Confidence switch
        {
            OrphanConfidence.High => "ALTO",
            OrphanConfidence.Medium => "MÉDIO",
            _ => "BAIXO",
        };

        public IBrush ConfidenceBrush => Finding.Confidence switch
        {
            OrphanConfidence.High => Danger,
            OrphanConfidence.Medium => WarningBrush,
            _ => TextMuted,
        };

        public IBrush ConfidenceTint => Finding.Confidence switch
        {
            OrphanConfidence.High => DangerTint,
            OrphanConfidence.Medium => WarningTint,
            _ => Surface,
        };

        public string SizeText => Humanize.Bytes(Finding.SizeBytes);
        public string Path => Finding.Path;
        public string Reason => Finding.Reason;
    }

    private sealed class HistoryRow
    {
        public HistoryRow(CleanManifest manifest)
        {
            Manifest = manifest;
        }

        public CleanManifest Manifest { get; }

        public string DateText => Manifest.CreatedAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
        public string ItemsText => $"{Manifest.TrashedCount} item(ns)";
        public string FreedText => Humanize.Bytes(Manifest.FreedBytes);
        public string Id => Manifest.Id;
    }
}
