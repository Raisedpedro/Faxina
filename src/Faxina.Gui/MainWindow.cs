using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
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
    private readonly ObservableCollection<CleanRow> _cleanRows = [];
    private readonly ObservableCollection<OrphanRow> _orphanRows = [];
    private readonly ObservableCollection<HistoryRow> _historyRows = [];

    private readonly TextBlock _status = new()
    {
        Text = "Pronto. Clique em \"Escanear\".",
        VerticalAlignment = VerticalAlignment.Center,
        Margin = new Thickness(14, 4, 14, 8),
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
        Foreground = Brushes.Orange,
        FontSize = 12,
    };

    private readonly TextBlock _details = new()
    {
        Text = "Selecione um item da lista para ver os detalhes da regra.",
        TextWrapping = TextWrapping.Wrap,
        Opacity = 0.85,
        FontSize = 12,
        MinHeight = 58,
    };

    private readonly TextBlock _selectedSummary = new()
    {
        Text = "0 item(ns) marcado(s).",
        Opacity = 0.7,
        FontSize = 12,
    };

    private readonly ListBox _cleanList = new();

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
        Height = 780;
        MinWidth = 900;
        MinHeight = 560;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        _scanButton.Click += async (_, _) => await SafeAsync(ScanAsync, "Scan");
        _cleanButton.Click += async (_, _) => await SafeAsync(CleanAsync, "Clean");
        _orphanButton.Click += async (_, _) => await SafeAsync(OrphansAsync, "Orphans");
        _historyButton.Click += (_, _) => Safe(RefreshHistory, "History");
        _recommendButton.Click += (_, _) => Safe(MarkRecommended, "Mark recommended");
        _clearButton.Click += (_, _) => Safe(ClearSelection, "Clear selection");
        _openButton.Click += (_, _) => Safe(OpenSelected, "Open selected");

        _cleanList.ItemsSource = _cleanRows;
        _cleanList.ItemTemplate = new FuncDataTemplate<CleanRow>((row, _) => CleanTemplate(row));
        _cleanList.SelectionChanged += (_, _) =>
        {
            _details.Text = _cleanList.SelectedItem is CleanRow row
                ? row.Details
                : "Selecione um item da lista para ver os detalhes da regra.";
        };

        var header = new StackPanel { Margin = new Thickness(14, 12, 14, 4), Spacing = 2 };
        header.Children.Add(new TextBlock
        {
            Text = "Faxina",
            FontSize = 24,
            FontWeight = FontWeight.Bold,
        });
        header.Children.Add(new TextBlock
        {
            Text = "Limpeza segura: nada é apagado sem confirmação e tudo vai para a Lixeira. " +
                   "Itens recomendados já vêm marcados; shaders de GPU ficam desmarcados.",
            Opacity = 0.7,
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
        });

        var toolbar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        toolbar.Children.Add(_scanButton);
        toolbar.Children.Add(new TextBlock
        {
            Text = "Risco:",
            VerticalAlignment = VerticalAlignment.Center,
        });
        toolbar.Children.Add(_risk);
        toolbar.Children.Add(_recommendButton);
        toolbar.Children.Add(_clearButton);
        toolbar.Children.Add(_openButton);
        toolbar.Children.Add(_cleanButton);

        var cleanTop = new StackPanel { Spacing = 6, Margin = new Thickness(14, 8, 14, 6) };
        cleanTop.Children.Add(toolbar);
        cleanTop.Children.Add(_gpuNote);

        var detailsBorder = new Border
        {
            BorderBrush = Brushes.DimGray,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(10),
            Child = _details,
        };

        var cleanBottom = new StackPanel { Margin = new Thickness(14, 6, 14, 8), Spacing = 6 };
        cleanBottom.Children.Add(detailsBorder);
        cleanBottom.Children.Add(_selectedSummary);

        var cleanTab = new TabItem
        {
            Header = "Limpeza",
            Content = Page(cleanTop, cleanBottom, _cleanList),
        };

        var orphanText = new TextBlock
        {
            Text = "Varredura heurística de AppData/ProgramData. Os resultados são pistas, não prova: " +
                   "pode haver falsos positivos. É só um relatório — nada é apagado por aqui.",
            Opacity = 0.7,
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center,
        };

        var orphanTop = new StackPanel { Spacing = 6, Margin = new Thickness(14) };
        orphanTop.Children.Add(_orphanButton);
        orphanTop.Children.Add(orphanText);

        var orphanList = new ListBox
        {
            ItemsSource = _orphanRows,
            ItemTemplate = new FuncDataTemplate<OrphanRow>((row, _) =>
                row is null ? new Panel() : TextRow(row.Display)),
        };

        var orphanTab = new TabItem
        {
            Header = "Órfãos",
            Content = Page(orphanTop, orphanList),
        };

        var openRecycle = new Button { Content = "Abrir Lixeira" };
        openRecycle.Click += (_, _) => Safe(OpenRecycleBin, "Open recycle bin");

        var historyText = new TextBlock
        {
            Text = "Cada limpeza aplicada grava um manifesto com o que foi para a Lixeira. " +
                   "Use \"Abrir Lixeira\" para restaurar manualmente (o manifesto mostra os caminhos).",
            Opacity = 0.7,
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center,
        };

        var openLog = new Button { Content = "Abrir log" };
        openLog.Click += (_, _) => Safe(OpenLog, "Open log");

        var historyBar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        historyBar.Children.Add(_historyButton);
        historyBar.Children.Add(openRecycle);
        historyBar.Children.Add(openLog);

        var historyTop = new StackPanel { Spacing = 6, Margin = new Thickness(14) };
        historyTop.Children.Add(historyBar);
        historyTop.Children.Add(historyText);

        var historyList = new ListBox
        {
            ItemsSource = _historyRows,
            ItemTemplate = new FuncDataTemplate<HistoryRow>((row, _) =>
                row is null ? new Panel() : TextRow(row.Display)),
        };

        var historyTab = new TabItem
        {
            Header = "Histórico",
            Content = Page(historyTop, historyList),
        };

        var tabs = new TabControl
        {
            ItemsSource = new Control[] { cleanTab, orphanTab, historyTab },
        };

        var root = new DockPanel();
        DockPanel.SetDock(header, Dock.Top);
        DockPanel.SetDock(_status, Dock.Bottom);
        root.Children.Add(header);
        root.Children.Add(_status);
        root.Children.Add(tabs);
        Content = root;

        Safe(RefreshHistory, "Initial history");
        UpdateSelectedSummary();
        GuiLog.Write("MainWindow initialized");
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

        var confirmed = await ConfirmAsync("Confirmar limpeza", message);
        if (!confirmed)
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

            _status.Text =
                $"Órfãos: {findings.Count} pasta(s), {Humanize.Bytes(findings.Sum(finding => finding.SizeBytes))}.";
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
            $"{selected.Count} item(ns) marcado(s) · {Humanize.Bytes(selected.Sum(row => row.Candidate.SizeBytes))}. " +
            "Shaders de GPU só entram se você marcar manualmente.";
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
        var row = _cleanList.SelectedItem as CleanRow;
        if (row is null)
        {
            _status.Text = "Selecione um item na lista para abrir a pasta.";
            return;
        }

        var path = row.Candidate.Path;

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
            GuiLog.Write("Open folder failed", exception);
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

    private static Control CleanTemplate(CleanRow? row)
    {
        // Avalonia may rebuild a recycled container with a null item while
        // virtualizing the list. Returning an empty panel prevents a crash.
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

        var badge = new TextBlock
        {
            Text = $"[{row.Risk}]",
            Foreground = row.RiskBrush,
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var title = new TextBlock
        {
            Text = row.Title,
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var size = new TextBlock
        {
            Text = row.SizeText,
            Opacity = 0.8,
            VerticalAlignment = VerticalAlignment.Center,
        };

        var titleLine = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        titleLine.Children.Add(badge);
        titleLine.Children.Add(title);
        titleLine.Children.Add(size);

        var meta = new TextBlock
        {
            Text = $"{row.Category}  ·  {row.StateText}",
            FontSize = 11,
            Opacity = 0.6,
        };
        var path = new TextBlock
        {
            Text = row.PathText,
            FontSize = 11,
            Opacity = 0.5,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        var description = new TextBlock
        {
            Text = row.Description,
            FontSize = 12,
            Opacity = 0.8,
            TextWrapping = TextWrapping.Wrap,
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
                Foreground = Brushes.Orange,
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap,
            });
        }

        stack.Children.Add(description);

        var panel = new DockPanel();
        DockPanel.SetDock(check, Dock.Left);
        panel.Children.Add(check);
        panel.Children.Add(stack);
        ToolTip.SetTip(panel, row.Details);
        return panel;
    }

    private static Control TextRow(string text)
        => new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center };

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
            RiskLevel.Safe => Brushes.LightGreen,
            RiskLevel.Caution => Brushes.Orange,
            _ => Brushes.IndianRed,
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

                var recommendation = IsGpuShader
                    ? "shader de GPU: manual"
                    : Recommended
                        ? "recomendado: marcado"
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

        public string Display =>
            $"[{Finding.Confidence.ToString().ToLowerInvariant()}] " +
            $"{Humanize.Bytes(Finding.SizeBytes),9}  {Finding.Path}\n" +
            $"      {Finding.Reason}";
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
