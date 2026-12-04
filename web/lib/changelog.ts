import { readFileSync } from "node:fs";
import { join } from "node:path";

export type ChangelogItem = {
  text: string;
  /** 0 for a top-level bullet, 1 for a bullet nested under the one above it. */
  depth: number;
};

export type ChangelogSection = {
  title: string;
  paragraphs: string[];
  items: ChangelogItem[];
};

export type ChangelogRelease = {
  version: string;
  date: string;
  sections: ChangelogSection[];
};

/**
 * The website ships a copy of the repository changelog. Reading it at build time keeps the page
 * static while leaving the Markdown as the single source of truth for the release history.
 *
 * The parser understands the shapes the release notes actually use: `## [version] - date` for a
 * release, `###` or `####` for a section, paragraphs under a section, and bullets nested one
 * level deep under another bullet.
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
  let item: Partial<ChangelogItem> | null = null;
  let paragraph = "";
  let continuation = false;

  const commitParagraph = () => {
    const text = paragraph.replace(/\s+/g, " ").trim();
    if (section && text) {
      section.paragraphs.push(text);
    }
    paragraph = "";
  };

  const commitItem = () => {
    if (section && item?.text?.trim()) {
      section.items.push({ text: item.text.replace(/\s+/g, " ").trim(), depth: item.depth ?? 0 });
    }
    item = null;
    continuation = false;
  };

  const commitAll = () => {
    commitItem();
    commitParagraph();
  };

  for (const rawLine of markdown.replace(/\r/g, "").split("\n")) {
    const line = rawLine.trimEnd();

    const releaseMatch = line.match(/^##\s+\[?([^\]]+?)\]?\s+[—–-]\s+(.+)$/);
    if (releaseMatch) {
      commitAll();
      release = { version: releaseMatch[1].trim(), date: releaseMatch[2].trim(), sections: [] };
      releases.push(release);
      section = null;
      continue;
    }

    if (!release) continue;

    // `###` and `####` both open a section: the notes use the deeper level for the grouped
    // headings inside a release, and rendering them all as sections keeps every heading visible.
    const sectionMatch = line.match(/^#{3,6}\s+(.+)$/);
    if (sectionMatch) {
      commitAll();
      section = { title: sectionMatch[1].trim(), paragraphs: [], items: [] };
      release.sections.push(section);
      continue;
    }

    const bulletMatch = line.match(/^(\s*)-\s+(.+)$/);
    if (bulletMatch) {
      commitItem();
      commitParagraph();
      item = { text: bulletMatch[2], depth: bulletMatch[1].length >= 2 ? 1 : 0 };
      continuation = true;
      continue;
    }

    if (line.trim() === "") {
      commitAll();
      continue;
    }

    if (continuation && item) {
      item.text = `${item.text} ${line.trim()}`;
      continue;
    }

    paragraph += ` ${line.trim()}`;
  }

  commitAll();
  return releases;
}
