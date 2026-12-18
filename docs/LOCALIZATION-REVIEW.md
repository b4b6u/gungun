# Localization quality review

Review of all 32 bundled locales (`locales/*.json`) against `locales/en-US.json`.
Date: 2026-12-18. Rechecked: 2026-12-18.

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

- At review time, all 32 files passed `scripts/validate-locales.ps1`: 558 keys each, no missing
  or extra keys, no empty values, no placeholder mismatches, no duplicate keys.
- At review time, 27 translatable keys were identical to English in **all 31** translated locales.
  `scripts/locale-source-hashes.json` recorded them as translated, so the sync check did not
  flag them. These were the main quality defect.
- 26 locale-specific values are identical to English in one or more locales (mostly short
  terms such as `System`, `General`, `Manual`, `Touchpad`, `10-min`).
- At review time, French used an ASCII space before `; : ? !` in 32 values instead of a
  non-breaking space.
- At review time, 51 short labels overflowed the 26-character guideline (report only, not a
  failure).
- Non-Latin script coverage is about 94%, consistent with the untranslated English strings.

## Recheck 2026-12-18

- `python scripts/locale-sync.py --check`: 670 keys, 31 translated files, all level: no missing,
  no stale, no extra, placeholders match.
- `scripts/validate-locales.ps1`: 32/32 locales passing, 670 keys each. Overflow report: 55 short
  labels.
- `dotnet test tests/Gungun.Tests/Gungun.Tests.csproj -c Release --filter
  "FullyQualifiedName~LocalizationGuardTests|FullyQualifiedName~LocalizationTests"`: 41 passed,
  0 failed.
- Finding 1: all 27 keys now have translations in all 31 locales. 0 of those keys remain identical
  to English in every locale.
- Finding 3: `fr-FR.json` has 0 plain ASCII spaces before `;`, `:`, `?` or `!`.
- Cloud Sync keys: the 12 keys added after the review are now translated in all 31 locales. 0 of
  these keys remain identical to English in every locale:
  `settingswindow.change-passphrase`, `settingswindow.change-passphrase-done`,
  `settingswindow.change-passphrase-failed`, `settingswindow.change-passphrase-hint`,
  `settingswindow.change-passphrase-needs-old`, `settingswindow.change-passphrase-save-failed`,
  `settingswindow.current-passphrase`, `settingswindow.new-passphrase`,
  `settingswindow.last-sync`, `settingswindow.last-sync-failed`, `settingswindow.no-sync-yet`,
  `settingswindow.sync-more-hint`.
- The 16 conflict column labels (`settingswindow.sync-column-*`) and the singular conflict notice
  (`settingswindow.sync-conflicts-found-one`) are translated in all 31 locales.
- 7 keys remain identical to English in all 31 locales: 5 intentional tokens
  (`mainwindow.source-url`, `mainwindow.wordmark`, `settingswindow.google`,
  `settingswindow.microsoft`, `updatespage.version-value`) and 2 short labels
  (`mainwindow.hover`, `settingswindow.version-short`).

## Finding 1 (High) — 27 keys never translated in any locale — Fixed

At review time, these keys appeared in English in every translated file. Each one's hash was marked
as current in `scripts/locale-source-hashes.json`, so `locale-sync.py --check` passed. They needed
a real translation (or a deliberate do-not-translate decision) in all 31 locales.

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

Status: fixed on 2026-12-18. All 27 keys are translated in all 31 locales; none remain identical to
English in every locale.

## Finding 2 (Medium) — locale-specific English values — Reviewed

Reviewed on 2026-12-18. The values below are identical to English only in the listed locales.
They are intentional cognates or established terms in those languages, except
`settingswindow.tenant-common`, where `(common)` was still English.

Intentional:

- `appearancepage.system` — de-DE, pl-PL, sv-SE, nb-NO, da-DK ("System" is the same word)
- `settings.group.system` — de-DE, pl-PL, sv-SE, nb-NO, da-DK ("System" is the same word)
- `settingswindow.version` — de-DE, fr-FR, sv-SE, da-DK ("Version" is the same word)
- `settings.section.touchpad.title` — de-DE, it-IT, pt-BR, nl-NL ("Touchpad" is the standard term)
- `settings.section.updates.title` — de-DE, nl-NL ("Updates" is the term used in those locales)
- `settingswindow.database` — it-IT, nl-NL, nb-NO, da-DK ("Database" is the same word)
- `mainwindow.10-min` / `mainwindow.15-min` — fr-FR, es-419, it-IT, pt-BR, pl-PL (numeric time labels)
- `mainwindow.15-minutes`, `25-minutes`, `45-minutes`, `50-minutes` — fr-FR ("minutes" is the same word)
- `settingswindow.notifications` — fr-FR ("Notifications" is the same word)
- `settings.section.general.title`, `settingswindow.general` — es-419, ro-RO ("General" is the same word)
- `updatespage.manual` — es-419, pt-BR, id-ID, ro-RO ("Manual" is the same word)
- `shellpage.minimal` — de-DE, fr-FR, id-ID ("Minimal" is the same word)
- `settingswindow.startup` — id-ID ("Startup" is the term used in Indonesian Windows text)
- `focus.state-in-focus` — nl-NL ("IN FOCUS" is natural Dutch)
- `mainwindow.check-okay` — de-DE ("Okay" is standard German)
- `settings.section.clips.title` — de-DE ("Clips & Screenshots" is the term used in the German locale)

Fixed on 2026-12-18:

- `settingswindow.tenant-common` — `(common)` was English in all 31 locales. It is now translated in
  all 31 locales (for example, `Tenant (allgemein)` in de-DE, `Tenant (comune)` in it-IT,
  `Tenant (algemeen)` in nl-NL, `Tenant (společný)` in cs-CZ). None of the 31 values remain
  identical to English.

## Finding 3 (Medium) — French punctuation spacing — Fixed

At review time, 32 values in `fr-FR.json` placed a plain ASCII space (U+0020) before `;`, `:`,
`?` or `!`. French typography needs a non-breaking space (U+00A0 or U+202F) so the mark stays on
the same line as the preceding word. A line wrap could leave ` ;` at the start of a line.

Fix: replace the space before those marks with U+00A0 in `locales/fr-FR.json`.

Status: fixed on 2026-12-18. `locales/fr-FR.json` has 0 plain ASCII spaces before `;`, `:`, `?`
or `!`.

## Finding 4 (Low) — label overflow report

`scripts/validate-locales.ps1` lists short labels (English <= 15 chars) whose translation is
longer than 26 chars. On 2026-12-18, the 10 worst labels (over 30 characters) were shortened.
The current report lists 55 short labels. Examples of remaining labels:

- `es-419` `appearancepage.use-system-font`: 30 chars
- `it-IT` `settings.group.sync-and-devices`: 30 chars
- `hi-IN` `insightsview.export-json`: 30 chars
- `nb-NO` `settingswindow.wrap-up-time`: 30 chars
- `fr-FR` `appearancepage.use-system-font`: 29 chars

Run `powershell -File scripts/validate-locales.ps1` for the full list. These are not failures;
shorten the worst ones where the layout allows.

## Finding 5 (Low) — keyboard modifier names

`Ctrl`, `Shift` and `Esc` are localized in 2-4 keys in de-DE, fr-FR, es-419 and it-IT (for
example `Strg`, `Maj`, `Échap`). That matches the localized Windows key labels and is likely
correct; confirm against the shortcut capture wording for those languages only.

## Recommended order

1. Translate the 12 new keys listed in the 2026-12-18 recheck — done on 2026-12-18.
2. Review the locale-specific identical terms (Finding 2) — done on 2026-12-18.
3. Shorten the worst overflowing labels (Finding 4) — the 10 worst were shortened on 2026-12-18.

Finding 1 (27 common keys) and Finding 3 (French punctuation spacing) are fixed.
