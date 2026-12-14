/**
 * The site's public origin — one place for metadataBase, canonical, sitemap and
 * robots.
 *
 * Local dev falls back to localhost. A production build without
 * NEXT_PUBLIC_SITE_URL throws instead of silently emitting localhost into the
 * sitemap, robots.txt and every canonical URL — which is exactly what shipped
 * to gamehub.naheel.me and pointed 32 sitemap entries at a dead host.
 */
function resolveSiteUrl(): string {
  const configured = process.env.NEXT_PUBLIC_SITE_URL?.trim();
  if (configured) return configured.replace(/\/+$/, "");

  if (process.env.NODE_ENV === "production" && process.env.VERCEL) {
    throw new Error(
      "NEXT_PUBLIC_SITE_URL is not set. Refusing to build: sitemap, robots " +
        "and canonical URLs would all point at localhost.",
    );
  }
  return "http://localhost:3000";
}

export const SITE_URL = resolveSiteUrl();
