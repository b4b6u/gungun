"use client";

import { useState } from "react";

type Step = {
  title: string;
  body: string;
  note?: string;
};

type Chapter = {
  id: string;
  number: string;
  nav: string;
  title: string;
  intro: string;
  steps: Step[];
};

const CHAPTERS: Chapter[] = [
  {
    id: "touchpad",
    number: "01",
    nav: "Touchpad Edge-Slide",
    title: "Turn the touchpad edges into sliders.",
    intro:
      "Edge-Slide reads the precision touchpad's raw HID reports and turns a one-finger vertical slide into brightness or volume. It is not a mouse-wheel shortcut.",
    steps: [
      {
        title: "Confirm the hardware is a precision touchpad",
        body:
          "Open Windows Settings › Bluetooth & devices › Touchpad. The pad must expose Windows Precision Touchpad gestures and raw HID reports. Then open Gungun Settings › Touchpad: the Edge-Slide switch is offered only when a HID touch-pad collection is found.",
        note: "A generic mouse or a driver that hides raw reports cannot drive Edge-Slide. Gungun shows a notice instead of quietly falling back to wheel emulation."
      },
      {
        title: "Turn it on and choose the edge band",
        body:
          "Enable Touchpad Edge-Slide, then set Edge zone width between 5% and 20% of the pad. The default is 10%. A touch must begin inside that band; starting in the middle and drifting onto the edge is treated as a cursor move, not a slide."
      },
      {
        title: "Tune speed, direction and sides",
        body:
          "Sensitivity sets how far a full vertical traverse moves the level: Low is 45%, Medium 90%, High 180%. Invert reverses the up/down direction. Swap sides makes the left edge volume and the right edge brightness; the default is left brightness and right volume."
      },
      {
        title: "Decide what the HUD should do",
        body:
          "Show notch level pill draws the monochrome 200 × 30 pill at the top-centre of the active display. It updates live, never takes a click, and fades out after 1.2 seconds of quiet. If the shell is parked, a small standalone HUD window appears in the same footprint."
      },
      {
        title: "Keep ordinary touchpad gestures ordinary",
        body:
          "A second contact cancels the gesture, so two-finger scrolling and pinching are never half-captured. A 2% start deadzone absorbs taps, and new slides are suppressed for 250 ms after a keystroke so resting palms cannot move the level. Changes apply to the next touch without restarting Gungun."
      }
    ]
  },
  {
    id: "calendar",
    number: "02",
    nav: "Calendar OAuth",
    title: "Link a calendar without handing over the keys.",
    intro:
      "Gungun talks to Google Calendar or Microsoft Graph directly through an OAuth 2.0 authorization-code flow with PKCE and a loopback listener. There is no Gungun account server in the middle.",
    steps: [
      {
        title: "Create your own OAuth client",
        body:
          "In Google Cloud Console or Microsoft Entra, create a desktop/native OAuth client with a loopback redirect. Gungun uses the public client ID and, for Microsoft, the tenant. No client secret is stored in the app or sent to a Gungun server."
      },
      {
        title: "Paste the public identifiers into Settings",
        body:
          "Open Gungun Settings › Calendars, choose Google or Microsoft, then enter the client ID. Microsoft also asks for a tenant; common is the usual starting point. These identifiers are public and are saved to settings.json; tokens are not."
      },
      {
        title: "Finish in the browser loopback",
        body:
          "Choose Connect. Gungun opens the provider's consent page, then catches the redirect on a short-lived local listener such as http://127.0.0.1:<port>. The browser returns to the app with an authorization code; Gungun exchanges it for tokens locally. Refresh tokens and calendar secrets are DPAPI-sealed to your Windows user in calendar-auth.bin."
      },
      {
        title: "Set the reminder, not another alarm clock",
        body:
          "Ring the bell on an event for at the start, 5 minutes before or 10 minutes before. When it comes due, the top-edge reminder tray offers Snooze 5 min and Okay. Esc counts as Okay. Snooze re-arms the reminder five minutes later."
      }
    ]
  },
  {
    id: "triggers",
    number: "03",
    nav: "Hotkey & overlay",
    title: "Open the workspace without stealing focus.",
    intro:
      "The shortcut, hover band and collapsed pill are three ways into the same non-activating shell. Each can be tuned or turned off independently.",
    steps: [
      {
        title: "Rebind the global shortcut",
        body:
          "Open Settings › General and choose the open shortcut, Alt + N by default. Press a chord that includes Ctrl, Alt, Shift or Windows. Esc cancels capture. If Windows or another app already owns the chord, Gungun reports the collision instead of silently failing."
      },
      {
        title: "Tune or disable the hover band",
        body:
          "The top-edge hover band is a 240 × 6 px sensor at the top-centre of the work area. Turn Open on hover off in Settings › General if you only want the hotkey or the pill. The band follows the active display when monitors or DPI change."
      },
      {
        title: "Hide the collapsed pill if you want no furniture",
        body:
          "Settings › Shell controls the folded pill. Hide it for a completely invisible hotkey-only workflow; the shortcut and the top edge still open the workspace. The pill can also stay visible only after a hover, rather than from launch."
      },
      {
        title: "Know what a failed pointer probe looks like",
        body:
          "PointerProbeService owns the low-level mouse hook on a background thread. It starts without blocking the UI, posts pointer events through the dispatcher, and marshals a failure onto the UI thread as a visible banner. If the hover band stops responding, check that banner and the log instead of restarting blindly."
      }
    ]
  },
  {
    id: "data",
    number: "04",
    nav: "Database & backup",
    title: "Take the workspace with you, safely.",
    intro:
      "Gungun is local-first, which also means backups are yours to make. The database, its key and the calendar seal are three separate files in one folder.",
    steps: [
      {
        title: "Find the data folder",
        body:
          "Open Settings › Data & Privacy and choose Show folder, or open %LOCALAPPDATA%\\Gungun in Explorer. gungun.db is the encrypted workspace. db.key is the DPAPI-sealed database key; calendar-auth.bin holds the sealed calendar credentials; settings.json holds preferences and public OAuth identifiers."
      },
      {
        title: "Quit before copying",
        body:
          "Use the tray menu to quit Gungun, then copy the folder. On exit the repository folds the write-ahead log back into the database with PRAGMA wal_checkpoint(TRUNCATE), so there is no half-written transaction log to carry along."
      },
      {
        title: "Keep the database and its key together",
        body:
          "A copy of gungun.db without the matching db.key cannot be opened. Back up both, plus calendar-auth.bin and settings.json if you want the linked calendar and preferences to survive. The key is sealed to your Windows user, so another account cannot decrypt the copy."
      },
      {
        title: "Restore into the same Windows account",
        body:
          "Quit Gungun, replace the folder with the backup, and start the app. Restoring under a different Windows user will not unseal the key or the calendar credentials. Gungun has no cloud copy to recover from, so keep the backup somewhere you trust."
      }
    ]
  }
];

export default function HowToGuide() {
  const [activeId, setActiveId] = useState(CHAPTERS[0].id);
  const [completed, setCompleted] = useState<Record<string, boolean>>({});
  const active = CHAPTERS.find((chapter) => chapter.id === activeId) ?? CHAPTERS[0];
  const totalSteps = CHAPTERS.reduce((total, chapter) => total + chapter.steps.length, 0);
  const completedSteps = Object.values(completed).filter(Boolean).length;
  const activeDone = active.steps.filter((_, index) => completed[`${active.id}-${index}`]).length;

  const toggle = (id: string) => {
    setCompleted((current) => ({ ...current, [id]: !current[id] }));
  };

  return (
    <div className="grid gap-8 lg:grid-cols-[255px_minmax(0,1fr)] lg:items-start lg:gap-12">
      <aside className="sticker-card bg-paper p-4 sm:p-5 lg:sticky lg:top-6">
        <div className="flex items-end justify-between gap-3 border-b-2 border-ink/15 pb-4">
          <div>
            <p className="m-0 font-mono text-[9px] uppercase tracking-[0.16em] text-inkSoft">
              Your progress
            </p>
            <p className="m-0 mt-1 font-display text-[30px] uppercase leading-none text-ink">
              {completedSteps}/{totalSteps}
            </p>
          </div>
          <span className="rounded-full border-2 border-ink bg-sun px-2.5 py-1 font-mono text-[9px] uppercase tracking-[0.1em] text-inkSolid">
            Steps
          </span>
        </div>

        <div
          aria-hidden
          className="mt-3 h-2 overflow-hidden rounded-full border border-ink bg-paperDeep"
        >
          <div
            className="h-full bg-ink transition-[width] duration-200"
            style={{ width: `${(completedSteps / totalSteps) * 100}%` }}
          />
        </div>

        <nav aria-label="How-to chapters" className="mt-5 grid gap-1.5">
          {CHAPTERS.map((chapter) => {
            const isActive = chapter.id === active.id;
            return (
              <button
                aria-controls="guide-panel"
                aria-pressed={isActive}
                className={`flex items-start gap-2.5 rounded-[11px] border-2 px-3 py-2.5 text-left transition-colors ${
                  isActive
                    ? "border-ink bg-ink text-paper"
                    : "border-transparent text-ink hover:border-ink hover:bg-paperDeep"
                }`}
                key={chapter.id}
                onClick={() => setActiveId(chapter.id)}
                type="button"
              >
                <span className="font-mono text-[9px] leading-5 opacity-75">{chapter.number}</span>
                <span className="text-[11px] font-bold uppercase leading-5 tracking-[0.08em]">
                  {chapter.nav}
                </span>
              </button>
            );
          })}
        </nav>

        <p className="m-0 mt-5 border-t-2 border-ink/15 pt-4 text-[11px] leading-relaxed text-inkSoft">
          Check off a step when it is done. The marks stay on this page; they are not
          stored in the app.
        </p>
      </aside>

      <section aria-labelledby="guide-title" className="min-w-0" id="guide-panel">
        <div className="flex flex-wrap items-center gap-2">
          <span className="rounded-full border-2 border-ink bg-leaf px-3 py-1 font-mono text-[9px] font-semibold uppercase tracking-[0.14em] text-inkSolid">
            Chapter {active.number}
          </span>
          <span className="font-mono text-[10px] uppercase tracking-[0.12em] text-inkSoft">
            {activeDone}/{active.steps.length} steps in this chapter
          </span>
        </div>

        <h2 className="mt-4 max-w-2xl font-display text-scene uppercase leading-[0.9]" id="guide-title">
          {active.title}
        </h2>
        <p className="mt-4 max-w-2xl text-[15px] leading-relaxed text-inkSoft">{active.intro}</p>

        <ol className="mt-7 grid list-none gap-3 p-0">
          {active.steps.map((step, index) => {
            const stepId = `${active.id}-${index}`;
            const done = Boolean(completed[stepId]);
            return (
              <li className={`sticker-card p-5 sm:p-6 ${done ? "bg-paperDeep" : "bg-paper"}`} key={stepId}>
                <div className="flex items-start gap-4">
                  <button
                    aria-label={done ? `Mark step ${index + 1} incomplete` : `Mark step ${index + 1} complete`}
                    aria-pressed={done}
                    className={`mt-0.5 grid h-8 w-8 shrink-0 place-items-center rounded-full border-2 border-ink font-mono text-[11px] transition-colors ${
                      done ? "bg-ink text-paper" : "bg-paper text-ink hover:bg-paperDeep"
                    }`}
                    onClick={() => toggle(stepId)}
                    type="button"
                  >
                    {done ? "✓" : String(index + 1).padStart(2, "0")}
                  </button>

                  <div className="min-w-0">
                    <p className="m-0 font-mono text-[9px] uppercase tracking-[0.14em] text-inkSoft">
                      Step {String(index + 1).padStart(2, "0")}
                    </p>
                    <h3 className="mt-1 font-display text-[23px] uppercase leading-none text-ink">
                      {step.title}
                    </h3>
                    <p className="m-0 mt-3 text-[13.5px] leading-relaxed text-inkSoft">{step.body}</p>
                    {step.note ? (
                      <p className="m-0 mt-3 border-l-2 border-orange pl-3 text-[12px] leading-relaxed text-inkSoft">
                        {step.note}
                      </p>
                    ) : null}
                  </div>
                </div>
              </li>
            );
          })}
        </ol>

        <div className="mt-6 flex flex-wrap items-center justify-between gap-3 border-t-2 border-ink/15 pt-5">
          <p className="m-0 text-[11px] uppercase tracking-[0.12em] text-inkSoft">
            Chapter {active.number} of {String(CHAPTERS.length).padStart(2, "0")}
          </p>
          <div className="flex gap-2">
            {CHAPTERS.map((chapter) => (
              <button
                aria-label={`Open chapter ${chapter.number}: ${chapter.nav}`}
                className={`h-2.5 w-2.5 rounded-full border border-ink ${
                  chapter.id === active.id ? "bg-ink" : "bg-paper"
                }`}
                key={chapter.id}
                onClick={() => setActiveId(chapter.id)}
                type="button"
              />
            ))}
          </div>
        </div>
      </section>
    </div>
  );
}
