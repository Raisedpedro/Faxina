namespace SweepKit.Cli;

/// <summary>Tiny dependency-free parser: supports --key value, --key=value and flags.</summary>
internal sealed class Arguments
{
    private readonly Dictionary<string, string> _options = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _positionals = new();

    public string? Command { get; private set; }

    public IReadOnlyList<string> Positionals => _positionals;

    public static Arguments Parse(string[] argv)
    {
        var result = new Arguments();

        for (var index = 0; index < argv.Length; index++)
        {
            var argument = argv[index];

            if (!argument.StartsWith('-'))
            {
                if (result.Command is null)
                {
                    result.Command = argument;
                }
                else
                {
                    result._positionals.Add(argument);
                }

                continue;
            }

            var key = argument.TrimStart('-');
            if (string.IsNullOrWhiteSpace(key))
            {
                continue;
            }

            string? value = null;
            var equals = key.IndexOf('=');
            if (equals >= 0)
            {
                value = key[(equals + 1)..];
                key = key[..equals];
            }
            else if (index + 1 < argv.Length && !argv[index + 1].StartsWith('-'))
            {
                value = argv[++index];
            }

            if (!string.IsNullOrWhiteSpace(key))
            {
                result._options[key] = value ?? "true";
            }
        }

        return result;
    }

    public bool Has(string name) => _options.ContainsKey(name);

    public string? Get(string name) => _options.TryGetValue(name, out var value) ? value : null;

    public bool Flag(string name)
        => Has(name) && !string.Equals(Get(name), "false", StringComparison.OrdinalIgnoreCase);
}
