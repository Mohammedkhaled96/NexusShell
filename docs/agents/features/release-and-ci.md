# Release, packaging and CI

## Version

The build reads the version from two files, and they must match (CI checks):

- `Directory.Build.props` → `<NexusShellVersion>` (every assembly; read at run time via `AppInfo`)
- `packaging/installer/version.iss` → `#define MyAppVersion` (both installers)

It is also written, as a default or as text, in places CI does not check — update them
in the same release:

- `Dockerfile` and `docker/Dockerfile.build` → `ARG NEXUSSHELL_VERSION=…` (and the
  example tag in the `Dockerfile` header comment)
- `docker-compose.yml` → both `NEXUSSHELL_VERSION: ${NEXUSSHELL_VERSION:-…}` defaults
- `README.md` → the title and the "What's New" heading
- `packaging/release-notes.md` → its title (`# ⚡ NexusShell v…`); the local quality gate
  checks it names the same version, because the Release workflow publishes this file

Change the version **only** for a release.

## Reproducible builds

| File | What it pins |
|---|---|
| `global.json` | .NET SDK version (roll forward within the feature band) |
| `packages.lock.json` (one per project) | Full NuGet graph; CI restores with `--locked-mode` |
| `Directory.Build.props` | Version, deterministic build, warnings as errors, NuGet audit |
| `NuGet.config` | nuget.org only |

Never regenerate `NexusShell.App/packages.lock.json` as a side effect of other work.
A real package change (maintainer-approved) updates the lock file from a restore on
Windows in the same commit.

## Workflows (`.github/workflows/`)

| Workflow | Trigger | What it does |
|---|---|---|
| `ci.yml` | push to `NexusShell_master`, PRs | Version check, repository checks (`eng/quality-check.ps1 -SkipBuild -SkipTests`), locked restore, Release build, tests, build artifact |
| `codeql.yml` | push, PRs, weekly | CodeQL `security-extended` for C# and JavaScript (`xterm.js` excluded) |
| `security.yml` | push, PRs | TruffleHog secret scan, vulnerable NuGet packages, dependency review |
| `sonar.yml` | push, PRs, manual | SonarQube Cloud analysis with coverage — runs only once a token is configured ([sonarqube.md](../sonarqube.md)) |
| `release.yml` | `v*` tag | Self-contained win-x64 publish, Inno Setup installers, zip + SHA256, GitHub release |
| `winget.yml` | release published | Pull request to `microsoft/winget-pkgs` for `MF.NexusShell` |

Dependabot (`.github/dependabot.yml`) updates NuGet packages and Actions.

## Packaging

- `packaging/installer/*.iss` — Inno Setup: normal and silent installers.
- `packaging/winget/` — manifests for the Windows Package Manager.
- `Dockerfile`, `docker/`, `docker-compose.yml` — the Docker image **carries** the
  published build with SHA-256 sums; the app does not run in a container. See the
  README's Docker sections.

## Rules for workflow changes

- Pin third-party actions to a major version (or SHA) and keep `permissions:` minimal.
- Never print secrets; pass them through `env:`, not command-line arguments where avoidable.
- Keep `--locked-mode` restore and the version check in CI.
- A workflow that needs a secret must skip cleanly (not fail) when it is missing, so
  forks and first-time setups stay green.

## Release steps (maintainer)

1. Bump the version in every place listed under [Version](#version); update README
   "What's new", About "What's new", Help, and `packaging/release-notes.md` (the
   Release workflow publishes that file as the GitHub release notes).
2. Build, test, run the quality gate, and smoke-test the app on Windows.
3. Tag `v<version>` and push the tag; the Release workflow builds and publishes.
