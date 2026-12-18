## [1.0.1] - 2026-12-18

### Changed
- **Update checksum required:** the updater now refuses a release that has no SHA-256 sidecar, logs the reason, and shows it in Settings. It no longer installs an update it cannot verify.
- **Cloud Sync conflicts wait for you:** shared-folder sync now compares each row with the last synced copy instead of trusting device clocks. When both devices changed the same item, the local copy stays and Settings › Cloud Sync shows a conflict list with **Keep this PC** and **Use other device**. The shared snapshot is not overwritten until the conflict is resolved.
- **Cloud Sync carries app preferences:** theme, accent, card layout, focus length, sounds, language and the other synced preferences now travel with the encrypted snapshot.
- **Exit backup feedback:** turning on automatic backup on exit without a backup folder or remembered passphrase now warns in Settings. The backup runs when the window closes and when Windows shuts down or logs off. A backup that cannot run is shown on the next launch and as a Windows notification.
- **Exit backup no longer overwrites shared sync:** automatic backup on exit now writes `gungun-exit-backup.gcbackup`, while shared-folder sync keeps `gungun-backup.gcbackup`.
- **Safer shared-folder sync:** snapshots carry a generation number. Sync checks it before writing and merges again if another device wrote first. Cloud conflict copies such as `gungun-backup (conflicted copy).gcbackup` are now merged and removed.
- **Change passphrase:** Cloud Sync now has a Change passphrase action. It decrypts the shared file and any conflict copies with the old phrase, re-encrypts them with the new phrase, and updates the remembered passphrase.
- **Field-level merge:** tasks, notes and journal days now merge column by column. Edits to different fields on two devices both survive; two different edits to the same field still wait in the conflict list.
- **Background sync during the day:** when auto-sync is on, Gungun syncs on start and every five minutes while it is open. Cloud Sync shows the last sync time and the last error.
- **Change log cleanup:** after a successful sync, delete tombstones older than 30 days are removed from `SyncLog`.
- **Windows releases are unsigned for now:** the SignPath Foundation application is still pending, so current Windows files are not code-signed. See `docs/CODE_SIGNING.md`.
- The Tasks card date controls work independently from the Week board's week arrows.
- The Tasks card title reads **Tasks** on other dates and **Today's tasks** on today.
- Website `dev` and `start` scripts bind to `127.0.0.1` on port 3000.

### Added
- **Focus timer presets and custom durations:** the timer's Set time menu now keeps the 15, 25, 45 and 50 minute presets plus a Custom option. A chosen length is remembered as the default and restored on the next launch; custom values must be a whole number from 1 to 180, and the dialog keeps open with a hint when the value is invalid.
- **Crash recovery with a pre-update backup:** before the updater starts the installer, Gungun copies the database, its key and the settings into a backup folder. The next launch restores that copy before opening the database and then removes it, so an update that fails, crashes or leaves a damaged file starts from the data you had before the update.
- **What's new after an update:** the first launch after an update shows a short "What's new" note with the version it came from and a button that opens the release notes. It shows once per update, and existing profiles on this build get no note.
- **Insights export:** the Insights tab now has an Export menu that saves the last seven days as CSV (one row per day) or JSON (summary plus the daily rows), through a normal Windows save picker.
- **First-run onboarding tour:** a small five-step welcome window for brand-new profiles (workspace, tasks, Focus timer and Notepad, Events and settings, privacy), with Back, Next, Skip and a progress line. Closing it marks the tour done and leaves the folded pill on screen; existing profiles and upgrades are not shown it.
- **Portable build:** a version-less `Gungun-Portable.zip` alias (with SHA-256 sidecar) published beside the installer, linked from the download page. Unzip and run `Gungun.exe` — no installer, no shortcuts; data stays in `%LOCALAPPDATA%\Gungun`.
- **Per-day Tasks card:** The Tasks card date arrows choose a day, and the **To do** and **Completed** chips show that day's open and finished tasks with their counts. New tasks from the card and lines promoted from Notepad belong to the chosen day, unless the text names a date.
- **Week board sync:** Open dated tasks appear in their day column on the Week board, while old tasks without a date stay in the Week Inbox.

### Fixed
- Ticking a task moves it from **To do** to that day's **Completed** view, and unticking moves it back.
- Tasks card date arrows use the correct **Previous day** and **Next day** labels in all 32 languages.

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
