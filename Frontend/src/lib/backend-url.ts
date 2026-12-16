/** Backend origin — one source, importable from proxy.ts. lib/api.ts
 *  pulls in next/cache, which must never be bundled into the proxy, so
 *  the raw constant lives here and both import from it.
 *
 *  Precedence:
 *    1. API_BASE_URL     — the name set in Vercel project settings
 *    2. BACKEND_API_URL  — older local-dev override, still honoured
 *    3. the deployed Azure origin
 *
 *  Reading API_BASE_URL first means the Vercel variable actually takes effect;
 *  before this, the app read a different name, silently missed the configured
 *  value and fell back to the hardcoded URL — which happened to be correct, so
 *  nothing appeared broken.
 */
const FALLBACK_API_BASE =
  "https://gamehub1-hsdtbxdcfvfva3fw.centralindia-01.azurewebsites.net";

/** A host pasted without `https://` (or a placeholder like `[REDACTED]`)
 *  makes fetch() throw `Invalid URL` at build time, which broke prerender.
 *  Normalise what we can and fall back to the known-good origin otherwise. */
export function normalizeApiBase(raw: string | undefined): string {
  const configured = raw?.trim();
  if (!configured) return FALLBACK_API_BASE;
  const withScheme = /^https?:\/\//i.test(configured)
    ? configured
    : `https://${configured}`;
  try {
    const url = new URL(withScheme);
    const isLocal = url.hostname === "localhost" || /^[\d.]+$/.test(url.hostname);
    if (!isLocal && !url.hostname.includes(".")) return FALLBACK_API_BASE;
    return withScheme.replace(/\/+$/, "");
  } catch {
    return FALLBACK_API_BASE;
  }
}

function resolveApiBase(): string {
  return normalizeApiBase(
    process.env.API_BASE_URL?.trim() || process.env.BACKEND_API_URL?.trim(),
  );
}

export const API_BASE = resolveApiBase();
