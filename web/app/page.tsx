/**
 * The landing page. Everything the site says about the app — the workspace tour, the three ways in,
 * calendar, customize, insights, the local-first facts and the install steps — set in the poster
 * language: cream stock, green ink, one loud orange, pastel cut-out cards and display type.
 */

import Image from "next/image";
import CopyCommand from "../components/CopyCommand";
import SiteFooter from "../components/SiteFooter";
import SiteHeader from "../components/SiteHeader";
import TouchpadDemo from "../components/TouchpadDemo";
import { OG_IMAGE, SITE_URL } from "../lib/site";

/** Same SoftwareApplication block the standalone page carried, minus the placeholder repo link. */
const STRUCTURED_DATA = {
  "@context": "https://schema.org",
  "@type": "SoftwareApplication",
  name: "Gungun",
  alternateName: "Gungun for Windows",
  url: `${SITE_URL}/`,
  description:
    "A top-edge overlay for Windows: tasks, a focus timer, a scratchpad and today's calendar drop out of the notch. Local-first, no account, WinUI 3.",
  applicationCategory: "ProductivityApplication",
  applicationSubCategory: "Desktop productivity overlay",
  operatingSystem: "Windows 10, Windows 11",
  softwareVersion: "1.0.1",
  isAccessibleForFree: true,
  inLanguage: "en",
  offers: {
    "@type": "Offer",
    price: "0",
    priceCurrency: "USD",
    availability: "https://schema.org/InStock"
  },
  image: `${SITE_URL}${OG_IMAGE.url}`,
  screenshot: [
    `${SITE_URL}/docs/gungun-expanded.png`,
    `${SITE_URL}/docs/gungun-customize.png`,
    `${SITE_URL}/docs/gungun-insights.png`
  ],
  featureList: [
    "Non-activating top-edge overlay opened by a shortcut, the top-edge hover band or the collapsed notch pill",
    "Tasks with one-line capture, a completion ring and a cleared section that keeps its date",
    "Deadline-derived focus timer with extend chips, pause on suspend and a completion chime",
    "Self-saving scratchpad that lifts a line into Tasks with Ctrl+Enter",
    "Today's calendar from one linked Google or Microsoft account, with a reminder tray and snooze",
    "Seven-day Insights chart drawn natively from a local SQLite file",
    "Week board, Clips clipboard clothesline, top-edge File Shelf, and end-of-day Wrap-up",
    "Natural-language task entry, 32 bundled languages, ten themes, and a local MCP server",
    "Local-first storage: no account, no telemetry, DPAPI-encrypted calendar tokens"
  ]
};

/** The four beats of the story the hummingbird carries across the page. */
const STORY = [
  {
    number: "01",
    tag: "The dart",
    title: "Attention darts.",
    copy: "A notification, an open tab, a chime from a calendar you forgot you linked. Every ping is a flower worth checking, and none of them are the thing you sat down to do."
  },
  {
    number: "02",
    tag: "The branch",
    title: "Find one place to land.",
    copy: "Alt + N drops a single strip out of the top edge: tasks, a timer, a note, today. It never covers the app you are working in and never takes your keyboard away from it."
  },
  {
    number: "03",
    tag: "The hold",
    title: "Twenty-five minutes, one task.",
    copy: "The countdown runs from a deadline rather than from ticks, so a busy machine cannot make it drift. Nothing in the strip rewards you for checking something else."
  },
  {
    number: "04",
    tag: "The return",
    title: "The branch stays.",
    copy: "Tick the rows off, close the note, fold the notch back into the edge. Nothing to maintain, nothing to log into — the next dithering spell already has somewhere to go."
  }
] as const;

const FEATURES = [
  {
    title: "Tasks",
    copy: "Type a line, press Enter. The ring on the left completes it, completed rows sink to the bottom, and every check-off feeds the weekly chart.",
    points: ["One-line capture", "Strikethrough, then re-sort", "Cleared tasks keep their date"],
    fill: "#9CC3A6",
    rotate: "-1.2deg"
  },
  {
    title: "Focus timer",
    copy: "A 25-minute countdown derived from a deadline, not from ticks — a busy machine cannot make it drift. Sleeping the PC pauses it.",
    points: ["5 / 10 / 15 min extend chips", "Pauses on suspend", "Bird call at 00:00"],
    fill: "#B8A9E0",
    rotate: "0.9deg"
  },
  {
    title: "Notepad",
    copy: "A scratch page with no title, no file and no save button. It writes itself 700 ms after you stop typing.",
    points: ["Word count and save state", "Ctrl + Enter lifts a line into Tasks", "Saves on quit"],
    fill: "#DFDC7A",
    rotate: "-0.7deg"
  },
  {
    title: "Calendar",
    copy: "Today's events, one row each, each with a bell. Link Google or Microsoft — one at a time, from your own OAuth client.",
    points: ["Today only, on purpose", "Reminders at the start or before", "Snooze 5 min, or Okay"],
    fill: "#9CC1DF",
    rotate: "1.1deg"
  }
] as const;

const ENTRIES = [
  {
    key: "Alt + N",
    title: "Your shortcut",
    copy: "Click the chord in Customize and press a new one. If Windows already owns it, Gungun keeps the old one and tells you why. Esc cancels."
  },
  {
    key: "Top edge",
    title: "The hover band",
    copy: "A thin strip at the top of the work area opens the workspace as the pointer crosses it. There is a switch for that too."
  },
  {
    key: "Pill",
    title: "The collapsed notch",
    copy: "Folded away, Gungun is a small black pill with the name and the countdown. Hide the pill and it disappears completely — the shortcut and the top edge still open it."
  }
] as const;

const FACTS = [
  {
    value: "0",
    title: "Accounts",
    copy: "No sign-up, no profile, no sync service. The calendar uses your own OAuth client, not ours."
  },
  {
    value: "1",
    title: "SQLite file",
    copy: "%LOCALAPPDATA%\\Gungun\\gungun.db holds the tasks, the note and every focus session."
  },
  {
    value: "DPAPI",
    title: "Encrypted tokens",
    copy: "Calendar credentials are sealed to your Windows user, so another account on the machine cannot read them."
  }
] as const;

/** A small tracked label — the editorial standing head over a headline. */
function Kicker({ children, className = "" }: { children: React.ReactNode; className?: string }) {
  return (
    <p
      className={`m-0 text-[10.5px] font-bold uppercase tracking-[0.24em] ${className}`}
    >
      {children}
    </p>
  );
}

/** A titled text column beside a screenshot; `flip` puts the shot on the left for the rhythm. */
function SplitSection({
  id,
  eyebrow,
  title,
  paragraphs,
  children,
  flip = false,
  caption
}: {
  id: string;
  eyebrow: string;
  title: string;
  paragraphs: readonly string[];
  children: React.ReactNode;
  flip?: boolean;
  caption?: React.ReactNode;
}) {
  return (
    <section
      id={id}
      className="mx-auto grid max-w-shell scroll-mt-24 items-center gap-10 px-5 py-16 sm:px-6 lg:grid-cols-2 lg:gap-16"
    >
      <div className={flip ? "lg:order-2" : undefined}>
        <Kicker className="mb-4 inline-block rotate-[-1.5deg] border-2 border-ink bg-sun px-2.5 py-1 text-inkSolid">
          {eyebrow}
        </Kicker>
        <h2 className="m-0 font-display text-[clamp(2rem,4.6vw,3.4rem)] uppercase leading-[0.9]">
          {title}
        </h2>
        {paragraphs.map((paragraph) => (
          <p key={paragraph} className="mt-4 text-[15.5px] leading-relaxed text-muted">
            {paragraph}
          </p>
        ))}
      </div>
      <figure className={flip ? "m-0 lg:order-1" : "m-0"}>{children}</figure>
      {caption ? (
        <figcaption className="order-last text-[12px] uppercase tracking-[0.14em] text-muted lg:col-span-2">
          {caption}
        </figcaption>
      ) : null}
    </section>
  );
}

export default function Home() {
  return (
    <div className="relative z-10">
      <script
        type="application/ld+json"
        dangerouslySetInnerHTML={{ __html: JSON.stringify(STRUCTURED_DATA) }}
      />
      <SiteHeader />

      <main id="main-content">
        {/* Hero */}
        <section className="relative overflow-hidden px-5 pb-10 pt-12 sm:px-6 sm:pt-16">
          <div className="mx-auto max-w-shell text-center">
            <h1 className="mx-auto max-w-5xl font-display text-hero uppercase">
              <span className="display-shadow -rotate-1 inline-block text-orange">Your day,</span>{" "}
              <span className="display-shadow inline-block">perfectly</span>{" "}
              <span className="display-shadow rotate-1 inline-block">anchored.</span>
            </h1>

            <p className="mx-auto mt-8 max-w-xl text-[17px] leading-relaxed text-inkSoft">
              Gungun hangs off the top edge of your screen. Pull it down and your tasks, a focus
              timer, a scratchpad and today&rsquo;s calendar are already open — without stealing
              focus from the app you are working in.
            </p>

            <div className="mt-9 flex flex-wrap items-center justify-center gap-4">
              <a
                className="rounded-full border-2 border-ink bg-orange px-7 py-3 text-[12px] font-bold uppercase tracking-[0.16em] text-paper shadow-sticker transition-transform hover:-translate-y-0.5 hover:bg-red"
                href="/download-steps"
              >
                Download Gungun &mdash; free
              </a>
              <a
                className="rounded-full border-2 border-ink bg-paper px-7 py-3 text-[12px] font-bold uppercase tracking-[0.16em] text-ink transition-transform hover:-translate-y-0.5 hover:bg-sun"
                href="#workspace"
              >
                See what&rsquo;s inside
              </a>
            </div>

            <p className="mt-6 text-[11px] font-medium uppercase tracking-[0.18em] text-muted">
              Free to use &middot; Unlimited updates &middot; No account
            </p>
          </div>

          {/* The overlay itself, recorded: the same four cards the app drops out of the notch. */}
          <figure className="relative mx-auto mt-14 max-w-[1100px]">
            <video
              aria-label="Screen recording of the Gungun workspace: tasks, focus timer, notepad and events at the top edge"
              autoPlay
              className="block h-auto w-full border-2 border-ink bg-ink"
              controls
              loop
              muted
              playsInline
              poster="/docs/gungun-expanded.png"
              src="/gungun-demo.mp4"
            />
            <figcaption className="mt-5 flex flex-wrap items-center justify-center gap-x-5 gap-y-2 text-[10.5px] font-bold uppercase tracking-[0.16em] text-muted">
              <span>Fig. 01 &mdash; the workspace, recorded</span>
              <span aria-hidden className="text-orange">
                &darr;&darr;&darr;
              </span>
            </figcaption>
          </figure>
        </section>

        {/* The story the bird is telling */}
        <section id="story" className="px-5 py-20 sm:px-6">
          <div className="mx-auto max-w-shell">
            <div className="mx-auto max-w-3xl text-center">
              <Kicker className="inline-block rotate-[-1.5deg] border-2 border-ink bg-leaf px-2.5 py-1 text-inkSolid">
                The story
              </Kicker>
              <h2 className="mt-5 font-display text-shout uppercase leading-[0.94]">
                Reclaiming focus, one branch at a time.
              </h2>
              <p className="mx-auto mt-5 max-w-lg text-[16px] leading-relaxed text-muted">
                A hummingbird never holds still for long — it darts, hovers, darts again. So does
                attention. Gungun is not a cage for it; it is one branch worth coming back to, and
                this bird is on its way across the page to prove it.
              </p>
            </div>

            <ol className="mt-14 grid list-none grid-cols-1 gap-6 p-0 md:grid-cols-2">
              {STORY.map((beat, index) => (
                <li
                  key={beat.number}
                  className="reveal sticker-card bg-paper p-7"
                  style={{ transform: index % 2 ? "rotate(0.6deg)" : "rotate(-0.6deg)" }}
                >
                  <div className="flex items-baseline gap-3">
                    <span className="font-display text-[40px] uppercase leading-none text-orange">
                      {beat.number}
                    </span>
                    <span className="text-[10px] font-bold uppercase tracking-[0.22em] text-ink/50">
                      {beat.tag}
                    </span>
                  </div>
                  <h3 className="mt-3 font-display text-[27px] uppercase leading-none">
                    {beat.title}
                  </h3>
                  <p className="m-0 mt-3 text-[14px] leading-relaxed text-muted">{beat.copy}</p>
                </li>
              ))}
            </ol>
          </div>
        </section>

        {/* The workspace — the standard canvas, not a loud orange band */}
        <section id="workspace" className="scroll-mt-24 bg-paper px-5 py-20 text-ink sm:px-6">
          <div className="mx-auto max-w-shell">
            <div className="mx-auto max-w-2xl text-center">
              <h2 className="font-display text-scene uppercase">
                <span className="display-shadow inline-block -rotate-1">Four cards.</span>{" "}
                <span className="display-shadow inline-block">Nothing</span>{" "}
                <span className="display-shadow inline-block rotate-1">to arrange.</span>
              </h2>
              <p className="mx-auto mt-6 max-w-lg text-[16px] leading-relaxed text-muted">
                They arrive in one strip that never covers the app underneath. Hide the ones
                you do not use, drag them into your own order.
              </p>
            </div>

            <div className="mt-14 grid grid-cols-1 gap-6 sm:grid-cols-2 lg:grid-cols-4">
              {FEATURES.map((feature, index) => (
                <article
                  key={feature.title}
                  className="sticker-card flex flex-col p-6 text-inkSolid transition-transform duration-200 hover:-translate-y-1"
                  style={{ backgroundColor: feature.fill, transform: `rotate(${feature.rotate})` }}
                >
                  <span className="font-mono text-[11px] tracking-[0.1em] opacity-60">
                    0{index + 1}
                  </span>
                  <h3 className="mt-3 font-display text-[30px] uppercase leading-none">
                    {feature.title}
                  </h3>
                  <p className="mt-3 text-[13.5px] leading-relaxed">{feature.copy}</p>
                  <ul className="mt-4 list-none space-y-1.5 border-t-2 border-inkSolid/25 p-0 pt-3 text-[12.5px]">
                    {feature.points.map((point) => (
                      <li key={point} className="flex gap-2">
                        <span aria-hidden className="text-inkSolid/60">
                          &rarr;
                        </span>
                        {point}
                      </li>
                    ))}
                  </ul>
                </article>
              ))}
            </div>

            <p className="mt-12 text-center text-[11px] font-bold uppercase tracking-[0.2em] text-muted">
              Local-first &middot; No account &middot; Your calendar tokens never leave the PC
            </p>
          </div>
        </section>

        {/* Three ways in */}
        <section className="px-5 py-20 sm:px-6">
          <div className="mx-auto max-w-shell">
            <div className="max-w-2xl">
              <Kicker className="mb-4 inline-block rotate-[-1.5deg] border-2 border-ink bg-blush px-2.5 py-1 text-inkSolid">
                Getting in
              </Kicker>
              <h2 className="font-display text-shout uppercase leading-[0.9]">
                Three ways in. Pick one.
              </h2>
              <p className="mt-5 text-[15.5px] leading-relaxed text-muted">
                The overlay is deliberately non-activating: clicking a card never moves your keyboard
                focus out of the editor you are in. Only a text field asks for it, and only when you
                click.
              </p>
            </div>

            <ol className="mt-10 grid list-none grid-cols-1 gap-6 p-0 sm:grid-cols-3">
              {ENTRIES.map((entry, index) => (
                <li key={entry.key} className="sticker-card bg-paper p-6">
                  <span className="rounded-full border-2 border-ink bg-sun px-3 py-1 text-inkSolid font-mono text-[11px]">
                    {entry.key}
                  </span>
                  <h3 className="mt-4 font-display text-[26px] uppercase leading-none">
                    {entry.title}
                  </h3>
                  <p className="m-0 mt-2.5 text-[13.5px] leading-relaxed text-muted">{entry.copy}</p>
                  <span className="mt-4 block text-[11px] font-bold uppercase tracking-[0.18em] text-ink/40">
                    0{index + 1}
                  </span>
                </li>
              ))}
            </ol>
          </div>
        </section>

        {/* Touchpad edge slide */}
        <section
          className="scroll-mt-24 border-t-2 border-ink bg-paperDeep px-5 py-20 sm:px-6"
          id="touchpad"
        >
          <div className="mx-auto max-w-shell">
            <div className="grid gap-10 lg:grid-cols-[0.44fr_0.56fr] lg:items-center lg:gap-14">
              <div>
                <Kicker className="mb-4 inline-block rotate-[-1.5deg] border-2 border-ink bg-blush px-2.5 py-1 text-inkSolid">
                  Hardware & touchpad
                </Kicker>
                <h2 className="font-display text-shout uppercase leading-[0.9]">
                  The edge of the trackpad is a slider.
                </h2>
                <p className="mt-5 max-w-xl text-[15.5px] leading-relaxed text-inkSoft">
                  On a Windows Precision Touchpad, a one-finger vertical slide along the
                  left edge changes brightness and the right edge changes volume. No
                  mouse-wheel emulation, no extra driver and no focus stolen from the app
                  underneath.
                </p>
                <ul className="mt-6 grid list-none gap-2.5 p-0 text-[13px] leading-relaxed text-inkSoft">
                  {[
                    "Raw HID reports from the touchpad's own digitizer collection.",
                    "5–20% edge bands, a 2% start deadzone and 45/90/180% sensitivity.",
                    "A small monochrome HUD pill that fades after a moment.",
                    "Two fingers cancel; typing suppresses new slides for 250 ms."
                  ].map((point) => (
                    <li className="flex gap-2.5" key={point}>
                      <span aria-hidden className="mt-[7px] h-1.5 w-1.5 shrink-0 rounded-full bg-ink" />
                      <span>{point}</span>
                    </li>
                  ))}
                </ul>
                <a
                  className="mt-7 inline-flex min-h-11 items-center rounded-full border-2 border-ink bg-paper px-5 text-[10.5px] font-bold uppercase tracking-[0.14em] text-ink transition-colors hover:bg-paperDeep"
                  href="/how-to"
                >
                  Set up Edge-Slide <span aria-hidden className="ml-2">&rarr;</span>
                </a>
              </div>

              <TouchpadDemo />
            </div>
          </div>
        </section>

        {/* Calendar */}
        <SplitSection
          eyebrow="Calendar & reminders"
          id="calendar"
          title="A reminder that looks like the timer."
          paragraphs={[
            "Link Google Calendar or Microsoft Calendar through OAuth with PKCE. Tokens are encrypted with DPAPI for your Windows user and never leave the machine; only the public client ID and tenant are written to settings.",
            "Ring the bell on an event — at the start, 5 or 10 minutes before. When it comes due, the same tray that ends a focus session drops down: the hummingbird, the event, the time, and two buttons."
          ]}
          caption="Snooze pushes it five minutes out. Okay dismisses it. Esc counts as Okay."
        >
          <div className="sticker-card bg-paperDeep p-6">
            <Image
              alt="The Gungun reminder tray: hummingbird mark, event title, a muted Reminder line, and two pills — Snooze 5 min and Okay."
              className="h-auto w-full"
              height={92}
              src="/docs/gungun-reminder.png"
              width={560}
            />
          </div>
        </SplitSection>

        {/* Customize */}
        <SplitSection
          eyebrow="Customize"
          flip
          id="customize"
          title="Set once, then forget it."
          paragraphs={[
            "General holds the shortcut, the hover band and the pill switch. Focus holds the session length, the completion sound, the chime volume and the expiry tray. Workspace holds card order and visibility.",
            "The gear beside the tabs opens Settings: the calendar link, privacy and data, permissions and updates, a link to this page, and five palettes — Glass (the shipped one), Graphite, Meadow, Sunset and Midnight — that repaint both windows the moment you pick one, plus a card surface (liquid glass or solid paper), a glass-clarity slider and the specular/pointer toggles. Reset to default restores the shipped cards, sounds and colours, and keeps your shortcut, your calendar link and your data."
          ]}
          caption={
            <>
              Three cards in the notch, one settings window behind the gear — and one file: everything
              lands in <code className="font-mono">settings.json</code>.
            </>
          }
        >
          <div className="sticker-card overflow-hidden bg-ink">
            <Image
              alt="Gungun's Customize view: a mint General card with the shortcut, hover and pill switches, a lilac Focus card, and a sky card for card order and visibility."
              className="h-auto w-full"
              height={480}
              src="/docs/gungun-customize.png"
              width={1000}
            />
          </div>
        </SplitSection>

        {/* Insights */}
        <SplitSection
          eyebrow="Insights"
          id="insights"
          title="Seven days, two ways to read them."
          paragraphs={[
            "The week you just had, beside the week before it: tasks completed or minutes focused, whichever you are in the mood to face. Every bar is drawn natively from the same SQLite file the cards write to — no charting library, no cloud round trip.",
            "If nothing has been logged yet, it says so instead of drawing an empty chart."
          ]}
          caption="Hover a column for the day's numbers."
        >
          <div className="sticker-card overflow-hidden bg-ink">
            <Image
              alt="The Insights tab: the week's headline and task count on a Momentum card, beside a bar chart of the last seven days."
              className="h-auto w-full"
              height={450}
              src="/docs/gungun-insights.png"
              width={1040}
            />
          </div>
        </SplitSection>

        {/* Everything included — open source */}
        <section id="more" className="scroll-mt-24 border-t-2 border-ink bg-paper px-5 py-20 sm:px-6">
          <div className="mx-auto max-w-shell">
            <div className="mx-auto max-w-2xl text-center">
              <Kicker className="inline-block rotate-[-1.5deg] border-2 border-ink bg-sun px-2.5 py-1 text-inkSolid">
                Open source · All included
              </Kicker>
              <h2 className="mt-5 font-display text-shout uppercase leading-[0.94]">
                More of the bird.
              </h2>
              <p className="mx-auto mt-5 max-w-lg text-[16px] leading-relaxed text-muted">
                Every board, palette and tool ships unlocked under the MIT licence — no account, no
                paywall, no feature tier.
              </p>
            </div>

            <div className="mt-14 grid grid-cols-1 gap-6 sm:grid-cols-2 lg:grid-cols-3">
              {[
                {
                  title: "Week board",
                  copy: "Seven days laid flat: drag tasks from the inbox onto a day, stack focus sessions, and see today's events beside them.",
                  fill: "#c9c2ea"
                },
                {
                  title: "Clips",
                  copy: "A clipboard clothesline that catches text and screenshots as you copy them, with one-click paste back and OCR search.",
                  fill: "#b8cd49"
                },
                {
                  title: "Shelf",
                  copy: "Drag files to the top edge of the screen and a strip meets them. Paths stay local — nothing is copied or moved.",
                  fill: "#ffcf4a"
                },
                {
                  title: "32 languages",
                  copy: "Every label, tooltip and date format ships inside the app, offline — including full Indic script support.",
                  fill: "#f5b6bf"
                },
                {
                  title: "NLP task entry",
                  copy: "\"Call the dentist tomorrow at 3pm\" parses the deadline straight from the sentence and leaves the title clean.",
                  fill: "#b8cd49"
                },
                {
                  title: "MCP server",
                  copy: "An opt-in local Model Context Protocol server exposes tasks, notes and focus sessions to agents on your PC.",
                  fill: "#c9c2ea"
                }
              ].map((feature, index) => (
                <article
                  key={feature.title}
                  className="sticker-card flex flex-col p-6 text-inkSolid transition-transform duration-200 hover:-translate-y-1"
                  style={{
                    backgroundColor: feature.fill,
                    transform: `rotate(${index % 2 === 0 ? "-0.6deg" : "0.7deg"})`
                  }}
                >
                  <h3 className="font-display text-[26px] uppercase leading-none">{feature.title}</h3>
                  <p className="m-0 mt-3 text-[13.5px] leading-relaxed">{feature.copy}</p>
                </article>
              ))}
            </div>
          </div>
        </section>

        {/* Local first */}
        <section className="border-y-2 border-ink bg-paperDeep px-5 py-20 sm:px-6">
          <div className="mx-auto max-w-shell">
            <div className="mx-auto max-w-2xl text-center">
              <Kicker className="text-ink/60">Where your data lives</Kicker>
              <h2 className="mt-5 font-display text-shout uppercase leading-[0.9]">
                On this PC. That is the whole story.
              </h2>
            </div>

            <dl className="m-0 mt-12 grid grid-cols-1 gap-6 sm:grid-cols-3">
              {FACTS.map((fact, index) => (
                <div
                  key={fact.title}
                  className="sticker-card bg-paper p-6"
                  style={{ transform: `rotate(${index === 1 ? "0.8deg" : "-0.7deg"})` }}
                >
                  <dt className="font-display text-[44px] uppercase leading-none text-orange">
                    {fact.value}
                  </dt>
                  <dd className="m-0 mt-2 font-display text-[24px] uppercase leading-none">
                    {fact.title}
                  </dd>
                  <p className="m-0 mt-3 text-[13.5px] leading-relaxed text-muted">{fact.copy}</p>
                </div>
              ))}
            </dl>

            <p className="mt-10 text-center text-[11px] font-bold uppercase tracking-[0.18em] text-muted">
              No telemetry &middot; no analytics &middot; no Electron runtime — a WinUI 3 app with a
              Win32 overlay layer
            </p>
          </div>
        </section>

        {/* Install */}
        <section id="install" className="scroll-mt-24 bg-ink px-5 py-20 text-paper sm:px-6">
          <div className="mx-auto grid max-w-shell gap-10 lg:grid-cols-[1.05fr_1fr] lg:gap-14">
            <div>
              <Kicker className="inline-block rotate-[-1.5deg] border-2 border-paper bg-orange px-2.5 py-1 text-paper">
                Install
              </Kicker>
              <h2 className="mt-5 font-display text-shout uppercase leading-[0.9] text-paper">
                Download it, run it, pin it.
              </h2>
              <p className="mt-5 text-[15.5px] leading-relaxed text-paper/80">
                One setup file and nothing to hunt down: Gungun brings its own .NET runtime and
                Windows App SDK. It installs for your Windows user, so there is no administrator
                prompt — Windows only asks once whether you trust the file;{" "}
                <a
                  className="font-semibold text-inkAccent underline decoration-inkAccent/45 decoration-2 underline-offset-4 transition-colors hover:decoration-inkAccent"
                  href="/download-steps"
                >
                  here is exactly what to click
                </a>
                .
              </p>

              <ol className="mt-8 grid list-none grid-cols-1 gap-4 p-0 sm:grid-cols-3">
                {[
                  "Download Gungun-Setup.exe and run it.",
                  "More info, then Run anyway — the SmartScreen prompt, explained.",
                  "Press Alt + N. It starts hidden in the notch."
                ].map((step, index) => (
                  <li key={step} className="border-t-2 border-paper/25 pt-3 text-[13px] leading-relaxed text-paper/80">
                    <span className="block font-display text-[32px] uppercase leading-none text-inkAccent">
                      0{index + 1}
                    </span>
                    <span className="mt-2 block">{step}</span>
                  </li>
                ))}
              </ol>

              <a
                className="mt-9 inline-block rounded-full border-2 border-paper bg-orange px-8 py-3.5 text-[12px] font-bold uppercase tracking-[0.16em] text-paper shadow-[4px_4px_0_rgb(var(--paper-rgb))] transition-transform hover:-translate-y-0.5 hover:bg-red"
                href="/download-steps"
              >
                Install on Windows
              </a>

              <p className="mt-5 text-[13px] leading-relaxed text-paper/70">
                Prefer no installer?{" "}
                <a
                  className="font-semibold text-inkAccent underline decoration-inkAccent/45 decoration-2 underline-offset-4 transition-colors hover:decoration-inkAccent"
                  href="/download-steps#portable"
                >
                  Download the portable zip
                </a>{" "}
                and run it from any folder.
              </p>

              <p className="mt-5 text-[13px] leading-relaxed text-paper/70">
                Windows installer signing follows Gungun&rsquo;s{" "}
                <a
                  className="font-semibold text-inkAccent underline decoration-inkAccent/45 decoration-2 underline-offset-4 transition-colors hover:decoration-inkAccent"
                  href="https://github.com/b4b6u/gungun/blob/main/docs/CODE_SIGNING.md"
                  rel="noreferrer"
                  target="_blank"
                >
                  code signing policy
                </a>
                .
              </p>
            </div>

            <div className="rounded-sticker border-2 border-paper/30 bg-inkSoft p-6">
              <Kicker className="text-paper/60">What you need</Kicker>
              <ul className="mt-4 list-none space-y-3 p-0 text-[14px] leading-relaxed text-paper/85">
                <li>Windows 10 build 19041 or later, or Windows 11.</li>
                <li>A ~70 MB download, about 280 MB once installed.</li>
                <li>No administrator rights — it installs to your user folder.</li>
                <li>Nothing else — the .NET runtime and Windows App SDK travel inside.</li>
                <li>No account, no card, no trial clock.</li>
              </ul>
              <div className="m-0 mt-5 border-t-2 border-paper/20 pt-4 text-[13px] leading-relaxed text-paper/70">
                <p className="m-0">Prefer to build it yourself? The source needs the .NET 8 SDK:</p>
                <CopyCommand command="dotnet build Gungun/Gungun.csproj -c Release" label="Copy build command" />
              </div>
            </div>
          </div>
        </section>

        {/* Support */}
        <section id="support" className="scroll-mt-24 border-t-2 border-ink bg-sun px-5 py-20 text-inkSolid sm:px-6">
          <div className="mx-auto max-w-shell">
            <div className="mx-auto max-w-2xl text-center">
              <Kicker className="inline-block rotate-[-1.5deg] border-2 border-ink bg-leaf px-2.5 py-1 text-inkSolid">
                Support
              </Kicker>
              <h2 className="mt-5 font-display text-shout uppercase leading-[0.9]">
                Free in full. A coffee is a thank-you.
              </h2>
              <p className="mx-auto mt-5 max-w-xl text-[15.5px] leading-relaxed text-inkSolid/85">
                Gungun has one version and one price: nothing. Ko-fi is the only place to send
                something back, and it buys no feature, no licence and no priority &mdash; it pays
                for things like the signing certificate. Bug reports are free too, and answered.
              </p>
            </div>

            <div className="mt-12 grid grid-cols-1 gap-5 sm:grid-cols-2 lg:grid-cols-4">
              <a
                className="sticker-card flex flex-col bg-paper p-6 text-ink transition-transform hover:-translate-y-1"
                href="https://ko-fi.com/b4b6u"
                rel="noreferrer"
                target="_blank"
              >
                <span className="font-mono text-[10px] uppercase tracking-[0.14em] text-muted">
                  The tip jar
                </span>
                <span className="mt-3 font-display text-[24px] uppercase leading-none">
                  Ko-fi
                </span>
                <span className="mt-2 text-[13px] leading-relaxed text-muted">
                  One-off or monthly, both fine. Nothing is unlocked either way.
                </span>
              </a>

              <a
                className="sticker-card flex flex-col bg-paper p-6 text-ink transition-transform hover:-translate-y-1"
                href="https://github.com/b4b6u/gungun"
                rel="noreferrer"
                target="_blank"
              >
                <span className="font-mono text-[10px] uppercase tracking-[0.14em] text-muted">
                  The source
                </span>
                <span className="mt-3 font-display text-[24px] uppercase leading-none">
                  GitHub
                </span>
                <span className="mt-2 text-[13px] leading-relaxed text-muted">
                  Read it, build it, fork it. The repository is the release page.
                </span>
              </a>

              <a
                className="sticker-card flex flex-col bg-paper p-6 text-ink transition-transform hover:-translate-y-1"
                href="https://github.com/b4b6u/gungun/blob/main/LICENSE"
                rel="noreferrer"
                target="_blank"
              >
                <span className="font-mono text-[10px] uppercase tracking-[0.14em] text-muted">
                  The licence
                </span>
                <span className="mt-3 font-display text-[24px] uppercase leading-none">
                  MIT
                </span>
                <span className="mt-2 text-[13px] leading-relaxed text-muted">
                  Everything included, no tiers, no field of use restrictions.
                </span>
              </a>

              <div className="sticker-card flex flex-col bg-paper p-6 text-ink">
                <span className="font-mono text-[10px] uppercase tracking-[0.14em] text-muted">
                  A bug, or an idea
                </span>
                <span className="mt-3 font-display text-[24px] uppercase leading-none">
                  Report it
                </span>
                <span className="mt-2 flex flex-col gap-1 text-[13px] leading-relaxed text-muted">
                  <a
                    className="break-words underline decoration-2 underline-offset-4 hover:text-orange"
                    href="mailto:yogjain2+gungun@gmail.com"
                  >
                    yogjain2+gungun@gmail.com
                  </a>
                </span>
              </div>
            </div>
          </div>
        </section>
      </main>

      <SiteFooter />
    </div>
  );
}
