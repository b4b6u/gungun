import type { MetadataRoute } from "next";

export const dynamic = "force-static";

import { SITE_URL } from "../lib/site";

/** Same host as `metadataBase` in app/layout.tsx — both read `SITE_URL`, so they cannot disagree. */
export default function robots(): MetadataRoute.Robots {
  return {
    rules: [{ userAgent: "*", allow: "/" }],
    sitemap: `${SITE_URL}/sitemap.xml`
  };
}
