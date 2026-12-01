# Contributing

Thanks for helping make cleanup less scary.

## Prerequisites

- Windows 10/11
- .NET 10 SDK

## Build and test

```powershell
dotnet restore
dotnet build -c Release
dotnet test -c Release
dotnet run --project src/SweepKit.Cli -c Release -- doctor
```

## Project layout

| Path | Purpose |
|---|---|
| `src/SweepKit.Core` | Portable rules, safety, scanning, cleaning, reporting |
| `src/SweepKit.Platform.Windows` | Windows probes and Recycle Bin backend |
| `src/SweepKit.Cli` | CLI/TUI orchestration |
| `rules/windows` | JSON rule packs |
| `tests/SweepKit.Core.Tests` | Unit tests |
| `docs` | Architecture and rule documentation |

## Adding a rule

1. Read [docs/RULES.md](docs/RULES.md).
2. Pick the right pack (`10-installer-cache`, `20-orphan-appdata`, `30-dev-caches`,
   `40-system-safe`) or add a new one.
3. Test it locally:

   ```powershell
   dotnet run --project src/SweepKit.Cli -c Release -- scan --only <rule-id>
   ```

4. Open a PR with:
   - the rule JSON;
   - a short justification (what the app is, why the path is disposable);
   - a test if the rule uses wildcards or non-trivial detection.

## Code guidelines

- Keep `SweepKit.Core` free of Windows-only APIs.
- Never add a permanent-delete path. Deletion goes through `ITrashService`.
- New probes implement the existing interfaces.
- Add tests that only touch temp directories.
- Follow the existing naming and 4-space indentation.

## Pull request checklist

- [ ] `dotnet build -c Release` is clean.
- [ ] `dotnet test -c Release` passes.
- [ ] New rules use environment variables and are scoped to one product.
- [ ] No system paths, user documents or save folders are targeted.
- [ ] Documentation updated when the CLI or schema changes.

## Commit style

Short, imperative subject lines, for example:

```
add report-only driver probe
fix safety guard on reparse points
rules: add npm cache
```
