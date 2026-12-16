import { firstBuild, playtestSeries, playtestVersion } from "../release-manifest";

export const owner = "Ustice/Timberborn-Wildfire";
export const github = "https://github.com/" + owner;
export const branch = "codex/wildfire-next";
export const pages = "https://ustice.github.io/Timberborn-Wildfire/playtest/";
export const steamBuild = "26732583";

export type Release = {
  id: number;
  body?: string;
  name?: string;
  draft: boolean;
  prerelease: boolean;
  tag_name: string;
  target_commitish: string;
  assets: { name: string; digest: string; state: string }[];
};

export type Check = {
  event: string;
  head_branch: string;
  head_sha: string;
  head_repository: { full_name: string };
  status: string;
  conclusion: string | null;
};

export function requireGreen(head: string, run?: Check) {
  if (!/^[a-f0-9]{40}$/.test(head) || run?.event !== "push" || run.head_branch !== branch ||
      run.head_sha !== head || run.head_repository.full_name !== owner ||
      run.status !== "completed" || run.conclusion !== "success")
    throw new Error("Waiting for successful push CI on " + head);
}

// Only this numbered prerelease series can advance the Mac download.
export function channel(releases: Release[]) {
  const numbered = releases.flatMap(release => {
    const tag = release.tag_name;
    if (!tag.startsWith(playtestSeries + ".")) return [];
    const suffix = tag.slice(playtestSeries.length + 1);
    if (!/^[1-9]\d*$/.test(suffix)) return [];
    if (!release.prerelease || !/^[a-f0-9]{40}$/.test(release.target_commitish))
      throw new Error("Unexpected Mac release identity for " + tag);
    return [{ build: Number(suffix), release }];
  }).sort((a, b) => b.build - a.build);
  const last = numbered.find(item => !item.release.draft);
  if (!last) throw new Error("Missing the previous published playtest");
  const version = playtestVersion(String(Math.max(firstBuild, last.build + 1)));
  const drafts = numbered.filter(item => item.release.draft);
  if (drafts.length > 1 || drafts.some(item => item.release.tag_name !== version))
    throw new Error("Unexpected pending playtest draft");
  return { previous: last.release, version, draft: drafts[0]?.release };
}

export function zipName(version: string, digest: string) {
  if (!/^\d+\.\d+\.\d+\.\d+$/.test(version) || !/^[a-f0-9]{64}$/.test(digest))
    throw new Error("Invalid playtest filename");
  return "Wildfire-" + version + "-macOS-" + digest.slice(0, 12) + ".zip";
}

export function playerZip(release: Release) {
  const zip = release.assets.find(asset => asset.name.endsWith(".zip"));
  const hash = zip?.digest?.replace(/^sha256:/, "") ?? "";
  if (release.draft || !release.prerelease || release.assets.length !== 3 ||
      zip?.name !== zipName(release.tag_name, hash) ||
      ![zip.name, "playtest.txt", "SHA256.txt"].every(name => release.assets.some(file =>
        file.name === name && file.state === "uploaded" && /^sha256:[a-f0-9]{64}$/.test(file.digest))))
    throw new Error("Incomplete or unexpected published playtest");
  return { name: zip.name, hash };
}

// A failed upload can leave a draft with only some of the three files.
// Refuse to overwrite anything, even in a draft.
export function missingAssets(release: Release, head: string, version: string, expected: Map<string, string>) {
  if (release.target_commitish !== head || !release.prerelease || release.tag_name !== version)
    throw new Error("Release no longer matches the verified commit");
  const missing = new Set(expected.keys());
  for (const asset of release.assets) {
    if (!missing.delete(asset.name) || asset.state !== "uploaded" || asset.digest !== "sha256:" + expected.get(asset.name))
      throw new Error("Unexpected or mismatched asset on " + version);
  }
  return [...missing];
}
