using SweepKit.Core.Paths;

namespace SweepKit.Core.Safety;

public sealed record SafetyVerdict(bool Allowed, string Reason)
{
    public static SafetyVerdict Allow() => new(true, "allowed");
    public static SafetyVerdict Deny(string reason) => new(false, reason);
}

/// <summary>
/// Last line of defence before any deletion. It blocks Windows components,
/// package caches, user documents and anything outside the supported roots.
/// </summary>
public sealed class SafetyGuard
{
    private readonly string[] _protectedRoots;
    private readonly string[] _allowedRoots;

    public SafetyGuard(IEnumerable<string>? protectedRoots = null, IEnumerable<string>? allowedRoots = null)
    {
        _protectedRoots = (protectedRoots ?? DefaultProtectedRoots())
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(PathResolver.Normalize)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        _allowedRoots = (allowedRoots ?? DefaultAllowedRoots())
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(PathResolver.Normalize)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public IReadOnlyList<string> ProtectedRoots => _protectedRoots;
    public IReadOnlyList<string> AllowedRoots => _allowedRoots;

    public static IEnumerable<string> DefaultAllowedRoots()
    {
        yield return Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        yield return Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        yield return Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        yield return Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        yield return Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        yield return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + Path.DirectorySeparatorChar + "AppData";
        yield return Path.GetTempPath();
    }

    public static IEnumerable<string> DefaultProtectedRoots()
    {
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        yield return windows;
        yield return Path.Combine(programFiles, "WindowsApps");
        yield return Path.Combine(programData, "Microsoft");
        yield return Path.Combine(programData, "Package Cache");
        yield return Path.Combine(programData, "Packages");
        yield return Path.Combine(programData, "USOPrivate");
        yield return Path.Combine(programData, "USOShared");
        yield return Path.Combine(programData, "SoftwareDistribution");

        foreach (var folder in new[]
                 {
                     "Desktop", "Documents", "Downloads", "Pictures", "Music", "Videos",
                     "OneDrive", "Favorites", "Links", "Contacts", "Saved Games", "Searches",
                 })
        {
            yield return Path.Combine(userProfile, folder);
        }
    }

    public SafetyVerdict Check(string path)
    {
        var normalized = PathResolver.Normalize(path);

        if (string.IsNullOrWhiteSpace(normalized) || !Path.IsPathFullyQualified(normalized))
        {
            return SafetyVerdict.Deny("path is not absolute");
        }

        var root = Path.GetPathRoot(normalized);
        if (!string.IsNullOrEmpty(root) &&
            string.Equals(normalized.TrimEnd(Path.DirectorySeparatorChar), root.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
        {
            return SafetyVerdict.Deny("refusing to delete a drive root");
        }

        var existsAsFile = File.Exists(normalized);
        var existsAsDirectory = Directory.Exists(normalized);
        if (!existsAsFile && !existsAsDirectory)
        {
            return SafetyVerdict.Deny("path does not exist");
        }

        foreach (var protectedRoot in _protectedRoots)
        {
            if (PathResolver.IsSameOrUnder(normalized, protectedRoot))
            {
                return SafetyVerdict.Deny($"protected system path: {protectedRoot}");
            }
        }

        if (!_allowedRoots.Any(allowed => PathResolver.IsSameOrUnder(normalized, allowed)))
        {
            return SafetyVerdict.Deny("outside allowed roots");
        }

        try
        {
            var attributes = File.GetAttributes(normalized);
            if ((attributes & FileAttributes.ReparsePoint) != 0)
            {
                return SafetyVerdict.Deny("reparse point (symlink or junction)");
            }
        }
        catch (Exception ex)
        {
            return SafetyVerdict.Deny($"cannot read attributes: {ex.Message}");
        }

        return SafetyVerdict.Allow();
    }
}
