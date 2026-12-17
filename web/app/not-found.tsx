import type { Metadata } from "next";
import Link from "next/link";

import SiteFooter from "../components/SiteFooter";
import SiteHeader from "../components/SiteHeader";
import { pageMetadata } from "../lib/metadata";

export const metadata: Metadata = pageMetadata({
  title: "Page Not Found · Gungun",
  description: "The requested page does not exist.",
  path: "/"
});

export default function NotFound() {
  return (
    <div className="min-h-screen flex flex-col justify-between bg-paper text-ink">
      <SiteHeader />

      <main id="main-content" className="flex flex-1 items-center justify-center px-5 py-16 sm:px-6">
        <div
          className="w-full max-w-md rounded-3xl border-2 border-ink p-8 text-center shadow-sticker sm:p-10"
          style={{ backgroundColor: "#DFDC7A", color: "#1B241C" }}
        >
          <p className="m-0 text-[10.5px] font-bold uppercase tracking-[0.24em] opacity-70">
            404
          </p>
          <h1 className="mt-3 font-display text-[clamp(2rem,6vw,3rem)] uppercase leading-[0.9]">
            404 · Page not found
          </h1>
          <p className="mt-4 text-[15px] leading-relaxed opacity-80">
            The link you followed doesn&apos;t exist or has moved. Head back home and try again.
          </p>
          <Link
            className="mt-7 inline-flex items-center justify-center rounded-full border-2 border-ink bg-orange px-7 py-3 text-[12px] font-bold uppercase tracking-[0.16em] text-paper shadow-sticker transition-transform hover:-translate-y-0.5 hover:bg-red"
            href="/"
            style={{ borderColor: "#1B241C" }}
          >
            Return to Home
          </Link>
        </div>
      </main>

      <SiteFooter />
    </div>
  );
}