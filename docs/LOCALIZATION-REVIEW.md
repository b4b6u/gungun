# Localization quality review

Review of all 32 bundled locales (`locales/*.json`) against `locales/en-US.json`.
Date: 2026-12-18.

## Method

Structural checks were run with `scripts/validate-locales.ps1` and `scripts/locale-sync.py`.
Additional heuristic checks were run over every file:

- key parity, empty values, duplicate keys, placeholder parity;
- script coverage for non-Latin locales (CJK, Hangul, Cyrillic, Devanagari, Bengali, Telugu,
  Tamil, Kannada, Malayalam, Thai);
- values identical to English (ignoring short labels and do-not-translate terms);
- brand/technical token drift (Gungun, Ctrl, Shift, Esc, Windows, ...);
- whitespace and punctuation issues;
- label overflow (English label <= 15 chars, translation > 26 chars).

## Summary

- All 32 files pass `scripts/validate-locales.ps1`: 558 keys each, no missing or extra keys,
  no empty values, no placeholder mismatches, no duplicate keys.
- 27 translatable keys are identical to English in **all 31** translated locales.
  `scripts/locale-source-hashes.json` records them as translated, so the sync check does not
  flag them. These are the main quality defect.
- 26 locale-specific values are identical to English in one or more locales (mostly short
  terms such as `System`, `General`, `Manual`, `Touchpad`, `10-min`).
- French uses an ASCII space before `; : ? !` in 32 values instead of a non-breaking space.
- 51 short labels overflow the 26-character guideline (report only, not a failure).
- Non-Latin script coverage is about 94%, consistent with the untranslated English strings.

## Finding 1 (High) — 27 keys never translated in any locale

These keys appear in English in every translated file. Each one's hash is marked as current in
`scripts/locale-source-hashes.json`, so `locale-sync.py --check` passes. They need a real
translation (or a deliberate do-not-translate decision) in all 31 locales.

| Key | English |
| --- | --- |
| `mainwindow.add-a-task-press-enter` | Add a task, press Enter |
| `mainwindow.customize` | Customize |
| `mainwindow.customize-workspace` | Customize workspace |
| `mainwindow.duration` | Duration |
| `mainwindow.every-card-is-hidden-hint` | Open Customize and switch a card back on to bring your workspace back. |
| `mainwindow.hidden-cards-keep-their-content` | Hidden cards keep their content. |
| `mainwindow.off-keeps-gungun-hidden` | Off keeps Gungun out of sight: open it with the shortcut or the top edge. |
| `mainwindow.refresh-todays-events` | Refresh today's events |
| `mainwindow.settings-hint` | The calendar link, privacy, updates, themes and the reset live in Settings — the gear beside the tabs. |
| `settingswindow.about-body` | A top-anchored workspace for Windows. Free and open source under the MIT licence — no account, no telemetry. |
| `settingswindow.about-gungun` | About Gungun |
| `settingswindow.appearance-hint` | The shell, the four card colours, the surface they are painted on and the ink. The change is immediate and remembered. |
| `settingswindow.balanced` | Balanced |
| `settingswindow.card-surface` | Card surface |
| `settingswindow.database-hint` | Notes and tasks are sealed with SQLCipher. db.key is protected by Windows for this account — back up the folder and the key together. |
| `settingswindow.licences` | Licences |
| `settingswindow.licences-hint` | The libraries and assets that ship with Gungun |
| `settingswindow.liquid-glass-hint` | Liquid glass frosts whatever is behind the shell and goes quiet when the pointer leaves. Solid paper trades the frost for opaque cards and a heavier grain. |
| `settingswindow.live-preview-hint` | Live preview over a loud backdrop - the same brushes the notch paints with. |
| `settingswindow.notifications-on` | Notifications: On |
| `settingswindow.open-the-source-repository` | Open the Gungun source repository |
| `settingswindow.pointer-catchlight` | Pointer catchlight |
| `settingswindow.preview-demo-task` | Ship the glass pass. Crisp at any clarity, legible on any wallpaper. |
| `settingswindow.reset-to-default` | Reset to default |
| `settingswindow.show-the-third-party-licences` | Show the third-party licences |
| `settingswindow.source` | Source |
| `settingswindow.third-party-licences` | Third-party licences |

Correctly kept in English in all locales: `mainwindow.source-url` (URL), `mainwindow.wordmark`
(GUNGUN), `settingswindow.google`, `settingswindow.microsoft`, `updatespage.version-value`
(`Gungun v{version}`).

Fix: translate the 27 keys into all 31 locales through
`python scripts/locale-sync.py --apply <patch.json>` so the hashes are refreshed only when a key
is complete in every locale. Keep the existing terminology for "card", "notch", "shell" and
"glass" per language.

## Finding 2 (Medium) — locale-specific English values

These are identical to English only in some locales. Several may be intentional (product names or
terms commonly kept in English), but they should be reviewed per language:

- `appearancepage.system` — de-DE, pl-PL, sv-SE, nb-NO, da-DK ("System")
- `settings.group.system` — de-DE, pl-PL, sv-SE, nb-NO, da-DK
- `settingswindow.version` — de-DE, fr-FR, sv-SE, da-DK ("Version")
- `settings.section.touchpad.title` — de-DE, it-IT, pt-BR, nl-NL ("Touchpad")
- `settings.section.updates.title` — de-DE, nl-NL ("Updates")
- `settingswindow.database` — it-IT, nl-NL, nb-NO, da-DK ("Database")
- `settingswindow.tenant-common` — de-DE, it-IT, nl-NL, cs-CZ ("Tenant (common)")
- `mainwindow.10-min` / `mainwindow.15-min` — fr-FR, es-419, it-IT, pt-BR, pl-PL
- `mainwindow.15-minutes`, `25-minutes`, `45-minutes`, `50-minutes` — fr-FR
- `settingswindow.notifications` — fr-FR
- `settings.section.general.title`, `settingswindow.general` — es-419, ro-RO
- `updatespage.manual` — es-419, pt-BR, id-ID, ro-RO
- `shellpage.minimal` — de-DE, fr-FR, id-ID
- `settingswindow.startup` — id-ID
- `focus.state-in-focus` — nl-NL
- `mainwindow.check-okay` — de-DE
- `settings.section.clips.title` — de-DE

## Finding 3 (Medium) — French punctuation spacing

32 values in `fr-FR.json` place a plain ASCII space (U+0020) before `;`, `:`, `?` or `!`.
French typography needs a non-breaking space (U+00A0 or U+202F) so the mark stays on the same
line as the preceding word. A line wrap can currently leave ` ;` at the start of a line.

Fix: replace the space before those marks with U+00A0 in `locales/fr-FR.json`.

## Finding 4 (Low) — label overflow report

`scripts/validate-locales.ps1` lists 51 short labels (English <= 15 chars) whose translation is
longer than 26 chars. Examples:

- `fr-FR` `appearancepage.use-system-font`: 29 chars
- `es-419` `appearancepage.use-system-font`: 30 chars
- `ta-IN` `settingswindow.no-photo-chosen`: 42 chars
- `ml-IN` `mainwindow.play-or-pause`: 38 chars
- `pl-PL` `settingswindow.drag-to-reorder`: 34 chars

Run `powershell -File scripts/validate-locales.ps1` for the full list. These are not failures;
shorten the worst ones where the layout allows.

## Finding 5 (Low) — keyboard modifier names

`Ctrl`, `Shift` and `Esc` are localized in 2-4 keys in de-DE, fr-FR, es-419 and it-IT (for
example `Strg`, `Maj`, `Échap`). That matches the localized Windows key labels and is likely
correct; confirm against the shortcut capture wording for those languages only.

## Recommended order

1. Translate the 27 common keys (Finding 1) — highest user impact.
2. Review the locale-specific identical terms (Finding 2) — mostly a quick decision per language.
3. Fix French non-breaking spaces (Finding 3).
4. Shorten the worst overflowing labels (Finding 4).
