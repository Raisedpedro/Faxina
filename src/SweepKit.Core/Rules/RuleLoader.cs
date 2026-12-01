using System.Text.Json;
using System.Text.Json.Serialization;

namespace SweepKit.Core.Rules;

public sealed record RuleLoadResult(
    RuleSet RuleSet,
    IReadOnlyList<string> Errors,
    IReadOnlyList<string> Files);

/// <summary>
/// Loads and validates merged rule packs. Every *.json file in a directory is
/// parsed; duplicate ids are rejected so a typo cannot silently override a rule.
/// </summary>
public static class RuleLoader
{
    public static JsonSerializerOptions JsonOptions { get; } = CreateOptions();

    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
            PropertyNameCaseInsensitive = true,
            WriteIndented = true,
        };
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
        return options;
    }

    public static RuleLoadResult LoadDirectory(string directory)
    {
        var errors = new List<string>();
        var files = new List<string>();
        var merged = new RuleSet { Version = 1, Name = Path.GetFileName(directory) };

        if (!Directory.Exists(directory))
        {
            errors.Add($"Rules directory not found: {directory}");
            return new RuleLoadResult(merged, errors, files);
        }

        foreach (var file in Directory
                     .EnumerateFiles(directory, "*.json", SearchOption.TopDirectoryOnly)
                     .OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            files.Add(file);
            try
            {
                var json = File.ReadAllText(file);
                var set = JsonSerializer.Deserialize<RuleSet>(json, JsonOptions);
                if (set is null)
                {
                    errors.Add($"{Path.GetFileName(file)}: empty rule set");
                    continue;
                }

                foreach (var rule in set.Rules)
                {
                    if (string.IsNullOrWhiteSpace(rule.Id))
                    {
                        errors.Add($"{Path.GetFileName(file)}: rule without id");
                        continue;
                    }

                    if (rule.Paths.Count == 0)
                    {
                        errors.Add($"{Path.GetFileName(file)}: rule '{rule.Id}' has no paths");
                        continue;
                    }

                    if (merged.Rules.Any(r => string.Equals(r.Id, rule.Id, StringComparison.OrdinalIgnoreCase)))
                    {
                        errors.Add($"{Path.GetFileName(file)}: duplicate rule id '{rule.Id}'");
                        continue;
                    }

                    merged.Rules.Add(rule);
                }
            }
            catch (Exception ex)
            {
                errors.Add($"{Path.GetFileName(file)}: {ex.Message}");
            }
        }

        return new RuleLoadResult(merged, errors, files);
    }

    public static RuleSet LoadFile(string file, out IReadOnlyList<string> errors)
    {
        var list = new List<string>();
        try
        {
            var json = File.ReadAllText(file);
            var set = JsonSerializer.Deserialize<RuleSet>(json, JsonOptions);
            if (set is null)
            {
                list.Add($"{file}: empty rule set");
                errors = list;
                return new RuleSet();
            }

            errors = list;
            return set;
        }
        catch (Exception ex)
        {
            list.Add($"{file}: {ex.Message}");
            errors = list;
            return new RuleSet();
        }
    }
}
