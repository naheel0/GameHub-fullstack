// ponytail: one runnable check, no test framework. `node src/lib/backend-url.check.mjs`
import assert from "node:assert/strict";
import { normalizeApiBase } from "./backend-url.ts";

const FALLBACK =
  "https://gamehub1-hsdtbxdcfvfva3fw.centralindia-01.azurewebsites.net";

assert.equal(normalizeApiBase(undefined), FALLBACK);
assert.equal(normalizeApiBase("  "), FALLBACK);
assert.equal(normalizeApiBase("api.example.net"), "https://api.example.net");
assert.equal(normalizeApiBase("https://api.example.net///"), "https://api.example.net");
assert.equal(normalizeApiBase("http://localhost:5177"), "http://localhost:5177");
assert.equal(normalizeApiBase("[REDACTED]"), FALLBACK);
assert.equal(normalizeApiBase("/api"), FALLBACK);

console.log("backend-url checks passed");
