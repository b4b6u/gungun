import type { MetadataRoute } from "next";

export const dynamic = "force-static";

import { SITE_URL } from "../lib/site";

export default function sitemap(): MetadataRoute.Sitemap {
  return [
    {
      url: `${SITE_URL}/`,
      lastModified: "2026-11-29",
      changeFrequency: "monthly",
      priority: 1
    },
    {
      url: `${SITE_URL}/features`,
      lastModified: "2026-12-03",
      changeFrequency: "weekly",
      priority: 0.9
    },
    {
      url: `${SITE_URL}/download-steps`,
      lastModified: "2026-11-29",
      changeFrequency: "monthly",
      priority: 0.8
    },
    {
      url: `${SITE_URL}/how-to`,
      lastModified: "2026-12-03",
      changeFrequency: "monthly",
      priority: 0.8
    },
    {
      url: `${SITE_URL}/changelog`,
      lastModified: "2026-12-03",
      changeFrequency: "monthly",
      priority: 0.6
    },
    {
      url: `${SITE_URL}/privacy`,
      lastModified: "2026-11-29",
      changeFrequency: "yearly",
      priority: 0.3
    },
    {
      url: `${SITE_URL}/licence`,
      lastModified: "2026-11-29",
      changeFrequency: "yearly",
      priority: 0.3
    }
  ];
}
