## [1.0.2] - 2026-12-28

### New Features
- **Encrypted Cloud Sync (optional):** sync your encrypted workspace through any shared folder you choose (e.g., OneDrive, Dropbox, Google Drive, or a local network share). Snapshots compare rows against the last synced copy rather than trusting device clocks, and merge tasks, notes, and journal days field by field.
- **Sync conflict resolution:** when both devices edit the same field, your local copy stays safe and Settings › Cloud Sync shows a conflict list with **Keep this PC** and **Use other device** actions. Shared snapshots are not overwritten until conflicts are resolved.
- **Preference sync:** theme, accent, card layout, focus timer length, sounds, language, and other synced preferences travel with the encrypted snapshot.
- **Background sync & status:** when auto-sync is enabled, Gungun syncs on startup and every five minutes while open, displaying the last sync time and any error in Settings.
- **Change passphrase:** re-encrypt the shared sync file and any cloud conflict copies with a new passphrase and update the remembered passphrase in one step.
- **Focus timer presets and custom durations:** the timer's Set time menu keeps 15, 25, 45, and 50 minute presets plus a **Custom** option (whole numbers from 1 to 180 minutes, with validation hints). Your chosen length is remembered across launches.
- **Insights export:** export the last seven days of focus and task data from the Insights tab as **CSV** (one row per day) or **JSON** (summary plus daily rows) via the Windows save picker.
- **First-run onboarding tour:** a five-step welcome walkthrough for brand-new profiles (workspace, tasks, Focus timer & Notepad, Events & settings, privacy) with Back, Next, Skip, and progress tracking. Existing profiles and upgrades skip the tour.
- **Crash recovery with pre-update backup:** before starting an update installer, Gungun backs up the database, key, and settings; if an update fails or leaves damaged files, the next launch restores the pre-update copy automatically.
- **What's new dialog:** the first launch after upgrading shows a brief note with the previous version and a button to open the release notes (shown once per update).

### Improvements
- **Required update checksum verification:** the updater now refuses to install any release that lacks a SHA-256 checksum sidecar, logs the reason, and reports it in Settings.
- **Safer shared-folder sync:** snapshots include a generation number to avoid clobbering concurrent writes, and cloud conflict copies (such as `gungun-backup (conflicted copy).gcbackup`) are merged and cleaned up automatically.
- **Separate exit backup file:** automatic backup on exit now writes `gungun-exit-backup.gcbackup`, leaving `gungun-backup.gcbackup` dedicated to shared-folder sync.
- **Exit backup feedback:** enabling backup on exit without a folder or remembered passphrase shows a warning in Settings. Backups run on window close, shutdown, or logoff, and failures surface on the next launch and via Windows notification.
- **Change log cleanup:** delete tombstones older than 30 days are pruned from `SyncLog` after a successful sync.
- **Recurring-task localization:** recurring-task labels are localized across all 32 supported languages.
- **Documentation & packaging:** clarified optional Cloud Sync and backup in privacy docs, added code signing policy links (`docs/CODE_SIGNING.md`), SignPath Foundation workflow scaffolding (inactive while application is pending; Windows releases remain unsigned for now), and Winget/Chocolatey release docs.

### Bug Fixes
- **French punctuation spacing:** added non-breaking spaces before French punctuation across the `fr-FR` locale catalog.
- **SignPath workflow validation:** fail fast when required SignPath secrets/variables are missing and remove the redundant echo step.

## [1.0.1] - 2026-12-18

### New Features
- **Per-day Tasks card:** each date has its own **To do** and **Completed** views. New tasks and lines promoted from Notepad belong to the chosen day unless the text names a date.
- **Week board sync:** open dated tasks appear in their day column, while undated tasks stay in the Week Inbox.
- **Portable build:** `Gungun-Portable.zip` with a SHA-256 sidecar — unzip and run `Gungun.exe` with no installer.
- **Interactive first-run starter items** for fresh installations.
- **Website updates:** custom branded 404 page plus SEO and accessibility metadata.

### Improvements
- Tasks card date controls work independently from the Week board's week arrows.
- Tasks card title reads **Tasks** on other dates and **Today's tasks** on today.
- Website `dev` and `start` scripts bind to `127.0.0.1` on port 3000.
- First-frame card brush defaults synced to the Paper palette.
- Demo video and link-preview card refreshed.

### Bug Fixes
- Ticking a task moves it from **To do** to that day's **Completed** view, and unticking moves it back.
- Tasks card date arrows use the correct **Previous day** and **Next day** labels in all 32 languages.
- Next.js upgraded to 15.5.29.
- CI release step indentation and website build command corrected.
- Website metadata preview cards restored.
- Reminder logging description and stale version references corrected.

## [1.0.0] - 2026-12-04

### Initial Public Release

Gungun is a local-first, privacy-focused productivity notch utility for Windows 10 and 11, built natively with WinUI 3 and .NET 8.

#### Workspace & Core Cards
- **4-Card Desktop Workspace:** Instant overlay via global hotkey (`Alt + N`) or top-edge cursor hover, featuring four dedicated productivity lanes:
  - **Today's Tasks:** Task list with inline quick-add, completion filters, due-date ordering, and speech-to-text input.
  - **Focus Session:** Dot-matrix countdown timer with customizable session lengths, quick extend chips (`+5`, `+10`, `+15`), and auto-logged focus intervals.
  - **Notepad:** Persistent scratchpad with instant local save, live word counter, and quick keyboard task generation (`Ctrl + Enter`).
  - **Calendar & Events:** Weekly calendar ribbon with active day highlighting and optional one-way Google/Microsoft Calendar OAuth integration.
- **Default Pastel Paper Palette:** Standardized four-card contrast system using soft pastel tones:
  - Tasks: Sage Green (`#9CC3A6`)
  - Focus Session: Lavender (`#B8A9E0`)
  - Notepad: Pale Yellow (`#DFDC7A`)
  - Events: Sky Blue (`#9CC1DF`)
- **Liquid Glass Shell:** Hardware-accelerated glass backdrop with smooth edge curvature resting along the top display bezel.

#### Top Utility Strip & Hardware Controls
- **System Media Status (Now Playing):** Integrated playback strip reading active Windows SMTC sessions with live track metadata, cover art, and transport controls (prev, play/pause, next, shuffle, repeat).
- **Privacy Status Lamps:** Real-time hardware indicators monitoring microphone and camera usage via Windows `CapabilityAccessManager`.
- **Utility Shortcuts:** Dedicated top-bar triggers for clipboard history (`Clips`), snooze/doze (`z²`), shelf storage, settings, and quick bug reporting.

#### Extended Views
- **Week Board:** Horizontal planning view with multi-day task columns (`Inbox`, `Today`, `Tomorrow`, upcoming days) for forward scheduling.
- **Local Insights:** 7-day focus duration and task completion analytics driven directly by local SQLite records with zero cloud round-trips.
- **Clips Manager:** Pinned clipboard manager preserving the last fifty copied text fragments and screenshots with one-click copy and drag-out support.
- **End of Day Review:** Evening wrap-up panel for daily reflection, journal logging, and rolling incomplete tasks into tomorrow's time blocks.

#### Interaction & Ergonomics
- **Precision Touchpad Edge-Slide:** Adjust system volume along the right touchpad edge and display brightness along the left touchpad edge using raw HID input reports.
- **Silent Single-Instance Handling:** Background execution with zero taskbar clutter and instant tray/hotkey recall.

#### Privacy, Storage & Architecture
- **Encrypted Local Storage:** Database encrypted on disk using AES-256 SQLCipher (`gungun.db`).
- **Secure Token Security:** Integration and authentication tokens protected locally using Windows DPAPI.
- **Zero Telemetry:** Completely offline-first architecture with no tracking, cloud analytics, user accounts, or telemetry services.
- **Hardened Packaging:** Clean NSIS silent installer with automatic update preservation and zero bloatware.
