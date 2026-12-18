# Gungun

A native Windows productivity overlay that lives at the top edge of the screen. It ships as a
background agent with no primary window: hover the top-centre notch or press **Alt + N** and a
dark shell slides down holding four cards — **Tasks**, **Focus timer**, **Notepad** and
**Events** — plus **Insights** and **Customize** views in the header and a **gear** beside them for
settings. The open chord is rebindable, the look is one of five palettes, and the Events card can
show one linked calendar — Google or Microsoft — whose events can carry a reminder tray of their own.

The shipped look is liquid glass: a near-black shell that frosts the desktop behind it, four tinted
glass cards with a lit top edge, and a procedural grain that keeps a card from reading as flat
plastic. Solid paper - opaque cards, heavier grain - and four more palettes sit one click away in
Settings › Appearance.

The mascot is the round navy bird from the logo — cream face, pink cheek, swept wing — on an
orange tile.
Built with C#, .NET 8, WinUI 3 and the Windows App SDK. No Electron, no MAUI, no web view.

![Expanded workspace](docs/gungun-expanded.png)

## Local by design

Gungun runs entirely on the device: the workspace lives in an encrypted SQLite file under
`%LOCALAPPDATA%\Gungun`, and there is no account, no telemetry and no server of ours. The only
network connections are the ones you start yourself by linking a calendar — Google Calendar or
Microsoft Graph, over their OAuth endpoints — plus the single GitHub Releases check the updater
makes when you ask for it or when Automatic mode's six-hour timer is due.

The published download is a per-user **Gungun-Setup.exe** installer with a portable zip. The
installer is code signed through the free SignPath Foundation programme once its application is
approved; the full policy is in [`docs/CODE_SIGNING.md`](docs/CODE_SIGNING.md). The portable zip is
not signed and relies on its SHA-256 sidecar. The MSIX remains an optional packaged build, signed
with **your own** certificate on your own machine (local steps in [`docs/SIGNING.md`](docs/SIGNING.md)).
The offline release checklist is in [`docs/RELEASE-DRY-RUN.md`](docs/RELEASE-DRY-RUN.md).

## Optional encrypted Cloud Sync and backup

Gungun stays local-first. Cloud Sync is optional and writes an encrypted snapshot to a folder you
choose, such as OneDrive, Dropbox or a USB drive. There is no Gungun-operated sync service or
server. Automatic backup on exit can write a separate encrypted backup to the same folder. Nothing
is uploaded unless you choose the folder and passphrase.

## Website

The landing page, the install guide and the legal pages are one Next.js app in `web/` — nothing
else in the repository is served. `web/app/page.tsx` is the landing page (workspace tour, the three
ways in, calendar, customize, insights, local-first facts, install), `web/app/download-steps/page.tsx`
explains the Windows SmartScreen prompt before the download, and `web/app/privacy` +
`web/app/licence` are the legal pages, in the same header and footer as everything else.
The site is a pure static export - `next build` writes `out/`, which is what gets deployed - so no
signed MSIX and no installer file is committed here. The download links point straight at the
latest `Gungun-Setup.exe` on GitHub Releases.

`web/public/support.json` is a static public endpoint the site publishes for community supporters —
the Ko-fi link in one place, so it can be linked to without hard-coding it into a page. It is part
of the website only: the desktop app has no code that fetches, polls or reads it.

```bash
cd web
npm install
npm run dev     # http://localhost:3000
npm run build   # static export into web/out
```

Production is <https://getgungun.pages.dev>, a Cloudflare Pages project whose build command is
`npm run build` in `web/` and whose output directory is `web/out`. A push to `main` deploys the
site; there is no build step at the repository root and no server code in the deployment. The
security headers live in `web/public/_headers` and the `/download` → latest release redirects in
`web/public/_redirects` — both are copied into `out/` verbatim, because a static export cannot run
Next.js `headers()`, `redirects()` or `rewrites()`.

The canonical host is written once, as `SITE_URL` in `web/lib/site.ts` (read from the `SITE_URL`
environment variable at build time, falling back to the Pages project). `metadataBase`, every
canonical, `robots.txt` and `sitemap.xml` all read it, so a domain change is one edit. Each page's
title, description, canonical and link-preview card come from `web/lib/metadata.ts`
(`pageMetadata()`), and `npm run build` finishes with `web/scripts/verify-metadata.mjs`, which fails
the export if any page is missing `og:image`, `twitter:image` or `twitter:card`.

Screenshots in `web/public/docs/` are copies of `docs/*.png`; recopy them after re-shooting the app.
The favicon set, the PWA icons, `manifest.webmanifest` and the link-preview card live in
`web/public/` and are generated from `docs/logo-source.png`. `docs/og-card.html` is the 1200 × 630
card; re-render it after changing the copy, writing straight into the app under a **new dated file
name** and pointing `OG_IMAGE` in `web/lib/site.ts` at it — Facebook, X and LinkedIn cache an image
by URL for weeks, so overwriting the old path leaves the old card showing:

```bash
msedge --headless=new --window-size=1200,630 --force-device-scale-factor=1 \
  --screenshot=web/public/og-image-2027-01.png docs/og-card.html
```

---

## Setup installer and portable zip

```powershell
.\scripts\package-installer.ps1
```

Publishes the same self-contained build, compresses it to `dist\Gungun-<version>-win-x64.zip` and
compiles `dist\Gungun-Setup-<version>.exe` from `installer\gungun.nsi`. It also writes the
version-less portable alias `dist\Gungun-Portable.zip` (the site links to
`releases/latest/download/Gungun-Portable.zip`) and SHA-256 sidecars for both the setup and the
zip. The portable zip unpacks and runs `Gungun.exe` with no installer. The setup installs per user
to `%LOCALAPPDATA%\Programs\Gungun`, with desktop and Start-menu shortcuts and an uninstaller — no
administrator rights. The setup is code signed through the SignPath Foundation policy
([`docs/CODE_SIGNING.md`](docs/CODE_SIGNING.md)); the portable zip is not signed and relies on its
SHA-256 sidecar. `makensis.exe` is expected in `build\nsis\` (the portable NSIS zip) or on `PATH`; the
script accepts `-MakensisPath`.

The setup is silent-capable: `/S` installs with no UI, and `/S /RELAUNCH` closes a running copy
politely, waits, force-kills only if it has not exited, replaces the folder and starts the new build
again. The app's data in `%LOCALAPPDATA%\Gungun` is
never part of `$INSTDIR` and is never touched by either the installer or the uninstaller.

The MSIX above remains the local packaged build, but it only installs where its own certificate is
trusted ([`docs/SIGNING.md`](docs/SIGNING.md)), so it is not the default download. Published
Windows setup installers follow the [code signing policy](docs/CODE_SIGNING.md). The App Installer
feed the site used to serve is gone with the static export.

## Distribution and updates

Gungun is distributed as a standalone Windows installer via GitHub Releases. The app can check that
page for a newer build, but only in one place and on one schedule:

- **Settings → Permissions & updates** shows the version you are on, the update mode, the status of
the last check and a **Check for updates** button. Nothing is ever shown over the notch or from the
tray.
- **Manual** (the shipping default) looks only when you open Settings or press the button; the button
  skips the cooldown.
- **Automatic** looks in the background at most once every six hours — the stamp lives in
  `settings.json`, so restarting does not reset it — downloads a newer installer quietly, and
  installs it on the next clean quit.

The check is one HTTPS request to `api.github.com/repos/b4b6u/gungun/releases/latest`. A download is
refused unless it comes from GitHub over HTTPS, and the installer is hashed before it can run: the
release's `SHA256SUMS` (or `.sha256`) sidecar must match, or the file is deleted and the update
fails. A verified installer is started as `Gungun-Setup.exe /S /RELAUNCH` — the silent path that
closes the app, swaps the files and starts the new build (see `installer/gungun.nsi`).

Each release publishes the installer's SHA-256 beside it, so the download can be verified before it
is run:

```powershell
Get-FileHash .\Gungun-Setup.exe -Algorithm SHA256
```

`%LOCALAPPDATA%\Gungun` is not part of the install folder, so running a newer setup keeps tasks,
notes and settings; the uninstaller does not delete them either.

## Requirements

| Item | Version |
| --- | --- |
| Windows | 10 (19041) or later; 11 recommended for Mica |
| .NET SDK | 8.0 or later (`dotnet --version`) |
| Windows App SDK | shipped **self-contained** in the output, nothing to install |

## Build and run

```bash
dotnet build Gungun/Gungun.csproj -c Debug
Gungun/bin/Debug/net8.0-windows10.0.19041.0/win-x64/Gungun.exe
```

The app starts hidden. Bring it up with:

- **Alt + N** — toggle the workspace (change it in Customize → General)
- move the pointer to the **top-centre 240 x 6 px band** — hover expands it
- clicking the **pill** also expands it (the pill itself can be switched off)

## Packaging an MSIX

```powershell
.\scripts\package-msix.ps1
```

The script builds one **self-contained** package — the .NET runtime and the Windows App SDK travel
inside it, so the target machine needs nothing pre-installed — signs it with a local code-signing
certificate, checks the signature and prints the SHA-256. The result is
dist\Gungun-<version>-x64.msix.

```powershell
Add-AppxPackage -Path .\dist\Gungun-1.0.1-x64.msix
```

Windows lists Gungun in the Start menu, and the first launch drops **Gungun.lnk** on the desktop
pointing at the app's AUMID with the package icon. An MSIX cannot run an install script, so the
shortcut is created by the app itself. Remove the app with:

```powershell
Get-AppxPackage Gungun.Desktop | Remove-AppxPackage
```

An MSIX must be signed or Windows refuses to install it, so the script needs a certificate: it uses
`CN=Gungun` from `Cert:\CurrentUser\My` by default, or `-Thumbprint` / `-PfxPath`. A self-signed
certificate also has to be trusted machine-wide in `Cert:\LocalMachine\TrustedPeople` (one elevated
import, only for packages you build yourself). Certificate options and verification are in
[docs/SIGNING.md](docs/SIGNING.md). Never commit a `.pfx`.

## Publishing a loose folder

```powershell
dotnet publish Gungun/Gungun.csproj -p:PublishProfile=win-x64
.\scripts\sign-release.ps1 -PfxPath .\gungun-signing.pfx -Zip
```

The profile writes a **self-contained** folder to `Gungun/bin/publish/win-x64` for running without
installing anything — handy while developing. It is not the release artifact; the MSIX above is.

## Controls

| Action | Result |
| --- | --- |
| `Alt + N` | Show / collapse the workspace (rebindable in Customize → General) |
| Hover top-centre band | Expands (global low-level mouse hook); switchable off |
| "Snooze 5 min" / "✓ Okay" on a reminder tray | Re-arms the reminder five minutes later / dismisses it |
| `Esc` | Collapse back to the pill |
| Click a text field | The only time the window takes focus; type freely |
| `Enter` in "Add a task" | Creates the task in SQLite |
| `Ctrl + Enter` in Notepad | Promotes the caret's line into a task, removes it from the note |
| Ring on a task row | Toggle completion (persisted, re-sorted) |
| "Set time" | 15 / 25 / 45 / 50 minute focus sessions |
| Chevron (top right) | Collapse |
| Power (top right) | Flush the note and quit |
| Microphone (Tasks footer / Notepad footer) | Focuses that field and starts Windows Voice Typing (`Win`+`H`), so speech is transcribed straight into the input by the OS. Dictating again appends at the caret; pressing `Win`+`H` or the bar's stop button ends the session |

The note auto-saves 700 ms after typing stops, and is flushed synchronously on exit.

## Views

**Workspace** — the four cards, laid out in the order and visibility chosen in Customize.
The **Tasks** card keeps its own chosen day: the date arrows move that day, **To do** and
**Completed** show that day's open and finished tasks, and new tasks and Notepad promotions
belong to the chosen day. The Week board keeps separate week arrows and shows each open dated
task in its day column; old undated tasks stay in the Week Inbox.

**Insights** — two cards over the last seven days, compared with the seven before. The sage card
leads with the momentum headline and the hero count of tasks completed, then the focus time and
active-day footer. The lilac card is a native bar chart (no charting library): a Tasks/Focus pill
toggle, the window's date range, hairline grid lines, light "planned" caps behind near-black bars,
and the legend along the bottom. Both series come from SQLite — `Tasks.CompletedAt` and
`FocusSessions` — and are recomputed every time the tab opens.

**Customize** — three cards, all of them about the notch itself. **General** (mint) holds how the notch opens: a **Hover** switch
for the top-centre band, a **Notch pill** switch (off hides the collapsed pill entirely, so Gungun
is reachable only by the shortcut or the top edge), and the editable **Open shortcut** (click it,
press the chord you want, Esc cancels). **Focus** (lilac) holds the default timer, session
duration, two independent sound switches — **Completion sound** (the bird call at 00:00) and
**Reminder sound** (a due calendar event) — chime volume (0–100% in 10% steps; 0% is silent for
both) and the **Expiry tray** switch that decides whether 00:00 may drop the notification tray.
**Customize workspace** (sky) holds per-card visibility toggles and drag-to-reorder, plus the
**Look** line that names the current theme and links straight into Settings. The header tabs sit
top-right, with the gear beside them.

**Settings** — a separate window opened by the **gear** to the right of the three tabs (or by the
Events card's empty state, which lands on the calendar section). Everything that is plumbing rather
than everyday work lives here, in five cards:

- **Linked calendar** — the provider chips, the OAuth client ID (and Microsoft tenant), **Connect**,
  **Disconnect**, and the status line. Linking here updates the Events card without a restart.
- **Privacy & data** — the microphone state with a **Check** button and a jump to Windows' mic
  privacy page; the database state and a **Show folder** button; the reminder that notes and tasks
  are sealed with SQLCipher and that `db.key` travels with the folder.
- **Permissions & updates** — calendar access, notifications, the version, the update mode
  (**Manual** or **Automatic**), **Check for updates**, and **Download update** / **Install update**
  when a newer release exists. This card is the only place updates are ever mentioned.
- **Appearance** — a live preview stage over a deliberately loud backdrop, painted with the same
  brushes the notch uses, then:
  - **Card surface** — **Liquid glass** (the shipped look: frosted translucent cards, a 1px specular
    rim, tinted glass fills) or **Solid paper** (opaque cards, a heavier procedural grain).
  - **Glass clarity** — how much wallpaper shows through the cards, from clear to tinted. The ink is
    pinned to WCAG AA at both ends of the slider, over any wallpaper.
  - **Specular outlines** — the 1px lit rim on every card and on the active tab.
  - **Pointer catchlight** — whether the key light follows the cursor. Off means the glass is
    completely idle: no frame loop is attached while the pointer is still.
  - **Palette** — five palettes, each with its four card colours as swatches: **Glass** (the shipped
    look: sage green, soft lavender, warm pale yellow and soft sky blue on a near-black shell),
    **Graphite** (grey on grey), **Meadow** (greener), **Sunset** (warm) and **Midnight** (dark
    cards, light ink, for a dim room). Choosing one repaints both windows immediately and is
    remembered.
- **About** — the source link (`github.com/b4b6u/Gungun`), **Licences** (the third-party notices
  shipped with the app), the data folder, and **Reset to default** (cards, focus, sounds, pill and
  theme return to how they ship; the shortcut, the calendar link and your data are kept).

All of it persists to `settings.json`. The theme is applied before the first frame, so the overlay
never flashes the wrong colours on launch.

**Focus expiry** — when the countdown reaches 00:00 the bird chime plays, unless **Completion
sound** is off, and the compact
`TimerExpiryTray` drops down only if the workspace is closed (folded to the pill or parked in the
background). It shows the hummingbird mark, the task the session was for, the time it finished, and
two actions: an **Extend** pill with three toggleable chips — **5 min**, **10 min**, **15 min** — where
the active one is the amount the last extend used (remembered in `settings.json`), plus **✓ Done**.
Clicking a chip adds that many minutes, resumes the countdown, and silences the chime; Done
completes that task, resets the countdown, and silences the chime. With the workspace open, or with
the Expiry tray switch off in Customize, nothing is shown or moved —the session simply ends on the timer card. The tray never gates the sound; the **Completion
sound** switch does.

![Customize: five palettes and two card surfaces](docs/gungun-customize.png)
![Focus expiry tray](docs/tray-closed.png)

### Calendar reminders

The Events card lists today's linked events, each with a bell. Ringing one asks when to be
reminded, then `ReminderScheduler` holds the time in
`%LOCALAPPDATA%\Gungun\reminders.bin` — DPAPI-sealed, because a reminder carries the event's
subject — and polls it every 15 s. A due reminder drops the *same*
tray as focus expiry — black 24-radius shell, no border, hummingbird mark, the event title and a
muted `Reminder · 8:15 PM` line — but with **Snooze 5 min**, which re-arms it five minutes later,
and **✓ Okay**, which dismisses it. Its ring is gated by **Reminder sound**, independently of the
focus chime, and the tray still appears when that switch is off. Reminders ignore the Expiry tray
switch and replace a focus tray that is already showing; afterwards the workspace returns to
whatever state it was in before.

### Focus chime

The expiry sound is Gungun's own asset rather than a system tone. Drop the file in and rebuild —
nothing else needs to change:

| | |
| --- | --- |
| Folder | `Gungun/Assets/` |
| File name | `bird-sound.wav` (preferred), or `bird-sound.mp3` / `bird-sound.m4a` |
| Format | WAV PCM 16-bit 44.1 kHz, mono or stereo, ~1–3 s; MP3 and M4A are also accepted |
| Build action | `Content` + *Copy to Output Directory* = `PreserveNewest` — already declared in `Gungun.csproj` for `Assets\*.wav`, `Assets\*.mp3` and `Assets\*.m4a` |

`Services/CompletionChime.cs` plays it with `Windows.Media.Playback.MediaPlayer`
(`AudioCategory = Alerts`, rewound to position 0 on every expiry) and is invoked from the focus
timer's `SessionCompleted` event, so it fires whether the workspace is open, collapsed to the pill,
or hidden. Until the file exists the app logs one hint and falls back to the system alert tone, so
the end of a session is never silent.

This is the only completion signal. `FocusTimerService` deliberately plays no tone of its own, so
00:00 can never produce two sounds; the **Completion sound** switch and the volume are the only
two things that silence it.

Calendar reminders reuse the same file and volume through a second switch, **Reminder sound**, so
the timer and the meeting alert can be muted independently.

## Architecture

```
Gungun/
├─ App.xaml(.cs)                  App lifecycle: single instance, hidden start, legacy data move
├─ MainWindow.xaml(.cs)           Overlay state machine (hidden → pill → workspace) + UI handlers
├─ Assets/                        Hummingbird brand assets (tiles, splash, ICO, header mark)
├─ Windows/
│  ├─ OverlayWindowController.cs  Presenter, chrome, taskbar/Alt-Tab, always-on-top, DWM polish
│  ├─ WindowGeometryService.cs    Top-centre anchoring in physical pixels, display/DPI changes
│  ├─ FocusGate.cs                WS_EX_NOACTIVATE ownership; explicit text-entry opt-in
│  └─ WindowMessageRouter.cs      SetWindowSubclass: WM_HOTKEY, WM_MOUSEACTIVATE, WM_DPICHANGED,
│                                 WM_DISPLAYCHANGE, WM_SETTINGCHANGE, Esc
├─ Interop/
│  ├─ NativeMethods.cs            Every user32/kernel32/comctl32/dwmapi entry point
│  ├─ DataProtection.cs           DPAPI protect/unprotect for the calendar tokens
│  └─ WindowStyle.cs              Verified Get/SetWindowLongPtr helpers
├─ Hooks/
│  ├─ GlobalHotKeyService.cs      RegisterHotKey for the open chord, re-registered on change
│  ├─ KeyboardCaptureService.cs   WH_KEYBOARD_LL chord capture, modifiers tracked per event
│  └─ PointerProbeService.cs      WH_MOUSE_LL on its own thread + message loop
├─ Data/
│  ├─ GungunDbContext.cs          EF Core + SQLite model (Tasks, Notes)
│  ├─ WorkspaceRepository.cs      Short-lived contexts per operation, error wrapping
│  └─ Entities/                   WorkspaceTask, EphemeralNote, FocusSession
├─ Settings/
│  ├─ WorkspaceSettings.cs        Card order/visibility, focus defaults, theme (settings.json)
│  └─ ThemeIds.cs                 The five theme ids, WinUI-free so the tests can cover them
├─ Services/
│  ├─ FocusTimerService.cs        Deadline-based countdown, PowerModeChanged pause, extend, no audio
│  ├─ CompletionChime.cs          The one completion signal: bird call at 00:00 (state-free)
│  ├─ ReminderScheduler.cs        Per-event reminders in reminders.bin (DPAPI), 15 s poll, snooze
│  ├─ Calendar/
│  │  ├─ CalendarOAuth.cs         OAuth 2.0 + PKCE, loopback redirect, token refresh
│  │  ├─ OAuthLoopbackListener.cs Raw TcpListener on 127.0.0.1, no URL ACL needed
│  │  ├─ CalendarTokenStore.cs    DPAPI-encrypted token record (calendar-auth.bin)
│  │  └─ LinkedCalendarService.cs Google calendarView / Microsoft Graph, today only
│  ├─ AppTheme.cs                 The five palettes; repaints the brushes in place
│  └─ AppLogger.cs                %LOCALAPPDATA%\Gungun\gungun.log
├─ ViewModels/                    ObservableCollection state, TaskRow, CalendarEventRow, insights
├─ SettingsWindow.xaml            The settings window: calendar, privacy, updates, look, reset
└─ Styles/Theme.xaml              Shell, card palettes, typography, control styles
```

### Window behaviour (Win32 layer)

- `AppWindow.IsShownInSwitchers = false` + `WS_EX_TOOLWINDOW` → no taskbar entry, no Alt-Tab.
- `OverlappedPresenter.SetBorderAndTitleBar(false, false)`, not minimizable/maximizable/resizable.
- `IsAlwaysOnTop = true`, `SetWindowPos(HWND_TOPMOST)` on every show and resize, **and** a
  `WM_WINDOWPOSCHANGING` hook that rewrites any z-order request to `HWND_TOPMOST`. Setting the
  band once is not enough: showing the window, moving it and the presenter's activation
  bookkeeping each issue their own `SetWindowPos`, and one of them dropping the window into the
  normal band is what left the overlay behind other apps.
- `WS_EX_NOACTIVATE` is applied with `GetWindowLongPtr`/`SetWindowLongPtr`. `WM_MOUSEACTIVATE`
  returns `MA_NOACTIVATE`, so clicking cards, buttons and task rows never touches the foreground
  window. Clicking a text field is the one explicit opt-in: the window drops the style, calls
  `SetForegroundWindow`, and restores the style the moment it deactivates.
- Geometry: `X = workArea.X + (workArea.Width - width) / 2`, `Y = workArea.Y` in physical pixels,
  recomputed on `WM_DPICHANGED`, `WM_DISPLAYCHANGE` and `WM_SETTINGCHANGE`.

### Data

SQLite database at `%LOCALAPPDATA%\Gungun\gungun.db`, created on first run via
`Database.EnsureCreatedAsync()`. Schema changes are logged, never fatal — a broken database
surfaces a banner instead of killing the overlay. On the first launch after the rebrand, an
existing `%LOCALAPPDATA%\TopSpace` folder is moved to `%LOCALAPPDATA%\Gungun` and `canopy.db` /
`canopy.log` are renamed, so no tasks or notes are lost.

`WorkspaceTask` carries `Id`, `Title`, `IsCompleted`, `CreatedAt`, `Deadline?`.
`EphemeralNote` is a single row (fixed id) with `Content` and `LastEdited`.

Reminder times are the one piece of per-event state outside SQLite: `reminders.json` next to the
database keeps `{ id, title, fireAt, notified }` for every event that asked for one. It is plain
text, and the title it holds is the calendar event's subject — treat the file as personal if your
event names are. Everything else of value lives in the encrypted database.

### Calendar

Gungun links **one** calendar at a time — Google Calendar or Microsoft Calendar — through OAuth 2.0
authorization code + PKCE. The General card takes a **Desktop app** OAuth client ID (plus the tenant
for Microsoft, `common` by default); **Connect** opens the browser and catches the redirect on a
loopback listener at `http://127.0.0.1:{port}/oauth`, so no URL ACL or elevation is needed. Access
and refresh tokens are encrypted with DPAPI for the current user in
`%LOCALAPPDATA%\Gungun\calendar-auth.bin` and never logged; the client ID and tenant live in
`settings.json`. Google is read through `calendarView` on `primary`, Microsoft through Graph
`me/calendarView`, both narrowed to today, and the access token refreshes itself when it expires.
Linking a second provider replaces the first, so the Events card always speaks for one calendar.
Nothing is fetched until a client ID is supplied — the link panel is the only place that asks for
one.

#### Registering a client

Gungun is a public client: PKCE only, no client secret. It listens on
`http://127.0.0.1:{port}/` with a fresh random port per attempt, and closes the listener as soon as
the code arrives.

| Provider | Console | Steps |
| --- | --- | --- |
| Google | Google Cloud console → APIs & Services → Credentials | Enable the **Google Calendar API**, create an **OAuth client ID → Desktop app**, paste the client ID. Desktop clients accept any loopback port, so no redirect URI has to be added. While the consent screen is in **Testing**, list your account under **Test users** (or publish the app). |
| Microsoft | Entra admin center → App registrations | Register an app, add the **Mobile and desktop applications** platform with `http://127.0.0.1` as a redirect URI, grant the delegated **Calendars.Read** permission, and paste the Application (client) ID. The portal refuses an `http` loopback that includes a port; add `http://127.0.0.1` through the app registration manifest instead — Entra then ignores the port. The tenant box takes `common`, a tenant id or a domain. |

The client ID and tenant are the only calendar values in `settings.json`; tokens stay in the
DPAPI blob.

## Brand assets

All icons derive from a single 2048 px master (`docs/logo-source.png`) and live in
`Gungun/Assets`. The generator crops the orange tile out of the master and keys the surround with
an anti-aliased rounded mask, so the artwork itself is never redrawn. Replace the master and rerun
the generator to refresh every size. Assets are copied next to the executable, so
`ms-appx:///Assets/gungun-mark.png` resolves in the unpackaged build too.

| File | Size (px) | Used by |
| --- | --- | --- |
| `gungun-mark.png` (+ `.scale-100/200/400`) | 96 / 192 / 384 | pill (20 px) and expanded header (30 px) `<Image>` |
| `Square44x44Logo.png` (+ `.scale-100/200/400`) | 44 / 88 / 176 | manifest `Square44x44Logo` |
| `Square44x44Logo.targetsize-{16,24,32,48,256}` (+ `_altform-unplated`) | 16–256 | taskbar / shell, transparent bird |
| `Square150x150Logo.png` (+ `.scale-100/200/400`) | 150 / 300 / 600 | manifest `Square150x150Logo` |
| `Wide310x150Logo.png` (+ `.scale-100/200/400`) | 310x150, 620x300, 1240x600 | manifest `Wide310x150Logo` |
| `StoreLogo.png` (+ `.scale-100/200/400`) | 50 / 100 / 200 | manifest `Logo` |
| `SplashScreen.png` (+ `.scale-100/200/400`) | 620x300, 1240x600, 2480x1200 | manifest `SplashScreen` |
| `LockScreenLogo.scale-100/200/400` | 24 / 48 / 96 | manifest lock screen |
| `gungun.ico` | 16, 24, 32, 48, 64, 128, 256 | `ApplicationIcon` (exe, Task Manager, Explorer) |
| `gungun-tray.ico` | 16, 20, 24, 32, 48 | reserved for a shell/tray icon |

Gungun itself has no notification-area icon: it is reachable through **Alt + N** and the hover
band. `gungun-tray.ico` exists so that adding `Shell_NotifyIcon` later needs no new artwork — point
`NOTIFYICONDATA.hIcon` at it.

## Design

A near-black shell, four tinted glass cards, one thread of colour: the notch is the object, the
cards are the work. Cards are laid out horizontally so the whole workspace fits in a 1000 x 340 DIP
strip that never covers the app you are working in. Every colour comes from the active palette in
`Services/AppTheme.cs`, so the same layout repaints in five moods without a second set of styles.

A card is built four layers deep, top to bottom: a 1px specular rim, a tinted glass fill (a
four-stop gradient: bright top edge, body, body, a faint bounce off the bottom), a near-black veil
that keeps light ink legible over any wallpaper, and a procedural grain at 3.5%. **Solid paper**
drops the frost and the veil, makes the fill opaque and doubles the grain to 7.5%.

| Card | Glass (shipped) | Graphite |
| --- | --- | --- |
| Tasks | `#9CC3A6` sage green | `#2F3A38` |
| Focus timer | `#B8A9E0` soft lavender | `#3E3442` |
| Notepad | `#DFDC7A` warm pale yellow | `#453C24` |
| Events / Customize / Today's shape | `#9CC1DF` soft sky blue | `#2C3545` |

In the shipping Glass palette the four cards carry their opaque hexes in Liquid mode; the frosted
shell backdrop, specular rim and catchlight still keep them reading as glass rather than flat paper.
See
[`docs/GLASS.md`](docs/GLASS.md) for the optic model, the shader, and the one part of it Windows
will not let anyone run.

Legibility is not left to taste. `GlassOptic` maps the clarity slider to a tint alpha and a veil
alpha, and the test suite fails the build if light ink `#F5F5F7` drops below WCAG AA 4.5:1 against
any of the four tints at any clarity over a pure-white, mid-grey or black backdrop. Secondary ink is
*derived* from the card it sits on rather than fixed, so it recedes as far as AA allows and no
further.

- Tasks: chips for open/completed, single-line rows with ring checkbox and dashed `2,2` dividers.
- Focus timer: headline shows the task you are focusing on; the countdown is fixed-width numerals
  with tight tracking, so the digits never shuffle sideways between minutes and seconds.
- Notepad: word count and save state, dictation in the footer.
- Events: today's agenda; every row carries a reminder bell, and an unlinked calendar shows the
  link empty state.
- Insights: a momentum card beside a chart card, activity bars over faint planned caps.
- Customize: three cards — General, Focus, workspace — with toggle switches and input fields.
- Settings: the same card palette on the black shell, one card per section, with the theme
  swatches drawn in the Look card.

### Themes

The shipped palette is **Glass**: near-black shell, the four hexes above, dark ink, and a single
violet thread for progress and brand. Four more are offered in Settings › Appearance: **Graphite**
(grey on grey), **Meadow** (greener cards, mossy brand), **Sunset** (warm cards, browned ink) and
**Midnight** (dark cards with light ink for a dim room). The pastel **Paper** set that shipped
through 1.0.4 is retired; a `settings.json` that still names it loads as Glass. A palette is a
table of colours in `Services/AppTheme.cs`; applying one mutates the `SolidColorBrush` instances that
`Styles/Theme.xaml` already handed to every control, so both windows repaint without being rebuilt
and without a restart. The id is stored in `settings.json` as `Theme` and is normalized against
`Settings/ThemeIds.cs` on load, so a hand-edited or unknown value falls back to Graphite instead of
leaving the app half-themed.

Expansion animates `WorkspaceSurface.Height` 0 → 340 and its opacity with WinUI storyboards
(`DoubleAnimation`, `EnableDependentAnimation` for height); collapse runs the reverse and only
then shrinks the window back to a 200 x 30 pill.

## Troubleshooting

- **Log file**: `%LOCALAPPDATA%\Gungun\gungun.log`
- **Alt+N does nothing**: another app may own the gesture — rebind it in Customize → General. If the
  new chord is taken too, Gungun keeps the previous one and the banner reports the Win32 error.
- **Nothing appears on hover**: the top-centre band is 240 x 6 px at the very top of the work area;
  move the pointer to the physical top edge.
- **No pill after collapsing**: the **Notch pill** switch in Customize → General may be off; with it
  off the overlay is fully hidden between uses and only the shortcut or the hover band opens it.
- **No events**: link a calendar from the gear → **Linked calendar** (or the Events card's empty
  state, which opens the same section) with a Desktop-app OAuth client ID; only one provider
  can be linked at a time.
- **The colours are wrong / no glass**: Settings › Appearance › **Solid paper** for opaque cards, or
  **Glass clarity** to taste, or **Reset to default**. A theme id that is not one of the five falls
  back to Glass on the next launch. If the cards render as flat black, the backdrop brush is
  unavailable on this display adapter and the veil is all that is showing - the fallback is
  deliberate, and `%LOCALAPPDATA%\Gungun\gungun.log` records it.
- **Microphone does nothing**: the button hands off to Windows Voice Typing, so the feature must
  be enabled once in Windows itself. Focus a text field and press `Win`+`H`: the first run shows a
  Microsoft Speech Services notice — accept it, then pick a language and check the microphone under
  Settings › Time & language › Speech. Windows also needs mic consent under Settings › Privacy ›
  Microphone. `%LOCALAPPDATA%\Gungun\gungun.log` records `Voice typing input synthesis sent N of N`
  when the chord was accepted, which separates an app problem from a Windows setup problem.
  (The WinRT `SpeechRecognizer` cannot be used here: it requires MSIX package identity and the
  online-speech consent that Gungun, an unpackaged app, does not have.)
- **Timer font**: the countdown uses the system's fixed-width face (Consolas). To change it, point
  `GungunTimerFontFamily` in `Styles/Theme.xaml` at a family the machine already has; a bundled
  `.ttf` would also have to be copied to the output folder.
