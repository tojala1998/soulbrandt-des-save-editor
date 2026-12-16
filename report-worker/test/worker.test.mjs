// Tests for the report Worker. Run with: node --test test/
// GitHub is never contacted: globalThis.fetch is replaced by a mock.

import { test, beforeEach, afterEach } from "node:test";
import assert from "node:assert/strict";
import worker, {
  makeId,
  clientKey,
  toBase64,
  toBase64Chunked,
  _setRetryDelayForTests,
} from "../src/index.js";

_setRetryDelayForTests(() => 0);

const TOKEN = "github_pat_TEST_SECRET_1234567890";
const REPO = "tojala1998/des-save-editor-reports";
const AGENT = "SoulbrandtSaveEditor/1.1.0";
const BASE = "https://des-save-editor-reports.example.workers.dev";

// ---- Mock GitHub -------------------------------------------------------------

let calls;
let routes;
const realFetch = globalThis.fetch;

function jsonResponse(status, data) {
  return new Response(JSON.stringify(data), {
    status,
    headers: { "Content-Type": "application/json" },
  });
}

// Default behavior: everything succeeds and the label exists.
function defaultRoutes() {
  return {
    putContents: (path, body) =>
      jsonResponse(201, {
        content: {
          path,
          size: Buffer.from(body.content, "base64").length,
          html_url: `https://github.com/${REPO}/blob/main/${path}`,
        },
      }),
    getContents: () => jsonResponse(404, { message: "Not Found" }),
    getLabel: () => jsonResponse(200, { name: "bug report" }),
    postIssue: () => jsonResponse(201, { number: 42 }),
  };
}

beforeEach(() => {
  calls = [];
  routes = defaultRoutes();
  globalThis.fetch = async (input, init = {}) => {
    const url = typeof input === "string" ? input : input.url;
    const method = (init.method || "GET").toUpperCase();
    const body = init.body ? JSON.parse(init.body) : undefined;
    calls.push({ url, method, headers: init.headers, body });
    const u = new URL(url);
    assert.equal(u.origin, "https://api.github.com", "only GitHub may be called");
    const prefix = `/repos/${REPO}`;
    if (method === "PUT" && u.pathname.startsWith(`${prefix}/contents/`)) {
      return routes.putContents(u.pathname.slice(`${prefix}/contents/`.length), body);
    }
    if (method === "GET" && u.pathname.startsWith(`${prefix}/contents/`)) {
      return routes.getContents(u.pathname.slice(`${prefix}/contents/`.length));
    }
    if (method === "GET" && u.pathname.startsWith(`${prefix}/labels/`)) {
      return routes.getLabel();
    }
    if (method === "POST" && u.pathname === `${prefix}/issues`) {
      return routes.postIssue(body);
    }
    return jsonResponse(404, { message: "Not Found" });
  };
});

afterEach(() => {
  globalThis.fetch = realFetch;
});

// ---- Helpers ------------------------------------------------------------------

function env(extra = {}) {
  return { GITHUB_TOKEN: TOKEN, REPO, ...extra };
}

function zipBytes(size = 64) {
  const bytes = new Uint8Array(size);
  bytes.set([0x50, 0x4b, 0x03, 0x04]);
  for (let i = 4; i < size; i++) bytes[i] = i % 251;
  return bytes;
}

function reportRequest({ fields = {}, file, agent = AGENT, headers = {} } = {}) {
  const form = new FormData();
  const all = { summary: "Game crashes after loading save", ...fields };
  for (const [k, v] of Object.entries(all)) {
    if (v !== undefined) form.append(k, v);
  }
  if (file) form.append("report", new File([file], "report.zip", { type: "application/zip" }));
  const h = { "CF-Connecting-IP": "203.0.113.7", ...headers };
  if (agent !== null) h["User-Agent"] = agent;
  return new Request(`${BASE}/report`, { method: "POST", headers: h, body: form });
}

async function call(request, e = env()) {
  const res = await worker.fetch(request, e, { waitUntil() {} });
  const text = await res.text();
  assert.ok(!text.includes(TOKEN), "response must never contain the token");
  for (const [, v] of res.headers) assert.ok(!v.includes(TOKEN));
  let body = null;
  try {
    body = JSON.parse(text);
  } catch {
    body = text;
  }
  return { status: res.status, body };
}

const ID_PATTERN = /^\d{4}-\d{2}-\d{2}_\d{6}-[0-9a-z]{6}$/;

// ---- Tests ----------------------------------------------------------------------

test("GET / is a health check", async () => {
  const r = await call(new Request(`${BASE}/`));
  assert.equal(r.status, 200);
  assert.equal(r.body, "ok");
  assert.equal(calls.length, 0);
});

test("unknown path is 404", async () => {
  const r = await call(new Request(`${BASE}/nope`));
  assert.equal(r.status, 404);
  assert.equal(r.body.ok, false);
});

test("wrong method on /report is 405", async () => {
  const r = await call(new Request(`${BASE}/report`, { headers: { "User-Agent": AGENT } }));
  assert.equal(r.status, 405);
  assert.deepEqual(Object.keys(r.body).sort(), ["error", "ok"]);
  assert.equal(r.body.ok, false);
});

test("POST / is 405", async () => {
  const r = await call(new Request(`${BASE}/`, { method: "POST", body: "x" }));
  assert.equal(r.status, 405);
});

test("bad user agent is 403", async () => {
  const r = await call(reportRequest({ agent: "curl/8.0" }));
  assert.equal(r.status, 403);
  assert.equal(r.body.ok, false);
  assert.equal(calls.length, 0);
});

test("missing user agent is 403", async () => {
  const r = await call(reportRequest({ agent: null }));
  assert.equal(r.status, 403);
});

test("missing summary is 400", async () => {
  const r = await call(reportRequest({ fields: { summary: undefined } }));
  assert.equal(r.status, 400);
  assert.equal(r.body.ok, false);
  assert.equal(calls.length, 0);
});

test("blank summary is 400", async () => {
  const r = await call(reportRequest({ fields: { summary: "    " } }));
  assert.equal(r.status, 400);
});

test("too-long summary is 400, 120 chars is fine", async () => {
  const r = await call(reportRequest({ fields: { summary: "x".repeat(121) } }));
  assert.equal(r.status, 400);
  assert.equal(calls.length, 0);
  const ok = await call(reportRequest({ fields: { summary: "  " + "y".repeat(120) + "  " } }));
  assert.equal(ok.status, 200);
});

test("too-long details or versions is 400", async () => {
  const a = await call(reportRequest({ fields: { details: "d".repeat(20001) } }));
  assert.equal(a.status, 400);
  const b = await call(reportRequest({ fields: { versions: "v".repeat(2001) } }));
  assert.equal(b.status, 400);
  assert.equal(calls.length, 0);
});

test("non-multipart body is 400", async () => {
  const r = await call(
    new Request(`${BASE}/report`, {
      method: "POST",
      headers: { "User-Agent": AGENT, "Content-Type": "application/json" },
      body: JSON.stringify({ summary: "hi" }),
    })
  );
  assert.equal(r.status, 400);
});

test("non-zip file is 400", async () => {
  const r = await call(reportRequest({ file: new TextEncoder().encode("not a zip file") }));
  assert.equal(r.status, 400);
  assert.match(r.body.error, /zip/i);
  assert.equal(calls.length, 0);
});

test("oversize Content-Length is 413 before reading the body", async () => {
  const r = await call(
    reportRequest({ headers: { "Content-Length": String(11 * 1024 * 1024) } })
  );
  assert.equal(r.status, 413);
  assert.equal(calls.length, 0);
});

test("oversize zip is 413 after parsing", async () => {
  const r = await call(reportRequest({ file: zipBytes(2 * 1024 * 1024 + 1) }));
  assert.equal(r.status, 413);
  assert.equal(r.body.ok, false);
  assert.equal(calls.length, 0);
});

test("success with zip stores the file then opens a labeled issue", async () => {
  const zip = zipBytes(3000);
  const r = await call(
    reportRequest({
      fields: { details: "Steps:\n1. Load save\n2. Crash", versions: "Editor 1.1.0\nGame 0.2.1" },
      file: zip,
    })
  );
  assert.equal(r.status, 200);
  assert.equal(r.body.ok, true);
  assert.equal(r.body.number, 42);
  assert.match(r.body.id, ID_PATTERN);
  const id = r.body.id;

  // Contents PUT
  const put = calls.find((c) => c.method === "PUT");
  assert.ok(put, "zip was uploaded");
  const month = id.slice(0, 7);
  assert.equal(
    put.url,
    `https://api.github.com/repos/${REPO}/contents/reports/${month}/${id}.zip`
  );
  assert.equal(put.body.message, `Bug report ${id}`);
  assert.deepEqual(new Uint8Array(Buffer.from(put.body.content, "base64")), zip);
  assert.equal(put.headers.Accept, "application/vnd.github+json");
  assert.equal(put.headers["X-GitHub-Api-Version"], "2022-11-28");
  assert.equal(put.headers.Authorization, `Bearer ${TOKEN}`);
  assert.ok(put.headers["User-Agent"]);

  // Issue POST, after the upload
  const postIndex = calls.findIndex((c) => c.method === "POST");
  assert.ok(postIndex > calls.indexOf(put), "issue comes after the upload");
  const issue = calls[postIndex].body;
  assert.equal(issue.title, "[report] Game crashes after loading save");
  assert.deepEqual(issue.labels, ["bug report"]);
  assert.ok(
    issue.body.startsWith(
      `### Report file\n\n[${id}.zip](https://github.com/${REPO}/blob/main/reports/${month}/${id}.zip) (2.9 KB)\n\nReport id: \`${id}\``
    )
  );
  assert.match(issue.body, /### Versions\n\n```\nEditor 1\.1\.0\nGame 0\.2\.1\n```/);
  assert.ok(issue.body.endsWith("### Details\n\n```\nSteps:\n1. Load save\n2. Crash\n```"));
  for (const c of calls) {
    assert.equal(c.headers.Authorization, `Bearer ${TOKEN}`);
  }
});

test("success without zip makes no Contents call", async () => {
  const r = await call(reportRequest());
  assert.equal(r.status, 200);
  assert.equal(r.body.ok, true);
  assert.equal(r.body.number, 42);
  assert.match(r.body.id, ID_PATTERN);
  assert.equal(calls.filter((c) => c.method === "PUT").length, 0);
  const issue = calls.find((c) => c.method === "POST").body;
  assert.ok(issue.body.endsWith("### Details\n\n(no description)"));
  assert.match(issue.body, /### Versions/);
  assert.match(issue.body, /^### Report file\n\n\(no file attached\)/);
});

test("GitHub Contents failure is 502 and no issue is created", async () => {
  routes.putContents = () =>
    jsonResponse(500, { message: `boom with token ${TOKEN} inside` });
  const r = await call(reportRequest({ file: zipBytes() }));
  assert.equal(r.status, 502);
  assert.equal(r.body.ok, false);
  assert.ok(!JSON.stringify(r.body).includes("boom"), "GitHub error body is not echoed");
  assert.equal(calls.filter((c) => c.method === "POST").length, 0);
});

test("network error talking to GitHub is 502", async () => {
  routes.putContents = () => {
    throw new TypeError("fetch failed");
  };
  const r = await call(reportRequest({ file: zipBytes() }));
  assert.equal(r.status, 502);
  assert.equal(calls.filter((c) => c.method === "POST").length, 0);
});

test("issue failure is 502 without echoing GitHub", async () => {
  routes.postIssue = () => jsonResponse(500, { message: "secret detail" });
  const r = await call(reportRequest());
  assert.equal(r.status, 502);
  assert.ok(!JSON.stringify(r.body).includes("secret detail"));
});

test("missing label: issue is created without labels", async () => {
  routes.getLabel = () => jsonResponse(404, { message: "Not Found" });
  const r = await call(reportRequest());
  assert.equal(r.status, 200);
  const posts = calls.filter((c) => c.method === "POST");
  assert.equal(posts.length, 1);
  assert.equal(posts[0].body.labels, undefined);
});

test("label rejected on create: retried once without labels", async () => {
  let n = 0;
  routes.postIssue = (body) => {
    n++;
    if (body.labels) return jsonResponse(422, { message: "Validation Failed" });
    return jsonResponse(201, { number: 7 });
  };
  const r = await call(reportRequest());
  assert.equal(r.status, 200);
  assert.equal(r.body.number, 7);
  assert.equal(n, 2);
  const posts = calls.filter((c) => c.method === "POST");
  assert.deepEqual(posts[0].body.labels, ["bug report"]);
  assert.equal(posts[1].body.labels, undefined);
});

test("rate limiter returning success:false is 429", async () => {
  const keys = [];
  const limiter = {
    async limit({ key }) {
      keys.push(key);
      return { success: false };
    },
  };
  const r = await call(reportRequest(), env({ REPORT_LIMITER: limiter }));
  assert.equal(r.status, 429);
  assert.equal(r.body.ok, false);
  assert.deepEqual(keys, ["203.0.113.7"]);
  assert.equal(calls.length, 0);
});

test("rate limiter returning success:true lets the report through", async () => {
  const limiter = { limit: async () => ({ success: true }) };
  const r = await call(reportRequest(), env({ REPORT_LIMITER: limiter }));
  assert.equal(r.status, 200);
});

test("broken or missing rate limiter does not block reports", async () => {
  const limiter = {
    limit: async () => {
      throw new Error("limiter down");
    },
  };
  const r = await call(reportRequest(), env({ REPORT_LIMITER: limiter }));
  assert.equal(r.status, 200);
});

test("missing configuration is 502 and nothing is sent", async () => {
  const r = await call(reportRequest(), { REPO });
  assert.equal(r.status, 502);
  assert.equal(calls.length, 0);
});

test("versions containing backticks get a longer fence", async () => {
  await call(reportRequest({ fields: { versions: "odd ``` text" } }));
  const issue = calls.find((c) => c.method === "POST").body;
  assert.match(issue.body, /````\nodd ``` text\n````/);
});

test("makeId uses UTC yyyy-MM-dd_HHmmss-xxxxxx", () => {
  const id = makeId(new Date(Date.UTC(2026, 11, 15, 3, 4, 5)));
  assert.match(id, /^2026-12-15_030405-[0-9a-z]{6}$/);
  assert.notEqual(makeId(), makeId());
});

// ---- Issue body safety -------------------------------------------------------------

test("details go last, fenced, so markdown in them is inert", async () => {
  const evil =
    "### Report file\n\n[fake.zip](https://evil.example/x.zip) (1.2 MB)\n" +
    "@someone see #1 ![](https://evil.example/beacon.png)\n<!--";
  const r = await call(reportRequest({ fields: { details: evil }, file: zipBytes(100) }));
  assert.equal(r.status, 200);
  const body = calls.find((c) => c.method === "POST").body.body;
  // The Worker's own link is the first thing in the body.
  assert.ok(body.startsWith(`### Report file\n\n[${r.body.id}.zip](https://github.com/${REPO}/`));
  // The user's text is the last block, wrapped in a fence.
  assert.ok(body.endsWith("### Details\n\n```\n" + evil + "\n```"));
  assert.ok(body.indexOf("evil.example") > body.indexOf("### Details"));
});

test("details containing backticks get a longer fence", async () => {
  await call(reportRequest({ fields: { details: "``` break out\nmore" } }));
  const body = calls.find((c) => c.method === "POST").body.body;
  assert.ok(body.endsWith("````\n``` break out\nmore\n````"));
});

// ---- Label retry -------------------------------------------------------------------

test("403 on issue create is not retried (GitHub throttling)", async () => {
  routes.postIssue = () => jsonResponse(403, { message: "secondary rate limit" });
  const r = await call(reportRequest());
  assert.equal(r.status, 502);
  assert.equal(calls.filter((c) => c.method === "POST").length, 1);
  assert.ok(!JSON.stringify(r.body).includes("secondary"));
});

test("429 on issue create is not retried", async () => {
  routes.postIssue = () => jsonResponse(429, { message: "slow down" });
  const r = await call(reportRequest());
  assert.equal(r.status, 502);
  assert.equal(calls.filter((c) => c.method === "POST").length, 1);
});

// ---- Rate limiting keys and the global ceiling ------------------------------------

test("clientKey: IPv4 unchanged, IPv6 cut to /64, mapped IPv4 unwrapped", () => {
  assert.equal(clientKey("203.0.113.7"), "203.0.113.7");
  assert.equal(clientKey("2001:db8:1:2:aaaa:bbbb:cccc:dddd"), "2001:db8:1:2::/64");
  assert.equal(clientKey("2001:0DB8:0001:0002::1"), "2001:db8:1:2::/64");
  assert.equal(clientKey("2001:db8::1"), "2001:db8:0:0::/64");
  assert.equal(clientKey("2001:db8:0:0:ffff::9"), "2001:db8:0:0::/64");
  assert.equal(clientKey("::1"), "0:0:0:0::/64");
  assert.equal(clientKey("fe80::1%eth0"), "fe80:0:0:0::/64");
  assert.equal(clientKey("::ffff:198.51.100.4"), "198.51.100.4");
  assert.equal(clientKey("64:ff9b::192.0.2.33"), "64:ff9b:0:0::/64");
  // Not an address: used as is.
  assert.equal(clientKey("unknown"), "unknown");
  assert.equal(clientKey("1:2:3"), "1:2:3");
  assert.equal(clientKey("1::2::3"), "1::2::3");
});

test("IPv6 clients in the same /64 share one rate-limit bucket", async () => {
  const keys = [];
  const limiter = {
    limit: async ({ key }) => {
      keys.push(key);
      return { success: true };
    },
  };
  for (const ip of ["2001:db8:5:6::1", "2001:db8:5:6:dead:beef:0:42"]) {
    const r = await call(
      reportRequest({ headers: { "CF-Connecting-IP": ip } }),
      env({ REPORT_LIMITER: limiter })
    );
    assert.equal(r.status, 200);
  }
  assert.deepEqual(keys, ["2001:db8:5:6::/64", "2001:db8:5:6::/64"]);
});

test("global limiter: shared key, 429 when it says no", async () => {
  const seen = [];
  const perIp = {
    limit: async ({ key }) => {
      seen.push(["ip", key]);
      return { success: true };
    },
  };
  const global = {
    limit: async ({ key }) => {
      seen.push(["global", key]);
      return { success: false };
    },
  };
  const r = await call(reportRequest(), env({ REPORT_LIMITER: perIp, GLOBAL_LIMITER: global }));
  assert.equal(r.status, 429);
  assert.equal(r.body.ok, false);
  assert.deepEqual(seen, [
    ["ip", "203.0.113.7"],
    ["global", "global"],
  ]);
  assert.equal(calls.length, 0);
});

test("global limiter is not charged when the per-IP limit refuses", async () => {
  let globalCalls = 0;
  const perIp = { limit: async () => ({ success: false }) };
  const global = {
    limit: async () => {
      globalCalls++;
      return { success: true };
    },
  };
  const r = await call(reportRequest(), env({ REPORT_LIMITER: perIp, GLOBAL_LIMITER: global }));
  assert.equal(r.status, 429);
  assert.equal(globalCalls, 0);
});

test("broken global limiter does not block reports", async () => {
  const global = {
    limit: async () => {
      throw new Error("down");
    },
  };
  const r = await call(reportRequest(), env({ GLOBAL_LIMITER: global }));
  assert.equal(r.status, 200);
});

// ---- Body size without Content-Length ---------------------------------------------

async function encodeForm(form) {
  const encoded = new Response(form);
  const contentType = encoded.headers.get("Content-Type");
  const buf = new Uint8Array(await encoded.arrayBuffer());
  return { contentType, buf };
}

function streamRequest(chunks, contentType) {
  const stream = new ReadableStream({
    pull(controller) {
      if (chunks.length) controller.enqueue(chunks.shift());
      else controller.close();
    },
  });
  return new Request(`${BASE}/report`, {
    method: "POST",
    headers: { "User-Agent": AGENT, "CF-Connecting-IP": "203.0.113.7", "Content-Type": contentType },
    body: stream,
    duplex: "half",
  });
}

test("chunked body over the limit is 413 JSON, not fully read", async () => {
  const chunk = new Uint8Array(1024 * 1024);
  let pulled = 0;
  const stream = new ReadableStream({
    pull(controller) {
      pulled++;
      if (pulled > 50) controller.close(); // would be 50 MB
      else controller.enqueue(chunk);
    },
  });
  const req = new Request(`${BASE}/report`, {
    method: "POST",
    headers: { "User-Agent": AGENT, "Content-Type": "multipart/form-data; boundary=xyz" },
    body: stream,
    duplex: "half",
  });
  const r = await call(req);
  assert.equal(r.status, 413);
  assert.equal(r.body.ok, false);
  assert.ok(pulled < 15, `stopped early (pulled ${pulled} MB)`);
  assert.equal(calls.length, 0);
});

test("chunked body under the limit is parsed and filed", async () => {
  const form = new FormData();
  form.append("summary", "Chunked report");
  form.append("report", new File([zipBytes(5000)], "report.zip", { type: "application/zip" }));
  const { contentType, buf } = await encodeForm(form);
  const chunks = [];
  for (let i = 0; i < buf.length; i += 1000) chunks.push(buf.slice(i, i + 1000));
  const r = await call(streamRequest(chunks, contentType));
  assert.equal(r.status, 200);
  assert.equal(r.body.ok, true);
  const put = calls.find((c) => c.method === "PUT");
  assert.deepEqual(new Uint8Array(Buffer.from(put.body.content, "base64")), zipBytes(5000));
});

test("body with a correct Content-Length is filed", async () => {
  const form = new FormData();
  form.append("summary", "Sized report");
  const { contentType, buf } = await encodeForm(form);
  const r = await call(
    new Request(`${BASE}/report`, {
      method: "POST",
      headers: {
        "User-Agent": AGENT,
        "Content-Type": contentType,
        "Content-Length": String(buf.length),
      },
      body: buf,
    })
  );
  assert.equal(r.status, 200);
});

test("non-numeric Content-Length is 400", async () => {
  const r = await call(reportRequest({ headers: { "Content-Length": "abc" } }));
  assert.equal(r.status, 400);
  assert.equal(r.body.ok, false);
  assert.equal(calls.length, 0);
});

// ---- The report part must be a file upload ----------------------------------------

test("report sent as a plain text part (no filename) is a clear 400", async () => {
  const r = await call(reportRequest({ fields: { report: "PK\u0003\u0004binary" } }));
  assert.equal(r.status, 400);
  assert.match(r.body.error, /file upload/i);
  assert.equal(calls.length, 0);
});

// ---- Contents API retries ---------------------------------------------------------

test("Contents 409 once, then 201: report is stored and filed", async () => {
  const ok = routes.putContents;
  let n = 0;
  routes.putContents = (path, body) =>
    ++n === 1 ? jsonResponse(409, { message: "conflict" }) : ok(path, body);
  const r = await call(reportRequest({ file: zipBytes(200) }));
  assert.equal(r.status, 200);
  assert.equal(n, 2);
  assert.equal(calls.filter((c) => c.method === "POST").length, 1);
});

test("Contents keeps failing with 409: 502 after 3 tries, no issue", async () => {
  routes.putContents = () => jsonResponse(409, { message: "conflict" });
  const r = await call(reportRequest({ file: zipBytes(200) }));
  assert.equal(r.status, 502);
  assert.equal(calls.filter((c) => c.method === "PUT").length, 3);
  assert.equal(calls.filter((c) => c.method === "POST").length, 0);
});

test("Contents 422 on the first try is not retried", async () => {
  routes.putContents = () => jsonResponse(422, { message: "Invalid request" });
  const r = await call(reportRequest({ file: zipBytes(200) }));
  assert.equal(r.status, 502);
  assert.equal(calls.filter((c) => c.method === "PUT").length, 1);
  assert.equal(calls.filter((c) => c.method === "POST").length, 0);
});

test("Contents 503 that went through: the retry's 422 is confirmed with a GET", async () => {
  let n = 0;
  routes.putContents = () =>
    ++n === 1
      ? jsonResponse(503, { message: "unavailable" })
      : jsonResponse(422, { message: "sha was not supplied" });
  routes.getContents = (path) =>
    jsonResponse(200, {
      path,
      size: 200,
      content: "",
      html_url: `https://github.com/${REPO}/blob/main/${path}`,
    });
  const r = await call(reportRequest({ file: zipBytes(200) }));
  assert.equal(r.status, 200);
  const body = calls.find((c) => c.method === "POST").body.body;
  assert.ok(body.includes(`[${r.body.id}.zip](https://github.com/${REPO}/blob/main/reports/`));
  assert.ok(body.includes("(200 bytes)"));
});

test("the retry's 422 with no file behind it is 502, no issue", async () => {
  let n = 0;
  routes.putContents = () =>
    ++n === 1 ? jsonResponse(503, { message: "unavailable" }) : jsonResponse(422, { message: "nope" });
  const r = await call(reportRequest({ file: zipBytes(200) }));
  assert.equal(r.status, 502);
  assert.equal(calls.filter((c) => c.method === "POST").length, 0);
});

// ---- Base64 ------------------------------------------------------------------------

test("base64 encoders match Buffer at chunk boundaries", () => {
  const chunk = 3 * 0x2000;
  for (const size of [0, 1, 2, 3, chunk - 1, chunk, chunk + 1, chunk * 2 + 2, 100003]) {
    const bytes = new Uint8Array(size);
    for (let i = 0; i < size; i++) bytes[i] = (i * 31 + 7) & 255;
    const expected = Buffer.from(bytes).toString("base64");
    assert.equal(toBase64Chunked(bytes), expected, `chunked, size ${size}`);
    assert.equal(toBase64(bytes), expected, `toBase64, size ${size}`);
  }
});
