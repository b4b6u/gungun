import type { Metadata, Viewport } from "next";
import "./globals.css";
import ForestJourney from "../components/ForestJourney";
import { pageMetadata } from "../lib/metadata";
import { SITE_URL } from "../lib/site";

/**
 * The site-wide defaults: every absolute URL is resolved against `metadataBase`, and the title,
 * description, canonical and link-preview card come from the same helper the pages use, so the
 * home page and a subpage cannot disagree about the house style. Pages that export their own
 * metadata override this object wholesale — see `lib/metadata.ts`.
 */
export const metadata: Metadata = {
  metadataBase: new URL(SITE_URL),
  ...pageMetadata({
    title: "Gungun — your day, perfectly anchored",
    description:
      "A top-anchored workspace for Windows: tasks, a focus timer, a scratchpad and today's calendar drop out of the notch. Free.",
    path: "/"
  }),
  manifest: "/manifest.webmanifest",
  icons: {
    icon: [
      { url: "/favicon.ico", sizes: "48x48" },
      { url: "/favicon-32x32.png", type: "image/png", sizes: "32x32" },
      { url: "/favicon-16x16.png", type: "image/png", sizes: "16x16" }
    ],
    apple: { url: "/apple-touch-icon.png", sizes: "180x180" }
  }
};

/**
 * `themeColor` is a viewport concern: Next 14 warns and silently drops it inside `metadata`. Two
 * values so the browser chrome follows whichever palette the page is already painting — the cream
 * poster or the forest dark — matching `--paper-rgb` in globals.css.
 */
export const viewport: Viewport = {
  themeColor: [
    { media: "(prefers-color-scheme: light)", color: "#fff2d6" },
    { media: "(prefers-color-scheme: dark)", color: "#0c201c" }
  ]
};

export default function RootLayout({ children }: { children: React.ReactNode }) {
  return (
    <html lang="en" suppressHydrationWarning>
      <head>
        {/* Set the palette before the first paint so a remembered dark choice never flashes cream. */}
        <script
          dangerouslySetInnerHTML={{
            __html:
              "try{var t=localStorage.getItem('gungun:theme');var d=t?t==='dark':window.matchMedia('(prefers-color-scheme: dark)').matches;if(d)document.documentElement.classList.add('dark')}catch(e){}"
          }}
        />
        <link rel="preconnect" href="https://fonts.googleapis.com" />
        <link rel="preconnect" href="https://fonts.gstatic.com" crossOrigin="anonymous" />
        <link
          href="https://fonts.googleapis.com/css2?family=Londrina+Solid:wght@400;900&family=DM+Sans:opsz,wght@9..40,400;9..40,500;9..40,700&family=IBM+Plex+Mono:wght@400;500&display=swap"
          rel="stylesheet"
        />
      </head>
      <body className="bg-paper font-sans text-ink antialiased transition-colors duration-300">
        <a
          className="sr-only focus:not-sr-only focus:fixed focus:left-4 focus:top-4 focus:z-50 focus:rounded-full focus:border-2 focus:border-ink focus:bg-paper focus:px-4 focus:py-2 focus:text-sm focus:font-bold focus:uppercase focus:tracking-[0.14em] focus:text-ink"
          href="#main-content"
        >
          Skip to main content
        </a>
        {children}
        <ForestJourney />
      </body>
    </html>
  );
}
