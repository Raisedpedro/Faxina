# Faxina

[English](README.md) | [Português (BR)](README.pt-BR.md)

[![ci](https://github.com/Raisedpedro/Faxina/actions/workflows/ci.yml/badge.svg)](https://github.com/Raisedpedro/Faxina/actions/workflows/ci.yml)

**Safe, rule-based cleanup for Windows — with a portable core.**

Faxina finds caches, installer leftovers and orphaned app-data folders, shows the
evidence, and only deletes what you explicitly approve. Deletions always go to the
Recycle Bin; there is no permanent-delete code path.

> Status: early MVP (`0.9.0`). The rule format and CLI are usable today, but expect
> breaking changes before `1.0`.

---

## Why another cleanup tool?

Most cleaners are either opaque ("we freed 12 GB!") or dangerous (registry surgery,
recursive deletes, anti-cheat folders). Faxina is built around a few hard rules:

1. **Read-only by default.** `scan` and `orphans` never touch the disk.
2. **Dry-run by default.** `clean` prints what it *would* do unless `--apply` is passed.
3. **Recycle Bin only.** Every deletion uses the OS trash (`SHFileOperation` with
   `FOF_ALLOWUNDO`). There is no permanent-delete function.
4. **Evidence, not guesses.** Each candidate shows whether the app is installed and
   whether a related process is running.
5. **Declarative rules.** Paths live in JSON packs, not in code, so they are reviewable
   and testable.
6. **Hard safety guard.** System folders, user documents, drive roots and
   symlinks/junctions are blocked before any size is even measured.

Faxina deliberately **does not** delete `WinSxS`, `DriverStore`, registry keys or
Windows components. Those need dedicated, report-only modules (see roadmap).

## Features

- `scan` — resolve rule packs into concrete, measured candidates (read-only).
- `orphans` — heuristic report of top-level `%LOCALAPPDATA%`, `%APPDATA%` and
  `%PROGRAMDATA%` folders with no matching installed app (registry + MSIX/Store) or
  running process.
- `clean` — dry-run plan or Recycle Bin removal with per-item results.
- `drivers` — read-only driver inventory with superseded-duplicate detection (pnputil).
- `winsxs` — read-only component store report (DISM; requires administrator).
- `history` — audit manifests of every applied clean run.
- `restore` — guided restore: lists a run's items and opens the Recycle Bin.
- `rules` — list the loaded rule pack.
- `doctor` — environment, elevation, indexed apps/processes and rule health.
- Avalonia desktop GUI (`Faxina.Gui`) with the same scan/clean/orphans/history flow.
- Stable JSON output (`--json`) for automation and future GUIs.
- 47 conservative rules out of the box (installer caches, browser/GPU caches,
  dev caches, launcher logs, orphan app data).

## Desktop GUI

![Faxina GUI](docs/gui.png)

The Avalonia app reuses the same engine, rule packs and safety guard as the CLI:

- **Auto-selection:** safe recommended items are checked after a scan.
- **GPU shaders are opt-in:** D3D/NVIDIA shader caches stay unchecked and show a warning
  that cleaning forces games to recompile shaders (slower first launch).
- **Explanations:** every row shows category, size, evidence (app installed / process in
  use) and the rule description; selecting a row shows full details.
- **Bulk actions:** mark recommended, clear selection, open folder.
- **Órfãos** is read-only; **Histórico** lists audit manifests and opens the Recycle Bin.

![Faxina orphans](docs/gui-orphans.png)

```powershell
dotnet run --project src/Faxina.Gui -c Release
```

If the GUI ever closes unexpectedly, open `%LOCALAPPDATA%\Faxina\logs\gui.log` (button
**Abrir log** in the Histórico tab).

## Requirements

- Windows 10/11 (x64)
- [.NET 10 SDK](https://dotnet.microsoft.com/) to build; the published framework-dependent
  binary needs the .NET 10 runtime.

## Build

```powershell
git clone https://github.com/Raisedpedro/Faxina.git
cd Faxina
dotnet build -c Release
dotnet test -c Release
```

Run from source:

```powershell
dotnet run --project src/SweepKit.Cli -c Release -- doctor
```

Publish a single-file, framework-dependent executable:

```powershell
dotnet publish src/SweepKit.Cli -c Release -r win-x64 --self-contained false -o publish
.\publish\faxina.exe doctor
```

## Usage

```text
faxina scan    [--rules DIR] [--risk safe|caution|dangerous] [--only TEXT] [--json FILE]
faxina orphans [--root PATH] [--min-confidence low|medium|high] [--top N] [--json FILE]
faxina clean   [--rules DIR] [--risk LEVEL] [--only TEXT] [--apply] [--yes] [--json FILE]
faxina drivers [--all] [--provider TEXT] [--json FILE]
faxina winsxs  [--json FILE]              (requires administrator)
faxina history [--limit N] [--json FILE]
faxina restore [ID] [--open]
faxina rules   [--rules DIR]
faxina doctor  [--rules DIR]
```

### Scan

```powershell
faxina scan
faxina scan --risk safe --json report.json
faxina scan --only "Dev cache"
```

`--risk` sets the **maximum** risk to include. `scan` shows everything by default.

### Orphans (report only)

```powershell
faxina orphans --min-confidence high --top 30
```

The detector normalizes folder names and compares them with installed applications and
running process names. It is a **lead generator**, not proof: some folders may be false
positives. The command never deletes anything.

### Clean

```powershell
faxina clean                      # dry run, safe rules only
faxina clean --risk caution       # include caution rules in the plan
faxina clean --apply              # asks for confirmation, then trashes items
faxina clean --apply --yes        # non-interactive (CI / scripts)
faxina clean --only "Installer cache" --apply
```

Items are skipped automatically when:

- a related process is running;
- the rule requires elevation and the process is not elevated;
- the safety guard rejects the path.

### Drivers (report only)

```powershell
faxina drivers
faxina drivers --all --provider NVIDIA
faxina drivers --json drivers.json
```

Reads `pnputil /enum-drivers`, measures each package in `DriverStore\FileRepository`
(best effort) and groups **superseded duplicates** by original INF + provider. The parser
works with both English and Portuguese output because it does not rely on field labels.

Faxina never removes drivers. If you decide to remove one, run an elevated terminal:

```powershell
pnputil /delete-driver oemXX.inf /uninstall
```

### WinSxS (report only, admin)

```powershell
faxina winsxs
faxina winsxs --json winsxs.json
```

Runs `DISM /Online /Cleanup-Image /AnalyzeComponentStore /English` and parses the sizes,
reclaimable package count and the official cleanup recommendation. It **never** calls
`/StartComponentCleanup` or `/ResetBase`.

### History and guided restore

Every `clean --apply` writes an **audit manifest** to `%LOCALAPPDATA%\Faxina\history`,
listing what went to the Recycle Bin, its size, rule and timestamp.

```powershell
faxina history
faxina restore latest
faxina restore clean-20261201-120000 --open
```

`restore` shows the manifest items and, with `--open`, opens the Recycle Bin so you can
choose **Restore**. Automatic restore through the Shell is **not** performed: Recycle Bin
verbs are localized and modal and can block the CLI (we tested it).

### JSON

Every command accepts `--json <file>` and writes a stable, versioned document
(`kind: scan | clean | orphans | drivers | winsxs | history`).

## Rule packs

Rules are plain JSON in `rules/windows/*.json`:

```json
{
  "version": 1,
  "rules": [
    {
      "id": "squirrel-machine-installs",
      "title": "Squirrel installer cache",
      "category": "Installer cache",
      "risk": "safe",
      "description": "Cached setup packages. Deleting does not uninstall the app.",
      "paths": ["%PROGRAMDATA%\\SquirrelMachineInstalls"],
      "detect": {
        "processes": ["Discord"],
        "installedAppPatterns": ["Discord"]
      }
    }
  ]
}
```

Paths support `%WINDOWS%` / `$UNIX` variables and `*` / `?` wildcards.
See [docs/RULES.md](docs/RULES.md) for the full schema and contribution guidelines.

## Safety model

| Guard | Behaviour |
|---|---|
| Protected roots | `%WINDIR%`, `WindowsApps`, `ProgramData\Microsoft`, `Package Cache`, `SoftwareDistribution`, user Documents/Desktop/Downloads/etc. |
| Allowed roots | `%LOCALAPPDATA%`, `%APPDATA%`, `%PROGRAMDATA%`, `%PROGRAMFILES%`, `%TEMP%` |
| Drive roots | refused |
| Symlinks / junctions | refused (never followed) |
| Running processes | candidate skipped |
| Elevation | elevation-only rules skipped when not elevated |
| Deletion | Recycle Bin via `SHFileOperation` + `FOF_ALLOWUNDO` |
| Audit | every applied clean writes a JSON manifest under `%LOCALAPPDATA%\Faxina\history` |

The guard runs **before** size measurement, so a bad rule cannot even walk a protected
tree.

## Roadmap

- [x] Report-only `drivers` module (`pnputil /enum-drivers`, duplicate/orphan detection)
- [x] Report-only `winsxs` module (`DISM /AnalyzeComponentStore`)
- [x] MSIX / Microsoft Store app probe
- [ ] Linux and macOS trash + package probes (portable core is ready)
- [x] Restore/undo manifest (guided: audit manifest + Recycle Bin)
- [ ] GUI (Avalonia) on top of the JSON contract
- [ ] `winget` / Scoop packaging and signed releases

## Contributing

Issues and PRs are welcome. Please read [CONTRIBUTING.md](CONTRIBUTING.md) and
[SECURITY.md](SECURITY.md) first. New rules must include a justification and, where
possible, a test.

## License

MIT — see [LICENSE](LICENSE).

---

## Aviso (PT-BR)

Ferramenta de limpeza mexe em arquivos. O padrão é **somente leitura / dry-run**, e toda
exclusão vai para a **Lixeira**. Sempre revise a saída de `scan` e `orphans` antes de usar
`--apply`. Pastas de jogos, projetos pessoais e ferramentas portáteis podem aparecer como
"órfãs" — o detector é heurístico. Mantenha backup dos seus dados.
