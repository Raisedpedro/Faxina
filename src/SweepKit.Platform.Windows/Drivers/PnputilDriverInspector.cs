using SweepKit.Core.Drivers;
using SweepKit.Core.Scanning;

namespace SweepKit.Platform.Windows.Drivers;

/// <summary>
/// Read-only driver inventory. It never calls pnputil /delete-driver; removal is a
/// deliberate, documented manual action.
/// </summary>
public sealed class PnputilDriverInspector
{
    private readonly string _driverStore;

    public PnputilDriverInspector()
    {
        _driverStore = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            "System32",
            "DriverStore",
            "FileRepository");
    }

    public async Task<DriverReport> InspectAsync(
        string? providerFilter = null,
        CancellationToken cancellationToken = default)
    {
        var (exitCode, output) = await ProcessRunner.RunAsync(
            "cmd.exe",
            "/c chcp 65001>nul & pnputil /enum-drivers",
            cancellationToken).ConfigureAwait(false);

        var parsed = PnputilParser.Parse(output);

        if (!string.IsNullOrWhiteSpace(providerFilter))
        {
            parsed = parsed
                .Where(package => package.Provider.Contains(providerFilter, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        if (parsed.Count == 0)
        {
            return new DriverReport(
                [],
                [],
                0,
                exitCode == 0 ? null : $"pnputil exited with code {exitCode}: {FirstLines(output, 4)}");
        }

        var packages = parsed
            .Select(package => package with { SizeBytes = MeasurePackage(package.OriginalName, cancellationToken) })
            .ToList();

        var superseded = PnputilParser.FindSuperseded(packages);
        var storeBytes = MeasureDirectory(_driverStore, cancellationToken);

        return new DriverReport(
            packages,
            superseded,
            storeBytes,
            exitCode == 0 ? null : $"pnputil exited with code {exitCode}");
    }

    private long MeasurePackage(string originalName, CancellationToken cancellationToken)
    {
        if (!Directory.Exists(_driverStore))
        {
            return 0;
        }

        try
        {
            long total = 0;
            foreach (var directory in Directory.EnumerateDirectories(_driverStore, originalName + "_*"))
            {
                total += SizeCalculator.DirectorySize(directory, cancellationToken);
            }

            return total;
        }
        catch
        {
            return 0;
        }
    }

    private static long MeasureDirectory(string directory, CancellationToken cancellationToken)
    {
        if (!Directory.Exists(directory))
        {
            return 0;
        }

        try
        {
            return SizeCalculator.DirectorySize(directory, cancellationToken);
        }
        catch
        {
            return 0;
        }
    }

    private static string FirstLines(string text, int count)
        => string.Join(" ", text
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Trim())
            .Where(line => line.Length > 0)
            .Take(count));
}
