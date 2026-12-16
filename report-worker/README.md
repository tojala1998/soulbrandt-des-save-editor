# Save editor bug-report Worker

A small Cloudflare Worker that receives bug reports from the Soulbrandt Save Editor and files them in a **private** GitHub repo.

The GitHub token is stored only in Cloudflare, as a secret. The editor never contains it. The editor only knows this Worker's URL.

## What it does

1. The editor sends `POST https://<worker>.workers.dev/report` as a multipart form:
   - `summary`: required, 1 to 120 characters after trimming
   - `details`: optional, up to 20,000 characters
   - `versions`: optional, up to 2,000 characters
   - `report`: optional zip file (must start with `PK\x03\x04`), up to 2 MB. Send it as a **file part with a filename**, e.g. `Content-Disposition: form-data; name="report"; filename="report.zip"` and `Content-Type: application/zip`. Without a filename the part arrives as text, the zip bytes are lost, and the Worker answers 400. Field names must be quoted (`name="summary"`): Cloudflare's form reader refuses unquoted ones with "The form could not be read". .NET's `MultipartFormDataContent.Add(content, name)` leaves them unquoted, so set `ContentDisposition` yourself with `Name = "\"summary\""` (and a quoted `FileName` for the zip), as the editor does.
   - The `User-Agent` header must start with `SoulbrandtSaveEditor/`.
2. The Worker checks the user agent, the rate limits (about 5 reports per minute per IPv4 address or IPv6 /64, plus a shared ceiling of about 10 per minute per Cloudflare location), the size and the fields. Without a `Content-Length` header the body is counted as it arrives and refused with 413 once it passes the limit.
3. If there's a zip, the Worker stores it in the repo as `reports/<yyyy-MM>/<id>.zip` (commit message `Bug report <id>`). A 409 Conflict or a GitHub 502/503/504 is retried up to twice. If storing still fails, it stops and returns 502, and no issue is created.
4. It opens an issue titled `[report] <summary>`. The issue body starts with the link to the stored zip and its size and the report id, then a Versions section, then the user's details. The versions and details are shown inside code blocks, so nothing the user types can hide or fake the Worker's sections, mention people or link other issues. The issue gets the `bug report` label **only if that label already exists in the repo**. The Worker never creates labels.
5. It replies `{"ok":true,"id":"<id>","number":<issue number>}`.

Errors come back as `{"ok":false,"error":"<short message>"}` with status 400 (bad input), 403 (wrong user agent), 404, 405, 413 (too big), 429 (rate limited) or 502 (GitHub failed or service not configured). GitHub's own error text and the token are never sent back.

`GET /` returns `ok` (health check).

Report ids look like `2026-12-15_130405-k3x9qa` (UTC date and time, then 6 random characters).

## One-time setup (owner)

1. **Cloudflare account.** Create a free account at https://dash.cloudflare.com/sign-up.
2. **Private repo.** On GitHub, create a **private** repo named `des-save-editor-reports` under `tojala1998`. Add a README so it has a `main` branch. Optionally create a label named `bug report` (Issues > Labels) if you want reports labeled.
   If you use a different owner or name, change `REPO` in `wrangler.toml`.
3. **Fine-grained token.** GitHub > Settings > Developer settings > Personal access tokens > Fine-grained tokens > Generate new token:
   - Repository access: **Only select repositories** > `des-save-editor-reports`
   - Permissions: **Contents: Read and write**, **Issues: Read and write** (Metadata: Read-only is added automatically)
   - Expiration: the longest allowed
   - Copy the token. You'll paste it in step 5.
4. **Log in to Cloudflare from this folder** (needs Node.js; Wrangler is fetched by `npx`):
   ```
   cd report-worker
   npx wrangler login
   ```
5. **Store the token as a secret** (paste it when asked; it is not saved in any file):
   ```
   npx wrangler secret put GITHUB_TOKEN
   ```
   If Wrangler says the Worker doesn't exist yet, run the deploy in step 6 first, then this command, then deploy again.
6. **Deploy:**
   ```
   npx wrangler deploy
   ```
   (or `npm run deploy`). Wrangler prints the URL, something like `https://des-save-editor-reports.<your-subdomain>.workers.dev`. Give that URL to the editor (the report endpoint is that URL plus `/report`).

The rate limiters use the two `[[ratelimits]]` bindings in `wrangler.toml` (`REPORT_LIMITER` per client, `GLOBAL_LIMITER` shared), which need Wrangler 4.36.0 or later. If Cloudflare ever refuses them, remove those blocks and deploy again: the Worker skips any limiter whose binding is absent.

**CPU time on the Free plan.** The Free plan gives a Worker about 10 ms of CPU per request. Encoding a large zip for GitHub costs more than that (measured locally in Node: about 5 ms for 1 MB and about 40 ms for 10 MB with the native encoder, more without it), so large reports may be stopped by Cloudflare with Error 1102, an HTML page rather than the JSON reply. Before release, send a real report (and a near-2 MB one) to the deployed Worker and check the CPU time in the dashboard (or `npx wrangler tail`). If it goes over, either move to Workers Paid or lower the zip limit in both the editor and the Worker. The editor should treat any reply that isn't JSON as a failure.

## Testing

Unit tests (no network, GitHub is mocked):

```
node --test test/
```

Against the deployed Worker, with curl (replace the URL):

```
curl https://des-save-editor-reports.<sub>.workers.dev/

curl -X POST https://des-save-editor-reports.<sub>.workers.dev/report \
  -A "SoulbrandtSaveEditor/test" \
  --form-string "summary=Test report, please ignore" \
  --form-string "details=Sent with curl" \
  --form-string "versions=Editor test" \
  -F "report=@report.zip;type=application/zip"
```

Leave out the `-F "report=..."` line to send a report without a zip. Each successful test creates a real issue (and a stored zip) in the private repo, so close or delete those afterwards.

## Renewing the token

When the token expires, reports start failing with 502. Create a new fine-grained token with the same settings and run:

```
npx wrangler secret put GITHUB_TOKEN
```

That's all. The new secret takes effect right away. No redeploy and **no new editor release** is needed, because the editor only knows the Worker URL.

## Files

- `src/index.js`: the Worker
- `wrangler.toml`: Worker name, repo name, rate-limit binding (no secrets)
- `test/worker.test.mjs`: tests (Node's built-in test runner)
- `package.json`: `npm test`, `npm run deploy` (no dependencies)
