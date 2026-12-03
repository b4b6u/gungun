/**
 * The host the site is served from, and where the installer lives - written once.
 *
 * This is a static export, so both are baked in at build time. Each value has a working default:
 * the Pages project name for the site, and the stable `latest` release asset for the download. A
 * build with no environment variables at all still ships links that resolve, so setting
 * NEXT_PUBLIC_SITE_URL or NEXT_PUBLIC_DOWNLOAD_URL is the way to point somewhere else, not a
 * prerequisite for deploying.
 *
 * The download default lives in `download-target.json` because a plain Node script
 * (`scripts/write-redirects.mjs`) writes `/download` and there is no TypeScript loader in a
 * static export. One file, two readers, one value.
 */
import downloadTarget from "./download-target.json";
import { normalizeDownloadUrl } from "./download-url.mjs";

const siteUrl = (process.env.NEXT_PUBLIC_SITE_URL ?? "https://getgungun.pages.dev").replace(/\/+$/, "");

const downloadUrl = normalizeDownloadUrl(
  process.env.NEXT_PUBLIC_DOWNLOAD_URL,
  downloadTarget.defaultDownloadUrl
);

export const SITE_URL = siteUrl;

/** Where the download button sends people: off-site, and version-independent. */
export const DOWNLOAD_URL = downloadUrl;

export const DOWNLOAD_HOST = (() => {
 try {
 return new URL(DOWNLOAD_URL).host;
 } catch {
 return DOWNLOAD_URL;
 }
})();
