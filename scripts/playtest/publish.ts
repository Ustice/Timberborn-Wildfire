import { execFileSync } from "node:child_process";
import { createHash } from "node:crypto";
import { mkdirSync, rmdirSync } from "node:fs";
import { join } from "node:path";
import { branch, channel, github, missingAssets, owner, pages, requireGreen, type Check, type Release } from "./channel";
import { ensureMac, root, store, verifiedKit } from "./build";
import { notes, page } from "./page";
import { releaseNotices } from "../release-manifest";

const [mode, ...extra] = Bun.argv.slice(2);
if (extra.length || !["--prepare", "--publish"].includes(mode)) throw new Error("Use --prepare or --publish");
const publish = mode === "--publish";
const path = "playtest/index.html";

function command(program: string, args: string[], input?: string) {
  return execFileSync(program, args, { cwd: root, encoding: "utf8", maxBuffer: 32 * 1024 * 1024, input }).trim();
}
const git = (...args: string[]) => command("git", args);
function api(endpoint: string, method = "GET", data?: object) {
  if (method !== "GET" && !publish) throw new Error("Cannot publish from prepare");
  const input = data && JSON.stringify(data);
  return JSON.parse(command("gh", ["api", "--method", method, "repos/" + owner + "/" + endpoint,
    ...(input ? ["--input", "-"] : [])], input));
}

function current(head: string) {
  if (git("branch", "--show-current") !== branch || git("rev-parse", "HEAD") !== head ||
      git("status", "--porcelain") || git("remote", "get-url", "origin") !== github + ".git" ||
      api("git/ref/heads/" + branch).object.sha !== head)
    throw new Error("Expected a clean local checkout matching the pushed development branch");
}

function green(head: string) {
  current(head);
  const query = "actions/workflows/ci.yml/runs?event=push&branch=" + encodeURIComponent(branch) + "&head_sha=" + head;
  const runs: Check[] = api(query).workflow_runs;
  requireGreen(head, runs[0]);
}

function history() {
  const releases: Release[][] = JSON.parse(command("gh", ["api", "--paginate", "--slurp",
    "repos/" + owner + "/releases?per_page=100"]));
  return channel(releases.flat());
}

function requireTag(release: Release) {
  const ref = api("git/ref/tags/" + release.tag_name);
  if (ref.object.type !== "commit" || ref.object.sha !== release.target_commitish)
    throw new Error("Unexpected playtest tag target");
}

// Only replace this one page. Concurrent edits fail the Contents API's
// SHA check. No release, asset or other Pages file is ever deleted.
function updatePage(release: Release) {
  const html = page(release);
  const tree = api("git/trees/gh-pages?recursive=1");
  if (tree.truncated) throw new Error("Incomplete Pages tree");
  const file = tree.tree.find((item: { path: string }) => item.path === path);
  const sha = createHash("sha1").update("blob " + Buffer.byteLength(html) + "\0").update(html).digest("hex");
  if (file?.sha === sha) return;
  if (file) {
    const old = Buffer.from(api("git/blobs/" + file.sha).content, "base64").toString("utf8");
    if (!old.includes('name="wildfire-playtest"')) throw new Error("Refusing to replace an unrelated page");
  }
  if (history().previous.id !== release.id) throw new Error("A newer release is available");
  api("contents/" + path, "PUT", { branch: "gh-pages", message: "Link Mac playtest " + release.tag_name,
    content: Buffer.from(html).toString("base64"), sha: file?.sha });
  console.log("Updated", pages);
}

function run() {
  const head = git("rev-parse", "HEAD");
  current(head);
  const { previous, draft, version } = history();
  requireTag(previous);
  git("merge-base", "--is-ancestor", previous.target_commitish, head);
  // Documentation, tests and the publisher itself need no new game download.
  const changes = git("diff", "--name-only", previous.target_commitish, head, "--", "src", "build",
    ...releaseNotices.map(({ source }) => source),
    "scripts/deploy-timberborn-mod.ts", "scripts/release-manifest.ts", "scripts/package-release.ts",
    "scripts/release-package-validation.ts", "scripts/package-playtest.ts", "docs/release/playtest.txt", "bun.lock");
  if (!changes) {
    console.log("No new player changes since", previous.tag_name);
    if (publish) updatePage(previous);
    return;
  }
  green(head);
  if (draft && draft.target_commitish !== head) throw new Error("Another playtest draft is pending");
  const kit = verifiedKit(head, version);
  const hashes = kit.hashes;
  green(head);
  if (!publish) return;

  // The bare numeric tag never invokes the v-prefixed stable workflow.
  const latest = history();
  if (latest.previous.id !== previous.id || latest.draft?.id !== draft?.id ||
      git("ls-remote", "--tags", "origin", "refs/tags/" + version))
    throw new Error("Playtest history changed. Check again before publishing");
  const name = "Wildfire " + version + " · macOS Experimental playtest";
  const body = notes(version, previous.tag_name);
  const pending: Release = draft ?? api("releases", "POST", {
    tag_name: version, target_commitish: head, name, body, draft: true, prerelease: true,
  });
  if (!pending.draft || pending.name !== name || pending.body !== body)
    throw new Error("Expected an unchanged automatic draft");
  const missing = missingAssets(pending, head, version, hashes);
  if (missing.length) command("gh", ["release", "upload", version, "--repo", owner,
    ...missing.map(name => join(kit.directory, name))]);

  const uploaded: Release = api("releases/" + pending.id);
  if (!uploaded.draft || uploaded.name !== name || uploaded.body !== body ||
      missingAssets(uploaded, head, version, hashes).length)
    throw new Error("Draft assets incomplete");
  green(head);
  ensureMac();
  const released: Release = api("releases/" + pending.id, "PATCH",
    { draft: false, prerelease: true, make_latest: "false" });
  if (released.draft || missingAssets(released, head, version, hashes).length)
    throw new Error("Published assets incomplete");
  requireTag(released);
  console.log("Verified published prerelease", github + "/releases/tag/" + version);
  updatePage(released);
}

mkdirSync(store, { recursive: true });
const lock = join(store, ".publishing");
mkdirSync(lock);
try { run(); } finally { rmdirSync(lock); }
