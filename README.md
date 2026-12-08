# ghru — GitHub Release Updater

A cross-platform CLI that tracks GitHub projects, checks for newer releases, and
downloads/installs updates using each platform's native installer mechanism.

- Tracks a list of GitHub repos with per-platform asset-matching rules.
- Distinguishes stable vs. pre-release, with optional tag-pattern filtering.
- Records the installed version separately from what's available (`config.json` is
  hand-edited; `state.json` is tool-owned).
- Verifies SHA-256 checksums (GitHub attestation digest, or a `*.sha256`/checksums file)
  before installing.
- Installs via the native mechanism for the asset type: `msiexec`, a bare `.exe`,
  `apt`/`dpkg`, `dnf`/`rpm`, `.pkg`, `.dmg`, AppImage, or a plain binary copy.
- Keeps a history of every download/install attempt, with cached installers so you can
  roll back to a previous version without re-downloading.

## Install

Download the archive for your platform from the
[Releases page](../../releases) and put the extracted `ghru`/`ghru.exe` on your `PATH`.
Binaries are self-contained (no .NET runtime install required).

Or build from source (requires the .NET 10 SDK):

```powershell
dotnet publish src/Ghru.Cli/Ghru.Cli.csproj -c Release -r <RID> -p:PublishSingleFile=true -o publish
```

where `<RID>` is one of `win-x64`, `win-arm64`, `linux-x64`, `linux-arm64`, `osx-x64`, `osx-arm64`.

## Quick start

```bash
ghru init                                        # create config.json for this platform
ghru add cli/cli --id gh \
  --asset win-x64='windows_amd64\.msi$' \
  --asset linux-x64='linux_amd64\.deb$' \
  --asset osx-arm64='macOS_arm64\.zip$'           # track a project, one asset regex per platform
ghru check                                        # see what's outdated or not yet installed (exit 10 if so)
ghru install gh                                   # first install
ghru update gh                                    # later, once installed: download, verify, and install the latest match
```

## Config and state locations

| | Windows | Linux/macOS |
|---|---|---|
| `config.json` | `%APPDATA%\ghru\` | `$XDG_CONFIG_HOME/ghru/` or `~/.config/ghru/` |
| `state.json`  | same dir | same dir |
| download cache | `%LOCALAPPDATA%\ghru\cache\` | `$XDG_CACHE_HOME/ghru/` or `~/.cache/ghru/` |

Pass `--config <path>` to any command to use a config file elsewhere; `state.json` and
the cache directory are then placed alongside it instead.

`config.json` is meant to be hand-edited for anything not covered by `add`'s flags
(e.g. `installerArgs`, `checksums`, `elevate`). `state.json` is only ever written by
`ghru` itself — don't edit it by hand.

## Commands

| Command | Purpose |
|---|---|
| `ghru init [--force]` | Create a new `config.json` for the auto-detected platform (edit the `platform` block by hand to override `os`/`arch`). |
| `ghru add <owner/repo> [--id] [--channel] [--asset key=regex]... [--installer]` | Track a new project. |
| `ghru remove <id>` | Stop tracking a project (config only; state history is left as-is). |
| `ghru list` | Show tracked projects and their configured channel/installer. |
| `ghru set-version <id> <version>` | Manually record the installed version, e.g. for a pre-existing install `ghru` didn't perform. |
| `ghru check [ids...] [--json]` | Compare the latest matching release against the recorded installed version. Exit `10` if any project is outdated **or not installed**. |
| `ghru download <id> [--version <tag>] [--require-checksum]` | Download and verify an asset without installing it. |
| `ghru install <id>... [--yes] [--dry-run] [--download-only] [--require-checksum] [--force]` | Download, verify, and install a project that has no recorded installed version. Refuses (exit `1`) if a version is already recorded, unless `--force`. |
| `ghru update [ids...] [--yes] [--dry-run] [--download-only] [--require-checksum] [--force]` | Download, verify, and install a newer version of an already-installed project. Projects already at the latest version (or newer) are reported as up to date and left alone unless `--force`. Refuses (exit `1`) never-installed projects unless `--force`. Prompts per pending install (`installed -> latest`, default yes: `[Y/n]`) unless `--yes`. `--dry-run` prints the installer command without running it. |
| `ghru history <id> [--limit N] [--json]` | Show recorded download/install attempts, newest first. |
| `ghru rollback <id> [--to <version>] [--yes] [--dry-run]` | Reinstall a previously cached, successfully-installed version. Fails (exit `4`) rather than re-downloading if the cached installer file is gone — run `ghru download <id> --version <tag>` first. |
| `ghru cache prune [--keep N] [--dry-run]` | Delete cached installers no longer needed for the installed version (keeps `N` additional recent versions per project for rollback). |

Run `ghru <command> --help` for the full flag list of any command.

## Exit codes

| Code | Meaning |
|---|---|
| `0` | Success. |
| `1` | Runtime error (network failure, install failure, project not found, etc.). |
| `2` | Usage error (bad arguments). |
| `3` | GitHub API rate limit hit. |
| `4` | Checksum verification failed, or (for `rollback`) the cached installer is missing. |
| `10` | (`check` only) At least one tracked project is outdated or not yet installed. |

## Authentication

Unauthenticated requests are subject to GitHub's low anonymous rate limit. Provide a
token via, in priority order: `--token`, the env var named by `github.tokenEnvVar` in
config (default `GITHUB_TOKEN`), the `GITHUB_TOKEN` env var, or `GH_TOKEN`. The token
is never written to `config.json` or `state.json`.

## Elevation on Windows

Installers that need per-machine elevation (e.g. `msiexec`, most `.exe` installers)
can't be silently relaunched with an elevated token while still capturing their
output, so `ghru` reports the exact command instead of prompting a UAC dialog it can't
observe the result of:

```
'gh' requires elevation: Run this command from an elevated (Administrator) prompt: msiexec /i ... /qn /norestart
```

Run `ghru update`/`ghru rollback` from an elevated prompt, or set `"elevate": "never"`
on a project if its installer doesn't actually need it.

## Development

```bash
dotnet build
dotnet test
dotnet publish src/Ghru.Cli/Ghru.Cli.csproj -c Release --runtime win-x64 -p:PublishSingleFile=true -o ./publish
```

CI (`.github/workflows/ci.yml`) builds and tests on Windows, Linux, and macOS for every
push/PR. Release binaries (`.github/workflows/release.yml`) are built for all six
supported RIDs and published to a GitHub Release on `v*` tags or manual dispatch.
