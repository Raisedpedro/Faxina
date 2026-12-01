using SweepKit.Core.Paths;
using SweepKit.Core.Probes;

namespace SweepKit.Core.Scanning;

/// <summary>
/// Heuristic orphan detector for top-level AppData / ProgramData folders.
/// It never deletes anything: it only ranks folders that have no matching
/// installed app or running process. Treat every finding as a lead, not proof.
/// </summary>
public sealed class OrphanDetector
{
    private static readonly HashSet<string> IgnoredFolders = new(StringComparer.OrdinalIgnoreCase)
    {
        "Microsoft", "Microsoft_Corporation", "Packages", "Temp", "Programs", "Common",
        "VirtualStore", "PlaceholderTileLogoFolder", "D3DSCache", "CrashDumps",
        "ConnectedDevicesPlatform", "Diagnostics", "ElevatedDiagnostics", "PeerDistRepub",
        "ToastNotificationManagerCompat", "Publishers", "Sentry", "CEF", "cache", "Apps",
        "setup", "Google", "NVIDIA", "NVIDIA Corporation", "AMD", "Intel",
        "ModifiableWindowsApps", "WindowsApps", "ssh", "USOPrivate", "USOShared",
        "SoftwareDistribution", "Package Cache", "Comms", "speech", "regid.1991-06.com.microsoft",
        "Dados de Aplicativos", "Histórico", "Temporary Internet Files", "Modelos",
        "MitigacoesEspeculativas", "EADesktop", "PackerCrashCanary",
        "npm-cache", "pip", "NuGet", "ms-playwright", "CrashDumps", "Sentry",
        "ASUS", "Electronic Arts", "4kdownload.com",
    };

    private static readonly HashSet<string> GenericTokens = new(StringComparer.OrdinalIgnoreCase)
    {
        "manager", "client", "service", "driver", "update", "setup", "install", "installer",
        "tools", "tool", "launcher", "studio", "games", "game", "cache", "data", "local",
        "users", "user", "system", "microsoft", "windows", "python", "software", "runtime",
        "library", "assistant", "platform", "helper", "apps", "app", "beta", "plus",
    };

    private static readonly HashSet<string> ShortVendorPrefixes = new(StringComparer.OrdinalIgnoreCase)
    {
        "amd", "nvidia", "intel", "asus", "msi", "ea", "epic", "gog", "ubisoft",
        "rockstar", "riot", "valve", "steam", "sony", "asus",
    };

    private readonly IProcessProbe _processes;
    private readonly IInstalledAppProbe _apps;

    public OrphanDetector(IProcessProbe processes, IInstalledAppProbe apps)
    {
        _processes = processes;
        _apps = apps;
    }

    public static IEnumerable<string> DefaultRoots()
    {
        yield return Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        yield return Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        yield return Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
    }

    public IReadOnlyList<OrphanFinding> Find(
        IEnumerable<string> roots,
        OrphanConfidence minimumConfidence = OrphanConfidence.Medium,
        int maxResults = 100,
        CancellationToken cancellationToken = default)
    {
        var known = _apps.DisplayNames
            .Concat(_processes.ProcessNames)
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Select(n => new KnownName(Normalize(n), Acronym(n), FirstWord(n)))
            .Where(k => k.Normalized.Length >= 2)
            .DistinctBy(k => k.Normalized, StringComparer.Ordinal)
            .ToArray();

        var findings = new List<OrphanFinding>();

        foreach (var root in roots)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!Directory.Exists(root))
            {
                continue;
            }

            foreach (var directory in EnumerateTopLevel(root, cancellationToken))
            {
                var name = Path.GetFileName(directory);
                if (IgnoredFolders.Contains(name) || IsHiddenSystem(directory))
                {
                    continue;
                }

                if (MatchesKnownApp(name, known))
                {
                    continue;
                }

                var (size, lastWrite) = SizeCalculator.Measure(directory, cancellationToken);
                var (confidence, reason) = Classify(size, lastWrite);

                if (confidence < minimumConfidence)
                {
                    continue;
                }

                findings.Add(new OrphanFinding(root, directory, size, lastWrite, confidence, reason));
            }
        }

        return findings
            .OrderByDescending(f => f.Confidence)
            .ThenByDescending(f => f.SizeBytes)
            .Take(maxResults)
            .ToList();
    }

    private static IEnumerable<string> EnumerateTopLevel(string root, CancellationToken cancellationToken)
    {
        IEnumerable<string> directories;
        try
        {
            directories = Directory.EnumerateDirectories(root);
        }
        catch
        {
            yield break;
        }

        foreach (var directory in directories)
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return directory;
        }
    }

    private static bool IsHiddenSystem(string path)
    {
        try
        {
            var attributes = File.GetAttributes(path);
            return (attributes & FileAttributes.Hidden) != 0 || (attributes & FileAttributes.System) != 0;
        }
        catch
        {
            return true;
        }
    }

    private static bool MatchesKnownApp(string folderName, IReadOnlyCollection<KnownName> knownNames)
    {
        var normalized = Normalize(folderName);
        if (normalized.Length < 2)
        {
            return true;
        }

        var upper = normalized.ToUpperInvariant();
        var tokens = Tokenize(folderName);

        foreach (var known in knownNames)
        {
            if (known.Normalized == normalized)
            {
                return true;
            }

            if (normalized.Length >= 5 && known.Normalized.Length >= 5 &&
                (normalized.Contains(known.Normalized, StringComparison.Ordinal) ||
                 known.Normalized.Contains(normalized, StringComparison.Ordinal)))
            {
                return true;
            }

            // Acronym match: "GCAC" -> "Gamers Club Anti-Cheat".
            if (upper.Length is >= 2 and <= 8 && known.Acronym.Length >= 2 &&
                string.Equals(upper, known.Acronym, StringComparison.Ordinal))
            {
                return true;
            }

            // Vendor prefix match: "AMDSoftwareInstaller" -> "AMD Chipset Software".
            // Generic first words such as "game" must not hide unrelated folders.
            if (known.FirstWord.Length >= 5 &&
                normalized.StartsWith(known.FirstWord, StringComparison.Ordinal))
            {
                return true;
            }

            if (ShortVendorPrefixes.Contains(known.FirstWord) &&
                normalized.StartsWith(known.FirstWord, StringComparison.Ordinal))
            {
                return true;
            }

            foreach (var token in tokens)
            {
                if (token.Length >= 5 &&
                    !GenericTokens.Contains(token) &&
                    known.Normalized.Contains(token, StringComparison.Ordinal))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static string Acronym(string value)
        => new(
            value
                .Split(new[] { ' ', '-', '_', '.', '(', ')', '/', '\\' }, StringSplitOptions.RemoveEmptyEntries)
                .Where(word => word.Length > 0 && char.IsLetterOrDigit(word[0]))
                .Select(word => char.ToUpperInvariant(word[0]))
                .ToArray());

    private static string FirstWord(string value)
        => Normalize(value.Split(new[] { ' ', '-', '_', '.', '(', ')', '/' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "");

    private sealed record KnownName(string Normalized, string Acronym, string FirstWord);

    private static (OrphanConfidence Confidence, string Reason) Classify(long size, DateTime? lastWrite)
    {
        if (size == 0)
        {
            if (lastWrite is null)
            {
                return (OrphanConfidence.Medium, "empty folder, no matching app or process, unknown age");
            }

            var emptyAge = DateTime.UtcNow - lastWrite.Value;
            if (emptyAge > TimeSpan.FromDays(180))
            {
                return (OrphanConfidence.High, "empty folder, no matching app or process");
            }

            if (emptyAge > TimeSpan.FromDays(30))
            {
                return (OrphanConfidence.Medium, $"empty folder, untouched for {emptyAge.Days} days");
            }

            return (OrphanConfidence.Low, "empty folder, changed recently");
        }

        if (lastWrite is null)
        {
            return (OrphanConfidence.Medium, "no matching app or process, unknown age");
        }

        var age = DateTime.UtcNow - lastWrite.Value;
        if (age > TimeSpan.FromDays(180))
        {
            return (OrphanConfidence.High, $"no matching app or process, untouched for {age.Days} days");
        }

        if (age > TimeSpan.FromDays(45))
        {
            return (OrphanConfidence.Medium, $"no matching app or process, untouched for {age.Days} days");
        }

        return (OrphanConfidence.Low, $"no matching app or process, recently used ({age.Days} days ago)");
    }

    private static string Normalize(string value)
        => new(value.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    private static string[] Tokenize(string value)
        => value
            .Split(new[] { '.', '-', '_', ' ', '(', ')', '[', ']' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(Normalize)
            .Where(token => token.Length >= 4)
            .ToArray();
}
