# Changelog

What changed in each released build of Gungun. Dates are the day the release was published.
Downloads live at <https://github.com/b4b6u/Gungun/releases>.

## [1.0.0] - 2026-12-04

The first public release of Gungun: a local-first, top-edge workspace for Windows that drops out
of the notch with `Alt + N` and never takes the keyboard away from the app underneath.

### Added

- **4-card workspace.** Today's tasks, a focus session, a scratch notepad and today's calendar
  events, side by side on the shipped pastel palette — tasks `#9CC3A6`, focus `#B8A9E0`, notepad
  `#DFDC7A`, events `#9CC1DF` — with liquid glass as the default surface. Open and fold it with
  `Alt + N`, the top-edge hover band, or the collapsed pill.
- **Top bar and utility strip.** The clay Saaras mark and `Gungun` title, quick utility buttons
  for clips, doze and the file shelf, and a segmented switcher between `Workspace`, `Week` and
  `Insights`. A Now Playing media bar drives whatever is already playing, and read-only
  microphone and camera status lamps report what Windows says is in use — they never intercept
  a click and never mute anything.
- **Week board.** A flat `Upcoming` week: drag tasks from the inbox onto the day they belong to,
  with today's events and focus sessions beside them.
- **Insights.** Seven-day task and focus analytics from the same local database the cards write
  to, with `Tasks` and `Focus` views and a composed empty state when nothing is logged yet.
- **Clips.** A clipboard clothesline that catches text and screenshots as you copy, with
  one-click paste-back and local OCR search.
- **End of day.** A wrap-up review that carries completed work forward, takes a journal line,
  and time-blocks tomorrow.
- **Touchpad edge-slide.** A one-finger vertical slide along the left edge of a
  Windows Precision Touchpad drives display brightness, and one along the right edge drives
  volume, read from the touchpad's raw HID input reports — no wheel emulation, no extra driver,
  no focus stolen from the app underneath.
- **Local-first privacy and security.** An AES-256 SQLCipher database, Windows DPAPI token
  encryption, optional Google or Microsoft Calendar OAuth with your own client, and zero
  telemetry: no account, no analytics, no crash reporter.

### Changed

- The executable, the installer, the tray, the window titles, the package identity and the data
  folder all carry the Gungun name. An existing workspace is moved across on first launch, so a
  change of name is not a change of workspace.
- Releases are published by hand from the canonical `Gungun/` project: the NSIS setup is built
  by `scripts/package-installer.ps1`, checksummed with a SHA-256 sidecar, and uploaded with the
  version-less `Gungun-Setup.exe` alias so `releases/latest/download/Gungun-Setup.exe` can
  never lag the release.

[1.0.0]: https://github.com/b4b6u/Gungun/releases/tag/v1.0.0
