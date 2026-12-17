import type { Metadata } from "next";

import SiteFooter from "../../components/SiteFooter";
import SiteHeader from "../../components/SiteHeader";
import { loadChangelog } from "../../lib/changelog";
import { pageMetadata } from "../../lib/metadata";

export const metadata: Metadata = pageMetadata({
  title: "Changelog — Gungun",
  description:
    "The first public Gungun release: the four-card workspace, its pastel palette, Now Playing, Touchpad Edge-Slide, encrypted local storage and zero telemetry.",
  path: "/changelog",
  type: "article"
});

function Inline({ text }: { text: string }) {
  const pattern = /(\*\*[^*]+\*\*|`[^`]+`|\[[^\]]+\]\([^)]+\)|<https?:\/\/[^>\s]+>)/g;
  const parts = text.split(pattern).filter(Boolean);

  return (
    <>
      {parts.map((part, index) => {
        if (part.startsWith("**") && part.endsWith("**")) {
          return <strong key={index}>{part.slice(2, -2)}</strong>;
        }
        if (part.startsWith("`") && part.endsWith("`")) {
          return (
            <code key={index} className="rounded bg-ink/5 px-1 py-0.5 font-mono text-[0.92em]">
              {part.slice(1, -1)}
            </code>
          );
        }
        const link = part.match(/^\[([^\]]+)\]\(([^)]+)\)$/);
        if (link) {
          return (
            <a
              key={index}
              className="underline decoration-orange decoration-2 underline-offset-2 hover:text-orange"
              href={link[2]}
              rel="noreferrer"
              target={link[2].startsWith("http") ? "_blank" : undefined}
            >
              {link[1]}
            </a>
          );
        }
        if (part.startsWith("<http") && part.endsWith(">")) {
          const href = part.slice(1, -1);
          return (
            <a
              key={index}
              className="break-all underline decoration-orange decoration-2 underline-offset-2 hover:text-orange"
              href={href}
              rel="noreferrer"
              target="_blank"
            >
              {href}
            </a>
          );
        }
        return <span key={index}>{part}</span>;
      })}
    </>
  );
}

export default function ChangelogPage() {
  const releases = loadChangelog();

  return (
    <div className="relative">
      <SiteHeader />

      <main id="main-content">
        <section className="border-b-2 border-ink px-5 py-20 text-center sm:px-6 sm:py-24">
          <div className="mx-auto max-w-3xl">
            <p className="m-0 text-[10.5px] font-bold uppercase tracking-[0.24em] text-muted">
              Release history
            </p>
            <h1 className="mt-5 font-display text-hero uppercase">All releases.</h1>
            <p className="mx-auto mt-5 max-w-xl text-[16px] leading-relaxed text-muted">
              Everything that has shipped in Gungun, newest first. The same notes live in the
              repository and beside each release.
            </p>
            <a
              className="mt-6 inline-block text-[11px] font-bold uppercase tracking-[0.16em] underline decoration-orange decoration-2 underline-offset-4 hover:text-orange"
              href="https://github.com/b4b6u/gungun/releases"
              rel="noreferrer"
              target="_blank"
            >
              Releases on GitHub
            </a>
          </div>
        </section>

        <section className="px-5 py-16 sm:px-6">
          <div className="mx-auto max-w-4xl">
            {releases.length === 0 ? (
              <p className="text-center text-muted">The changelog is being prepared.</p>
            ) : (
              <div className="space-y-6">
                {releases.map((release, index) => (
                  <details
                    key={release.version}
                    className="group sticker-card bg-paper p-6 open:bg-paper sm:p-8"
                    open={index === 0}
                  >
                    <summary className="flex cursor-pointer list-none flex-wrap items-baseline justify-between gap-3">
                      <span className="font-display text-[clamp(1.8rem,4vw,2.8rem)] uppercase leading-none">
                        v{release.version}
                      </span>
                      <span className="font-mono text-[10.5px] uppercase tracking-[0.14em] text-muted">
                        {release.date}
                      </span>
                    </summary>

                    <div className="mt-6 space-y-7 border-t-2 border-ink/15 pt-6">
                      {release.sections.map((section) => (
                        <section key={section.title}>
                          <h2 className="m-0 font-display text-[22px] uppercase leading-none">
                            {section.title}
                          </h2>
                          {section.paragraphs.length > 0 ? (
                            <p className="m-0 mt-3 text-[14px] leading-relaxed text-muted">
                              {section.paragraphs.join(" ")}
                            </p>
                          ) : null}
                          {section.items.length > 0 ? (
                            <ul className="mt-3 list-none space-y-3 p-0">
                              {section.items.map((item, itemIndex) => (
                                <li
                                  key={itemIndex}
                                  className={`flex gap-3 text-[14px] leading-relaxed text-muted ${
                                    item.depth > 0 ? "pl-5" : ""
                                  }`}
                                >
                                  <span
                                    aria-hidden
                                    className={`shrink-0 rounded-full bg-orange ${
                                      item.depth > 0 ? "mt-[9px] h-1 w-1" : "mt-[7px] h-1.5 w-1.5"
                                    }`}
                                  />
                                  <span>
                                    <Inline text={item.text} />
                                  </span>
                                </li>
                              ))}
                            </ul>
                          ) : null}
                        </section>
                      ))}
                    </div>
                  </details>
                ))}
              </div>
            )}
          </div>
        </section>
      </main>

      <SiteFooter />
    </div>
  );
}
