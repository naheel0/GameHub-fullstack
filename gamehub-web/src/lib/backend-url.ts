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
function resolveApiBase(): string {
  const configured =
    process.env.API_BASE_URL?.trim() || process.env.BACKEND_API_URL?.trim();
  if (configured) return configured.replace(/\/+$/, "");
  return "https://gamehub1-hsdtbxdcfvfva3fw.centralindia-01.azurewebsites.net";
}

export const API_BASE = resolveApiBase();
