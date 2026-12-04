# Working on Gungun

Read this before building, packaging, publishing or editing anything in this repository. Every rule
below exists because it was broken at least once, and the breakage was expensive: an installer that
shipped an older build, a website that quietly showed a different app, and a commit graph carrying
attribution that had to be scrubbed out.

## 1. `Gungun/` is the only canonical app project

| What | Path |
| --- | --- |
| Solution | `Gungun.sln` |
| App project | `Gungun/Gungun.csproj` |
| Test project | `tests/Gungun.Tests/Gungun.Tests.csproj` |
| Installer script | `installer/gungun.nsi`, built by `scripts/package-installer.ps1` |
| Website | `web/` (Next.js static export) |

There is exactly **one** .NET application project in this repository and it is `Gungun/`. If you find
yourself reading, building or publishing a second one, stop: you are in the wrong tree.

Known commands, from the repository root:

```powershell
dotnet build  Gungun.sln -c Release
dotnet build  Gungun/Gungun.csproj -c Release
dotnet test   tests/Gungun.Tests/Gungun.Tests.csproj -c Release
dotnet publish Gungun/Gungun.csproj -c Release -p:PublishProfile=win-x64
```

`Gungun.sln` holds exactly those two projects. `RepositoryLayoutTests` fails the build if a
second `*Gungun.csproj` ever appears anywhere in the tree, so adding a project is a deliberate act
that has to update that test and the solution together.

The publish profile writes `Gungun/bin/publish/win-x64` and is self-contained, so the output runs on
a machine with no .NET installed.

## 2. `pro/` is dead — never build, package or ship from it

`pro/` is a gitignored working clone of the separate private repository (`/pro/` in `.gitignore`).
It is not part of this project, it is not tracked, and it is **not** a source of truth.

Do not:

- build, publish, or package anything out of `pro/`;
- copy `.exe`, `.dll` or installer files out of `pro/` into `dist/` or a release;
- edit `pro/web` and expect the live site to change.

This is not hypothetical. `pro/` once held a complete second copy of both the app and the website. A
build was packaged from its stale output, and its `pro/web` tree — with a different nav and different
pages — is why three site pages were "written but not live". If you need a file from `pro/`, copy the
source into `Gungun/` or `web/` and treat it as a normal edit to the tracked tree.

## 3. The shipped Glass palette is four fixed hexes

The default palette is the one with id `paper`, displayed as **Paper**, and these are its card
colours. They are asserted by `tests/Gungun.Tests/DefaultAppearanceTests.cs`, so a change here means
changing the test too.

| Card | Lane | Hex |
| --- | --- | --- |
| Tasks | `Mint` | `#9CC3A6` sage |
| Focus timer | `Lilac` | `#B8A9E0` lavender |
| Notepad | `Butter` | `#DFDC7A` pale yellow |
| Events | `Sky` | `#9CC1DF` sky blue |

- Shell is `#000000`, card ink is `#1B241C`.
- Liquid Glass is the default surface: `AppStyle = AppearanceIds.Liquid` (`liquidglass`) and
  `CardGlass = true` in `WorkspaceSettings`. Do not default to a solid surface.
- The single source of these values is `Gungun/Settings/ThemePalettes.cs`.

`Gungun/Settings/ThemePalettes.cs` is the single source of truth. Anything else that paints these
cards must agree with it, or the site and the app disagree again:

- `web/components/AppDemo.tsx` — the playable workspace on the landing page (`const C`). It carries
  the four hexes verbatim and was once left on the retired set;
- `README.md` — the palette table in the Design section;
- `Gungun/Styles/Theme.xaml` — the first-frame brush defaults. `AppTheme.Apply` repaints every brush
  before the window is shown, so these are only a pre-paint value; they currently sit a few points
  off the palette (`#9BC4A4`, `#ACA4D8`, `#DED680`, `#9BBED7`) and are overdue an exact sync rather
  than a redefinition of the palette.

The older, muddier set (`#8DBA98`, `#A39CD0`, `#D2CA72`, `#8CB1CD`) is retired as *card* colours. If
you see those on a card, or the name **Nectar** anywhere in an asset, you are looking at a stale file.

Careful with false positives: `web/tailwind.config.ts` defines `sage`, `lavender`, `mustard` and
`steel` as **website** design tokens using those same older values, and `SettingsChrome.cs` uses
`8DBA98` as a shell accent swatch. Those are page chrome, not the four cards — leave them alone.

## 4. Installers are built only from `Gungun/`, only with the script

Never call `makensis` by hand and never upload a `.exe` you did not just build. **Purge the previous
output first** — `bin/`, `obj/`, `dist/` and `build/installer/payload/` — because a publish that
reuses a warm `obj/` will happily hand you yesterday's binary under today's version number. Then:

```powershell
Remove-Item -Recurse -Force Gungun/bin, Gungun/obj, tests/Gungun.Tests/bin, tests/Gungun.Tests/obj,
  dist, build/installer/payload -ErrorAction SilentlyContinue
./scripts/package-installer.ps1
```

It publishes `Gungun/` fresh, stages a clean `build/installer/payload`, compiles the NSIS setup and
writes the SHA-256 sidecars. `makensis.exe` is expected in `build/nsis-3.11/` (or pass
`-MakensisPath`).

Before any upload, all four must hold — a stale timestamp or a hash that disagrees with the sidecar
means you are holding the wrong binary:

```powershell
Get-Item .\dist\Gungun-Setup-1.0.0.exe | Select-Object LastWriteTime   # minutes old, not days
(Get-Item .\dist\Gungun-Setup-1.0.0.exe).VersionInfo.FileVersion       # matches the release tag
Get-FileHash .\dist\Gungun-Setup-1.0.0.exe -Algorithm SHA256           # matches the .sha256 sidecar
gh release view v1.0.0 --json tagName --jq .tagName                    # tag equals the version
```

The version in `Gungun/Gungun.csproj` must equal the release tag; `.github/workflows/release-msix.yml`
enforces it for tagged builds. Upload with `--clobber`, then re-fetch the served sidecar and confirm
it matches the local hash:

```powershell
gh release upload v1.0.0 --repo b4b6u/gungun --clobber .\dist\Gungun-Setup-1.0.0.exe .\dist\Gungun-Setup-1.0.0.exe.sha256 .\dist\Gungun-Setup.exe .\dist\Gungun-Setup.exe.sha256
curl.exe -sL https://github.com/b4b6u/gungun/releases/download/v1.0.0/Gungun-Setup.exe.sha256
```

Releases are published **by hand**, not by a tag push. `release-msix.yml` is
`workflow_dispatch`-only and takes the tag as an input, because the assets attached to `v1.0.0` were
built, hashed and verified locally; an automatic `push: tags` trigger could rebuild from whatever
the tree looks like later and silently replace them. Never re-add a tag trigger to that workflow.

Download links on the site use the **version-less alias**
`releases/latest/download/Gungun-Setup.exe`, never a pinned `Gungun-Setup-1.0.0.exe`. That alias is a
release asset that has to be re-uploaded with every release, or `latest` will keep serving the old
build under a new version number.

## 5. Commits carry no bot or AI attribution

This repository's history is authored and committed solely by `b4b6u <yogjain2@gmail.com>`.

- No `Co-Authored-By:` trailers naming a tool, bot or team.
- No "Generated with …" lines in a commit body.
- Do not add a `.mailmap` alias that merges an assistant identity into the graph.

Configure once per clone:

```bash
git config user.name "b4b6u"
git config user.email "yogjain2@gmail.com"
```

A commit that invents a second author changes GitHub's Contributors index and cannot be fixed without
rewriting history, which force-pushes `main` and detaches release tags. Keep it clean the first time.

## Quick checks before you say "done"

```bash
git status --short                       # clean, or explain what is intentionally dirty
git grep -il "nectar" -- web/            # no stale brand in site assets or screenshots
git grep -n "8DBA98\|A39CD0\|D2CA72\|8CB1CD" -- \
  web/components/AppDemo.tsx Gungun/Settings/ThemePalettes.cs   # cards only; see the note above
cd web && npx tsc --noEmit && npm run build                     # site type-checks and exports
```

The website deploys from `web/` on every push to `main` via Cloudflare Pages — there is no workflow
and no `wrangler` call to make by hand. Committing is deploying.
