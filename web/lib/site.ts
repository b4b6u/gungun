/**
 * The host the site is served from, and where the installer lives - written once.
 *
 * This is a static export, so both are baked in at build time. Each value has a working default:
 * the Pages project name for the site, and the stable `latest` release asset for the download. A
 * build with no environment variables at all still ships links that resolve, so setting SITE_URL
 * (or the older NEXT_PUBLIC_SITE_URL) or NEXT_PUBLIC_DOWNLOAD_URL is the way to point somewhere
 * else, not a prerequisite for deploying.
 *
 * The download default lives in `download-target.json` because a plain Node script
 * (`scripts/write-redirects.mjs`) writes `/download` and there is no TypeScript loader in a
 * static export. One file, two readers, one value.
 */
import downloadTarget from "./download-target.json";
import { normalizeDownloadUrl } from "./download-url.mjs";

/**
 * Read at build time by the metadata, robots and sitemap modules, all of which are server-only —
 * nothing under `components/` imports this into a client bundle, so a bare `SITE_URL` is inlined
 * here rather than the `NEXT_PUBLIC_` form. Legacy builds that set `NEXT_PUBLIC_SITE_URL` keep
 * working; the trailing slash is stripped either way so `${SITE_URL}/x` never doubles up.
 */
const siteUrl = (
  process.env.SITE_URL ??
  process.env.NEXT_PUBLIC_SITE_URL ??
  "https://getgungun.pages.dev"
).replace(/\/+$/, "");

const downloadUrl = normalizeDownloadUrl(
  process.env.NEXT_PUBLIC_DOWNLOAD_URL,
  downloadTarget.defaultDownloadUrl
);

export const SITE_URL = siteUrl;

/** Where the download button sends people: off-site, and version-independent. */
export const DOWNLOAD_URL = downloadUrl;

/**
 * The one 1200 × 630 link-preview card in `web/public`.
 *
 * The file name is dated on purpose. Facebook, X and LinkedIn cache a preview by image URL for
 * weeks, so re-rendering `docs/og-card.html` over the same path leaves the old picture in place no
 * matter what the markup says. A new card ships under a new name, and every crawler refetches it.
 *
 * A page that sets its own `openGraph` replaces the root layout's object instead of merging into
 * it, which is why `lib/metadata.ts` names this on every page rather than leaving it to the layout.
 */
export const OG_IMAGE = {
  url: "/og-image-2026-12.png",
  width: 1200,
  height: 630,
  alt: "Gungun — your day, perfectly anchored"
} as const;

export const DOWNLOAD_HOST = (() => {
  try {
    return new URL(DOWNLOAD_URL).host;
  } catch {
    return DOWNLOAD_URL;
  }
})();
