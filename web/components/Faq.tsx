import Link from "next/link";

const QUESTIONS = [
  {
    question: "How does the non-activating overlay work?",
    answer:
      "The shell is a WinUI 3 surface with the Win32 extended styles WS_EX_TOPMOST, WS_EX_TOOLWINDOW and WS_EX_NOACTIVATE. It can sit above a game, terminal or editor and accept clicks on its cards without becoming the foreground window. Only an explicit text field, such as task entry or Notepad, asks for the keyboard."
  },
  {
    question: "Does Touchpad Edge-Slide work on every Windows laptop?",
    answer:
      "No. It needs a Windows Precision Touchpad that exposes raw HID multi-touch reports. Gungun checks for a HID touch-pad collection and shows the switch only when one is present; a generic mouse, an older trackpad or a laptop whose driver hides raw reports will not drive it. When the hardware is unavailable, Gungun says so in Settings instead of falling back to wheel emulation."
  },
  {
    question: "Where is my data stored and is it safe?",
    answer:
      "Everything stays in %LOCALAPPDATA%\\Gungun. Tasks, notes and focus history live in gungun.db, encrypted with SQLCipher using 256-bit AES; the key is DPAPI-sealed to your Windows user. Calendar refresh tokens are sealed with DPAPI in calendar-auth.bin. There is no telemetry, no analytics, no crash reporter and no account."
  },
  {
    question: "Why does Windows SmartScreen appear on first install?",
    answer:
      "Gungun is an unsigned open-source build, so Windows has little reputation data for the installer. Click More info, then Run anyway. The separate install guide walks through it. Every release also publishes a SHA-256 sidecar; compare it with Get-FileHash before running the file if you want to verify the exact bytes."
  },
  {
    question: "How do updates work?",
    answer:
      "With Automatic updates enabled, Gungun checks GitHub Releases in the background at most once every six hours; Manual mode leaves the check to Settings. A downloaded installer is checked against the release's published SHA-256 before it is run. Your data lives outside the install folder, so an update replaces the app without replacing the workspace."
  },
  {
    question: "Is Gungun truly free?",
    answer:
      "Yes. It is one MIT-licensed build with no paid tier, no locked cards and no account. Ko-fi is a tip jar for the project, not a licence or a feature key."
  }
] as const;

export default function Faq() {
  return (
    <section className="scroll-mt-24 border-t-2 border-ink bg-paper px-5 py-20 sm:px-6" id="faq">
      <div className="mx-auto max-w-shell">
        <div className="grid gap-6 lg:grid-cols-[0.4fr_0.6fr] lg:items-start lg:gap-14">
          <div className="lg:sticky lg:top-6">
            <p className="m-0 font-mono text-[10px] uppercase tracking-[0.2em] text-inkSoft">
              Straight answers
            </p>
            <h2 className="mt-4 font-display text-shout uppercase leading-[0.9]">
              Questions, before the install.
            </h2>
            <p className="mt-5 max-w-sm text-[14.5px] leading-relaxed text-inkSoft">
              The short version of the architecture, the hardware requirement and the
              first-run Windows prompt. The How-to guide has the step-by-step version.
            </p>
            <Link
              className="mt-6 inline-flex min-h-11 items-center rounded-full border-2 border-ink bg-paper px-5 text-[10.5px] font-bold uppercase tracking-[0.14em] text-ink transition-colors hover:bg-paperDeep"
              href="/how-to"
            >
              Open the How-to guide <span aria-hidden className="ml-2">&rarr;</span>
            </Link>
          </div>

          <div className="grid gap-3">
            {QUESTIONS.map((item) => (
              <details className="group sticker-card bg-paper px-5 py-1" key={item.question}>
                <summary className="flex cursor-pointer list-none items-center justify-between gap-5 py-4 text-[13.5px] font-bold leading-snug text-ink [&::-webkit-details-marker]:hidden">
                  <span>{item.question}</span>
                  <span
                    aria-hidden
                    className="grid h-6 w-6 shrink-0 place-items-center rounded-full border-2 border-ink font-mono text-[13px] leading-none transition-transform group-open:rotate-45"
                  >
                    +
                  </span>
                </summary>
                <p className="m-0 border-t-2 border-ink/15 pb-5 pt-4 text-[13.5px] leading-relaxed text-inkSoft">
                  {item.answer}
                </p>
              </details>
            ))}
          </div>
        </div>
      </div>
    </section>
  );
}
