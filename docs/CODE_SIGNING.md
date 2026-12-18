# Code signing policy

Free code signing provided by [SignPath.io](https://about.signpath.io/), certificate by
[SignPath Foundation](https://signpath.org/).

> **Status:** the SignPath Foundation application is pending, so the current Windows releases are
> not code-signed yet. Each release says in its notes whether its Windows files are signed. Every
> release file already has a SHA-256 sidecar (see "Verifying a download").

## What is signed

- The Windows installer `Gungun-Setup-<version>.exe` (NSIS, per-user install) and the version-less
  alias `Gungun-Setup.exe` that the site and the download redirect point at.
- The portable zip `Gungun-<version>-win-x64.zip` is not signed; it ships the same binaries and
  carries a SHA-256 sidecar instead.
- Only binaries built by this repository's GitHub Actions release workflow on GitHub-hosted
  runners, from the source code and build scripts in this public repository. Nothing built on a
  personal computer is submitted for signing.
- Gungun has no proprietary components. Its third-party dependencies are the .NET 8 runtime and
  the Windows App SDK, which ship as Microsoft system libraries and are not re-signed. All other
  code is in this repository under the MIT licence.

## Team roles

Gungun is maintained by one person, so all roles are held by the maintainer:

| Role | Members | What the role means |
| --- | --- | --- |
| Committers and reviewers | [b4b6u](https://github.com/b4b6u) | May change the source code directly; reviews every pull request from other contributors before it is merged. |
| Approvers | [b4b6u](https://github.com/b4b6u) | Approves each signing request in SignPath by hand, after checking that it comes from the release workflow for a published release tag. |

All team members use multi-factor authentication on GitHub and on SignPath.

## Privacy policy

Gungun is local-first and collects no data. See the [privacy page](https://getgungun.pages.dev/privacy)
for the full statement. Summary:

- No account, no sign-up, no profile, and no Gungun-operated sync service. Optional Cloud Sync
  writes an encrypted snapshot to a folder you choose; Gungun runs no sync server. The calendar
  uses your own OAuth client, not ours.
- All data (tasks, note, focus sessions) lives in `%LOCALAPPDATA%\Gungun\gungun.db`, a local
  SQLite file. Nothing is uploaded.
- Calendar tokens are encrypted with DPAPI for your Windows user and never leave the machine.
- No telemetry, no analytics, no crash upload. The only network traffic is the calendar's own
  OAuth flow to Google or Microsoft, and an optional update check against GitHub Releases.
- The update check asks GitHub whether a newer release exists; it sends no personal data or
  project content.

## Verifying a download

- **Signature (once signing is active):** on Windows, right-click the file → **Properties** →
  **Digital Signatures**. The signer is SignPath Foundation.
- **Checksums:** every release publishes a SHA-256 sidecar beside the file. Compare yours with:
  `Get-FileHash .\Gungun-Setup.exe`
- **Source:** the build is reproducible from this repository. The release notes state whether the
  Windows files for that release are signed.

Report a suspicious release or a policy violation through the
[issue tracker](https://github.com/b4b6u/gungun/issues).
