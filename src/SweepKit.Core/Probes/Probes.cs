namespace SweepKit.Core.Probes;

/// <summary>Fast, read-only process inspection used as evidence.</summary>
public interface IProcessProbe
{
    int Count { get; }
    IReadOnlyCollection<string> ProcessNames { get; }
    bool IsAnyRunning(IEnumerable<string> names);
}

/// <summary>Installed applications, regardless of the OS package source.</summary>
public interface IInstalledAppProbe
{
    int Count { get; }
    IReadOnlyCollection<string> DisplayNames { get; }
    bool IsAnyInstalled(IEnumerable<string> patterns);
}

public sealed record TrashResult(bool Success, string? Error);

/// <summary>Moves a path to the OS recycle bin / trash. Must never permanently delete.</summary>
public interface ITrashService
{
    string Name { get; }
    TrashResult Send(string path);
}
