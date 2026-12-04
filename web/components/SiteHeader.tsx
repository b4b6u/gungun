import Image from "next/image";
import Link from "next/link";

/**
 * The masthead: a cream bar with an ink rule under it, the wordmark set in the display face, a
 * short row of section links, the GitHub and Ko-fi jars and one filled pill for the download on
 * the right. Short on purpose — the landing page carries the tour, this bar gets you back to it
 * or straight to the installer.
 */
export default function SiteHeader() {
  return (
    <header className="relative z-20 border-b-2 border-ink bg-paper">
      <div className="mx-auto flex max-w-shell items-center justify-between gap-4 px-5 py-4 sm:px-6">
        <Link className="group flex items-center gap-2" href="/">
          <Image
            alt="Gungun"
            className="h-[30px] w-[30px] rounded-[9px] border-2 border-ink transition-transform group-hover:-rotate-6"
            height={30}
            priority
            src="/Gungun/Assets/gungun-mark.scale-400.png"
            width={30}
          />
          <span className="font-display text-[26px] uppercase leading-none tracking-[0.01em]">
            gungun
          </span>
          <span className="text-[15px] text-orange transition-transform group-hover:scale-110">
            &hearts;
          </span>
        </Link>

        <nav
          aria-label="Sections"
          className="hidden items-center gap-6 text-[11px] font-medium uppercase tracking-[0.16em] md:flex"
        >
          <Link className="transition-colors hover:text-orange" href="/#workspace">
            Workspace
          </Link>
          <Link className="transition-colors hover:text-orange" href="/features">
            Features
          </Link>
          <Link className="transition-colors hover:text-orange" href="/#install">
            Install
          </Link>
          <Link className="transition-colors hover:text-orange" href="/how-to">
            How-to
          </Link>
          <Link className="transition-colors hover:text-orange" href="/changelog">
            Changelog
          </Link>
        </nav>

        <div className="flex items-center gap-2">
          <a
            aria-label="Gungun on GitHub"
            className="inline-flex h-11 w-11 items-center justify-center rounded-full border-2 border-ink bg-paper text-ink transition-transform hover:-translate-y-0.5 hover:bg-paperDeep"
            href="https://github.com/b4b6u/gungun"
            rel="noreferrer"
            target="_blank"
            title="Gungun on GitHub"
          >
            <svg aria-hidden className="h-[19px] w-[19px]" fill="currentColor" viewBox="0 0 16 16">
              <path d="M8 0C3.58 0 0 3.58 0 8c0 3.54 2.29 6.53 5.47 7.59.4.07.55-.17.55-.38 0-.19-.01-.82-.01-1.49-2.01.37-2.53-.49-2.69-.94-.09-.23-.48-.94-.82-1.13-.28-.15-.68-.52-.01-.53.63-.01 1.08.58 1.23.82.72 1.21 1.87.87 2.33.66.07-.52.28-.87.51-1.07-1.78-.2-3.64-.89-3.64-3.95 0-.87.31-1.59.82-2.15-.08-.2-.36-1.02.08-2.12 0 0 .67-.21 2.2.82.64-.18 1.32-.27 2-.27.68 0 1.36.09 2 .27 1.53-1.04 2.2-.82 2.2-.82.44 1.1.16 1.92.08 2.12.51.56.82 1.27.82 2.15 0 3.07-1.87 3.75-3.65 3.95.29.25.54.73.54 1.48 0 1.07-.01 1.93-.01 2.2 0 .21.15.46.55.38A8.01 8.01 0 0 0 16 8c0-4.42-3.58-8-8-8Z" />
            </svg>
          </a>

          <a
            aria-label="Support Gungun on Ko-fi"
            className="inline-flex h-11 w-11 items-center justify-center rounded-full border-2 border-ink bg-paper text-ink transition-transform hover:-translate-y-0.5 hover:bg-blush"
            href="https://ko-fi.com/b4b6u"
            rel="noreferrer"
            target="_blank"
            title="Support Gungun on Ko-fi"
          >
            <svg aria-hidden className="h-[19px] w-[19px]" fill="currentColor" viewBox="0 0 24 24">
              <path d="M12 21.1 10.4 20C4.9 15.4 1.5 12.3 1.5 8.4 1.5 5.2 4 2.8 7.1 2.8c1.8 0 3.5.8 4.9 2.2 1.4-1.4 3.1-2.2 4.9-2.2 3.1 0 5.6 2.4 5.6 5.6 0 3.9-3.4 7-8.9 11.6L12 21.1Z" />
            </svg>
          </a>

          <Link
            className="rounded-full border-2 border-ink bg-sun px-4 py-1.5 text-inkSolid text-[11px] font-bold uppercase tracking-[0.16em] shadow-sticker transition-transform hover:-translate-y-0.5 hover:bg-leaf"
            href="/download-steps"
          >
            Download <span aria-hidden>&darr;</span>
          </Link>
        </div>
      </div>
    </header>
  );
}
