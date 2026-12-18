# Signing and shipping Gungun

Gungun ships as **`Gungun-Setup.exe`**, the standalone NSIS installer built by
`scripts/package-installer.ps1`. That file is what the site offers, what people download from
GitHub Releases, and what needs no certificate trusted first. The MSIX and its
`.appinstaller` feed described below are a **legacy, optional artifact**: they still build and sign,
but nothing in the distribution path depends on them, and the website no longer serves a feed.

Windows will not install an unsigned MSIX, so signing is part of packaging rather than an optional
extra: the certificate signs the package, and the package identity (`Gungun.Desktop`) is bound to
it through the `Publisher="CN=Gungun"` value in `Gungun/Package.appxmanifest`.

Everything here runs on your own machine with a certificate you already hold; the app never contacts
a signing service.

## 1. Build and sign

```powershell
.\scripts\package-msix.ps1
```

The script runs the MSIX build, signs the result with SHA-256 and an RFC 3161 timestamp, verifies
the signature, copies the package to `dist\Gungun-<version>-x64.msix` and prints its SHA-256. It
looks for a code-signing certificate in `Cert:\CurrentUser\My`:

```powershell
# subject lookup (the default: CN=Gungun)
.\scripts\package-msix.ps1

# a specific certificate
.\scripts\package-msix.ps1 -Thumbprint 62ADE8CB0735EF316343D872680CBF4C7B30B05A

# a .pfx file, password from the GUNGUN_PFX_PASSWORD environment variable
.\scripts\package-msix.ps1 -PfxPath .\gungun-signing.pfx
```

The package is self-contained: the .NET runtime and the Windows App SDK are inside it, so installing
it needs no separate runtime.

To build without signing (for inspection only — it will not install):

```powershell
dotnet msbuild Gungun/Gungun.csproj -p:Configuration=Release -p:Platform=x64 `
  -p:RuntimeIdentifier=win-x64 -p:WindowsPackageType=MSIX `
  -p:AppxPackage=true -p:GenerateAppxPackageOnBuild=true `
  -p:UapAppxPackageBuildMode=SideloadOnly -p:AppxBundle=Never `
  -p:AppxPackageSigningEnabled=false -p:AppxPackageDir=".\build\msix\"
```

`signtool.exe` comes from the `Microsoft.Windows.SDK.BuildTools` NuGet package the project already
references, so a build machine needs no system-wide Windows SDK.

## 2. Choose a certificate

Signing is optional only in the sense that you choose the certificate; it is always local.

| Option | Use it when | Notes |
| --- | --- | --- |
| **OV code-signing certificate** | You buy from a public CA (Sectigo, DigiCert, SSL.com…) | Identity-validated; the private key usually lives on a hardware token or in a cloud HSM. SmartScreen reputation accrues over downloads rather than existing on day one. |
| **EV code-signing certificate** | You need trust immediately | Extended validation, hardware token required; historically the fastest route past SmartScreen warnings, at a higher price. |
| **Self-signed certificate** | Local testing only | Fine to prove the pipeline works; **never** ship it. Other machines show "Unknown publisher" and the package will not install. |

The manifest's `Publisher` must match the certificate subject exactly. A different certificate
means editing `Gungun/Package.appxmanifest` and rebuilding — and a different package identity, so
Windows treats it as a different app.

Never commit a `.pfx` or its password. Keep it outside the repository, or in the CI secret store.

### Self-signed certificate for a dry run

```powershell
$cert = New-SelfSignedCertificate `
  -Type CodeSigningCert `
  -Subject "CN=Gungun" `
  -CertStoreLocation Cert:\CurrentUser\My `
  -KeyUsage DigitalSignature `
  -KeyExportPolicy Exportable `
  -NotAfter (Get-Date).AddYears(1)
```

`CN=Gungun` is what the manifest declares. For a different subject, change the manifest and the
`-Subject` argument together.

An MSIX installs only when its signing chain is trusted. For a self-signed certificate, trust it
machine-wide — this needs an elevated PowerShell session:

```powershell
Export-Certificate -Cert $cert -FilePath .\Gungun.cer
Import-Certificate -FilePath .\Gungun.cer -CertStoreLocation Cert:\LocalMachine\TrustedPeople
```

`Cert:\CurrentUser\TrustedPeople` is **not** enough: `Add-AppxPackage` still fails with
`0x800B0109` (the certificate chain ends in an untrusted root). Only do this for packages you built
yourself, and remove the certificate when you are done:

```powershell
Get-ChildItem Cert:\LocalMachine\TrustedPeople | Where-Object Subject -eq 'CN=Gungun' |
  Remove-Item
```

## 3. Install

```powershell
Add-AppxPackage -Path .\dist\Gungun-1.0.3-x64.msix
```

Windows adds Gungun to the Start menu and the first launch writes `Gungun.lnk` to the desktop,
pointing at `explorer.exe shell:AppsFolder\<PackageFamilyName>!Gungun` with
`Assets\gungun.ico` from the package as the icon. Remove the app with:

```powershell
Get-AppxPackage Gungun.Desktop | Remove-AppxPackage
```

## 4. Verify by hand

```powershell
Get-AuthenticodeSignature .\dist\Gungun-1.0.3-x64.msix |
  Format-List Status, StatusMessage, SignerCertificate

Get-FileHash .\dist\Gungun-1.0.3-x64.msix -Algorithm SHA256
Get-AppxPackage Gungun.Desktop | Format-List Name, Version, PackageFullName, Status
```

`Status` must be `Valid`, the signer subject must match the manifest's `Publisher`, and the hash
must match the one published with the download. In the app, Customize → General shows the version
and the encrypted database status; if the package launched at all, signing worked.

## 5. What signing does and does not fix

- Signing proves the package has not changed since it was signed. It does not make the app safe.
- SmartScreen reputation for a new OV certificate builds up with download volume; expect a warning
  on a brand-new certificate even when signed. EV certificates are the usual shortcut.
- Sign **after** building and **before** copying to `dist`. Never edit a file inside the package
  afterwards — every byte is covered.
- Re-sign for every version bump. The version lives in three places that must agree:
  `Gungun/Gungun.csproj` (`<Version>`), `Gungun/app.manifest` and `Gungun/Package.appxmanifest`.
- A self-signed package is only installable on machines that trust its certificate. It is a way to
  test the pipeline, not a way to distribute the app.

## Signing in CI: `.github/workflows/release-msix.yml`

Running the workflow by hand (there is deliberately no tag-push trigger) builds and signs the MSIX
and attaches four files to the release: `Gungun-<version>-x64.msix`, its `.sha256`,
`gungun.appinstaller` and its `.sha256`. The site no longer reads that feed — `/downloads/gungun.appinstaller` is a
302 to the latest `Gungun-Setup.exe`, so a packaged install that still polls it lands on the
standalone installer instead of a 404. The names above are kept so those releases stay
self-describing.

What the job enforces before it uploads anything:

- **The version already agrees.** It reads `<Version>` from `Gungun/Gungun.csproj`, fails unless
  `Package.appxmanifest` declares the same value with a fourth part (`2.0.1` → `2.0.1.0`), and fails
  on a tag push whose tag is not `v<version>`. Nothing is stamped at build time, so a tag can never
  disagree with the package it publishes.
- **The package is signed and installable.** It signs through `scripts/package-msix.ps1 -PfxPath`,
  the same script used locally, then reopens the finished package, reads `AppxManifest.xml` and
  compares the identity `Publisher` with the signing certificate subject. `signtool` accepts a
  mismatch; `Add-AppxPackage` does not — it would fail on every customer machine instead of here.
- **The feed matches the build.** *(Legacy artifact.)* `gungun.appinstaller` is rendered from the
  packed identity and the certificate subject, never from a hard-coded publisher. `/downloads/gungun.appinstaller` parses
  that file for the publisher, which is why the download page needs no separate configuration
  (`MSIX_PUBLISHER` stays as a fallback for a release published without the asset).

The job deliberately does **not** install the package: trusting a self-signed certificate
machine-wide on the runner would prove nothing about a real machine, and there is no elevated step
in the workflow at all. Install verification stays local — see `docs/RELEASE-DRY-RUN.md`.

### Secrets

Create them under **Settings → Secrets and variables → Actions → New repository secret**:

| Secret | Value |
| --- | --- |
| `BASE64_PFX` | The `.pfx`, base64-encoded without line breaks (below) |
| `PFX_PASSWORD` | The `.pfx` password; passed to the script through the environment, never the command line |

```powershell
[Convert]::ToBase64String([IO.File]::ReadAllBytes('.\gungun-signing.pfx')) | Set-Clipboard
```

Never commit the `.pfx`; `.gitignore` covers `*.pfx`, `*.cer` and `*.pvk`. The workflow deletes the
decoded copy from the runner in an `if: always()` step, so a failed or cancelled run leaves no key
behind.

## 6. Free signing via SignPath Foundation (recommended for the public build)

SignPath Foundation (https://signpath.org) provides free Authenticode signing for open-source
projects. Gungun is MIT-licensed, already released, and has no proprietary components, so it
qualifies. The certificate is issued to SignPath Foundation, which vouches that the binary was
built from this repository.

### Apply

1. Open https://signpath.org/apply and submit the project:
   - Repository: https://github.com/b4b6u/gungun
   - License: MIT (LICENSE)
   - Release URL: https://github.com/b4b6u/gungun/releases
   - Code signing policy: https://github.com/b4b6u/gungun/blob/main/docs/CODE_SIGNING.md
   - Description: Gungun, a Windows top-edge productivity overlay.
2. Wait for approval (days to weeks). Reviewer follow-ups arrive by email.
3. Accept the organization invitation, enable MFA on SignPath, and confirm the CI user email.

### Configure (after approval)

1. Trusted build system: add the predefined GitHub.com trusted build system to the org.
2. Project: slug `gungun`, repository URL https://github.com/b4b6u/gungun.
3. Artifact configuration: import `.signpath/artifact-configurations/default.xml` as `default`.
4. Signing policies:
   - `test-signing`: test certificate, auto-approve, for debugging only.
   - `release-signing`: foundation certificate, manual approval by the maintainer, restricted to
     `main` and `v*` tags. Never auto-approve production signing.
5. CI user: submitter role only. Store its API token as the `SIGNPATH_API_TOKEN` secret.
6. Repository variables: `SIGNPATH_ORG_ID`, `SIGNPATH_PROJECT_SLUG` (`gungun`),
   `SIGNPATH_POLICY_SLUG` (`release-signing`).

### Release

Run the workflow by hand:

    gh workflow run release-signpath.yml -f tag=v1.1.0

It builds the installer unsigned, uploads it as a GitHub artifact, submits it to SignPath, waits for
approval, downloads the signed file, writes SHA-256 sidecars, and attaches the signed installer to
the release. The maintainer approves the signing request in the SignPath UI before the workflow
completes.

### Notes

- The existing `release-msix.yml` workflow (self-signed certificate from a PFX secret) stays
  available for the legacy MSIX. The NSIS installer is the artifact the site serves.
- Until the first signed release ships, the download-steps page correctly says "Unknown publisher".
  Update that copy once a signed release is published.
