# Chocolatey package

Gungun is published on Chocolatey as `gungun`. The package files live in this repository at
`packaging/chocolatey/gungun/`.

## Files

- `gungun.nuspec` — package metadata and version.
- `tools/chocolateyInstall.ps1` — downloads the installer, checks its SHA-256 and installs it.
- `tools/chocolateyUninstall.ps1` — runs the NSIS uninstaller silently.
- `tools/VERIFICATION.txt` — manual checksum check for reviewers.

## Update for a new release

1. Make the release and note its version, for example `1.0.2`.
2. In `gungun.nuspec`, set `<version>` to the new version and update `<releaseNotes>`.
3. In `tools/chocolateyInstall.ps1`, set `url`, `url64bit`, `checksum` and `checksum64`:

   ```powershell
   $url = 'https://github.com/b4b6u/gungun/releases/download/v1.0.2/Gungun-Setup-1.0.2.exe'
   ```

   Get the SHA-256 from the release sidecar:

   ```powershell
   curl.exe -sL https://github.com/b4b6u/gungun/releases/download/v1.0.2/Gungun-Setup-1.0.2.exe.sha256
   ```

4. In `tools/VERIFICATION.txt`, update the download URL, the expected SHA-256 and the release link.
5. Build the package:

   ```powershell
   cd packaging/chocolatey/gungun
   choco pack
   ```

   This creates `gungun.1.0.2.nupkg` in the current folder.

## Submit

1. Get your API key from your chocolatey.org account.
2. Set it once:

   ```powershell
   choco apikey --key <KEY> --source https://push.chocolatey.org/
   ```

3. Push the package:

   ```powershell
   choco push gungun.1.0.2.nupkg --source https://push.chocolatey.org/
   ```

4. Wait for moderation. Fix any reported issue in a new package version; do not push the same
   version again.

The installer is per-user and runs silently with `/S`, so no administrator rights are needed.
