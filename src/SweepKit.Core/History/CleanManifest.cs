using System.Text.Json;
using System.Text.Json.Serialization;

namespace SweepKit.Core.History;

public sealed record ManifestItem(
    string Path,
    string RuleId,
    string RuleTitle,
    string Category,
    string Risk,
    long SizeBytes,
    bool Success,
    string Message);

public sealed record CleanManifest(
    string Id,
    DateTime CreatedAtUtc,
    string MachineName,
    bool Elevated,
    string ToolVersion,
    string MaxRisk,
    IReadOnlyList<ManifestItem> Items)
{
    [JsonIgnore]
    public long FreedBytes => Items.Where(item => item.Success).Sum(item => item.SizeBytes);

    [JsonIgnore]
    public int TrashedCount => Items.Count(item => item.Success);
}

/// <summary>
/// Persists one JSON manifest per clean run under
/// <c>%LOCALAPPDATA%\Faxina\history</c> so every deletion is auditable.
/// </summary>
public sealed class ManifestStore
{
    public static JsonSerializerOptions JsonOptions { get; } = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
    };

    public ManifestStore(string? directory = null)
    {
        Directory = string.IsNullOrWhiteSpace(directory)
            ? DefaultDirectory()
            : Path.GetFullPath(directory);
    }

    public string Directory { get; }

    public static string DefaultDirectory()
        => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Faxina",
            "history");

    public string Save(CleanReport report, string toolVersion)
    {
        System.IO.Directory.CreateDirectory(Directory);

        var baseId = "clean-" + report.FinishedAtUtc.ToLocalTime().ToString("yyyyMMdd-HHmmss");
        var path = Path.Combine(Directory, baseId + ".json");
        var suffix = 2;
        while (File.Exists(path))
        {
            path = Path.Combine(Directory, $"{baseId}-{suffix}.json");
            suffix++;
        }

        var manifest = new CleanManifest(
            Path.GetFileNameWithoutExtension(path),
            report.FinishedAtUtc,
            report.Environment.MachineName,
            report.Environment.IsElevated,
            toolVersion,
            report.MaxRisk.ToString().ToLowerInvariant(),
            report.Outcomes
                .Select(outcome => new ManifestItem(
                    outcome.Candidate.Path,
                    outcome.Candidate.Rule.Id,
                    outcome.Candidate.Rule.Title,
                    outcome.Candidate.Rule.Category,
                    outcome.Candidate.Rule.Risk.ToString().ToLowerInvariant(),
                    outcome.Candidate.SizeBytes,
                    outcome.Success,
                    outcome.Message))
                .ToList());

        File.WriteAllText(path, JsonSerializer.Serialize(manifest, JsonOptions));
        return path;
    }

    public IReadOnlyList<CleanManifest> LoadAll()
    {
        if (!System.IO.Directory.Exists(Directory))
        {
            return [];
        }

        var manifests = new List<CleanManifest>();

        foreach (var file in System.IO.Directory.EnumerateFiles(Directory, "*.json"))
        {
            var manifest = Read(file);
            if (manifest is not null)
            {
                manifests.Add(manifest);
            }
        }

        return manifests
            .OrderByDescending(manifest => manifest.CreatedAtUtc)
            .ToList();
    }

    public CleanManifest? Load(string idOrPath)
    {
        if (string.IsNullOrWhiteSpace(idOrPath))
        {
            return null;
        }

        if (File.Exists(idOrPath))
        {
            return Read(idOrPath);
        }

        var candidate = idOrPath.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
            ? idOrPath
            : idOrPath + ".json";

        var path = Path.Combine(Directory, candidate);
        return File.Exists(path) ? Read(path) : null;
    }

    private static CleanManifest? Read(string path)
    {
        try
        {
            return JsonSerializer.Deserialize<CleanManifest>(File.ReadAllText(path), JsonOptions);
        }
        catch
        {
            return null;
        }
    }
}
