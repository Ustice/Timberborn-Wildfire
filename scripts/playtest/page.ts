import { github, playerZip, type Release } from "./channel";

// Keep the test on the matching download and release. Older tags retain
// their own notes, and the next build can ship without a new prompt.
export const playtestFocus = {
  version: "0.1.0.324",
  text: "Watch a busy farm or logging area at normal speed with the camera still. " +
    "Do walking beavers move smoothly through a harvest? If you see a hitch, tell us what happened nearby " +
    "and whether it repeats. Include your Mac model, screen resolution and colony population.",
} as const;

function highlight(version: string) {
  if (version === playtestFocus.version) return playtestFocus.text;
}

function saveWarning(version: string) {
  const plant = "Version 0.1.0.1 cannot reload saves containing exhausted-plant data.";
  if (!version.startsWith("0.1.0.") || Number(version.split(".")[3]) < 10) return plant;
  return "Builds before 0.1.0.10 cannot read the Fire Bell inventory. Use your untouched save if you switch back. " + plant;
}

export function notes(version: string, previous: string) {
  const links = github + "/blob/" + version;
  return [
    "**macOS · Timberborn Experimental 1.1.2.9**",
    "Download the Wildfire macOS ZIP under Assets. The source archives are for developers.",
    "Quit Timberborn, move your previous Wildfire folder out of Mods, and extract the new folder to " +
      "`~/Documents/Timberborn/Mods/Wildfire`. Select Experimental in Steam before starting.",
    "**Keep a separate save before updating.** " + saveWarning(version),
    highlight(version),
    "[Install and test](" + links + "/docs/release/playtest.txt) · [Firefighting guide](" + links + "/docs/firefighting.md) · [Compare with " + previous + "](" + github + "/compare/" + previous + "..." + version + ")",
    "[Report an issue](" + github + "/issues/new) with the ZIP filename, game branch and faction. Keep saves and logs private.",
  ].filter(Boolean).join("\n\n");
}

// Static HTML works without a GitHub login, API requests or browser scripts.
// Only validated version and digest values enter the page.
export function page(release: Release) {
  const { name, hash } = playerZip(release);
  const version = release.tag_name;
  const focus = highlight(version);
  const download = github + "/releases/download/" + version;
  const docs = github + "/blob/" + version + "/docs";
  return `<!doctype html>
<html lang="en"><head>
<meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<meta name="wildfire-playtest" content="${version}">
<title>Wildfire · Mac playtest ${version}</title>
<style>
*{box-sizing:border-box}
body{margin:0;background:#111e20;color:#f4f0de;font:17px/1.55 system-ui,sans-serif}
main{max-width:720px;margin:5vh auto;padding:0 22px 50px}
header{padding:36px 24px;min-height:190px;display:flex;flex-direction:column;justify-content:end;border-radius:16px;
background:linear-gradient(90deg,#071515ec,#07151588 48%,#07151512),url(../beyond.jpg) center 66%/cover}
h1{font:700 clamp(48px,11vw,74px)/1 Georgia,serif;letter-spacing:-.04em;margin:4px 0 8px}
header b{letter-spacing:.13em;font-size:12px;text-transform:uppercase;color:#ffda9e}
p{margin:16px 0}a{color:#94ddcf;text-underline-offset:4px}
.download{background:#ffbf69;color:#1d241f;text-decoration:none;text-align:center;font-weight:750;display:block;padding:15px 10px;border-radius:10px}
.download:hover{background:#ffda90}
small,code{overflow-wrap:anywhere}small{display:block;color:#c4d4d0;text-align:center;margin:9px auto}
h2{margin:30px 0 10px;font-size:22px}ol{padding-left:1.5em;margin-top:6px}
li{padding:4px 0 4px 5px}li::marker{color:#ffbf69;font-weight:700}
footer{margin-top:24px;border-top:1px solid #435655;padding-top:16px;font-size:15px}
@media(max-width:550px){main{margin:18px auto;padding:0 16px 36px}header{min-height:158px;padding:24px 18px}body{font-size:16px}}
</style></head><body><main>
<header><b>Timberborn · Mac playtest</b><h1>Wildfire</h1><span>Prerelease ${version}</span></header>
<p>Use <strong>Timberborn Experimental 1.1.2.9</strong> on macOS. Check Game Versions &amp; Betas in Steam. Both branches can show the same version. Stable compatibility is unverified. <a href="${docs}/release/support.md#when-the-game-closes-before-the-menu">Trouble starting?</a></p>
<a class="download" href="${download}/${name}">Download for Mac ↓</a>
<small>${name} · <a href="${download}/SHA256.txt">SHA-256</a></small>
${focus ? `<h2>What to try</h2><p>${Bun.escapeHTML(focus)}</p>` : ""}
<h2>Install or update</h2>
<p><a href="${github}/blob/${version}/README.md#mac-playtest">Copy the Terminal command</a> to install the latest playtest and start Timberborn through Steam. For a manual install, follow the steps below.</p>
<ol>
<li>Quit Timberborn. Move any previous Wildfire folder out of Mods.</li>
<li>Unzip the download. In Finder, press ⇧⌘G and open <code>~/Documents/Timberborn/Mods</code>. Create the Mods folder if needed.</li>
<li>Move the extracted Wildfire folder there. Look for <code>Mods/Wildfire/manifest.json</code>.</li>
<li>Launch the game, enable Wildfire and restart if prompted. Look for Heat view in your settlement.</li>
</ol>
<p><strong>Keep a separate save.</strong> Try a new settlement or a copy. Fire can destroy buildings and supplies. ${saveWarning(version)}</p>
<p><a href="${docs}/release/playtest.txt">What to test</a> · <a href="${docs}/firefighting.md">Firefighting guide</a> · <a href="${github}/releases/tag/${version}">Release notes</a></p>
<footer><a href="${github}/issues/new">Report a bug</a> with build ${version} (${hash.slice(0,12)}), your faction and game branch. Issues are public. Keep saves and logs private.
<p><a href="${github}/releases">All downloads</a></p></footer>
</main></body></html>
`;
}
