# Rule format

Rule packs are JSON files in `rules/windows/`. Files are merged in alphabetical order;
duplicate `id` values are rejected.

## Schema

```jsonc
{
  "version": 1,
  "name": "my-pack",          // optional, informational
  "rules": [
    {
      "id": "unique-kebab-case-id",
      "title": "Human readable title",
      "category": "Installer cache",
      "risk": "safe",          // safe | caution | dangerous
      "description": "What this is and what happens when it is removed.",
      "paths": ["%LOCALAPPDATA%\\AppName\\Cache"],
      "requiresElevation": false,
      "docs": "https://example.com/why",
      "detect": {
        "processes": ["AppName"],
        "installedAppPatterns": ["App Name"]
      }
    }
  ]
}
```

### `risk`

| Level | Meaning |
|---|---|
| `safe` | Disposable cache/temp data; the app rebuilds it. |
| `caution` | May contain settings, saves, profiles or need a re-download. |
| `dangerous` | Reserved for explicit opt-in with `--include-dangerous`. |

`clean` defaults to `safe` only.

### `paths`

- Absolute path, or a path starting with an environment variable.
- Supported variables: `%LOCALAPPDATA%`, `%APPDATA%`, `%PROGRAMDATA%`, `%PROGRAMFILES%`,
  `%USERPROFILE%`, `%TEMP%`, plus any real environment variable (`$HOME` also works).
- Wildcards `*` and `?` are supported per segment:
  `%LOCALAPPDATA%\\App\\app-*`, `%LOCALAPPDATA%\\Microsoft\\Windows\\Explorer\\thumbcache_*.db`.
- The safety guard only allows paths under the allowed roots. A rule targeting
  `C:\\Windows`, Documents or a drive root will be rejected at runtime.

### `detect`

Used as **evidence**, not as an automatic block:

- `processes` — process names (with or without `.exe`). If any is running, `clean` skips
  the candidate.
- `installedAppPatterns` — substrings matched against installed app display names.
  Shown in `scan` as `app` so a reviewer can tell whether the app still exists.

### `requiresElevation`

Set to `true` for paths under `%PROGRAMFILES%`. `clean` skips those rules when the
process is not running as administrator, with a clear message.

## Guidelines for new rules

1. **One product per rule.** Do not bundle unrelated paths.
2. **Be specific.** `%LOCALAPPDATA%\\AppName\\Cache` is good; `%LOCALAPPDATA%\\*` is not.
3. **Never target user documents, saves, profiles or system components.**
4. **Explain the consequence** in `description` (rebuild cost, re-download, lost settings).
5. **Prefer `caution`** when the folder can contain settings or saves.
6. **Add a test** if the rule involves wildcards or special detection.

## Review checklist

- [ ] `id` is unique and kebab-case.
- [ ] `risk` reflects real impact.
- [ ] `paths` use variables instead of hardcoded user names.
- [ ] `description` explains rebuild/restore behaviour.
- [ ] Rule was tested with `faxina scan --only <id>`.
- [ ] No Windows/system paths.
