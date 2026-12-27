export const playtestSeries = "0.1.0";
export const firstBuild = 2;

// Keep the notices inside the mod folder so they travel with an installation.
export const releaseNotices = [
  { source: "LICENSE", file: "LICENSE.txt" },
  { source: "NOTICE.md", file: "NOTICE.md" },
] as const;

// A numbered Mac playtest can advance independently of the next stable release.
export function playtestVersion(build = String(firstBuild)) {
  if (!/^[1-9]\d*$/.test(build) || Number(build) < firstBuild || Number(build) > 65535)
    throw new Error("Invalid Wildfire playtest build number");
  return `${playtestSeries}.${build}`;
}

// Shared by local staging and package validation. This is an API compatibility
// floor, not evidence that a packaged build has passed live-game validation.
export const releaseManifestIdentity = {
  Name: "Wildfire",
  Version: playtestVersion(process.env.WILDFIRE_PLAYTEST_BUILD),
  Id: "JasonKleinberg.Wildfire",
  MinimumGameVersion: "1.1.2.4",
} as const;
