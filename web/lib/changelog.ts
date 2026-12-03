import { readFileSync } from "node:fs";
import { join } from "node:path";

export type ChangelogSection = {
  title: string;
  items: string[];
};

export type ChangelogRelease = {
  version: string;
  date: string;
  sections: ChangelogSection[];
};

/**
 * The website ships a copy of the repository changelog. Reading it at build time keeps the page
 * static while leaving the Markdown as the single source of truth for the release history.
 */
export function loadChangelog(): ChangelogRelease[] {
  let markdown = "";
  const sources = [
    join(process.cwd(), "..", "CHANGELOG.md"),
    join(process.cwd(), "content", "changelog.md")
  ];
  for (const source of sources) {
    try {
      markdown = readFileSync(source, "utf8");
      break;
    } catch {
      // A deployment build may only include the web folder; keep the bundled copy as a fallback.
    }
  }
  if (!markdown) return [];

  const releases: ChangelogRelease[] = [];
  let release: ChangelogRelease | null = null;
  let section: ChangelogSection | null = null;
  let item = "";
  let continuation = false;

  const commitItem = () => {
    if (section && item.trim()) {
      section.items.push(item.replace(/\s+/g, " ").trim());
    }
    item = "";
    continuation = false;
  };

  for (const rawLine of markdown.replace(/\r/g, "").split("\n")) {
    const line = rawLine.trimEnd();

    const releaseMatch = line.match(/^##\s+\[?([^\]]+?)\]?\s+[—–-]\s+(.+)$/);
    if (releaseMatch) {
      commitItem();
      release = { version: releaseMatch[1].trim(), date: releaseMatch[2].trim(), sections: [] };
      releases.push(release);
      section = null;
      continue;
    }

    if (!release) continue;

    const sectionMatch = line.match(/^###\s+(.+)$/);
    if (sectionMatch) {
      commitItem();
      section = { title: sectionMatch[1].trim(), items: [] };
      release.sections.push(section);
      continue;
    }

    const bulletMatch = line.match(/^-\s+(.+)$/);
    if (bulletMatch) {
      commitItem();
      item = bulletMatch[1];
      continuation = true;
      continue;
    }

    if (continuation && /^\s{2,}\S/.test(rawLine)) {
      item += ` ${line.trim()}`;
      continue;
    }

    if (continuation && line.trim() === "") {
      commitItem();
    }
  }

  commitItem();
  return releases;
}
