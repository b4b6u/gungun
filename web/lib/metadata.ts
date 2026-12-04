import type { Metadata } from "next";

import { OG_IMAGE, SITE_URL } from "./site";

type OpenGraphType = "website" | "article";

interface PageMetadataOptions {
  title: string;
  description: string;
  /** Route path with a leading slash; `/` for the home page. */
  path?: string;
  type?: OpenGraphType;
}

/** `SITE_URL` plus a route, absolute — the form canonicals and `og:url` are required to take. */
export function absoluteUrl(path: string): string {
  if (!path || path === "/") return `${SITE_URL}/`;
  return `${SITE_URL}${path.startsWith("/") ? path : `/${path}`}`;
}

/**
 * The metadata every page gets, in one place.
 *
 * A page that exports its own `metadata` replaces the root layout's object rather than merging into
 * it. Written by hand, that silently dropped `og:image` from every subpage once already: the card
 * pointed at nothing, and the `twitter` block kept describing the home page while `og:title`
 * described the page. Building the object here means a page can only be missing the card if it
 * stops using this helper — and `scripts/verify-metadata.mjs` fails the build when any exported
 * HTML is missing the tags below.
 */
export function pageMetadata({
  title,
  description,
  path = "/",
  type = "website"
}: PageMetadataOptions): Metadata {
  const url = absoluteUrl(path);

  return {
    title,
    description,
    alternates: { canonical: url },
    openGraph: {
      title,
      description,
      url,
      siteName: "Gungun",
      type,
      images: [OG_IMAGE]
    },
    twitter: {
      card: "summary_large_image",
      title,
      description,
      images: [OG_IMAGE.url]
    }
  };
}
