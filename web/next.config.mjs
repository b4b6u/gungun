/**
 * Static export for Cloudflare Pages.
 *
 * The site is a landing page and a download page: nothing on it needs a server at request time.
 * `output: "export"` writes the whole site to `out/`, so Pages serves plain files and there is no
 * function runtime, no cold start and nothing to keep patched.
 *
 * The rules that used to live in `headers()`/`redirects()`/`rewrites()` cannot be expressed by a
 * static export - Next.js refuses to build with them - so they moved to the two files Pages reads
 * natively: `public/_headers` (the CSP and the rest of the security headers) and `public/_redirects`
 * (the download entry points, pointed straight at the latest GitHub release asset).
 *
 * Notes on the CSP, which now lives in `public/_headers`:
 * - Next.js injects inline bootstrap/hydration scripts, so `script-src` needs 'unsafe-inline'
 *   unless you move to a nonce-based policy, which is not available without a server.
 * - Google Fonts is the only third-party origin: the stylesheet comes from fonts.googleapis.com
 *   and the font files from fonts.gstatic.com.
 * - `frame-ancestors 'none'` in the CSP is the modern clickjacking control; X-Frame-Options is
 *   kept for older browsers.
 */

/** @type {import('next').NextConfig} */
const nextConfig = {
  output: "export",
  images: { unoptimized: true },
  reactStrictMode: true,
  poweredByHeader: false
};

export default nextConfig;
