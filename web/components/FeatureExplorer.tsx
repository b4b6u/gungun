"use client";

import { useState, type ReactNode } from "react";

type DetailBlock = {
  label: string;
  text: string;
};

type Feature = {
  name: string;
  kicker: string;
  summary: string;
  points: string[];
  details: DetailBlock[];
  shortcuts?: string[];
};

type Pillar = {
  number: string;
  title: string;
  kicker: string;
  intro: string;
  features: Feature[];
};

const PILLARS: Pillar[] = [
  {
    number: "01",
    title: "Top-edge shell, touchpad & native Windows",
    kicker: "The window model",
    intro:
      "A WinUI 3 workspace that behaves like part of the desktop edge, plus a raw-HID touchpad path and a HUD that never competes for the keyboard.",
    features: [
      {
        name: "Non-activating overlay",
        kicker: "WS_EX_NOACTIVATE · WinUI 3",
        summary:
          "Drops over your current app without taking keyboard focus away from your IDE, terminal, browser or game.",
        points: [
          "Clickable cards and controls work in the background.",
          "Only task input and Notepad ask for text focus.",
          "Esc returns the shell to the edge immediately."
        ],
        details: [
          {
            label: "Window styles",
            text:
              "The overlay combines WinUI 3 with low-level Win32 extended window styles: WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE. It stays above the desktop without appearing as a normal taskbar window."
          },
          {
            label: "Focus contract",
            text:
              "Checking a task, extending a timer or changing a filter is deliberately non-activating. The overlay can accept pointer input without making the window you are working in lose its foreground state; explicit text entry is the one place a focus handoff is expected."
          },
          {
            label: "Escape hatch",
            text:
              "Esc collapses the overlay from anywhere inside it, so the workspace never traps the pointer or the keyboard."
          }
        ],
        shortcuts: ["Alt + N", "Esc"]
      },
      {
        name: "Three entry pathways",
        kicker: "Hotkey · hover · pill",
        summary:
          "Open the workspace the way the moment asks: a keyboard chord, a pointer brush along the top edge, or the folded pill.",
        points: [
          "Global hotkey, default Alt + N.",
          "240 × 6 px invisible top-edge hover band.",
          "Collapsed pill with the live timer countdown."
        ],
        details: [
          {
            label: "Global hotkey",
            text:
              "The default chord is registered through RegisterHotKey. It is configurable in Settings; collision detection explains a rejected chord instead of silently doing nothing. Esc cancels chord capture or collapses the open shell."
          },
          {
            label: "Hover band",
            text:
              "A calibrated 240 × 6 px sensor sits at the top-centre of the primary work area. Crossing it expands the workspace without a click, and the band can be switched off in Settings."
          },
          {
            label: "Collapsed pill",
            text:
              "The folded pill carries the active timer and status at the top edge. It can be hidden entirely for a hotkey-only workflow."
          },
          {
            label: "Pointer probe service",
            text:
              "The top-edge sensor is driven by PointerProbeService, which owns the low-level mouse hook on its own background thread and message loop. Startup no longer blocks the UI; events are marshalled through the dispatcher, and a hook failure is posted to a visible UI failure banner rather than disappearing into the log."
          }
        ],
        shortcuts: ["Alt + N", "Esc"]
      },
      {
        name: "Monitor, DPI & geometry engine",
        kicker: "WM_DPICHANGED · work areas",
        summary:
          "Re-anchors to the active display when monitors, scaling or work areas change, without blurring the shell.",
        points: [
          "Follows monitor topology and work-area changes.",
          "Re-anchors to the top-centre of the active display.",
          "Whole-pixel layout rounding keeps borders crisp."
        ],
        details: [
          {
            label: "Display changes",
            text:
              "The shell listens for WM_DPICHANGED and display reconfiguration events, then recomputes its anchor and size for the active display's work area instead of assuming the primary monitor never moves."
          },
          {
            label: "Geometry",
            text:
              "The silhouette, cards and hit targets are laid out with whole-pixel rounding (UseLayoutRounding) so fractional DPI scales do not produce blurry type, half-pixel borders or torn edges."
          },
          {
            label: "Multiple monitors",
            text:
              "The pointer's active display is the reference point. Re-anchoring happens when the display changes, not only when Gungun is first opened."
          }
        ]
      },
      {
        name: "Touchpad Edge-Slide",
        kicker: "Precision touchpad · raw HID",
        summary:
          "Slide one finger along a precision touchpad edge to change brightness or volume, with a monochrome HUD that never takes focus.",
        points: [
          "Raw HID reports from the touchpad digitizer, not wheel emulation.",
          "5–20% edge bands with a 2% start deadzone.",
          "Left brightness, right volume; swap and invert are options.",
          "The HUD fades after 1.2 seconds and is never clickable."
        ],
        details: [
          {
            label: "Raw input path",
            text:
              "TouchpadEdgeSlideService registers for the HID digitizer's Touch Pad usage page with RIDEV_INPUTSINK, on a background thread with a hidden top-level window. It opens the device with zero access, reads its preparsed X/Y ranges and decodes each report itself. This is why it works while Gungun is folded away and why it does not depend on a mouse-wheel driver."
          },
          {
            label: "Gesture rules",
            text:
              "A touch is classified once, at contact: only one finger starting inside the selected 5–20% edge band becomes a slide. A 2% vertical deadzone absorbs taps, a second contact cancels the gesture, and new slides wait 250 ms after a keystroke. Sensitivity is 45%, 90% or 180% per full pad traverse; Swap sides and Invert are saved in settings.json."
          },
          {
            label: "HUD window",
            text:
              "The level pill is the folded notch's own 200 × 30 monochrome surface: icon, thin bar and percentage. It updates live, fades after 1.2 seconds and is hit-test invisible. When the shell is parked, HardwareHudWindow draws the same pill in the same top-centre footprint with no border, taskbar entry or activation."
          }
        ]
      }
    ]
  },
  {
    number: "02",
    title: "The four productivity cards",
    kicker: "The daily loop",
    intro:
      "Capture, focus, write and see today's commitments in one strip that is designed to disappear the moment you are done.",
    features: [
      {
        name: "Tasks & intelligent capture",
        kicker: "Enter · offline NLP",
        summary:
          "A one-line inbox that parses dates and deadlines locally, then keeps the list sorted without ceremony.",
        points: [
          "Enter captures the line immediately.",
          "Offline date parsing removes deadlines from the title.",
          "Completion rings, reordering and preserved timestamps.",
          "Windows speech dictation for hands-free input."
        ],
        details: [
          {
            label: "Capture pipeline",
            text:
              "The parser reads phrases such as “Review release notes tomorrow at 4pm” locally, extracts the deadline into task metadata and leaves a clean title. No network request is involved."
          },
          {
            label: "List behaviour",
            text:
              "Interactive completion rings finish a task; finished items sink beneath open work. Reordering is direct, and cleared items keep their original timestamps instead of becoming anonymous rows."
          },
          {
            label: "Storage and dictation",
            text:
              "Tasks are written to the encrypted local store. The microphone button is opt-in, delegates to Windows dictation and never uploads a recording."
          }
        ],
        shortcuts: ["Enter", "Ctrl + Enter"]
      },
      {
        name: "Deadline-driven focus timer",
        kicker: "Absolute target · PowerModeChanged",
        summary:
          "A 25-minute focus countdown that calculates from a target timestamp rather than accumulating ticks.",
        points: [
          "No drift under load, sleep or suspend.",
          "Pauses automatically on Windows power changes.",
          "+5, +10 and +15 minute extend chips.",
          "Completion chime and automatic session logging."
        ],
        details: [
          {
            label: "Clock model",
            text:
              "Remaining time is derived from an absolute end timestamp, not from a counter that loses accuracy when the UI thread is busy. Heavy CPU work, gaming or a delayed dispatcher cannot make the timer drift."
          },
          {
            label: "Power and controls",
            text:
              "PowerModeChanged pauses the session across sleep and suspend. The card exposes start/pause, reset, quick-extend chips and a completion chime that can be muted."
          },
          {
            label: "History",
            text:
              "Completed sessions are logged to the same local database that feeds Insights. The focus data stays on the PC."
          }
        ],
        shortcuts: ["+5", "+10", "+15"]
      },
      {
        name: "Zero-friction Notepad",
        kicker: "700 ms debounce · Ctrl + Enter",
        summary:
          "A title-free, file-free scratchpad that saves itself and turns the current line into a task on command.",
        points: [
          "Debounced background autosave to SQLite.",
          "Live word and character counters.",
          "Flushes on close and system shutdown.",
          "Ctrl + Enter lifts a line into Tasks."
        ],
        details: [
          {
            label: "Autosave",
            text:
              "Typing schedules a 700 ms debounce, then writes the note to SQLite without blocking the editor. Closing the shell or shutting down the system explicitly flushes the pending write."
          },
          {
            label: "Lift to Tasks",
            text:
              "Ctrl + Enter takes the current line, creates a task from it and removes that line from the note. The line becomes actionable without a copy-and-paste detour."
          },
          {
            label: "No document model",
            text:
              "There is no filename, save dialogue or document lifecycle to manage. The note is one always-present surface, with word and character counts visible while you write."
          }
        ],
        shortcuts: ["Ctrl + Enter"]
      },
      {
        name: "Calendar & reminder tray",
        kicker: "OAuth 2.0 PKCE · today",
        summary:
          "Today's Google or Microsoft agenda, with a small reminder tray for the moments that need an answer.",
        points: [
          "Direct OAuth 2.0 with PKCE via a loopback listener.",
          "Today's events only, not a calendar replacement.",
          "Alarms at start, 5 minutes or 10 minutes before.",
          "Snooze 5 min or Okay from the top-edge tray."
        ],
        details: [
          {
            label: "Connection",
            text:
              "Linking uses an RFC-compliant OAuth 2.0 authorization-code flow with PKCE and a loopback listener. There is no Gungun account sitting between the app and the provider."
          },
          {
            label: "Agenda",
            text:
              "The Events card is deliberately scoped to today. Event rows carry the time, title, location and an optional reminder bell. A refresh path asks the linked provider for the current day."
          },
          {
            label: "Reminders and tokens",
            text:
              "A due reminder opens the top-edge tray with Snooze (5 min) and Okay; Esc dismisses it. Refresh tokens and calendar secrets are sealed with DPAPI for the current Windows user and stored in calendar-auth.bin."
          }
        ],
        shortcuts: ["Esc"]
      }
    ]
  },
  {
    number: "03",
    title: "Insights, Week Board & utilities",
    kicker: "Beyond the four cards",
    intro:
      "The rest of the toolbelt is local, optional and built around the same database rather than a second cloud service.",
    features: [
      {
        name: "Local Insights engine",
        kicker: "Native chart · indexed SQLite",
        summary:
          "A seven-day retrospective drawn from the same encrypted database as the cards.",
        points: [
          "Current week compared with the previous week.",
          "Completed tasks and focused minutes.",
          "Native WinUI rendering with no chart dependency.",
          "A composed empty state when there is no history."
        ],
        details: [
          {
            label: "Data path",
            text:
              "Insights runs indexed queries against the local SQLite store. It does not call an analytics endpoint, a chart service or a remote account."
          },
          {
            label: "Rendering",
            text:
              "The chart is native WinUI drawing rather than a web view or a third-party charting package. The same visual language as the cards is maintained for bars, labels and the empty-state illustration."
          }
        ]
      },
      {
        name: "Week Board",
        kicker: "Seven-day planning",
        summary:
          "A flat week where tasks move from the inbox onto the day they actually belong to.",
        points: [
          "Drag tasks from the inbox onto a day.",
          "Arrange multi-day workflows.",
          "See focus sessions and calendar commitments alongside tasks."
        ],
        details: [
          {
            label: "Interaction",
            text:
              "The board keeps the inbox visible while the week columns give every task a date. Dragging is the scheduling gesture; the underlying task remains the same record."
          },
          {
            label: "Context",
            text:
              "Scheduled focus work and calendar commitments sit beside the task columns, so a day is planned against the time that actually exists."
          }
        ]
      },
      {
        name: "Clips",
        kicker: "Clipboard · local OCR",
        summary:
          "A clothesline for text and screenshots captured as you copy, with quick paste-back and local search.",
        points: [
          "Captures text, links and screenshots.",
          "Paste a clip back with one click.",
          "Local optical search keeps snippets private."
        ],
        details: [
          {
            label: "Capture",
            text:
              "Clips watches the local clipboard and stores recent items with enough metadata to identify text, links and images. The history is a local feature, not a cloud sync feed."
          },
          {
            label: "Retrieval",
            text:
              "Clicking a clip returns it to the clipboard. Local OCR makes screenshot text searchable without uploading the image."
          }
        ]
      },
      {
        name: "Top-edge file shelf",
        kicker: "Drop to hold",
        summary:
          "Drop a file at the top edge and keep a reference to it while you move between apps.",
        points: [
          "A holding shelf appears at the top edge.",
          "Stores references to local file-system paths.",
          "No file is duplicated, moved or uploaded."
        ],
        details: [
          {
            label: "Mechanics",
            text:
              "The shelf is a temporary holding surface for paths, not a file store. Dropping an item records where it already lives and leaves the original untouched."
          },
          {
            label: "Privacy",
            text:
              "Because the shelf only holds local references, there is no upload step and no second copy to clean up."
          }
        ]
      },
      {
        name: "Now Playing bar",
        kicker: "System media sessions · SMTC",
        summary:
          "A transport pill in the shell's header that drives whatever is already playing, without opening the player or stealing focus.",
        points: [
          "Cover art, track title and five transport buttons in a 24 px pill.",
          "Shuffle, previous, play/pause, next and repeat.",
          "Repeat cycles off → all → one, the same order Windows uses.",
          "The pill only exists while the system has a session; otherwise it is collapsed."
        ],
        details: [
          {
            label: "Session source",
            text:
              "MediaSessionService reads the system's GlobalSystemMediaTransportControls sessions and adopts whichever one is current. Every subscription is symmetric - the session is released before the next is adopted - so a player closing while another opens leaves exactly one set of handlers alive."
          },
          {
            label: "The pill",
            text:
              "The pill is centred in the header gap between the wrap-up chip and the view tabs, 24 px tall and capped at 320 px wide. Cover art sits in a fixed 18 px square with uniform stretch, so any aspect ratio is letterboxed rather than cropped. The title is capped and trimmed, so a long podcast episode becomes an ellipsis instead of pushing the tabs along."
          },
          {
            label: "What it does not do",
            text:
              "There is no Gungun player, no queue and no scrobbling. The pill issues transport commands to the session the system already has, so Spotify, a browser tab or a local player keeps owning playback."
          }
        ],
        shortcuts: ["Shuffle", "Play/Pause", "Repeat"]
      },
      {
        name: "Microphone & camera lamps",
        kicker: "CapabilityAccessManager · status only",
        summary:
          "Two lamps beside the bug button that light when Windows says an app is using the microphone or the camera right now.",
        points: [
          "Read from Windows' own per-app consent store, not from a driver hook.",
          "Polled off the UI thread, so the header never stalls.",
          "Status only and hit-test invisible — they never intercept a click.",
          "No audio or video leaves the machine; nothing is recorded."
        ],
        details: [
          {
            label: "Where the state comes from",
            text:
              "Windows writes a start and a stop stamp under the CapabilityAccessManager consent key for every app that opens the microphone or camera. PrivacyMonitor polls those stamps on a background thread and PrivacyIndicators paints the pair - the same data the taskbar's privacy dot is drawn from."
          },
          {
            label: "Interpreting a stamp",
            text:
              "A capability counts as in use while it has been started and not yet stopped: a real stop time means the session ended, and a stop stamp behind its start (a clock jump or a hand-edited key) is treated as finished rather than live, so a lamp can never stick on."
          },
          {
            label: "Deliberately passive",
            text:
              "The lamp group is hit-test invisible, so every click in that corner still reaches the header. Gungun reports what Windows reports; it does not mute, unmute or block a device."
          }
        ]
      },
      {
        name: "Local MCP server",
        kicker: "Opt-in · local pipes",
        summary:
          "Expose tasks and notes to local AI agents through an opt-in Model Context Protocol server.",
        points: [
          "Off by default and enabled in Settings.",
          "Read and append tasks; query focus statistics.",
          "Local pipes, not a cloud relay."
        ],
        details: [
          {
            label: "Scope",
            text:
              "The MCP server gives a local client a bounded set of tools for tasks, notes and focus statistics. It is a separate opt-in switch, not an always-on account service."
          },
          {
            label: "Transport",
            text:
              "Communication stays on the local machine through local pipes. There is no Gungun cloud endpoint holding the workspace."
          }
        ]
      }
    ]
  },
  {
    number: "04",
    title: "Security, encryption & privacy",
    kicker: "The local-first guarantee",
    intro:
      "Gungun's default is not “we protect your data in our cloud.” It is “your data does not go to our cloud.”",
    features: [
      {
        name: "Absolute local-first architecture",
        kicker: "No account · no telemetry",
        summary:
          "No telemetry, no phone-home pings, no analytics, no crash reporter and no sign-in.",
        points: [
          "No account or profile is required.",
          "No Google Analytics or equivalent SDK.",
          "Calendar access is the only linked network service.",
          "The workspace is usable entirely offline."
        ],
        details: [
          {
            label: "Network surface",
            text:
              "The app has no telemetry pipeline, no crash-reporting endpoint and no account server. The visible network calls are a calendar the user linked, a release check and the support figure on the website."
          },
          {
            label: "Ownership",
            text:
              "The local database is the source of truth. There is no server-side copy to delete, export or recover."
          }
        ]
      },
      {
        name: "Dual-layer cryptographic protection",
        kicker: "SQLCipher · DPAPI",
        summary:
          "The database is encrypted at rest, and calendar credentials are sealed to the current Windows user.",
        points: [
          "SQLCipher with 256-bit AES for gungun.db.",
          "WAL checkpointing on exit.",
          "DPAPI-sealed refresh tokens in calendar-auth.bin.",
          "Another Windows account cannot decrypt the secrets."
        ],
        details: [
          {
            label: "Database",
            text:
              "The store lives at %LOCALAPPDATA%\\Gungun\\gungun.db and is encrypted with SQLCipher using 256-bit AES. On exit, a WAL checkpoint (PRAGMA wal_checkpoint(TRUNCATE)) folds the transaction log back into the database so no plaintext tail lingers."
          },
          {
            label: "Credential sealing",
            text:
              "Calendar refresh tokens and secrets are protected with the Windows Data Protection API for the current user security identifier, then written to calendar-auth.bin. Copying that file to another Windows account does not make it readable."
          }
        ]
      }
    ]
  },
  {
    number: "05",
    title: "Customization, globalization & packaging",
    kicker: "The last mile",
    intro:
      "Five palettes, a live glass surface, thirty-two translated catalogs and an installer that respects the Windows account it lands in.",
    features: [
      {
        name: "Thirty-two locale engine",
        kicker: "Offline · full parity",
        summary:
          "Thirty-two translated catalogs ship beside the executable, with English as the safe fallback.",
        points: [
          "32 translated catalogs, no language downloads.",
          "Keys and placeholders stay in parity with en-US.",
          "Missing translations fall back instantly.",
          "Script-specific typography for Indic languages."
        ],
        details: [
          {
            label: "Locale corpus",
            text:
              "The application reads locale files from beside the executable. The build checks that every language carries the same keys and placeholders; a missing line falls back to English rather than showing a blank or a key."
          },
          {
            label: "ScriptTypography",
            text:
              "The typography layer removes letter-spacing and applies a 1.55 line-height multiplier for Hindi, Marathi, Bengali, Telugu, Tamil, Kannada and Malayalam so stacked marks and connected headlines are not clipped."
          }
        ]
      },
      {
        name: "Palettes, glass & accessibility",
        kicker: "Five palettes · 12 px floor",
        summary:
          "Glass is the shipped surface, with four more palettes and a solid-paper fallback held to a measured contrast standard.",
        points: [
          "Glass, Graphite, Meadow, Sunset and Midnight.",
          "Liquid Glass with clarity and specular-outline controls.",
          "Solid paper fallback for any palette.",
          "Secondary ink at least 4.8:1; 12 px caption floor."
        ],
        details: [
          {
            label: "Five palettes",
            text:
              "Glass is the shipped Liquid Glass look. Graphite is grey-on-grey, Meadow is greener, Sunset is warm and Midnight uses dark cards with light ink. Each palette is a complete set of shell, card and ink colours rather than a single accent swap."
          },
          {
            label: "Surface model",
            text:
              "Liquid Glass and Solid paper are a separate choice from the palette. Glass clarity tunes the tint and veil; Specular outlines switch the 1px lit rim on every card and active tab; decorative edges and transparent cards have their own toggles. Changes apply in the live app without a restart, and the chosen ids persist in settings.json."
          },
          {
            label: "Accessibility",
            text:
              "Palette contrast is measured on the darkest card, not against a convenient background: secondary ink targets at least 4.8:1 and interactive borders stay above 3:1. Captions and labels do not go below 12 px, and keyboard navigation keeps the native system focus visuals."
          }
        ]
      },
      {
        name: "Silent upgrade & resilient installer",
        kicker: "NSIS · per-user · SHA-256",
        summary:
          "A roughly 75 MB setup with a per-user install, silent upgrade path and a published checksum.",
        points: [
          "About 75 MB setup and 280 MB installed.",
          ".NET 8 and Windows App SDK travel inside.",
          "No administrator UAC prompt.",
          "Silent /S /RELAUNCH upgrades and SHA-256 sidecar."
        ],
        details: [
          {
            label: "Install",
            text:
              "The NSIS package installs per user under %LOCALAPPDATA%\\Programs\\Gungun, so it does not need an administrator prompt. The self-contained payload includes the .NET runtime and Windows App SDK."
          },
          {
            label: "Upgrade",
            text:
              "A silent /S /RELAUNCH path asks the running process to close, waits for the DLLs to be released, swaps the binaries and restarts the app. The local database is outside the install tree and is left intact."
          },
          {
            label: "Verification",
            text:
              "Every release publishes an authoritative SHA-256 sidecar alongside the installer so the download can be checked before it is run."
          }
        ],
        shortcuts: ["/S", "/RELAUNCH"]
      }
    ]
  }
];

const TAG_TONES = ["bg-leaf text-inkSolid", "bg-sun text-inkSolid", "bg-blush text-inkSolid", "bg-paperDeep text-ink"];

function Tag({ children, index }: { children: ReactNode; index: number }) {
  return (
    <span className={`inline-flex w-fit rounded-full border-2 border-ink px-2.5 py-1 font-mono text-[9.5px] font-medium uppercase tracking-[0.12em] ${TAG_TONES[index % TAG_TONES.length]}`}>
      {children}
    </span>
  );
}

function Shortcut({ children }: { children: ReactNode }) {
  return (
    <kbd className="rounded-md border-2 border-ink bg-paper px-2 py-1 font-mono text-[10px] font-medium text-ink">
      {children}
    </kbd>
  );
}

export default function FeatureExplorer() {
  const [detailed, setDetailed] = useState(false);

  return (
    <>
      <section
        aria-label="Feature detail level"
        className="sticky top-0 z-30 border-y-2 border-ink bg-paper/95 px-5 py-3 backdrop-blur sm:px-6"
      >
        <div className="mx-auto flex max-w-shell flex-col gap-3 sm:flex-row sm:items-center sm:justify-between">
          <div>
            <p className="m-0 font-mono text-[10px] uppercase tracking-[0.16em] text-inkSoft">
              Choose how much of the machine you want to see
            </p>
            <p aria-live="polite" className="m-0 mt-1 text-[12px] font-medium text-ink">
              {detailed ? "Detailed architecture and specifications" : "Summary view: the capabilities at a glance"}
            </p>
          </div>

          <div
            aria-label="Feature view"
            className="sticker-card flex w-full max-w-[430px] gap-1 bg-paper p-1 sm:w-auto"
            role="group"
          >
            <button
              aria-controls="feature-pillars"
              aria-pressed={!detailed}
              className={`flex-1 rounded-[12px] px-3 py-2.5 text-[11px] font-bold uppercase tracking-[0.1em] transition-colors sm:flex-none ${
                !detailed ? "bg-ink text-paper" : "bg-transparent text-ink hover:bg-paperDeep"
              }`}
              onClick={() => setDetailed(false)}
              type="button"
            >
              Summary View
            </button>
            <button
              aria-controls="feature-pillars"
              aria-pressed={detailed}
              className={`flex-1 rounded-[12px] px-3 py-2.5 text-[11px] font-bold uppercase tracking-[0.1em] transition-colors sm:flex-none ${
                detailed ? "bg-ink text-paper" : "bg-transparent text-ink hover:bg-paperDeep"
              }`}
              onClick={() => setDetailed(true)}
              type="button"
            >
              Detailed Architecture &amp; Specs
            </button>
          </div>
        </div>
      </section>

      <div id="feature-pillars">
        {PILLARS.map((pillar) => (
          <section
            className="border-b-2 border-ink px-5 py-16 sm:px-6 sm:py-20"
            key={pillar.number}
          >
            <div className="mx-auto max-w-shell">
              <div className="grid gap-5 border-b-2 border-ink/20 pb-7 lg:grid-cols-[0.42fr_0.58fr] lg:items-end">
                <div>
                  <p className="m-0 font-mono text-[10px] uppercase tracking-[0.2em] text-inkSoft">
                    Pillar {pillar.number} / {pillar.kicker}
                  </p>
                  <h2 className="mt-3 font-display text-shout uppercase leading-[0.92]">
                    {pillar.title}
                  </h2>
                </div>
                <p className="m-0 text-[14.5px] leading-relaxed text-inkSoft lg:pb-1">
                  {pillar.intro}
                </p>
              </div>

              <div className={`mt-7 grid gap-5 ${detailed ? "lg:grid-cols-2" : "sm:grid-cols-2 xl:grid-cols-3"}`}>
                {pillar.features.map((feature, index) => (
                  <article className="sticker-card flex flex-col bg-paper p-5 sm:p-6" key={feature.name}>
                    <Tag index={index}>{feature.kicker}</Tag>
                    <h3 className="mt-3 font-display text-[24px] uppercase leading-none">
                      {feature.name}
                    </h3>
                    <p className="m-0 mt-3 text-[14px] leading-relaxed text-inkSoft">
                      {feature.summary}
                    </p>

                    {detailed ? (
                      <>
                        <dl className="mt-5 grid gap-4 border-t-2 border-ink/15 pt-4">
                          {feature.details.map((detail) => (
                            <div key={detail.label}>
                              <dt className="font-mono text-[10px] uppercase tracking-[0.14em] text-ink">
                                {detail.label}
                              </dt>
                              <dd className="m-0 mt-1.5 text-[13px] leading-relaxed text-inkSoft">
                                {detail.text}
                              </dd>
                            </div>
                          ))}
                        </dl>
                        {feature.shortcuts?.length ? (
                          <div className="mt-5 flex flex-wrap items-center gap-2 border-t-2 border-ink/15 pt-4">
                            <span className="font-mono text-[9.5px] uppercase tracking-[0.14em] text-inkSoft">
                              Keys
                            </span>
                            {feature.shortcuts.map((shortcut) => (
                              <Shortcut key={shortcut}>{shortcut}</Shortcut>
                            ))}
                          </div>
                        ) : null}
                      </>
                    ) : (
                      <ul className="mt-4 grid list-none gap-2 border-t-2 border-ink/15 p-0 pt-3">
                        {feature.points.map((point) => (
                          <li className="flex gap-2 text-[13px] leading-relaxed text-inkSoft" key={point}>
                            <span aria-hidden className="mt-[7px] h-1.5 w-1.5 shrink-0 rounded-full bg-ink" />
                            <span>{point}</span>
                          </li>
                        ))}
                      </ul>
                    )}
                  </article>
                ))}
              </div>
            </div>
          </section>
        ))}
      </div>
    </>
  );
}
