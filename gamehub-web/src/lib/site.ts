/**
 * The site's public origin — one place for metadataBase, canonical, sitemap and
 * robots.
 *
 * Server-only: every consumer (layout, sitemap, robots) is a server component,
 * so plain `SITE_URL` is enough and no NEXT_PUBLIC_ prefix is needed. That
 * prefix only exposes a value to the browser, which never reads this one.
 *
 * Local dev falls back to localhost. A production build without SITE_URL throws
 * instead of silently emitting localhost into the sitemap, robots.txt and every
 * canonical URL — which is exactly what shipped to gamehub.naheel.me and
 * pointed 32 sitemap entries at a dead host.
 */
function resolveSiteUrl(): string {
  const configured = process.env.SITE_URL?.trim();
  if (configured) return configured.replace(/\/+$/, "");

  if (process.env.NODE_ENV === "production" && process.env.VERCEL) {
    throw new Error(
      "SITE_URL is not set. Refusing to build: sitemap, robots and canonical " +
        "URLs would all point at localhost.",
    );
  }
  return "http://localhost:3000";
}

export const SITE_URL = resolveSiteUrl();
