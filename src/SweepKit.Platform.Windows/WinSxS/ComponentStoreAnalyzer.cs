using SweepKit.Core.WinSxS;

namespace SweepKit.Platform.Windows.WinSxS;

/// <summary>
/// Runs DISM in analyze-only mode. It never calls /StartComponentCleanup or /ResetBase.
/// DISM requires an elevated process.
/// </summary>
public sealed class ComponentStoreAnalyzer
{
    public async Task<ComponentStoreReport> AnalyzeAsync(CancellationToken cancellationToken = default)
    {
        var (exitCode, output) = await ProcessRunner.RunAsync(
            "cmd.exe",
            "/c chcp 65001>nul & dism.exe /Online /Cleanup-Image /AnalyzeComponentStore /English",
            cancellationToken).ConfigureAwait(false);

        return ComponentStoreParser.Parse(output, exitCode);
    }
}
