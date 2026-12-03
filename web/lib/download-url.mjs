/**
 * Keep the two download readers — the static pages and the generated `_redirects` file — in
 * agreement, even when an environment variable arrives with copy/paste formatting.
 *
 * A value pasted from Markdown can look like `[Download](https://example.com/file.exe)`. Putting
 * that directly into `href` makes the browser request a relative path and land on a 404. Unwrap
 * that shape, require an absolute HTTPS URL, and fall back to the known-good release asset when
 * the value cannot be used.
 */
const MARKDOWN_LINK = /^\s*\[[^\]]*\]\((https?:\/\/[^\s)]+)\)\s*$/i;

export function normalizeDownloadUrl(value, fallback) {
  const raw = typeof value === "string" ? value.trim() : "";
  if (!raw) return fallback;

  const markdownTarget = raw.match(MARKDOWN_LINK)?.[1];
  const candidate = (markdownTarget ?? raw).replace(/^<(.+)>$/, "$1").trim();

  try {
    const url = new URL(candidate);
    if (url.protocol !== "https:" || !url.hostname) return fallback;
    return url.toString();
  } catch {
    return fallback;
  }
}
