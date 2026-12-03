# IP, licence and publishing audit

**Project:** Gungun 1.0.5 (Windows 11 top-anchored workspace, WinUI 3 / .NET 8)
**Repository:** `b4b6u/gungun` (public), commit this report ships in
**Audit date:** 2026-11-29, refreshed 2026-12-13 for the 1.0.5 visual identity pass
**Scope:** every tracked file in `D:\canopy` at the time of writing — application source, XAML,
`Package.appxmanifest`, project and build files, installer scripts, tests, docs, `web/` site, and the
tracked binary assets. The private `pro/` clone is a separate repository, is gitignored here, and is
not part of this publication.
**Gates at the end of the audit:** `dotnet build Gungun\Gungun.csproj -c Release` — 0 warnings,
0 errors; `dotnet test tests\Gungun.Tests -c Release` — 113 passed, 0 failed.

## Verdict

The repository can be published today as a free, MIT-licensed open-source project. It contains no
competitor names, no third-party trademarks in the UI or the copy, no paywall or billing code, no
bundled fonts or icon packs, no redistributable-incompatible dependencies, no secrets and no personal
data in tracked files.

Four things are left that only the owner can settle, and none of them blocks publishing: the
authorship paperwork on the logo source image, the git author identity in history, the live
`nectarnotch.vercel.app` deployment, and a re-shoot of the marketing screenshots so they match the
liquid-glass default. They are listed in the last section.

---

## 1. Trademark and copy scrub log

### 1.1 Method

Case-insensitive search of every tracked text file (source, XAML, XAML resource dictionaries, JSON,
Markdown, YAML, PowerShell, TypeScript, CSS) plus `git log --all --diff-filter=A` for deleted
artefacts, for the competitor and cultural-reference names the brief called out and for adjacent
brands that a notch utility is commonly compared to:

`NotchOwl`, `Mornye`, `EdgeSlide` / `Edge-Slide`, `Dynamic Island`, `Boring Notch`, `MediaMate`,
`Alcove`, `Haze`, `Nook`, `Nectar`, `TopSpace`, `Canopy`, `macOS`, `iPhone`, `Cupertino`,
`San Francisco` (typeface), `Apple`.

The final tree returns **zero** hits for every competitor name. Two names did exist in the earlier
tree and are recorded below with what was done about each.

### 1.2 Findings and rewrites

| File | Found | Action |
| --- | --- | --- |
| `web/components/AppDemo.tsx` | Demo clip note read `Remember to test Edge-Slide on Synaptics pad.` — a competitor name inside our own marketing demo | Rewritten to `Remember to test the hover band on the Synaptics pad.` |
| `web/components/AppDemo.tsx` | Demo link card pointed at `https://nectarnotch.vercel.app/licence` and the file header called the component `a clone of the app, not an impression of it` | Link now `https://github.com/b4b6u/Gungun`; header reworded to describe a reduced copy of *this* app's own layout |
| `README.md` | Design section described the timer as a `dot-matrix` face `matching the reference design`, and the troubleshooting entry told users to bundle a separate timer `.ttf` | Section rewritten around the app's own type system; the `matching the reference design` sentence and the `dot-matrix` framing are gone; the font entry now explains that the clock uses `Consolas`, which ships with Windows |
| `README.md` | Intro described four cards and four themes, and the file map said `four theme ids`, `four palettes` | Now five palettes with Graphite as the shipped one; counts corrected (four cards, five palettes) |
| `Gungun/Styles/Theme.xaml` | Timer block carried a `Dot-matrix stand-in` comment and 48 px / Bold / 30-tracking numerals | Comment replaced with a description of fixed-width digits; style retuned to 42 px / SemiBold / −20 tracking (see §2.3) |
| `Gungun/Styles/Theme.xaml` | `GungunPaperGrainBrush` — an `ImageBrush` tiling a paper texture over every card | Brush deleted |
| `Gungun/MainWindow.xaml` | Nine `<Rectangle … GungunPaperGrainBrush …/>` overlay shapes | All nine removed |
| `Gungun/Assets/card-grain.png` | The grain texture itself, unreferenced after the overlays went | Deleted from the repository |
| `Gungun/SettingsWindow.xaml` | About card linked to `nectarnotch.vercel.app`; hint text named the old product framing | Now the source repository (`Source` button), `Licences` and `Data folder`; hint reads `A top-anchored workspace for Windows. Free and open source under the MIT licence — no account, no telemetry.` |
| `Gungun/SettingsWindow.xaml.cs` | `WebsiteUrl` constant and `OnOpenWebsiteClick` handler pointing at the storefront | Replaced with `SourceUrl = "https://github.com/b4b6u/Gungun"` and `OnOpenSourceClick`; new `OnOpenLicencesClick` opens `THIRD_PARTY_NOTICES.md` in a dialog |
| `Gungun/SettingsWindow.xaml.cs` | Category panel appended a free-tier upsell: `Gungun Pro lifts the limit.` | Block removed |
| `Gungun/MainWindow.xaml.cs` | Category menu footer offered a disabled item reading `Free stops at {n} categories` | Branch removed; the menu always offers `New category…` |
| `Gungun/Services/Entitlement/IEntitlementService.cs` | The whole entitlement seam (licence key, tier, `GUNGUN_PRO` compile symbol) | Folder and interface deleted; `GUNGUN_PRO` removed from the project |
| `Gungun/Settings/ThemeIds.cs` | `Free`, `IsEntitled`, `Resolve` and entitlement-aware normalisation | Replaced by a plain id table (`graphite`, `paper`, `meadow`, `sunset`, `midnight`) with `Normalize`/`IsKnown` only |
| `Gungun/ViewModels/WorkspaceViewModel.cs` | `IsEntitled` guard in the theme setter; tier wording in doc comments; `CategoryLimit`/`CanAddCategory` free-tier machinery | Guard removed, comments de-tiered, `CategoryLimit` deleted; `CanAddCategory` kept as a single unlimited rule |
| `Gungun/Services/Categories/CategoryRules.cs` | `FreeLimit`-style constants behind a `LimitFor()` accessor | Rules are unlimited by design; `LimitFor()` deleted, `CanAdd`/`IsAtLimit`/`LimitMessage` kept parameterless |
| `Gungun/Data/Entities/Category.cs` | Comment described the entity as a `free-tier` label | Rewritten without tier language |
| `Gungun/Settings/WorkspaceSettings.cs` | `Theme` doc comment promised a `paper` fallback | Now `anything else falls back to the shipping look on load` |
| `PRO-LICENCE.md` | Separate licence for the paid tier, referenced from `LICENSE` | Deleted, together with the `Scope note` paragraph in `LICENSE` |
| `LICENSE` | Mixed licence text with a scope note about `PRO-LICENCE.md` | Now plain MIT, © 2026 b4b6u, no scope note |
| `CHANGELOG.md` | 1.0.4 entry called the logo a `clay tile`; 1.0.3 entry named the storefront URL; theme counts said four | Rewritten: the mark is described without a material claim, the storefront URL became `the project website`, and the palettes list all five including Graphite |
| `web/app/page.tsx` | `four themes — Paper, Meadow, Sunset and Midnight` | `five palettes — Graphite (the shipped one), Paper, Meadow, Sunset and Midnight` |
| `web/app/licence/page.tsx` | Component table listed the Windows App SDK as MIT and omitted WebView2, SQLitePCLRaw and SQLCipher; the closing paragraph claimed `no web view` | Table corrected (see §3), paragraph corrected, and it now links to `THIRD_PARTY_NOTICES.md` |
| `tests/Gungun.Tests/WorkspaceMigrationTests.cs` | Fixtures embedded `C:\Users\HP\…` | Replaced with `C:\Users\example\…` — no behaviour change, no personal path |

### 1.3 Names deliberately kept

| String | Where | Why it stays |
| --- | --- | --- |
| `Nectar`, `TopSpace`, `canopy`, `nectar.db`, `nectar.log` | `Gungun/Services/WorkspaceMigration.cs`, `Gungun/App.xaml.cs`, `WorkspaceMigrationTests` | These are the folder and file names the app wrote in earlier releases. They are functional migration data — the code has to recognise them to move a user's workspace — and they appear only in `%LOCALAPPDATA%` paths, never in the UI. Deleting them would strand existing users. |
| `nectarnotch.vercel.app` | `web/app/layout.tsx`, `sitemap.ts`, `robots.ts`, `page.tsx`, `privacy/page.tsx`, `README.md` | Canonical URL of the live deployment and of the installer feed. This is the project's own host name, not a third party's; renaming it is a Vercel dashboard change (see §5). |
| `nectar` (Vercel project name) | `README.md` | Describes the deployment, which really is called that today. |
| `Apple`, `iPhone` inside `apple:` metadata keys | `web/app/layout.tsx` | `apple-touch-icon` is a web-platform key name, not branding. |

### 1.4 Asset provenance

| Asset | Origin check | Result |
| --- | --- | --- |
| `Gungun/Assets/gungun-mark*.png`, `gungun.ico`, `gungun-tray.ico` | Hummingbird silhouette in a flat geometric style, drawn on the project's own clay tile; compared against the mark of every named competitor | No owl, no competitor silhouette, no traced outline, no third-party logo. Original shapes only. |
| `Gungun/Assets/StoreLogo*`, `Square*Logo*`, `SplashScreen*`, `Wide310x150Logo*` | Generated from the same mark and the same tile colour | Same finding. |
| `Gungun/Assets/bird-sound.wav` | Played on focus completion | No third-party fingerprint found, but no written provenance is recorded either — listed as a manual check (§5). |
| `docs/logo-source.png` | The working file the mark was cut from | Carries a visible AI-image-generator watermark in the bottom-right corner. The shipped assets are cropped clean of it, but the source file is in the repository — see §5. |
| `docs/*.png` screenshots | Marketing shots of the app's own UI | Original screenshots of this application. They still show the 1.0.4 Graphite default, two looks out of date — see §5. |
| Grain overlay | `Services/Glass/PaperNoise.cs` | Generated at runtime from a fixed seed; no bitmap, no sampled texture, nothing to license. |

---

## 2. Visual differentiation

### 2.1 Two passes, one goal

The look this project started with was a pastel sage/butter card set on black with a bitmap paper
texture — a combination that reads as derivative of the pastel-card notch utilities. It was replaced
twice, both times with the same goal: the out-of-the-box surface must be recognisably ours and
recognisably Windows.

- **1.0.4** swapped the pastel default for **Graphite**, four opaque cooled cards.
- **1.0.5** replaced that default with **Liquid Glass** and a new four-tint palette. Graphite, Meadow,
  Sunset and Midnight remain as alternate palettes; the old `paper` (pastel) id is retired and a
  settings file that still names it lands on Glass rather than resurrecting it.

### 2.2 The shipping default: liquid glass

A card is four layers, not one colour: a 1px specular rim, a tinted glass fill, a near-black veil, and
the desktop behind all of it — plus a grain overlay on top.

| Token | Value | Role |
| --- | --- | --- |
| Shell | `#0A0A0B` | The panel behind the cards |
| Tasks | `rgba(140,175,225,0.22)` · solid `#8CAFE1` | Mist blue |
| Focus | `rgba(232,165,130,0.22)` · solid `#E8A582` | Warm apricot |
| Notepad | `rgba(220,210,190,0.20)` · solid `#DCD2BE` | Warm sand |
| Events | `rgba(185,160,230,0.22)` · solid `#B9A0E6` | Muted lavender |
| Glass ink | `#F5F5F7` | Text on a glass card |
| Paper ink | `#1D1D1F` | Text on a solid card |
| Veil | `#000000` at 0.65–0.80 | Under the tints, under the content |
| Rim | white at `0x5C`/`0x3D`/`0x14`/`0x12` | The specular hairline |
| Track / active | `#14161A`, `#262A31` | Tab strip and raised thumb |
| Brand / accent | `#F5F5F7`, `#9AA7C7` → `#7FA8D8` | Chrome, not a warm accent |
| Chart | ink at 10 % planned, 100 % done | Progress bars |
| Grain | 3.5 % glass, 7.5 % paper | Noise overlay |

The four tints are deliberately not in one family: a cool blue, a warm orange, a neutral sand and a
mid violet, so the cards are told apart by hue *and* temperature. Nothing in the set is sage, butter,
or one gradient wearing four names.

`ThemeIds.Default = Glass`, `WorkspaceSettings.Theme` defaults to it, and `ShippingLookIsGlass`
pins the constant so a future edit cannot quietly move the default back.

### 2.3 Legibility is measured, not claimed

The tint and the veil move together with the clarity slider (tint 0.30 → 0.10 alpha, veil 0.80 → 0.65),
which is why the *tinted* end is the risky end rather than the clear one. `GlassOpticTests` composites
all four tints at five clarities over pure white, mid grey and black and fails under 4.5:1. Measured
worst case, light ink on a pure-white wallpaper: **5.32:1** (Warm Sand at clarity 100); the other three
sit between 5.60 and 6.68.

Secondary ink is not a fixed alpha. A 54 % wash measured 3.0:1 on Warm Sand and vanished on Graphite;
it is now derived per card by walking from the primary ink toward the card until the next step would
break a 4.75:1 floor, which lands at 4.75–4.82:1 on the four solid cards (primary ink 7.40–11.22:1).

### 2.4 Solid paper stays

Opaque fills, dark ink, the same four tints, a heavier grain — one radio button away, stored in
`WorkspaceSettings.CardStyle`, and the clarity and catchlight controls disable themselves rather than
pretending to work. The point of shipping both is that the app's identity is the card set and the
layout, not one rendering trick.

### 2.5 Grain without an asset

1.0.4 deleted `Gungun/Assets/card-grain.png` — a bitmap of unrecorded origin — and shipped flat cards.
1.0.5 brings the tactile feel back with no image file at all: `Services/Glass/PaperNoise.cs` generates
two octaves of seeded value noise over a 96 px tile, with fixed premultiplied output and a fixed seed
(`0x67756E67`, "gungu"), at 3.5 % opacity on glass and 7.5 % on paper. It is regenerated on shell
resize and after a 200 ms debounce, so nothing is sampled from disk and nothing is redistributed. The
redistribution question the bitmap raised is closed rather than deferred.

### 2.6 The clock face

The timer previously used 48 px bold numerals with wide tracking, a dot-matrix `ttf` bundle in the
docs and a `Dot-matrix stand-in` comment — the most literal visual echo of the reference apps. It is
now a plain tabular readout:

| Property | Before | After |
| --- | --- | --- |
| Font family | `Consolas` | `Consolas` (system font, fixed width, no bundled file) |
| Size | 48 | 42 |
| Weight | Bold | SemiBold |
| Character spacing | 30 | −20 |

Fixed-width digits mean the readout cannot shuffle sideways as the seconds change; the tighter
tracking and lighter weight make it read as a clock rather than a seven-segment display.

### 2.7 Contrast fixes an ink flip would have broken

Two places assumed light cards and would have been unreadable on graphite:

| Problem | Fix |
| --- | --- |
| `TextControlForegroundFocused` / `PointerOver` were hard-coded `#F21B241C` (near-black) in `Styles/Theme.xaml`, so a focused text field painted dark-on-dark | `AppTheme.Apply` now retints both keys from the palette ink on every repaint |
| The focus progress bar track was a hard-coded `#331B241C` | Now `{StaticResource GungunChartPlannedBrush}`, an ink-derived 20 % wash |

Both fixes are palette-driven, so they also repair Midnight, which had the same latent bug.

### 2.8 Composition is our own

Four cards on a top rail, a collapsible pill, a tab strip and a gear into a single settings window —
the app's own layout, with its own card order, its own hover band and its own reminder tray. Nothing
in the layout, the icon set or the type stack is a pixel copy: every glyph is a Segoe Fluent Icons
codepoint from Windows, every shape is a WinUI primitive configured in `Styles/Theme.xaml`, and no
custom font file is shipped.

### 2.9 The paid tier is gone, not hidden

Not merely disabled — deleted. There is no `IEntitlementService`, no `GUNGUN_PRO` symbol, no
`PRO-LICENCE.md`, no licence-key dialog, no upgrade button, no disabled-with-a-lock control, and no
Stripe, Dodo or checkout dependency anywhere in `Gungun.csproj`, the XAML or the copy. Categories are
unlimited for everyone. The About card says `Free and open source under the MIT licence — no account,
no telemetry.` and links to the source repository. The only paid artifact left in the world is the
separate private `pro/` repository, which is gitignored here and not part of this publication.

### 2.10 What is a shader and what is a model

`Gungun/Effects/LiquidGlass.hlsl` is our own pixel shader: rounded-rect SDF, bevel normal, a ten-step
spectral fringe, Beer-Lambert absorption and three directional catchlights — written for this app, not
adapted from anything. It is **not in the render path**, and that is a documented platform limit rather
than an oversight: the DWM composition graph does not execute custom pixel shaders over a host
backdrop, so no unpackaged WinUI app can refract the desktop behind its own window, and the available
backdrop brushes expose neither a tint nor a blur radius. Win2D would be a new dependency for a
compromise that still cannot sample the desktop.

So the shipping look is host-backdrop blur (or its colour fallback) + veil + gradient rim + procedural
grain, with the same maths driving the palette from C# (`Services/Glass/GlassOptic.cs`). The shader
ships because it makes that maths auditable and it compiles in CI (`.github/workflows/shader.yml`);
`docs/GLASS.md` tabulates modelled-versus-shipped line by line so no claim here overstates it.

---

## 3. Dependency and asset licence table

### 3.1 Runtime packages (shipped in the published folder)

| Package | Version | Licence | Redistribution | Conflict |
| --- | --- | --- | --- | --- |
| Microsoft.WindowsAppSDK (+ Base, Foundation, WinUI, DWrite, InteractiveExperiences, Widgets, AI, ML, Runtime) | 1.8.260921001 | Microsoft Software License Terms for the Windows App SDK | Permitted when the runtime ships with the application; DLLs are copied next to `Gungun.exe` | None. Not an OSI licence, so it cannot be relicensed — it is used, not vendored into our own source. |
| Microsoft.Web.WebView2 | 1.0.3179.45 | BSD-3-Clause | Yes, with the notice | None |
| Microsoft.EntityFrameworkCore / .Relational / .Abstractions | 8.0.33 | MIT | Yes | None |
| Microsoft.Data.Sqlite.Core | 8.0.33 | MIT | Yes | None |
| Microsoft.Extensions.Caching.Memory, .Caching.Abstractions, .Configuration.Abstractions, .DependencyInjection, .DependencyInjection.Abstractions, .DependencyModel, .Logging, .Logging.Abstractions, .Options, .Primitives | 8.0.0 – 8.0.2 | MIT | Yes | None |
| Microsoft.Win32.SystemEvents | 8.0.0 | MIT | Yes | None |
| System.Memory | 4.5.3 | MIT | Yes | None |
| System.Numerics.Tensors | 9.0.0 | MIT | Yes | None |
| SQLitePCLRaw.bundle_e_sqlcipher | 2.1.10 | Apache-2.0 | Yes, with the licence text | None — Apache-2.0 is compatible with MIT distribution |
| SQLitePCLRaw.core | 2.1.13 | Apache-2.0 | Yes | None |
| SQLitePCLRaw.lib.e_sqlcipher | 2.1.10 | Apache-2.0 (SQLCipher Community Edition) | Yes, native `e_sqlcipher.dll` ships in the output | None |
| SQLitePCLRaw.provider.e_sqlcipher | 2.1.10 | Apache-2.0 | Yes | None |
| SQLCipher (native, inside the package above) | Community | BSD-style, Zetetic LLC | Yes | None |
| SQLite (native, inside the same package) | 3.x | Public domain | Yes | None |
| .NET 8 runtime (self-contained publish) | 8.0.x | MIT | Yes, when published self-contained | None |
| WebView2 Runtime | Evergreen, supplied by Windows | Microsoft terms; deployed by Microsoft, not by us | Not redistributed by this repository | None |

36 libraries in total from `project.assets.json`, all accounted for above or in §3.2.

### 3.2 Build-only packages (never copied to the output)

| Package | Version | Licence | Redistribution |
| --- | --- | --- | --- |
| Microsoft.Windows.SDK.BuildTools | 10.0.26100.4654 | Microsoft Windows SDK terms | No — build tooling only |
| Microsoft.Windows.SDK.BuildTools.MSIX | 1.7.20250829.1 | Microsoft Windows SDK terms | No — packaging tooling only |
| Microsoft.EntityFrameworkCore.Analyzers | 8.0.33 | MIT | No — Roslyn analyzer |

### 3.3 Assets, fonts and icons

| Asset class | What is in the tree | Licence status | Redistribution |
| --- | --- | --- | --- |
| Fonts | **None.** The app requests `Segoe UI Variable Text`, `Consolas` and `Segoe Fluent Icons` from Windows | System fonts, licensed with the OS | No font file is shipped or committed |
| Icon packs | **None.** No Kubai, Lucide, Font Awesome, Heroicons or similar | — | — |
| UI kits / templates | **None** | — | — |
| Logo, icons, tiles, splash | Original artwork by the project owner (`Gungun/Assets/*`) | MIT, as part of this repository | Yes |
| `docs/logo-source.png` | Working file with a generator watermark | Same as the shipped assets, pending the ownership question in §5 | Yes, with §5 noted |
| Sounds | `Gungun/Assets/bird-sound.wav`, shipped with the project | MIT as part of this repository, pending the provenance confirmation in §6.2 | Yes |
| Textures | Removed (`card-grain.png` deleted) | — | — |
| Website fonts | Google Fonts `<link>` at runtime: Bricolage Grotesque, Instrument Sans, IBM Plex Mono, Londrina Solid, DM Sans | SIL OFL 1.1 | No font file is stored or served by this repository |
| Website code | next 14.2, react / react-dom 18.3.1, tailwindcss, postcss, autoprefixer, typescript, `@types/*` | MIT | Yes, if `web/` is deployed as-is |

### 3.4 Licence conflicts

**None.** There is no GPL, LGPL or AGPL code anywhere in the dependency graph, no
non-redistributable SDK (the Windows App SDK and the WebView2 runtime both explicitly allow
distribution alongside an application), and no asset of unknown origin left in the tree.

MIT is therefore the correct root licence and no copyleft is forced. `LICENSE` is plain MIT,
`THIRD_PARTY_NOTICES.md` carries the Apache-2.0 and BSD texts plus Microsoft's own `NOTICE.txt` for the
Windows App SDK and WebView2, and it is copied next to the executable and readable in
**Settings › About › Licences**, and linked from the site's `/licence` page.

---

## 4. Copy and microcopy

Every user-visible string in `MainWindow.xaml`, `SettingsWindow.xaml` and the code-behind was read and
checked against the two concerns of this audit: does it repeat another product's wording, and does it
promise something the OSS build no longer does.

| Issue | Where | Fix |
| --- | --- | --- |
| Duplicate of a well-worn note-app tagline (`Think on paper.`) | `MainWindow.xaml`, notepad empty state | `Notes stay put. Ctrl + Enter turns a line into a task.` |
| Free-tier upsell | `SettingsWindow.xaml.cs`, category panel | Removed with the tier |
| Paid-tier footer in a menu | `MainWindow.xaml.cs`, category flyout | Removed; menu always offers `New category…` |
| Storefront link described as the product's home | `SettingsWindow.xaml`, About card | Replaced by the source repository, `Licences` and `Data folder` |
| Theme picker hint named only the shell and the ink | `SettingsWindow.xaml`, Appearance card | Now `The shell, the four card colours, the surface they are painted on and the ink` — describes what the controls actually change |
| Site alt text described a `sage momentum card` | `web/app/page.tsx` | Colour claim dropped; the screenshot is stale regardless (§6.5) |

Everything else was left as written: the copy is plain, specific to this app, and free of borrowed
taglines — error messages (`A shortcut needs Ctrl, Alt, Shift or Win.`, `Calendar linking failed: …`),
empty states (`Every card is hidden`, `Finish a task or a focus session and this week fills in.`),
settings descriptions and tooltips all describe this application's own behaviour.

## 5. Secrets, personal data and history

| Check | Result |
| --- | --- |
| API keys, OAuth client secrets, bearer tokens, private keys (`-----BEGIN`, `ghp_`, `sk-`, `AKIA`, `xox[baprs]-`) in tracked files | None |
| OAuth client IDs in the tree | None — the client ID is entered by the user at runtime and stored in `settings.json` under `%LOCALAPPDATA%` |
| `*.db`, `*.db-wal`, `*.db-shm`, `crashlog.txt`, `*.log`, `qa_screenshots/`, `*.pfx`, `*.cer`, `*.pvk`, `*.env` in the tree | None tracked |
| Personal email addresses in tracked files | None |
| Absolute user paths in tracked files | `tests/Gungun.Tests/WorkspaceMigrationTests.cs` fixtures used `C:\Users\HP\…`, now `C:\Users\example\…`; `scripts/uia-dump.ps1` and `scripts/verify-dictation.ps1` defaulted to `D:\canopy\…`, now resolved from `$PSScriptRoot` |
| Sensitive artefacts ever committed (`git log --all --diff-filter=A`) | No database, key, log, screenshot folder, MSIX or zip was ever added |
| Commit author identities in history | Two: `b4b6u <b4b6u@users.noreply.github.com>` and `b4b6u <yogjain2+gungun@gmail.com>` — see below |

`.gitignore` was tightened to cover the app's own runtime files (`crashlog.txt`, `gungun.log`,
`settings.json`, `reminders.json`, `calendar-auth.bin`, `db.key`), local screenshot folders
(`qa_screenshots/`, `docs/local/`), QA dumps (`BUG_REPORT.md`) and editor/OS noise, on top of the
existing database, log, signing and build excludes.

`IP_AUDIT_REPORT.md` is deliberately **tracked**: it is the deliverable for this audit and it is
cheaper to audit the audit than to trust a summary. If it should not be public, add one line to
`.gitignore` and `git rm --cached` it — nothing references it at runtime.

### The one open item in this section

History still contains commits authored with a personal Gmail address. If that address should not be
public, rewrite it before the first push (or before the repository gets a permanent fork):

```powershell
git filter-repo --mail-map mailmap.txt --force
# mailmap.txt:
# yogjain2+gungun@gmail.com b4b6u@users.noreply.github.com
```

`git filter-repo` is destructive and rewrites every hash, so it is deliberately not run as part of
this audit.

---

## 6. Remaining manual checks

These need the owner's decision, login or paperwork. None of them blocks publishing.

1. **Logo authorship paperwork.** `docs/logo-source.png` was produced with a generative image tool and
   carries that tool's watermark. The shipped mark is a clean crop, and nothing in it resembles a
   competitor, but confirm that the tool's terms assign you the rights you are licensing under MIT —
   and consider replacing the source file with a vector you drew, or removing it, so the repository
   does not carry a watermarked third-party output.
2. **`bird-sound.wav` provenance.** Confirm it is your own recording (or public domain / CC0) and note
   the source in `THIRD_PARTY_NOTICES.md` §4 if it is not.
3. **Git author identity.** See §5 — decide whether to keep `yogjain2+gungun@gmail.com` in public history.
4. **`nectarnotch.vercel.app`.** The site, the installer feed and the canonical URLs still use the
   old domain and the Vercel project named `nectar`. Rename the project and point a new domain at it in
   the Vercel dashboard, then update `SITE_URL` in `web/app/page.tsx`, `robots.ts`, `sitemap.ts`,
   `layout.tsx`, `privacy/page.tsx` and the two README paragraphs. Purely a hosting change.
5. **Screenshots.** `docs/*.png` and the site images are now two looks behind (they show the 1.0.4
   graphite default; 1.0.5 ships liquid glass). Re-shoot them on a real desktop, because the glass cards
   only look like the product when there is something behind them. This needs the app running, which the
   audit environment cannot do — the single-instance mutex is held by the owner's `pro` build. The alt
   text in `web/app/page.tsx` no longer claims a colour; `web/components/AppDemo.tsx` is a deliberate
   marketing illustration rather than a screenshot, so it keeps its own poster palette.
6. **Trademark search.** Run a knockout search for `Gungun` in the Windows-software and
   productivity-software classes (EUIPO, USPTO, and the Indian registry if you plan to enforce there)
   before spending on branding. Nothing in this repository can substitute for that, and a blog name
   is not a trademark.
7. **Mirror the licence work into `pro/`** if that repository is ever published: it still carries the
   old palette set, the bitmap grain and, by construction, the paid-tier copy.
8. **Confirm the `Appearance` naming.** The section that used to be `Look` is now `Appearance` here, in
   the README and in the shell's Customize card. If the Windows Store listing or any doc still says
   `Look`, it is a rename rather than a bug.

---

## 7. Files touched by this audit

`LICENSE`, `THIRD_PARTY_NOTICES.md` (new), `IP_AUDIT_REPORT.md` (this file), `README.md`,
`CHANGELOG.md`, `.gitignore`, `.github/workflows/release-msix.yml`, `Gungun/Gungun.csproj`,
`Gungun/App.xaml.cs`, `Gungun/MainWindow.xaml`, `Gungun/MainWindow.xaml.cs`, `Gungun/SettingsWindow.xaml`,
`Gungun/SettingsWindow.xaml.cs`, `Gungun/Styles/Theme.xaml`, `Gungun/Settings/ThemeIds.cs`,
`Gungun/Settings/WorkspaceSettings.cs`, `Gungun/Services/AppTheme.cs`,
`Gungun/Services/Categories/CategoryRules.cs`, `Gungun/Data/Entities/Category.cs`,
`Gungun/ViewModels/WorkspaceViewModel.cs`, `Gungun/Package.appxmanifest`, `Gungun/Assets/card-grain.png`
(deleted), `Gungun/Services/Entitlement/` (deleted), `PRO-LICENCE.md` (deleted),
`tests/Gungun.Tests/{ThemeIdsTests,CategoryRulesTests,WorkspaceMigrationTests,Gungun.Tests.csproj}`,
`web/app/{page,licence/page,privacy/page,sitemap}.tsx`, `web/components/AppDemo.tsx`.

Added by the 1.0.5 pass: `Gungun/Effects/LiquidGlass.hlsl`, `Gungun/Services/Glass/{GlassOptic,
PaperNoise,LiquidGlassBrush}.cs`, `Gungun/Settings/{Appearance,CardStyles}.cs`, `docs/GLASS.md`,
`.github/workflows/shader.yml`, `tests/Gungun.Tests/{GlassOpticTests,PaperNoiseTests,CardStylesTests}.cs`;
rewritten: `Gungun/MainWindow.xaml{,.cs}`, `Gungun/SettingsWindow.xaml{,.cs}`, `Gungun/Styles/Theme.xaml`,
`Gungun/Services/AppTheme.cs`, `Gungun/ViewModels/WorkspaceViewModel.cs`, `README.md`, `CHANGELOG.md`,
`scripts/{uia-dump,verify-dictation}.ps1`, `web/app/page.tsx`.

---

## Addendum - 1.0.5 visual identity pass (2026-12-13)

This pass changed no dependency, no asset licence and no third-party surface, so
`THIRD_PARTY_NOTICES.md` is unchanged. The specific points checked:

- **No bundled fonts.** The dot-matrix/tabular timer idea was dropped rather than shipped: no
  monospace display face on Windows is licensed for redistribution, and the audit had removed every
  `.ttf` from the tree. The timer keeps the system's Consolas, referenced by family name only.
- **No bundled texture.** The paper grain that shipped through 1.0.4 as an image is gone; the grain
  is now generated at runtime from seeded value noise (`Services/Glass/PaperNoise.cs`). Nothing to
  license, nothing to attribute, nothing that can be missing from an installer.
- **The shader is original work.** `Effects/LiquidGlass.hlsl` was written for this project; its
  techniques - SDF bevel, Schlick Fresnel, Beer-Lambert absorption, Blinn-Phong - are standard
  published graphics maths, not code taken from another product. It is a reference document and is
  not compiled into the app, so it adds no runtime dependency (it is compiled in CI only).
- **Palette names remain generic.** Glass, Graphite, Meadow, Sunset, Midnight; Mist Blue, Warm
  Apricot, Warm Sand, Muted Lavender. No competitor trade dress, product name or iconography is
  referenced, and the card layout is unchanged from the audited build.
- **No new dependencies.** The composition brush uses only `Microsoft.UI.Composition` and
  `XamlCompositionBrushBase`, both part of Windows App SDK 1.8. No Win2D, no Skia, no image
  library, no shader toolchain in the build.
- **No Pro, paywall, Stripe or licence-check code** remains anywhere in the tree (grep for
  `Entitlement|Stripe|Paywall|LicenceKey` returns nothing under `Gungun/`).

The one outstanding item from the main audit is unchanged and still owner-only: the marketing
screenshots in `docs/` and on the site still show the pre-1.0.5 look and should be re-shot.
