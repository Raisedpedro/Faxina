using SweepKit.Core.Probes;
using Windows.Management.Deployment;

namespace SweepKit.Platform.Windows;

/// <summary>
/// Enumerates MSIX / Microsoft Store packages for the current user through the
/// WinRT PackageManager. Registry-only probes miss these apps entirely.
/// </summary>
public sealed class MsixInstalledAppProbe : IInstalledAppProbe
{
    private readonly Lazy<IReadOnlyCollection<string>> _names;

    public MsixInstalledAppProbe()
    {
        _names = new Lazy<IReadOnlyCollection<string>>(LoadNames);
    }

    public int Count => _names.Value.Count;

    public IReadOnlyCollection<string> DisplayNames => _names.Value;

    public bool IsAnyInstalled(IEnumerable<string> patterns)
        => InstalledAppMatcher.Matches(DisplayNames, patterns);

    private static IReadOnlyCollection<string> LoadNames()
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        try
        {
            var manager = new PackageManager();
            foreach (var package in manager.FindPackagesForUser(string.Empty))
            {
                try
                {
                    var displayName = package.DisplayName;
                    if (!string.IsNullOrWhiteSpace(displayName))
                    {
                        names.Add(displayName.Trim());
                    }

                    var familyName = package.Id?.Name;
                    if (!string.IsNullOrWhiteSpace(familyName))
                    {
                        names.Add(familyName.Trim());
                    }
                }
                catch
                {
                    // Some packages throw when their resources cannot be resolved.
                }
            }
        }
        catch
        {
            // PackageManager is unavailable on some SKUs; registry apps still work.
        }

        return names.OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToArray();
    }
}
