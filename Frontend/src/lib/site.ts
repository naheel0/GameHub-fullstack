/**
 * The site's public origin — one place for metadataBase, canonical, sitemap and
 * robots.
 *
 * Server-only: every consumer (layout, sitemap, robots) is a server component,
 * so plain `SITE_URL` is enough and no NEXT_PUBLIC_ prefix is needed.
 *
 * SITE_URL overrides this if set. The default is the production domain, not
 * localhost: this app has exactly one public host, so a deploy that forgets the
 * variable still ships correct canonicals, a correct sitemap and a correct
 * robots.txt instead of pointing all three at http://localhost:3000.
 */
function resolveSiteUrl(): string {
  const configured = process.env.SITE_URL?.trim();
  if (configured) return configured.replace(/\/+$/, "");

  // Local dev gets localhost so links stay local; every other environment gets
  // the real domain so a missing variable can never leak into the build.
  if (process.env.NODE_ENV === "development") {
    return "http://localhost:3000";
  }
  return "https://gamehub.naheel.me";
}

export const SITE_URL = resolveSiteUrl();
