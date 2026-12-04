import type { Metadata } from "next";
import Link from "next/link";

import HowToGuide from "../../components/HowToGuide";
import SiteFooter from "../../components/SiteFooter";
import SiteHeader from "../../components/SiteHeader";
import { OG_IMAGE, SITE_URL } from "../../lib/site";

export const metadata: Metadata = {
  title: "How-to — Gungun",
  description:
    "Set up Gungun's Touchpad Edge-Slide, link Google or Microsoft calendars with OAuth PKCE, tune the shortcut and hover band, and back up the local encrypted workspace.",
  alternates: { canonical: `${SITE_URL}/how-to` },
  /* A page-level openGraph replaces the layout's object rather than merging into it, so the card
     has to be named here too — otherwise this preview goes out without an image. */
  openGraph: {
    title: "How-to — Gungun",
    description:
      "A practical guide to Gungun's touchpad edge-slide, calendar linking, overlay triggers and local backups.",
    url: `${SITE_URL}/how-to`,
    siteName: "Gungun",
    type: "article",
    images: [OG_IMAGE]
  },
  twitter: {
    card: "summary_large_image",
    title: "How-to — Gungun",
    description:
      "A practical guide to Gungun's touchpad edge-slide, calendar linking, overlay triggers and local backups.",
    images: [OG_IMAGE.url]
  }
};

const QUICK_FACTS = [
  { label: "Touchpad", value: "Precision HID" },
  { label: "Calendar", value: "OAuth + PKCE" },
  { label: "Storage", value: "Local SQLCipher" },
  { label: "Backup", value: "Copy 4 files" }
];

export default function HowToPage() {
  return (
    <div className="relative bg-paper text-ink">
      <SiteHeader />

      <main>
        <section className="border-b-2 border-ink px-5 pb-14 pt-14 sm:px-6 sm:pb-20 sm:pt-20">
          <div className="mx-auto max-w-shell">
            <div className="max-w-3xl">
              <p className="inline-flex rounded-full border-2 border-ink bg-sun px-3 py-1 font-mono text-[10px] font-semibold uppercase tracking-[0.14em] text-inkSolid">
                Manual · Settings · Edge cases
              </p>
              <h1 className="mt-6 font-display text-hero uppercase leading-[0.84]">
                <span className="display-shadow inline-block">The</span>{" "}
                <span className="display-shadow -rotate-1 inline-block text-orange">How-to.</span>
              </h1>
              <p className="mt-6 max-w-2xl text-[16.5px] leading-relaxed text-inkSoft sm:text-[17.5px]">
                Four chapters for the parts of Gungun that touch hardware, other
                accounts and the files on this PC. Check steps off as you go; every
                instruction is written against the shipping Windows build.
              </p>
              <div className="mt-7 flex flex-wrap gap-2">
                {QUICK_FACTS.map((fact) => (
                  <span
                    className="rounded-full border-2 border-ink bg-paper px-3 py-1 text-[10px] font-bold uppercase tracking-[0.1em] text-ink"
                    key={fact.label}
                  >
                    {fact.label}: {fact.value}
                  </span>
                ))}
              </div>
            </div>
          </div>
        </section>

        <section className="px-5 py-14 sm:px-6 sm:py-20">
          <div className="mx-auto max-w-shell">
            <HowToGuide />
          </div>
        </section>

        <section className="border-y-2 border-ink bg-ink px-5 py-14 text-paper sm:px-6 sm:py-20">
          <div className="mx-auto flex max-w-shell flex-col gap-6 sm:flex-row sm:items-center sm:justify-between">
            <div>
              <p className="m-0 font-mono text-[10px] uppercase tracking-[0.18em] text-paper">
                Looking for the full capability list?
              </p>
              <h2 className="mt-2 max-w-xl font-display text-shout uppercase leading-[0.9]">
                The manual is the door. Features is the floor plan.
              </h2>
            </div>
            <div className="flex flex-wrap gap-3">
              <Link
                className="inline-flex min-h-11 items-center rounded-full border-2 border-ink bg-sun px-5 text-[10.5px] font-bold uppercase tracking-[0.14em] text-inkSolid transition-transform hover:-translate-y-0.5"
                href="/features"
              >
                Explore features
              </Link>
              <Link
                className="inline-flex min-h-11 items-center rounded-full border-2 border-paper px-5 text-[10.5px] font-bold uppercase tracking-[0.14em] text-paper transition-colors hover:bg-paper hover:text-ink"
                href="/features#faq"
              >
                Read the FAQ
              </Link>
            </div>
          </div>
        </section>
      </main>

      <SiteFooter />
    </div>
  );
}
