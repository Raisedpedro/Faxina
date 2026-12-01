# Security policy

SweepKit deletes files by design. A bug here can destroy user data, so security and
safety reports are treated as high priority.

## Reporting

Please **do not open a public issue** for a vulnerability or a destructive safety bug.
Contact the maintainers privately (GitHub Security Advisories is preferred) with:

- a description and the affected command;
- the rule id and path involved;
- steps to reproduce on a throw-away VM or a temp directory;
- the expected vs. actual behaviour.

## Scope

In scope:

- bypassing the safety guard (protected roots, allowed roots, drive roots);
- following a symlink/junction or escaping the target path;
- deleting a path while its related process is running;
- permanent deletion instead of Recycle Bin;
- path traversal through rule packs or CLI arguments;
- privilege escalation through the elevated flow;
- JSON output injection that could mislead automation.

Out of scope:

- rules that remove data the user explicitly approved (`--apply`), as long as the rule
  is documented;
- false positives from the `orphans` heuristic (it is read-only and documented as
  heuristic);
- Windows components intentionally not supported (`WinSxS`, `DriverStore`, registry).

## Threat model

Rule packs are treated as **trusted input** shipped with the repo, but the engine still
validates every path at runtime. A malicious pack should not be able to delete outside
the allowed roots or touch protected system locations.

The CLI is designed to run as the current user. Elevation is optional and only needed
for rules marked `requiresElevation`.
