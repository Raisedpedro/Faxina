using SweepKit.Core.Probes;

namespace SweepKit.Core.Cleaning;

/// <summary>Sends approved candidates to the OS trash and reports per-item results.</summary>
public sealed class Cleaner
{
    private readonly ITrashService _trash;

    public Cleaner(ITrashService trash)
    {
        _trash = trash;
    }

    public CleanReport Apply(
        ScanEnvironment environment,
        IEnumerable<Candidate> candidates,
        RiskLevel maxRisk,
        bool dryRun,
        CancellationToken cancellationToken = default)
    {
        var outcomes = new List<CleanOutcome>();

        foreach (var candidate in candidates)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (candidate.Rule.Risk > maxRisk)
            {
                outcomes.Add(new CleanOutcome(candidate, false, "risk above the selected limit"));
                continue;
            }

            if (candidate.ProcessRunning)
            {
                outcomes.Add(new CleanOutcome(candidate, false, "process still running"));
                continue;
            }

            if (candidate.Rule.RequiresElevation && !environment.IsElevated)
            {
                outcomes.Add(new CleanOutcome(candidate, false, "requires elevation (run as administrator)"));
                continue;
            }

            if (dryRun)
            {
                outcomes.Add(new CleanOutcome(candidate, true, "dry run"));
                continue;
            }

            var result = _trash.Send(candidate.Path);
            outcomes.Add(new CleanOutcome(
                candidate,
                result.Success,
                result.Success ? $"moved to {_trash.Name}" : result.Error ?? "unknown error"));
        }

        return new CleanReport(environment, maxRisk, dryRun, outcomes, DateTime.UtcNow);
    }
}
