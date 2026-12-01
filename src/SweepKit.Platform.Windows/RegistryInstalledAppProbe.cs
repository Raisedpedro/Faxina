using Microsoft.Win32;
using SweepKit.Core.Probes;

namespace SweepKit.Platform.Windows;

/// <summary>
/// Reads installed applications from the classic Uninstall keys (HKLM 64/32 + HKCU).
/// Store/MSIX apps can be added later through the PackageManager API.
/// </summary>
public sealed class RegistryInstalledAppProbe : IInstalledAppProbe
{
    private static readonly string[] UninstallKeys =
    [
        @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
        @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall",
    ];

    private readonly Lazy<IReadOnlyCollection<string>> _names;

    public RegistryInstalledAppProbe()
    {
        _names = new Lazy<IReadOnlyCollection<string>>(LoadNames);
    }

    public int Count => _names.Value.Count;

    public IReadOnlyCollection<string> DisplayNames => _names.Value;

    public bool IsAnyInstalled(IEnumerable<string> patterns)
    {
        var normalizedPatterns = patterns
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(Normalize)
            .Where(p => p.Length > 0)
            .ToArray();

        if (normalizedPatterns.Length == 0)
        {
            return false;
        }

        foreach (var name in DisplayNames)
        {
            var normalizedName = Normalize(name);
            if (normalizedPatterns.Any(pattern =>
                    normalizedName.Contains(pattern, StringComparison.Ordinal) ||
                    pattern.Contains(normalizedName, StringComparison.Ordinal)))
            {
                return true;
            }
        }

        return false;
    }

    private static string Normalize(string value)
        => new(value.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    private static IReadOnlyCollection<string> LoadNames()
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var hive in new[] { Registry.LocalMachine, Registry.CurrentUser })
        {
            foreach (var keyPath in UninstallKeys)
            {
                try
                {
                    using var key = hive.OpenSubKey(keyPath);
                    if (key is null)
                    {
                        continue;
                    }

                    foreach (var subKeyName in key.GetSubKeyNames())
                    {
                        try
                        {
                            using var appKey = key.OpenSubKey(subKeyName);
                            if (appKey?.GetValue("DisplayName") is string displayName &&
                                !string.IsNullOrWhiteSpace(displayName))
                            {
                                names.Add(displayName.Trim());
                            }
                        }
                        catch
                        {
                            // Ignore unreadable entries.
                        }
                    }
                }
                catch
                {
                    // Ignore inaccessible hives.
                }
            }
        }

        return names.OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToArray();
    }
}
