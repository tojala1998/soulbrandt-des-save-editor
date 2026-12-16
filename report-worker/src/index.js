// Bug report relay for the Soulbrandt Save Editor.
//
// The editor POSTs a bug report here (multipart form). This Worker checks it,
// stores the optional zip in a private GitHub repo through the Contents API,
// and opens an issue in that repo. The GitHub token lives only here, as a
// Cloudflare secret, so the editor never has to ship one.
//
// Plain JavaScript ES module. No build step, no dependencies.

// ---- Limits (keep in step with the editor) ---------------------------------

const MAX_SUMMARY = 120; // characters, after trimming
const MAX_DETAILS = 20000; // characters
const MAX_VERSIONS = 2000; // characters
const MAX_ZIP_BYTES = 2 * 1024 * 1024; // 2 MB: keeps the base64 work inside the Free plan's ~10 ms of CPU (real reports are a few hundred KB)
// The whole request may be a little bigger than the zip: text fields plus
// multipart boundaries. Text is at most ~22k chars, i.e. < 100 KB in UTF-8.
const MAX_BODY_BYTES = MAX_ZIP_BYTES + 256 * 1024;

const TOO_BIG = "The report is too big (limit 2 MB)";

// Contents API retries: a 409 Conflict (parallel commits to the branch) or a
// GitHub gateway error is retried after a short, jittered pause.
const UPLOAD_ATTEMPTS = 3;
const RETRY_STATUSES = new Set([409, 502, 503, 504]);
let retryDelay = () => 300 + Math.floor(Math.random() * 500); // ms

// For tests only: make retries instant.
export function _setRetryDelayForTests(fn) {
  retryDelay = fn;
}

const AGENT_PREFIX = "SoulbrandtSaveEditor/";
const ISSUE_LABEL = "bug report";
const GITHUB_API = "https://api.github.com";
const WORKER_AGENT = "des-save-editor-reports-worker";

// ---- Entry point ------------------------------------------------------------

export default {
  async fetch(request, env, ctx) {
    const url = new URL(request.url);

    // Health check.
    if (url.pathname === "/") {
      if (request.method === "GET" || request.method === "HEAD") {
        return new Response(request.method === "HEAD" ? null : "ok", {
          status: 200,
          headers: { "Content-Type": "text/plain; charset=utf-8" },
        });
      }
      return fail(405, "Method not allowed", { Allow: "GET, HEAD" });
    }

    if (url.pathname !== "/report") {
      return fail(404, "Not found");
    }
    if (request.method !== "POST") {
      return fail(405, "Method not allowed", { Allow: "POST" });
    }

    try {
      return await handleReport(request, env);
    } catch {
      // Anything unexpected. Say nothing about the cause.
      return fail(502, "The report could not be saved. Please try again later.");
    }
  },
};

// ---- The report flow ---------------------------------------------------------

async function handleReport(request, env) {
  // 1. Only the editor may post.
  const agent = request.headers.get("User-Agent") || "";
  if (!agent.startsWith(AGENT_PREFIX)) {
    return fail(403, "Reports are only accepted from the save editor");
  }

  // 2. Rate limit per IP, then a shared ceiling, before reading the body.
  if (!(await withinRateLimit(request, env))) {
    return fail(429, "Too many reports. Please wait a minute and try again.");
  }

  // 3. Size check from the header, if the client sent one.
  const declared = request.headers.get("Content-Length");
  if (declared !== null) {
    const length = Number(declared);
    if (!/^\s*\d+\s*$/.test(declared) || !Number.isFinite(length)) {
      return fail(400, "Bad Content-Length");
    }
    if (length > MAX_BODY_BYTES) {
      return fail(413, TOO_BIG);
    }
  }

  // 4. Parse the form.
  const contentType = request.headers.get("Content-Type") || "";
  if (!contentType.toLowerCase().startsWith("multipart/form-data")) {
    return fail(400, "Expected a multipart form");
  }
  let form;
  try {
    if (declared === null) {
      // No length given (chunked upload): count bytes as they arrive so a huge
      // body is refused before it is all held in memory.
      const buf = await readCapped(request.body, MAX_BODY_BYTES);
      if (buf === null) return fail(413, TOO_BIG);
      form = await new Response(buf, { headers: { "Content-Type": contentType } }).formData();
    } else {
      form = await request.formData();
    }
  } catch {
    return fail(400, "The form could not be read");
  }

  let checked = await validateForm(form);
  form = null; // the zip bytes are copied out; let the parsed form go
  if (checked.error) {
    return fail(checked.status, checked.error);
  }
  const { summary, details, versions } = checked;
  let zip = checked.zip;
  checked = null;

  // 5. Configuration must be present.
  if (!env || !env.GITHUB_TOKEN || !isRepoName(env.REPO)) {
    return fail(502, "The report service is not configured");
  }

  const now = new Date();
  const id = makeId(now);

  // 6. Store the zip first. If that fails, do not open an issue.
  let stored = null;
  if (zip) {
    stored = await uploadZip(env, id, now, zip);
    zip = null;
    if (!stored) {
      return fail(502, "The report file could not be saved. Please try again later.");
    }
  }

  // 7. Open the issue.
  const number = await createIssue(env, { id, summary, details, versions, stored });
  if (number === null) {
    return fail(502, "The report could not be filed. Please try again later.");
  }

  return json(200, { ok: true, id, number });
}

// Check every field. Returns either {status, error} or the clean values.
async function validateForm(form) {
  const summaryRaw = form.get("summary");
  if (typeof summaryRaw !== "string") {
    return { status: 400, error: "A summary is required" };
  }
  const summary = summaryRaw.trim();
  if (summary.length < 1) {
    return { status: 400, error: "A summary is required" };
  }
  if (summary.length > MAX_SUMMARY) {
    return { status: 400, error: `The summary must be ${MAX_SUMMARY} characters or fewer` };
  }

  const details = optionalText(form.get("details"));
  if (details === undefined) return { status: 400, error: "Details must be text" };
  if (details.length > MAX_DETAILS) {
    return { status: 400, error: `Details must be ${MAX_DETAILS} characters or fewer` };
  }

  const versions = optionalText(form.get("versions"));
  if (versions === undefined) return { status: 400, error: "Versions must be text" };
  if (versions.length > MAX_VERSIONS) {
    return { status: 400, error: `Versions must be ${MAX_VERSIONS} characters or fewer` };
  }

  let zip = null;
  const report = form.get("report");
  if (report !== null) {
    if (typeof report === "string") {
      // A text value where a file belongs. Allow an empty one (no file chosen).
      // A multipart part only arrives as a file when its Content-Disposition
      // has a filename; without one the zip bytes were decoded as text and
      // cannot be recovered.
      if (report !== "") {
        return {
          status: 400,
          error: "The report must be sent as a zip file upload (with a filename)",
        };
      }
    } else if (report.size > 0) {
      if (report.size > MAX_ZIP_BYTES) {
        return { status: 413, error: TOO_BIG };
      }
      const bytes = new Uint8Array(await report.arrayBuffer());
      if (bytes.length > MAX_ZIP_BYTES) {
        return { status: 413, error: TOO_BIG };
      }
      if (!isZip(bytes)) {
        return { status: 400, error: "The report must be a zip file" };
      }
      zip = bytes;
    }
  }

  return { summary, details, versions, zip };
}

// Missing field -> "". Text -> the text, with line endings made "\n"
// (multipart encoding turns them into "\r\n"). A file where text belongs -> undefined.
function optionalText(value) {
  if (value === null) return "";
  if (typeof value === "string") return value.replace(/\r\n?/g, "\n");
  return undefined;
}

// A zip file starts with the local-file-header signature PK\x03\x04.
function isZip(bytes) {
  return (
    bytes.length >= 4 &&
    bytes[0] === 0x50 &&
    bytes[1] === 0x4b &&
    bytes[2] === 0x03 &&
    bytes[3] === 0x04
  );
}

// ---- Rate limiting ----------------------------------------------------------

// Uses the Workers rate limiting bindings in wrangler.toml:
// REPORT_LIMITER per client (IPv4 address, or IPv6 /64), then GLOBAL_LIMITER
// with one shared key as a ceiling across all clients (Cloudflare counts per
// location, so this caps each location rather than the whole world).
// If a binding is missing or errors, let the report through: a broken
// limiter should not block real bug reports.
async function withinRateLimit(request, env) {
  const ip = request.headers.get("CF-Connecting-IP") || "unknown";
  if (!(await allowed(env && env.REPORT_LIMITER, clientKey(ip)))) return false;
  return allowed(env && env.GLOBAL_LIMITER, "global");
}

async function allowed(limiter, key) {
  if (!limiter || typeof limiter.limit !== "function") return true;
  try {
    const { success } = await limiter.limit({ key });
    return success !== false;
  } catch {
    return true;
  }
}

// IPv4 stays as is. IPv6 is cut to its /64, because one client normally
// controls a whole /64 and could rotate through it. IPv4-mapped IPv6
// (::ffff:a.b.c.d) becomes the plain IPv4 address.
export function clientKey(ip) {
  if (!ip.includes(":")) return ip;
  const hextets = expandIPv6(ip);
  if (!hextets) return ip;
  if (hextets.slice(0, 5).every((h) => h === 0) && hextets[5] === 0xffff) {
    return [hextets[6] >> 8, hextets[6] & 255, hextets[7] >> 8, hextets[7] & 255].join(".");
  }
  return hextets.slice(0, 4).map((h) => h.toString(16)).join(":") + "::/64";
}

// "2001:db8::1" -> [0x2001, 0xdb8, 0, 0, 0, 0, 0, 1]; null if not valid.
function expandIPv6(text) {
  let s = text.trim().toLowerCase();
  const zone = s.indexOf("%");
  if (zone !== -1) s = s.slice(0, zone);
  const halves = s.split("::");
  if (halves.length > 2) return null;
  if (halves.length === 2 && halves[0].includes(".")) return null; // IPv4 part only at the end
  const toHextets = (part) => {
    if (part === "") return [];
    const out = [];
    const pieces = part.split(":");
    for (let i = 0; i < pieces.length; i++) {
      const p = pieces[i];
      if (i === pieces.length - 1 && p.includes(".")) {
        const v4 = p.split(".");
        if (v4.length !== 4 || !v4.every((o) => /^\d{1,3}$/.test(o) && Number(o) <= 255)) {
          return null;
        }
        const [a, b, c, d] = v4.map(Number);
        out.push((a << 8) | b, (c << 8) | d);
      } else if (/^[0-9a-f]{1,4}$/.test(p)) {
        out.push(parseInt(p, 16));
      } else {
        return null;
      }
    }
    return out;
  };
  const head = toHextets(halves[0]);
  const tail = halves.length === 2 ? toHextets(halves[1]) : [];
  if (!head || !tail) return null;
  if (halves.length === 2) {
    const missing = 8 - head.length - tail.length;
    if (missing < 1) return null;
    return [...head, ...new Array(missing).fill(0), ...tail];
  }
  return head.length === 8 ? head : null;
}

// ---- Reading the body ---------------------------------------------------------

// Read a stream into one Uint8Array, giving up (null) past maxBytes.
async function readCapped(stream, maxBytes) {
  if (!stream) return new Uint8Array(0);
  const reader = stream.getReader();
  let chunks = [];
  let total = 0;
  for (;;) {
    const { done, value } = await reader.read();
    if (done) break;
    total += value.byteLength;
    if (total > maxBytes) {
      try {
        await reader.cancel();
      } catch {
        // already closed
      }
      return null;
    }
    chunks.push(value);
  }
  const buf = new Uint8Array(total);
  let offset = 0;
  for (const c of chunks) {
    buf.set(c, offset);
    offset += c.byteLength;
  }
  chunks = null;
  return buf;
}

// ---- GitHub -----------------------------------------------------------------

function githubHeaders(env) {
  return {
    Accept: "application/vnd.github+json",
    "X-GitHub-Api-Version": "2022-11-28",
    "User-Agent": WORKER_AGENT,
    Authorization: `Bearer ${env.GITHUB_TOKEN}`,
  };
}

// fetch() that never throws: network errors come back as null.
// body: an object (sent as JSON) or a ready JSON string.
async function github(env, method, path, body) {
  const init = { method, headers: githubHeaders(env) };
  if (body !== undefined) {
    init.headers["Content-Type"] = "application/json";
    init.body = typeof body === "string" ? body : JSON.stringify(body);
  }
  try {
    return await fetch(GITHUB_API + path, init);
  } catch {
    return null;
  }
}

// PUT the zip to reports/<yyyy-MM>/<id>.zip. Returns {htmlUrl, size, path} or null.
async function uploadZip(env, id, now, bytes) {
  const path = `reports/${now.toISOString().slice(0, 7)}/${id}.zip`;
  const apiPath = `/repos/${env.REPO}/contents/${path}`;
  const size = bytes.length;
  // Build the JSON by hand so the large base64 string is not copied again by
  // JSON.stringify (base64 never needs escaping).
  const body =
    '{"message":' + JSON.stringify(`Bug report ${id}`) + ',"content":"' + toBase64(bytes) + '"}';

  let res = null;
  for (let attempt = 1; attempt <= UPLOAD_ATTEMPTS; attempt++) {
    if (attempt > 1) await sleep(retryDelay());
    res = await github(env, "PUT", apiPath, body);
    if (res && res.ok) break;
    if (attempt > 1 && res && res.status === 422) {
      // An earlier attempt may have gone through after all (the path is
      // unique and no sha is sent, so GitHub refuses to overwrite). Check.
      res = await github(env, "GET", apiPath);
      if (res && res.ok) break;
      return null;
    }
    if (res && !RETRY_STATUSES.has(res.status)) return null;
  }
  if (!res || !res.ok) return null;

  let data = {};
  try {
    data = await res.json();
  } catch {
    // Stored, but GitHub's answer was not JSON. Fall back to a built URL.
  }
  // PUT answers {content: {...}}; GET answers the content object itself.
  const content = (data && (data.content && typeof data.content === "object" ? data.content : data)) || {};
  return {
    path,
    htmlUrl: content.html_url || `https://github.com/${env.REPO}/blob/main/${path}`,
    size: typeof content.size === "number" ? content.size : size,
  };
}

function sleep(ms) {
  return new Promise((resolve) => setTimeout(resolve, ms));
}

// Open the issue. Returns the issue number or null.
async function createIssue(env, report) {
  const issue = {
    title: "[report] " + report.summary.replace(/\s+/g, " "),
    body: issueBody(report),
  };

  // Add the label only if it already exists, because GitHub would otherwise
  // create it for us.
  const labelRes = await github(
    env,
    "GET",
    `/repos/${env.REPO}/labels/${encodeURIComponent(ISSUE_LABEL)}`
  );
  const useLabel = !!(labelRes && labelRes.ok);

  let res = await github(
    env,
    "POST",
    `/repos/${env.REPO}/issues`,
    useLabel ? { ...issue, labels: [ISSUE_LABEL] } : issue
  );
  // If labeling is what failed (422 Validation Failed), try once more without
  // it. Not on 403/429: those are GitHub throttling the token, and a retry
  // would only add load.
  if (useLabel && res && res.status === 422) {
    res = await github(env, "POST", `/repos/${env.REPO}/issues`, issue);
  }
  if (!res || !res.ok) return null;
  try {
    const data = await res.json();
    return typeof data.number === "number" ? data.number : null;
  } catch {
    return null;
  }
}

// The Worker's own sections come first. The user's text comes last and inside
// code fences, so it cannot hide or fake those sections (an unclosed "<!--"
// would otherwise hide everything after it), ping people with @mentions,
// link other issues with #refs, or load tracking images.
function issueBody({ id, details, versions, stored }) {
  const parts = [];
  parts.push("### Report file");
  parts.push("");
  if (stored) {
    parts.push(`[${id}.zip](${stored.htmlUrl}) (${formatSize(stored.size)})`);
  } else {
    parts.push("(no file attached)");
  }
  parts.push("");
  parts.push(`Report id: \`${id}\``);
  parts.push("");
  parts.push("### Versions");
  parts.push("");
  if (versions.trim()) {
    const fence = fenceFor(versions);
    parts.push(fence, versions, fence);
  } else {
    parts.push("(not given)");
  }
  parts.push("");
  parts.push("### Details");
  parts.push("");
  if (details.trim()) {
    const fence = fenceFor(details);
    parts.push(fence, details, fence);
  } else {
    parts.push("(no description)");
  }
  return parts.join("\n");
}

// A code fence longer than any run of backticks in the text.
function fenceFor(text) {
  const runs = text.match(/`+/g) || [];
  const longest = runs.reduce((n, r) => Math.max(n, r.length), 0);
  return "`".repeat(Math.max(3, longest + 1));
}

function formatSize(bytes) {
  if (bytes < 1024) return `${bytes} bytes`;
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1)} KB`;
  return `${(bytes / (1024 * 1024)).toFixed(2)} MB`;
}

// ---- Small helpers ------------------------------------------------------------

// yyyy-MM-dd_HHmmss-<6 random base36 chars>, in UTC.
export function makeId(now = new Date()) {
  const iso = now.toISOString(); // 2026-12-15T13:04:05.123Z
  const date = iso.slice(0, 10);
  const time = iso.slice(11, 19).replace(/:/g, "");
  return `${date}_${time}-${randomBase36(6)}`;
}

function randomBase36(length) {
  const alphabet = "0123456789abcdefghijklmnopqrstuvwxyz";
  const bytes = new Uint8Array(length);
  crypto.getRandomValues(bytes);
  let out = "";
  // 252 is the largest multiple of 36 below 256; skip bytes above it so every
  // character is equally likely.
  let i = 0;
  while (out.length < length) {
    if (i >= bytes.length) {
      crypto.getRandomValues(bytes);
      i = 0;
    }
    const b = bytes[i++];
    if (b < 252) out += alphabet[b % 36];
  }
  return out;
}

// Base64 for large byte arrays. Uses the native Uint8Array.prototype.toBase64
// when the runtime has it (much faster and one copy). Otherwise encodes in
// chunks whose size is a multiple of 3, so each chunk's base64 can simply be
// joined and no single 10M-character binary string is built; the chunks also
// keep String.fromCharCode from overflowing the call stack.
export function toBase64(bytes) {
  if (typeof bytes.toBase64 === "function") return bytes.toBase64();
  return toBase64Chunked(bytes);
}

export function toBase64Chunked(bytes) {
  const chunk = 3 * 0x2000;
  const pieces = [];
  for (let i = 0; i < bytes.length; i += chunk) {
    pieces.push(btoa(String.fromCharCode.apply(null, bytes.subarray(i, i + chunk))));
  }
  return pieces.join("");
}

function isRepoName(value) {
  return typeof value === "string" && /^[A-Za-z0-9_.-]+\/[A-Za-z0-9_.-]+$/.test(value);
}

function json(status, data, extraHeaders = {}) {
  return new Response(JSON.stringify(data), {
    status,
    headers: {
      "Content-Type": "application/json; charset=utf-8",
      "Cache-Control": "no-store",
      ...extraHeaders,
    },
  });
}

function fail(status, message, extraHeaders) {
  return json(status, { ok: false, error: message }, extraHeaders);
}
