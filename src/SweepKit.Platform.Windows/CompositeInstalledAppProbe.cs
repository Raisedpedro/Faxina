using SweepKit.Core.Probes;

namespace SweepKit.Platform.Windows;

/// <summary>Merges several installed-app sources (registry + MSIX + future sources).</summary>
public sealed class CompositeInstalledAppProbe : IInstalledAppProbe
{
    private readonly IInstalledAppProbe[] _probes;
    private readonly Lazy<IReadOnlyCollection<string>> _names;

    public CompositeInstalledAppProbe(params IInstalledAppProbe[] probes)
    {
        _probes = probes;
        _names = new Lazy<IReadOnlyCollection<string>>(() => probes
            .SelectMany(probe => probe.DisplayNames)
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToArray());
    }

    public int Count => _names.Value.Count;

    public IReadOnlyCollection<string> DisplayNames => _names.Value;

    public bool IsAnyInstalled(IEnumerable<string> patterns)
    {
        var materialized = patterns as ICollection<string> ?? patterns.ToArray();
        return _probes.Any(probe => probe.IsAnyInstalled(materialized));
    }
}
