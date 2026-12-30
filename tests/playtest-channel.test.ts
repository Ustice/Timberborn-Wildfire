import { expect, test } from "bun:test";
import { mkdtempSync, rmSync, copyFileSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { hash, kitFiles, root } from "../scripts/playtest/build";
import { branch, channel, missingAssets, owner, playerZip, requireGreen, zipName } from "../scripts/playtest/channel";
import { notes, page, playtestFocus } from "../scripts/playtest/page";
import { playtestVersion } from "../scripts/release-manifest";

const head = "a".repeat(40);
const version = "0.1.0.2";
const digest = "b".repeat(64);
const filename = zipName(version, digest);
const assets = [filename, "SHA256.txt", "playtest.txt"].map(name => ({ name, state: "uploaded", digest: "sha256:" + digest }));
const release = { id: 23, target_commitish: head, prerelease: true, draft: false, tag_name: version, assets };

test("only successful push CI on the exact local Mac branch and commit can qualify", () => {
  expect(branch).toBe("main");
  const run = { event: "push", head_branch: branch, head_sha: head, head_repository: {full_name: owner},
    status: "completed", conclusion: "success" };
  requireGreen(head, run);
  expect(() => requireGreen(head)).toThrow();
  for (const change of [{head_sha: "c".repeat(40)}, {event: "pull_request"}, {status: "in_progress"},
    {conclusion: "failure"}, {head_branch: "codex/wildfire-next"}, {head_repository: {full_name: "fork/Wildfire"}}])
    expect(() => requireGreen(head, {...run, ...change})).toThrow();
});

test("select numeric Mac releases independently of ordering and resume only the next draft", () => {
  const previous = { ...release, tag_name: "0.1.0.10" };
  const draft = { ...release, draft: true, tag_name: "0.1.0.11" };
  const stable = { ...release, tag_name: "v0.1.0.80", prerelease: false };
  const windows = { ...release, tag_name: "windows-test-0.1.0.138" };
  expect(channel([windows, stable, previous, draft, release])).toEqual({ previous, draft, version: "0.1.0.11" });
  expect(() => channel([draft, release])).toThrow();
  expect(() => channel([stable])).toThrow();
  expect(() => channel([{...release, prerelease: false}])).toThrow();
  for (const build of ["", "0", "02", "2.1", "65536", "abc"]) expect(() => playtestVersion(build)).toThrow();
});

test("resume missing assets only, without clobbering an unknown or changed file", () => {
  const expected = new Map(assets.map(asset => [asset.name, digest]));
  const missing = (files: typeof assets) => missingAssets({...release, draft: true, assets: files}, head, version, expected);
  expect(missing(assets.slice(0,1))).toEqual(["SHA256.txt","playtest.txt"]);
  expect(missing(assets)).toEqual([]);
  for (const change of [{name: "Player.log"}, {digest: "sha256:0"}, {state: "started"}])
    expect(() => missing([{ ...assets[0], ...change }])).toThrow();
  expect(() => missing([...assets, assets[0]])).toThrow();
  expect(() => missingAssets(release, "c".repeat(40), version, expected)).toThrow();
});

test("a published link uses the exact immutable ZIP, matching guide and checksum", () => {
  const html = page(release);
  expect(html).toContain("/releases/download/" + version + "/" + filename);
  expect(html).toContain("/blob/" + version + "/docs/firefighting.md");
  expect(html).toContain("/blob/" + version + "/docs/release/support.md#when-the-game-closes-before-the-menu");
  expect(html).toContain("/releases/download/" + version + "/SHA256.txt");
  expect(() => playerZip({...release, draft: true})).toThrow();
  expect(() => page({...release, assets: assets.slice(0,2)})).toThrow();
  expect(() => page({...release, tag_name: 'x" onclick="alert(1)'})).toThrow();
  expect(() => playerZip({...release, assets: assets.map(asset => ({...asset,digest:"sha256:"+"a".repeat(64)}))})).toThrow();
});

test("only the matching download and release notes show the current playtest prompt", () => {
  const current = Number(playtestFocus.version.split(".").at(-1));
  for (const build of [current - 1, current, current + 1]) {
    const tag = playtestVersion(String(build));
    const zip = { ...assets[0], name: zipName(tag, digest) };
    const html = page({ ...release, tag_name: tag, assets: [zip, ...assets.slice(1)] });
    expect(html.includes("<h2>What to try</h2>")).toBe(build === current);
    expect(html.includes(Bun.escapeHTML(playtestFocus.text))).toBe(build === current);
    expect(notes(tag, playtestVersion(String(build - 1))).includes(playtestFocus.text)).toBe(build === current);
  }
});

test("the download page and release notes warn about saves from the first Fire Bell inventory build onward", () => {
  for (const build of [9, 10, 26]) {
    const tag = playtestVersion(String(build));
    const zip = { ...assets[0], name: zipName(tag, digest) };
    const html = page({ ...release, tag_name: tag, assets: [zip, ...assets.slice(1)] });
    for (const text of [html, notes(tag, playtestVersion(String(build - 1)))]) {
      expect(text.includes("before 0.1.0.10")).toBe(build >= 10);
      expect(text).toContain("exhausted-plant");
    }
  }
});

test("the upload directory admits exactly the identified download, checksum and committed guide", () => {
  const folder = mkdtempSync(join(tmpdir(), "wildfire-upload-"));
  try {
    const file = join(folder,"candidate");
    writeFileSync(file, "example");
    const id = hash(file);
    const name = zipName(version, id);
    copyFileSync(file, join(folder, name));
    rmSync(file);
    copyFileSync(join(root,"docs/release/playtest.txt"),join(folder,"playtest.txt"));
    writeFileSync(join(folder,"SHA256.txt"), id + "  " + name + "\n");
    expect(kitFiles(folder,version).zip).toBe(name);
    writeFileSync(join(folder, "save.timber"), "private");
    expect(() => kitFiles(folder,version)).toThrow();
    rmSync(join(folder, "save.timber"));
    writeFileSync(join(folder, name), "different");
    expect(() => kitFiles(folder,version)).toThrow();
  } finally { rmSync(folder, {recursive:true, force:true}); }
});
