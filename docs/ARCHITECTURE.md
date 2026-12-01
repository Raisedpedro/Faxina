# Architecture

Faxina is split into three layers so the cleanup logic can be reused by a future GUI
or ported to other operating systems.

```
┌──────────────────────────────┐
│ SweepKit.Cli (net10.0-windows)│  argument parsing, tables, JSON wiring
└──────────────┬───────────────┘
               │
┌──────────────▼───────────────┐        ┌───────────────────────────────┐
│ SweepKit.Platform.Windows    │        │ SweepKit.Core (net10.0)       │
│ probes + Recycle Bin         │◄───────┤ rules, paths, safety, scan,   │
│ (registry, processes, P/Invoke)│      │ orphan detection, reporting   │
└──────────────────────────────┘        └───────────────────────────────┘
```

## Layers

### `SweepKit.Core` (portable)

Contains no Windows-only API:

- `Models` — `CleanupRule`, `Candidate`, `ScanResult`, `CleanReport`, `OrphanFinding`.
- `Rules.RuleLoader` — loads and validates JSON packs, rejects duplicate ids.
- `Paths.PathResolver` — expands `%VARS%`, `$VARS` and `*`/`?` wildcards.
- `Safety.SafetyGuard` — protected/allowed roots, drive roots, reparse points.
- `Scanning.ScanEngine` — turns rules into measured candidates.
- `Scanning.OrphanDetector` — read-only heuristic for unmatched AppData folders.
- `Scanning.SizeCalculator` — recursive size, never follows reparse points.
- `Drivers.PnputilParser` — locale-independent pnputil block parser + duplicate grouping.
- `WinSxS.ComponentStoreParser` — DISM `/English` report parser.
- `Cleaning.Cleaner` — risk, process and elevation checks, then `ITrashService`.
- `History.ManifestStore` — audit manifest per applied clean run.
- `Probes` — `IProcessProbe`, `IInstalledAppProbe`, `ITrashService`.

### `SweepKit.Platform.Windows`

- `WindowsProcessProbe` — `Process.GetProcesses()` snapshot.
- `RegistryInstalledAppProbe` — HKLM/HKCU Uninstall keys (64/32-bit).
- `MsixInstalledAppProbe` — MSIX/Store packages through WinRT `PackageManager`.
- `CompositeInstalledAppProbe` — merges registry + MSIX (+ future sources).
- `WindowsElevation` — administrator check.
- `ShellTrashService` — `SHFileOperationW` with `FOF_ALLOWUNDO`; no permanent delete.
- `Drivers.PnputilDriverInspector` — runs `pnputil /enum-drivers` and measures packages.
- `WinSxS.ComponentStoreAnalyzer` — runs `DISM /AnalyzeComponentStore` (read-only).
- `ProcessRunner` — UTF-8 console runner used by the report modules.

### `SweepKit.Cli`

Thin orchestration: parse args → load rules → build probes → call Core → render.
Rendering uses Spectre.Console; `--json` uses `ReportWriter`.

## Data flow

```
rule pack ──► RuleLoader ──► SafetyGuard ──► PathResolver ──► SizeCalculator
                                   │                              │
                                   ▼                              ▼
                            rejected paths                 Candidate + evidence
                                                                  │
                         ┌────────────────────────────────────────┴───────────┐
                         ▼                                                    ▼
                    scan / orphans report                        clean (dry-run or trash)
```

## Safety invariants

1. The safety guard runs before size measurement.
2. Deletion is only implemented in `ITrashService`; the Windows implementation always
   sets `FOF_ALLOWUNDO`.
3. Reparse points are refused, never traversed.
4. A candidate whose related process is running is never trashed.
5. Elevation-only rules are skipped when the process is not elevated.
6. `scan` and `orphans` contain no write calls (except optional `--json`).
7. `drivers` and `winsxs` are report-only: no pnputil delete or DISM cleanup call exists.

## Adding a platform

Implement the three probe interfaces and feed them to `ScanEngine` / `OrphanDetector`.
The rule packs stay the same; only path roots and the trash backend differ.

## Testing strategy

- Unit tests for path expansion, safety decisions, rule loading and orphan heuristics.
- Integration tests are intentionally conservative: they operate on temp folders only.
- Never write a test that deletes outside a temporary directory.
