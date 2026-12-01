# Changelog

All notable changes to this project will be documented here.
The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and
[Semantic Versioning](https://semver.org/).

## [0.9.0] - 2026-12-01

### Added

- New desktop layout: sidebar navigation, summary cards, card-style rows, confidence
  badges, per-page headers and a details panel.
- Orphan tab now shows confidence badges, size and reason, plus **Abrir pasta**.
- `docs/gui-orphans.png` screenshot.

### Fixed

- Orphan detection no longer hides folders when a generic word (`manager`) or a short
  prefix (`game`) matches an unrelated installed app such as "Python Install Manager" or
  "Game Bar". Added a regression test (18 tests total).

## [0.8.2] - 2026-12-01

### Changed

- Simplified the orphan-scan explanation in the GUI and READMEs: removed the over-specific
  "your projects / game saves" wording. It now says the results are leads and may contain
  false positives.

## [0.8.1] - 2026-12-01

### Fixed

- GUI crashed with `NullReferenceException` in `CleanTemplate` when Avalonia recycled a
  virtualized row (triggered by scrolling the Clean list). The list data templates are now
  null-safe (Clean, Órfãos and Histórico) and return an empty panel for recycled `null`
  items.
- Verified with automated scrolling (15 pages down and up) with no new log entries.

## [0.8.0] - 2026-12-01

### Fixed

- GUI hardening: global unhandled-exception logging, `ShutdownMode.OnMainWindowClose`, and
  every button handler wrapped with visible error reporting.
- Unexpected GUI exits now leave a diagnostic trail at `%LOCALAPPDATA%\Faxina\logs\gui.log`
  (the Histórico tab has an **Abrir log** button).

### Added

- Recommended safe items are **auto-checked** after a scan.
- GPU shader caches (D3D/NVIDIA) stay **unchecked by default** with an explicit warning that
  cleaning forces games to recompile shaders (slower first launch).
- Richer rows: category, size, evidence (app installed / process in use), description and
  per-item warning; selecting a row shows full rule details.
- Bulk actions: mark recommended, clear selection, open folder.
- Updated `docs/gui.png`.

## [0.7.0] - 2026-12-01

### Added

- Avalonia desktop GUI (`src/Faxina.Gui`): scan with risk filter, checkbox selection,
  Recycle Bin cleaning, orphans tab, history tab and a Recycle Bin shortcut. It reuses the
  same `ScanEngine`, `SafetyGuard` and `ManifestStore` as the CLI.
- `docs/gui.png` screenshot in both READMEs.
- Release workflow now publishes both the CLI and GUI self-contained zips plus
  `SHA256SUMS.txt`.

## [0.6.0] - 2026-12-01

### Added

- 18 new rules: Spotify, Slack, Microsoft Teams (classic), VS Code, Cursor, OBS Studio,
  Chrome, Firefox, Yarn, NVIDIA shader cache, JetBrains indexes, Epic Games, Battle.net,
  Ubisoft Connect, EA app, GOG Galaxy and Windows WebCache. **47 rules total.**
- `RulePackTests` validates every shipped JSON pack (no duplicate ids, no empty paths).
- Tag-triggered release workflow: builds the self-contained zip, writes
  `SHA256SUMS.txt` and publishes the GitHub release automatically.

## [0.5.0] - 2026-12-01

### Added

- Every `clean --apply` now writes an audit manifest to
  `%LOCALAPPDATA%\Faxina\history` with path, rule, risk, size and result.
- `faxina history [--limit N] [--json FILE]` lists past clean runs.
- `faxina restore [ID] [--open]` shows a run's items and opens the Recycle Bin for a
  guided restore.
- `ManifestStore` in `SweepKit.Core.History`, covered by tests.

### Notes

- Automatic Recycle Bin restore is intentionally not implemented: Windows exposes
  localized, modal shell verbs that can block the CLI (verified on pt-BR Windows).

## [0.4.0] - 2026-12-01

### Changed

- Renamed the product from SweepKit to **Faxina**. The repository is now
  `Raisedpedro/Faxina` and the executable is `faxina.exe`. Internal `SweepKit.*`
  namespaces and project folders are intentionally unchanged.
- CLI help, TUI headers and the JSON `tool` field now report `Faxina`.

## [0.3.0] - 2026-12-01

### Added

- MSIX / Microsoft Store app probe (WinRT `PackageManager`) merged with the registry
  probe through `CompositeInstalledAppProbe`. On a test machine the installed-app index
  grew from 281 to 479 entries, which reduces false positives in `orphans`.
- `InstalledAppMatcher`, shared by every probe, with accent/case/punctuation-insensitive
  matching.
- Brazilian Portuguese README (`README.pt-BR.md`) and a language switcher.

### Changed

- Windows and CLI now target `net10.0-windows10.0.19041.0` to use WinRT projections.

## [0.2.0] - 2026-12-01

### Added

- `faxina drivers` — read-only `pnputil /enum-drivers` inventory with localized-label
  independent parsing, per-package sizes, superseded-duplicate detection and JSON output.
- `faxina winsxs` — read-only `DISM /AnalyzeComponentStore /English` report with parsed
  sizes, reclaimable package count and cleanup recommendation (requires administrator).
- Portable `PnputilParser` and `ComponentStoreParser` in `SweepKit.Core`, covered by tests.

## [0.1.0] - 2026-12-01

### Added

- Portable `SweepKit.Core`: rule model and loader, path expansion, safety guard,
  size calculator, scan engine, orphan detector, cleaner and JSON reporting.
- Windows platform: process probe, registry installed-app probe, elevation check and
  Recycle Bin backend (`SHFileOperationW` + `FOF_ALLOWUNDO`).
- CLI commands: `scan`, `orphans`, `clean`, `rules`, `doctor`.
- Dry-run by default; `--apply` with confirmation; `--yes` for automation.
- 29 initial rules: installer caches, browser/GPU caches, dev caches and orphan app data.
- Unit tests for path expansion, safety decisions, rule loading and orphan heuristics.
- GitHub Actions CI (build, test, publish artifact) and documentation.
