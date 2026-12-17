import Image from "next/image";
import Link from "next/link";

/**
 * The footer every page shares: ink band, the wordmark, the product line in one sentence, and the
 * links that are not selling anything - install, privacy, the MIT licence, the source and the tip jar.
 */
export default function SiteFooter() {
  return (
    <footer className="relative z-10 border-t-2 border-ink bg-ink text-paper">
      {/* Extra bottom room: the forest-sound control floats in the bottom-right corner. */}
      <div className="mx-auto flex max-w-shell flex-col gap-6 px-5 pb-20 pt-10 sm:px-6 md:flex-row md:items-center md:justify-between">
        <Link className="group flex items-center gap-2" href="/">
          <Image
            alt="Gungun"
            className="h-[30px] w-[30px] rounded-[9px] border-2 border-paper/40 transition-transform group-hover:-rotate-6"
            height={30}
            src="/Gungun/Assets/gungun-mark.scale-400.png"
            width={30}
          />
          <span className="font-display text-[30px] uppercase leading-none">gungun</span>
          <span aria-hidden className="text-[15px] text-orange transition-transform group-hover:scale-110">
            &hearts;
          </span>
        </Link>

        <p className="m-0 max-w-md text-[13px] leading-relaxed text-paper/70">
          Free in full &middot; MIT licensed &middot; no account, no telemetry. A top-edge
          workspace for Windows 10 and 11, built in C# and WinUI 3 with no web view.
        </p>

        <nav aria-label="Footer" className="flex flex-wrap gap-5 text-[11px] uppercase tracking-[0.16em]">
          <Link className="transition-colors hover:text-inkAccent" href="/features">
            Features
          </Link>
          <Link className="transition-colors hover:text-inkAccent" href="/download-steps">
            Install
          </Link>
          <Link className="transition-colors hover:text-inkAccent" href="/how-to">
            How-to
          </Link>
          <Link className="transition-colors hover:text-inkAccent" href="/changelog">
            Changelog
          </Link>
          <Link className="transition-colors hover:text-inkAccent" href="/privacy">
            Privacy
          </Link>
          <Link className="transition-colors hover:text-inkAccent" href="/licence">
            Licence
          </Link>
          <a
            className="inline-flex items-center gap-1 transition-colors hover:text-inkAccent"
            href="https://github.com/b4b6u/gungun"
            rel="noreferrer"
            target="_blank"
          >
            GitHub
          </a>
          <a
            className="inline-flex items-center gap-1 transition-colors hover:text-inkAccent"
            href="https://ko-fi.com/b4b6u"
            rel="noreferrer"
            target="_blank"
          >
            Support <span aria-hidden>&hearts;</span>
          </a>
        </nav>
      </div>
    </footer>
  );
}
