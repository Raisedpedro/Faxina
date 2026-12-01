using System.Diagnostics;
using SweepKit.Core.Probes;

namespace SweepKit.Platform.Windows;

public sealed class WindowsProcessProbe : IProcessProbe
{
    private readonly Lazy<IReadOnlyCollection<string>> _names;

    public WindowsProcessProbe()
    {
        _names = new Lazy<IReadOnlyCollection<string>>(LoadNames);
    }

    public int Count => _names.Value.Count;

    public IReadOnlyCollection<string> ProcessNames => _names.Value;

    public bool IsAnyRunning(IEnumerable<string> names)
    {
        foreach (var raw in names)
        {
            var expected = Path.GetFileNameWithoutExtension(raw);
            if (string.IsNullOrWhiteSpace(expected))
            {
                continue;
            }

            foreach (var actual in ProcessNames)
            {
                if (string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase) ||
                    actual.Contains(expected, StringComparison.OrdinalIgnoreCase) ||
                    expected.Contains(actual, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static IReadOnlyCollection<string> LoadNames()
    {
        var names = new List<string>();
        try
        {
            foreach (var process in Process.GetProcesses())
            {
                try
                {
                    if (!string.IsNullOrWhiteSpace(process.ProcessName))
                    {
                        names.Add(process.ProcessName);
                    }
                }
                finally
                {
                    process.Dispose();
                }
            }
        }
        catch
        {
            // Best effort: a probe must never crash the scan.
        }

        return names.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(n => n).ToArray();
    }
}
