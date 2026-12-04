import type { Metadata } from "next";
import Link from "next/link";

import Faq from "../../components/Faq";
import FeatureExplorer from "../../components/FeatureExplorer";
import Shot from "../../components/Shot";
import SiteFooter from "../../components/SiteFooter";
import SiteHeader from "../../components/SiteHeader";
import { DOWNLOAD_URL, OG_IMAGE, SITE_URL } from "../../lib/site";

export const metadata: Metadata = {
  title: "Features — Gungun",
  description:
    "Everything inside Gungun: the non-activating top-edge overlay, productivity cards, the Now Playing transport bar, microphone and camera lamps, local insights, encryption, 32 locales and the silent installer. Free, MIT licensed and local-first for Windows 10 and 11.",
  alternates: { canonical: `${SITE_URL}/features` },
  /* A page-level openGraph replaces the layout's object rather than merging into it, so the card
     has to be named here too — otherwise this preview goes out without an image. */
  openGraph: {
    title: "Features — Gungun",
    description:
      "Everything inside Gungun: the top-edge shell, cards, Now Playing bar, mic and camera lamps, local insights, privacy architecture, locales and installer.",
    url: `${SITE_URL}/features`,
    siteName: "Gungun",
    type: "website",
    images: [OG_IMAGE]
  },
  twitter: {
    card: "summary_large_image",
    title: "Features — Gungun",
    description:
      "Everything inside Gungun: the top-edge shell, cards, Now Playing bar, mic and camera lamps, local insights, privacy architecture, locales and installer.",
    images: [OG_IMAGE.url]
  }
};

const SHOTS = [
  {
    src: "/screenshots/notch-collapsed.png",
    alt: "Gungun's collapsed top-edge notch pill showing a running focus timer over the desktop.",
    width: 1600,
    height: 900,
    label: "Top notch, collapsed",
    caption: "The folded pill, one of three ways in."
  },
  {
    src: "/screenshots/workspace-paper.png",
    alt: "Gungun's expanded workspace with Tasks, Timer, Notepad and Events cards over the desktop.",
    width: 1600,
    height: 680,
    label: "Workspace, Paper theme",
    caption: "The workspace in the default Paper palette."
  },
  {
    src: "/screenshots/settings-appearance.png",
    alt: "Gungun's Appearance settings showing the Paper theme, Liquid Glass finish and pastel card palette.",
    width: 1040,
    height: 780,
    label: "Settings, Appearance",
    caption: "Appearance settings, including Liquid Glass."
  }
];

const BADGES = ["100% free", "MIT licensed", "Local-first", "Windows 10 & 11", "WinUI 3"];

export default function FeaturesPage() {
  return (
    <div className="relative bg-paper text-ink">
      <SiteHeader />

      <main>
        <section className="relative overflow-hidden border-b-2 border-ink px-5 pb-16 pt-14 sm:px-6 sm:pb-20 sm:pt-20">
          <div className="mx-auto max-w-shell">
            <div className="mx-auto max-w-4xl text-center">
              <p className="inline-flex rounded-full border-2 border-ink bg-paper px-4 py-1.5 font-mono text-[10px] font-medium uppercase tracking-[0.16em] text-ink">
                CAPABILITIES · ARCHITECTURE · SPECS
              </p>

              <h1 className="mt-7 font-display text-hero uppercase leading-[0.84]">
                <span className="display-shadow inline-block">Everything inside</span>{" "}
                <span className="display-shadow -rotate-1 inline-block text-orange">Gungun.</span>
              </h1>

              <p className="mx-auto mt-7 max-w-2xl text-[16.5px] leading-relaxed text-inkSoft sm:text-[17.5px]">
                Gungun is a 100% free, MIT-licensed, local-first top-edge workspace
                for Windows 10 and 11. It opens over your current app without stealing
                focus, keeps tasks, notes and calendar data on this PC, and asks for no
                account, no subscription and no telemetry.
              </p>

              <div className="mt-7 flex flex-wrap items-center justify-center gap-2">
                {BADGES.map((badge) => (
                  <span
                    className="rounded-full border-2 border-ink bg-paper px-3 py-1 text-[10px] font-bold uppercase tracking-[0.12em] text-ink"
                    key={badge}
                  >
                    {badge}
                  </span>
                ))}
              </div>

              <div className="mt-9 flex flex-wrap items-center justify-center gap-3">
                <a
                  className="rounded-full border-2 border-ink bg-ink px-6 py-3 text-[11.5px] font-bold uppercase tracking-[0.14em] text-paper transition-transform hover:-translate-y-0.5"
                  href={DOWNLOAD_URL}
                >
                  Download for Windows
                </a>
                <Link
                  className="rounded-full border-2 border-ink bg-paper px-6 py-3 text-[11.5px] font-bold uppercase tracking-[0.14em] text-ink transition-transform hover:-translate-y-0.5 hover:bg-paperDeep"
                  href="/changelog"
                >
                  Read the changelog
                </Link>
              </div>
            </div>
          </div>
        </section>

        <FeatureExplorer />

        <Faq />

        <section className="border-b-2 border-ink bg-paperDeep px-5 py-16 sm:px-6 sm:py-20">
          <div className="mx-auto max-w-shell">
            <div className="flex flex-col gap-4 sm:flex-row sm:items-end sm:justify-between">
              <div>
                <p className="m-0 font-mono text-[10px] uppercase tracking-[0.2em] text-inkSoft">
                  The real build, not a mock
                </p>
                <h2 className="mt-3 font-display text-shout uppercase leading-[0.92]">
                  See the edge in place.
                </h2>
              </div>
              <p className="m-0 max-w-md text-[14px] leading-relaxed text-inkSoft">
                Three unretouched captures of the shipped app: the folded pill, the
                open workspace and the theme controls.
              </p>
            </div>

            <div className="mt-8 grid gap-5 md:grid-cols-2 lg:grid-cols-3">
              {SHOTS.map((shot) => (
                <figure className="sticker-card m-0 bg-paper p-3" key={shot.src}>
                  <Shot
                    alt={shot.alt}
                    framed={false}
                    height={shot.height}
                    label={shot.label}
                    src={shot.src}
                    width={shot.width}
                  />
                  <figcaption className="mt-3 border-t-2 border-ink/15 px-1 pt-3 text-[12px] leading-relaxed text-inkSoft">
                    {shot.caption}
                  </figcaption>
                </figure>
              ))}
            </div>
          </div>
        </section>

        <section className="border-b-2 border-ink bg-ink px-5 py-16 text-paper sm:px-6 sm:py-20">
          <div className="mx-auto grid max-w-shell gap-8 lg:grid-cols-[1fr_auto] lg:items-end">
            <div>
              <p className="m-0 font-mono text-[10px] uppercase tracking-[0.2em] text-paper">
                No trial clock. No locked cards.
              </p>
              <h2 className="mt-3 max-w-2xl font-display text-scene uppercase leading-[0.9]">
                The whole workspace is the free version.
              </h2>
              <p className="mt-5 max-w-xl text-[15px] leading-relaxed text-paper">
                Download the per-user installer, verify the published SHA-256 and
                keep the app at the top edge. Updates are silent and your local data
                stays where it is.
              </p>
            </div>
            <div className="flex flex-wrap gap-3">
              <a
                className="rounded-full border-2 border-ink bg-sun px-6 py-3 text-[11.5px] font-bold uppercase tracking-[0.14em] text-inkSolid transition-transform hover:-translate-y-0.5"
                href={DOWNLOAD_URL}
              >
                Download for Windows
              </a>
              <Link
                className="rounded-full border-2 border-paper bg-transparent px-6 py-3 text-[11.5px] font-bold uppercase tracking-[0.14em] text-paper transition-transform hover:-translate-y-0.5 hover:bg-paper hover:text-ink"
                href="/#install"
              >
                Install steps
              </Link>
            </div>
          </div>
        </section>
      </main>

      <SiteFooter />
    </div>
  );
}
