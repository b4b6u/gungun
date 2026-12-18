# Winget package

Gungun is published on Winget as `b4b6u.Gungun`. The manifest lives in this repository at
`packaging/winget/manifests/b/b4b6u/Gungun/<version>/`.

## Files

- `b4b6u.Gungun.yaml` — package version and default locale.
- `b4b6u.Gungun.installer.yaml` — installer URL, SHA-256 and silent switches.
- `b4b6u.Gungun.locale.en-US.yaml` — name, publisher, licence, tags and release notes.

## Update for a new release

1. Make the release and note its version, for example `1.0.2`. Keep the version-less installer
   alias on the release page, since the site links to it.
2. Copy the previous version folder to the new version:

   ```powershell
   Copy-Item packaging/winget/manifests/b/b4b6u/Gungun/1.0.1 `
             packaging/winget/manifests/b/b4b6u/Gungun/1.0.2 -Recurse
   ```

3. In all three files, set `PackageVersion` to the new version.
4. In `b4b6u.Gungun.installer.yaml`, set `InstallerUrl` to the versioned installer:

   ```
   https://github.com/b4b6u/gungun/releases/download/v1.0.2/Gungun-Setup-1.0.2.exe
   ```

5. Get the SHA-256 from the release sidecar:

   ```powershell
   curl.exe -sL https://github.com/b4b6u/gungun/releases/download/v1.0.2/Gungun-Setup-1.0.2.exe.sha256
   ```

   Put that value in `InstallerSha256`. Do not use the version-less alias hash by accident.
6. In the locale file, update `ReleaseNotesUrl` to the new release tag.
7. Validate the manifest:

   ```powershell
   winget validate --manifest packaging/winget/manifests/b/b4b6u/Gungun/1.0.2
   ```

## Submit

1. Fork `microsoft/winget-pkgs`.
2. Copy `packaging/winget/manifests/b/b4b6u/Gungun/1.0.2/` into the fork at the same path.
3. Commit, push and open a pull request against `microsoft/winget-pkgs` `main`.

The installer is per-user and runs silently with `/S`, so the manifest uses `Scope: user` and
`InstallModes: interactive, silent, silentWithProgress`.
