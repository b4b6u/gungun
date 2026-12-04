# Changelog

What changed in each released build of Gungun. Dates are the day the release was published.
Downloads live at <https://github.com/b4b6u/Gungun/releases>.

## [Unreleased]

### Added

- **Updates live in Settings, not over the notch.** `UpdateService` asks GitHub Releases for the
  latest tag, compares it numerically (1.10.0 beats 1.9.9), and shows the result only in the
  **Permissions & updates** card: the version, the update mode, the last check and a **Check for
  updates** button. Nothing appears on the notch or from the tray.
- **Manual and Automatic modes.** Manual, the default, looks when Settings opens or the button is
  pressed, and the button bypasses the cooldown. Automatic looks at most once every six hours (the
  stamp lives in `settings.json`, so restarts do not reset it), downloads quietly, and installs on
  the next clean quit. Both verify the installer against the release's `SHA256SUMS` or `.sha256`
  sidecar before a file can run.
- **Downloads are pinned to GitHub.** The release document is fetched only from
  `api.github.com/repos/b4b6u/gungun/releases/latest`, and an asset URL must be HTTPS on GitHub or
  one of its object hosts; a mismatched SHA-256 deletes the partial file and fails the update.
- **The silent swap is the hardened one.** A verified installer starts as
  `Gungun-Setup.exe /S /RELAUNCH`, the path that closes the app politely, swaps the files and starts
  the new build.

### Changed

- `NetworkGuard` now recognises the GitHub release hosts alongside the two calendar providers, so a
  legitimate update check is not logged as an unexpected destination.

### Fixed

- **Secondary ink clears AA on every card of every palette.** It was derived from the lightest card
  regardless of the ink, so Glass, Meadow and Sunset dimmed it to 3.2-3.5:1 on their darkest card.
  It is now derived from the card closest to the ink, which is the dark one for dark ink, and every
  palette measures 4.77-4.86:1.
- **Caption text is 12 px or larger, rounded, and fully opaque.** Card meta, chips, settings labels,
  values, hints and section headers were 9.5-11.5 px and the hint colour was 35% ink (2.9-3.8:1 on
  the light palettes). They are now 12 px with `UseLayoutRounding`, and hints use the AA-derived
  secondary ink; both windows round layout at the root as well.
- **Keyboard focus is visible again.** Fourteen styles set `UseSystemFocusVisuals="False"`, which
  removed the focus rectangle from every tab stop they dressed. They now use the system visuals,
  and Esc closes Settings.
- **Theme swatches carry an ink rim.** On Graphite and Midnight the dark card dots disappeared into
  the dark settings card; each dot now has a 1 px rim in the palette's own ink.

## [1.1.0] - 2026-12-04

### Changed

- **`Gungun/` is the whole application again.** The full build — Week board, Insights, Clips,
  Wrap-up, the top-edge file shelf, the local MCP server and the touchpad gesture — is what ships,
  and it is the only application project in the repository. The duplicate copy that lived beside it
  is gone, so there is one `Gungun.csproj`, one `Gungun.sln`, and no second tree to build from by
  mistake. Every part of this release was packed from that tree.
- **The four cards carry the shipped pastel palette.** Today's tasks are `#9CC3A6`, the focus timer
  `#B8A9E0`, the notepad `#DFDC7A` and events `#9CC1DF`, on a `#000000` shell with `#1B241C` ink
  and liquid glass as the default surface. `DefaultAppearanceTests` asserts those exact values;
  `Theme.xaml`, the site's playable demo and the README palette table repeat them.
- **A two-finger edge slide on the touchpad moves brightness and volume.** A vertical slide that
  starts on the left edge of the pad drives display brightness, one on the right edge drives volume,
  read from the touchpad's HID reports rather than the pointer. A gesture that starts mid-pad is
  ignored for its whole life, a second finger cancels it, a tap moves nothing, and the first few
  millimetres of travel are deadzone rather than motion.
- **The website is a static export.** `web/` builds with `output: "export"` into `web/out`, so the
  deployment is plain files and there is no server runtime to keep patched. The security headers
  moved to `web/public/_headers` (CSP, `nosniff`, `X-Frame-Options`, `Referrer-Policy`,
  `Permissions-Policy`, HSTS) and the download redirects to `web/public/_redirects`, because a
  static export cannot run Next.js `headers()`, `redirects()` or `rewrites()`.
- **`/downloads/gungun.appinstaller` is a 302 to the latest `Gungun-Setup.exe`.** A packaged install
  that still polls the retired feed lands on the standalone installer instead of a 404.
- **The download page honours `NEXT_PUBLIC_DOWNLOAD_URL`** and falls back to the fixed GitHub release
  alias, so a mirror only needs a build-time variable.
- **README, `docs/SIGNING.md` and the site's privacy page describe the release as it is:** the NSIS
  installer downloaded from GitHub Releases, MSIX marked as a legacy artifact, and no updater
  process of any kind. `/downloads/gungun.appinstaller` is a 302 rather than a feed.
- **Canonical URLs point at `https://getgungun.pages.dev`** in the site metadata, `robots.txt` and
  the sitemap, instead of the first-release host.
- **The installer's silent path could not complete a silent upgrade.** `Gungun-Setup.exe /S
  /RELAUNCH` now recognises `/RELAUNCH`, closes the app with `WM_CLOSE` first,
  waits, force-kills only if it has not exited, and starts the new build once the swap is done.
  Before this, a silent upgrade closed the app and left nothing running, because the finish page
  that offers "Start Gungun now" never appears when `/S` is passed. The uninstaller now uses the
  same polite-close-then-kill order and refuses to delete a folder that does not contain
  `Gungun.exe`, so a bad `InstallDir` value cannot turn it into a recursive delete elsewhere.
- **Startup no longer waits for the mouse hook.** `PointerProbeService.Start()` used to block the
  UI thread on a `ManualResetEventSlim` for up to three seconds while the hook thread installed
  itself; it now returns immediately and reports a late failure through an event, so a slow hook
  cannot hold the first frame. The shortcut-capture hook keeps its two-second wait, because there
  the user has just asked to record a key and a missed first keystroke is worse than the wait.
- **A clean quit folds the WAL back into `gungun.db`.** `WorkspaceRepository.CheckpointAsync()`
  runs `PRAGMA wal_checkpoint(TRUNCATE)` after the note flush on both close and Quit, so the
  folder holds one database file instead of a `.db-wal` a backup might miss.
- **Teardown releases the grain timer and the probe failure handler.** `Dispose()` stopped the
  collapse and agenda timers but left the grain timer running and subscribed; it is stopped and
  unsubscribed with the rest now.
- **Settings persistence has regression tests.** `SettingsStore` takes an optional folder, so the
  suite covers the save/load round-trip, a missing file, an unreadable file falling back to
  defaults, `Normalize()` repairing out-of-range values and hand-edited card lists, and `Reset()`
  keeping the shortcut and the linked calendar. Tests never touch the real profile.
- **Reminders are sealed with DPAPI at rest.** `reminders.json` is replaced by
  `%LOCALAPPDATA%\Gungun\reminders.bin`, written through user-scope DPAPI exactly like
  `calendar-auth.bin`, because a reminder carries the calendar event's subject. A plaintext file
  from an older build is migrated on first launch: the sealed copy is written first, and the
  plaintext one is deleted only after that write succeeded. An unsealable file (another Windows
  account, a corrupt blob) is reported without its contents and treated as "no reminders".
- **Diagnostics no longer record calendar event titles.** Reminder log lines name a reminder by its
  local id instead of its subject, and `AppLogger` now states the rule it is held to: no task
  titles, note text, clipboard contents, event subjects, tokens or keys ever reach `gungun.log`.
- **Every target the app hands to the shell goes through an allowlist.** Only `https`, `mailto`,
  `ms-settings:` and a bare `explorer.exe` are launched; `http`, `file:`, `javascript:`, `shell:`,
  UNC paths and program names are refused and logged instead of executed. The calendar sign-in URL
  is checked against the same list before the browser is opened.
- **The site's PostCSS is pinned to 8.5.34** through an npm override, clearing the XSS and
  source-map file-read advisories in the copy Next.js bundled.
- **The shell's glass backdrop is held live only while the window is on screen.** A composition
  backdrop cannot be committed for a hidden or cloaked window, and the app starts hidden; the brush
  is now built between show and hide and the collapsed pill paints the veil instead.
- Version manifests are 1.1.0: assembly, MSIX identity and the site package.

### Added

- `web/public/support.json`, the single support destination (Ko-fi), served as a static file.

### Removed

- **The site's App Installer feed** (`/api/download/appinstaller`, plus its
  `/downloads/gungun.appinstaller` alias) **and the runtime `/download/windows` resolver.** They
  needed a server and a GitHub API call per download. `/download` is now a 302 to the latest
  `Gungun-Setup.exe` on GitHub Releases, which is what the download buttons already used.
- The route tests and the TypeScript harness that existed only to exercise those two endpoints.

## [1.0.5] - 2026-12-13

### Changed

- **Liquid glass is the look.** A card is no longer a flat rectangle of colour. It is a 1px specular
  rim over a tinted glass fill over a near-black veil, sitting on a frost of whatever is behind the
  shell, with a procedural grain over the top at 3.5%. The active tab is a raised glass thumb and
  slides in from the side you came from on a damped spring instead of swapping instantly.
- **The four cards have four different colours again** - and none of them are the old pastels. Tasks
  are mist blue, the Focus timer warm apricot, the Notepad warm sand and Events muted lavender, all
  at ~22% alpha so the wallpaper still does part of the work. The retired **Paper** palette loads as
  **Glass**; nothing else about a saved workspace changes.
- **Text on glass is pinned, not tuned.** The clarity slider moves two numbers together - the tint
  alpha and the veil alpha - so light ink stays above WCAG AA 4.5:1 over a white, grey or black
  wallpaper at every slider position. Secondary ink is derived from the card it sits on, so it
  recedes exactly as far as AA allows. The test suite enforces both.
- **The countdown keeps its fixed-width digits** and gains a cleaner hierarchy: tabular figures at
  42pt, the session's task above them, letter-spacing tightened to -0.02em on the clock itself. The
  optional dot-matrix face is not shipped: no monospace display face in
  Windows is licensed for us to bundle, so the system's Consolas stays and the retro variant remains
  a documented omission.

### Added

- **Settings › Appearance**, with a live preview stage painted by the same brushes the notch uses:
  **Card surface** (Liquid glass / Solid paper), **Glass clarity**, **Specular outlines** and
  **Pointer catchlight**, next to the five palettes. Every change repaints both windows in the same
  frame, with no restart.
- **A reference optic model**, `Services/Glass/GlassOptic.cs`, and a matching pixel shader,
  `Effects/LiquidGlass.hlsl`: rounded-rect SDF, bevelled normal, chromatic dispersion, Fresnel rim,
  Beer-Lambert absorption and three speculars. [docs/GLASS.md](docs/GLASS.md) documents what runs,
  what is modelled, and why the shader is not in the render path. It is compiled in CI.
- **Procedural paper grain.** The grain is generated from seeded value noise at runtime instead of
  shipped as a texture, so there is no image to license, no asset to lose, and no silent fallback
  when the file is missing.

### Removed

- **The pastel Paper palette.** Five palettes remain: Glass, Graphite, Meadow, Sunset, Midnight.
- **The flat card.** Cards no longer paint a single opaque colour, and the paper-grain texture stays
  gone; the grain is generated now.
## [1.0.4] - 2026-11-29

### Changed

- **The app is called Gungun.** A Hindi word - the sound of humming - and the name the product goes
  forward with. The executable, the installer, the tray, the window titles, the package identity,
  the data folder and the docs all carry it; the hummingbird mark introduced in 1.0.3 is unchanged.
  An existing workspace is moved across on first launch, folder, database and log, so a change of
  name is not a change of workspace.
- **Graphite is the default look.** A fresh install opens on the monochrome palette: near-black
  shell, four graphite cards, light ink and one thread of violet. Paper, Meadow, Sunset and Midnight
  are still there, one click away in Settings › Look.
- **Cards are flat.** The paper-grain overlay and its texture are gone; a card is its palette colour
  and a corner radius, nothing else, which is what lets the dark palettes read cleanly.
- **The countdown reads like a clock,** not a display panel: fixed-width digits, tighter tracking, a
  slightly smaller size, and no dot-matrix styling.

### Added

- **Categories, unlimited.** A task can now be filed under a category: the tag on any task
  row opens a menu with "No category", every category you have, and "New category…". The name rides
  along on the row's meta line. Categories are made, renamed and removed in Settings with no limit.
- **Existing databases upgrade in place.** The category table and the task column are created on
  the next launch without touching a single task.
- **Every palette included.** Paper, Meadow, Sunset, Midnight and Graphite are all available to
  everyone. Nothing in the app requires an account, a licence key or a network round trip.
- **Third-party notices ship with the app.** `THIRD_PARTY_NOTICES.md` sits next to the executable
  and Settings › About › **Licences** shows it in full. The About card links to the source
  repository instead of the storefront.

## [1.0.3] — 2026-11-14

### Added

- **A settings window, behind a gear beside the tabs.** The three tabs are now only about the notch;
  everything that is plumbing moved into its own window: the calendar link (provider, OAuth client
  ID, tenant, connect, disconnect, status), privacy & data (microphone state with a re-check and a
  jump to Windows' mic privacy page, the database state, the data folder), permissions & updates
  (calendar access, notifications, the running version, the latest release), a link to the project
  website, the data folder, and the reset. One window at a time — a second click
  raises the one already open — and it closes with the overlay.
- **Four themes** in Settings › Look: **Paper** (the shipping pastel-on-black look), **Meadow**
  (greener cards, mossy brand), **Sunset** (warm cards, browned ink) and **Midnight** (dark cards
  with light ink). Each is shown with its four card colours as swatches. Picking one repaints the
  notch and the settings window immediately, with no restart, and the choice is remembered.
- The theme is applied from `settings.json` before the first frame, so the overlay never flashes
  one look and then swaps to another on launch.

### Changed

- **Customize is down to what it does best:** General (hover band, pill switch, shortcut), Focus
  (session length, sounds, chime volume, expiry tray) and Customize workspace (card order,
  visibility). The calendar block, the privacy block and the reset button left the card.
- The Customize card's **Look** line now names the current theme and links into Settings.
- The Events card's empty state opens Settings on the calendar section instead of switching to
  Customize with a panel open underneath.
- `settings.json` gains `Theme`. An unknown, empty or hand-edited value is normalized to `paper` on
  load, so the app can never start half-themed; **Reset to default** restores the shipping look
  along with the cards and sounds, while the shortcut, the calendar link and your data stay.
- The README, the site's Customize section and its feature list describe the new split, and the
  site's copy no longer sends people to Customize for the calendar.

### Notes

- `Settings/ThemeIds.cs` holds the four ids without any WinUI types, so `dotnet test` covers the
  normalization rules; `Services/AppTheme.cs` owns the colours and repaints the existing brushes in
  place rather than rebuilding the windows.

### The website, rebuilt around the app

- **Fig. 01 is the workspace itself now.** The hero demo renders the app's real 1000 × 340 surface
  at its own measurements — the 34 px header, four 239 px cards with 13/10 padding and 18 px
  corners, the XAML type scale (13.5 titles, 12 rows, 10.5 chips, 9.5 meta, 48 Consolas countdown)
  and the brushed card colours — and scales as one piece, so its proportions never drift. Tasks,
  the timer, the note, the event bells and the three tabs are all live.
- The story page has the hummingbird's flock, the branches, the drifting leaves, a night palette
  and three densities, so the forest stands back on a phone instead of crowding the type.
- Removed the hero's platform line, the promises ticker, the "Vol. 01 / The workspace" label and
  the bird caption: decoration that repeated what the cards already say. The footer now carries
  the app mark beside the wordmark, like the masthead.
- The dark palette's accent ink is darker, so links and step numerals stay legible on cream.

### Download and API hardening

- The setup-exe redirect (`/download/windows`) was an unauthenticated GitHub API call per request.
  It now has its own per-client budget and a 30-second resolved-asset cache, so a loop against the
  button cannot drain the quota the installer feed also needs.
- Release tags are escaped before they reach the feed's HTML status pages.
- The feed rate limiter keys on `x-vercel-forwarded-for` and the rightmost forwarded hop, so a
  proxy in front of the site cannot turn the per-client budget into a client-chosen one.

### Notes

- 1.0.2 was stamped in the project and superseded before a release was cut, so this is the first
  published build that carries the settings window and the four themes.

## [1.0.1] — 2026-11-13

### Fixed

- **The overlay stays above other apps.** It was pinned to the top of the z-order once at launch,
  and the window calls WinUI makes when the overlay shows, moves or activates could drop it back
  into the normal band — so the notch strip ended up behind whatever was open. Every z-order
  request is now rewritten to keep Gungun on top, and a resize re-pins it, which also covers DPI
  changes, moving between displays, and collapse/expand. Measured over a maximised window, the
  overlay used to sit below it and now sits above it.
- **The `.appinstaller` feed reports its own version.** The feed's `Version` attribute was fixed at
  `1.0.0.0` regardless of the package, and Windows compares that attribute to tell one feed from
  the next; it now follows the package identity (`1.0.1.0` for this release).

### Changed

- The site's download button links straight at the version-less release asset
  `releases/latest/download/Gungun-Setup.exe`, so it needs no GitHub API call, no environment
  variable and no redeploy to keep working.
- The install guide no longer sends people to a domain the project does not own, checks the
  published SHA-256 instead of a package signer that only exists for MSIX installs, and says
  plainly that an update is a newer setup run over the top rather than a silent background update.
- Site canonical, Open Graph and sitemap URLs follow the domain the project actually serves.

### Release tooling

- CI restores before building the MSIX; a clean checkout has no `obj/project.assets.json` and the
  build failed with `NETSDK1004`.
- The signature is verified by signer identity rather than chain status, because a fresh runner has
  never trusted this self-signed certificate and reports `UnknownError` for a correctly signed
  package.
- The NSIS download uses `curl` with a ZIP magic-byte check, so a blocked mirror fails with a
  readable message instead of an unformatted exception.
- CI builds the setup exe and the portable zip alongside the MSIX and refreshes the version-less
  alias asset on every tag, so the download can never lag the release.

## [1.0.0] — 2026-11-13

First release.

- Offline Windows workspace overlay: tasks, an ephemeral note, insights, a focus timer,
  reminders, and an optional calendar link (Google or Microsoft), with all data in SQLite under
  `%LOCALAPPDATA%\Gungun`.
- Three ways to install: a per-user **setup exe** that needs no administrator rights and no
  certificate, a **portable zip**, and a **signed MSIX** with an `.appinstaller` feed for
  automatic updates.
- The MSIX is signed with a self-signed certificate (`CN=Gungun`), so Windows shows a "Windows
  protected your PC" prompt on first run; the setup exe is not code-signed at all. Every asset
  ships with a `.sha256` sidecar.
- The website moved into the `web/` Next app: landing page, install walk-through, privacy and
  licence pages, and the routes that serve the MSIX feed and the download redirect.

[1.0.3]: https://github.com/b4b6u/Gungun/releases/tag/v1.0.3
[1.0.1]: https://github.com/b4b6u/Gungun/releases/tag/v1.0.1
[1.0.0]: https://github.com/b4b6u/Gungun/releases/tag/v1.0.0
