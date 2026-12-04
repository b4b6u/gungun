#!/usr/bin/env node
/**
 * Fails `npm run build` when an exported page is missing its link-preview metadata.
 *
 * A page that exports its own `metadata` replaces the root layout's object instead of merging into
 * it, so `og:image` disappears from that page's HTML while nothing errors and nothing looks wrong
 * in the browser — the card only shows up broken in someone else's timeline. `lib/metadata.ts`
 * builds the object correctly; this script is the part that cannot be forgotten, because the build
 * stops when a page loses the card.
 *
 * The expected image is read from `out/index.html` rather than hard-coded: every page has to carry
 * the same card as the home page, and the card file is renamed whenever it is re-rendered so
 * crawler caches are bypassed. One source of truth, checked everywhere.
 */
import { readFileSync, readdirSync, statSync } from "node:fs";
import { dirname, join, relative } from "node:path";
import { fileURLToPath } from "node:url";

const here = dirname(fileURLToPath(import.meta.url));
const out = join(here, "..", "out");

/** Every `.html` the static export wrote, at any depth. */
function htmlFiles(dir) {
  const found = [];
  for (const entry of readdirSync(dir)) {
    const full = join(dir, entry);
    if (statSync(full).isDirectory()) found.push(...htmlFiles(full));
    else if (entry.endsWith(".html")) found.push(full);
  }
  return found;
}

/** The `content` of a `<meta>` by attribute and key, or "" when absent. */
function metaContent(html, attribute, key) {
  const match = html.match(new RegExp(`<meta ${attribute}="${key}" content="([^"]*)"`));
  return match ? match[1] : "";
}

let files;
try {
  files = htmlFiles(out).sort();
} catch {
  console.error(`verify-metadata: no export at ${out} — run \`next build\` first.`);
  process.exit(1);
}

if (files.length === 0) {
  console.error(`verify-metadata: ${out} holds no HTML.`);
  process.exit(1);
}

const card = metaContent(readFileSync(join(out, "index.html"), "utf8"), "property", "og:image");
if (!/^https:\/\/[^\s"]+\/og-image[\w.-]*\.png$/.test(card)) {
  console.error(
    `verify-metadata: out/index.html has no absolute og:image card URL (got ${card ? `"${card}"` : "nothing"}).`
  );
  process.exit(1);
}

const problems = [];
for (const file of files) {
  const page = relative(out, file).split("\\").join("/");
  const html = readFileSync(file, "utf8");

  const ogImage = metaContent(html, "property", "og:image");
  if (ogImage !== card) {
    problems.push(`${page}: og:image is ${ogImage ? `"${ogImage}"` : "missing"}`);
  }

  const twitterImage = metaContent(html, "name", "twitter:image");
  if (twitterImage !== card) {
    problems.push(`${page}: twitter:image is ${twitterImage ? `"${twitterImage}"` : "missing"}`);
  }

  const twitterCard = metaContent(html, "name", "twitter:card");
  if (twitterCard !== "summary_large_image") {
    problems.push(`${page}: twitter:card is ${twitterCard ? `"${twitterCard}"` : "missing"}`);
  }
}

if (problems.length > 0) {
  console.error(`verify-metadata: ${problems.length} problem(s) across ${files.length} pages:`);
  for (const problem of problems) console.error(`  - ${problem}`);
  process.exit(1);
}

console.log(`verify-metadata: ${files.length} pages carry og:image, twitter:image and twitter:card (${card}).`);
