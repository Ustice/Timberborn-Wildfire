// Build only Windows assets, leaving the installed game and Mac release pipeline alone.
import { execFileSync } from "node:child_process";
import { copyFileSync, cpSync, mkdirSync, readFileSync, rmdirSync, writeFileSync } from "node:fs";
import { dirname, join, resolve } from "node:path";
import { layout, root } from "../qa/forest/launch";
import { requireIdle } from "../qa/forest/mac-session";

const source = join(root, "src/Wildfire.Unity");
const template = join(source, "UnityBatchmodeProject");
const builders = [
  ["compute", "FireSimAssetBundleBuilder", ["--shader", join(source, "FireSim.compute")]],
  ["effects", "WildfireEffectsAssetBundleBuilder", [
    "--flame", join(source, "WildfireFlame.shader"), "--cloud", join(source, "WildfireCloud.shader"),
    "--smooth", join(source, "WildfireSmoothing.compute"),
  ]],
  ["diagnostic", "DiagnosticTextAssetBundleBuilder", ["--shader", join(source, "FireSim.compute")]],
  ["visual", "AshOverlayAssetBundleBuilder", ["--shader", join(source, "AshOverlay.shader")]],
] as const;

function prepare(project: string) {
  const scripts = join(project, "Assets/Editor");
  mkdirSync(scripts, { recursive: true });
  cpSync(join(template, "ProjectSettings"), join(project, "ProjectSettings"), { recursive: true });
  const checks = ["CloudCompositeValidation", "SmokeCompactionValidation", "VisualCompactionProbe"];
  for (const name of [...builders.map(([, builder]) => builder), ...checks])
    copyFileSync(join(template, "Assets/Editor", name + ".cs"), join(scripts, name + ".cs"));
  mkdirSync(join(project, "Packages"));
  writeFileSync(join(project, "Packages/manifest.json"),
    JSON.stringify({ dependencies: { "com.unity.modules.assetbundle": "1.0.0" } }));
}

function build(editor: string, output: string) {
  const project = join(output, "project");
  mkdirSync(output);
  prepare(project);
  for (const [kind, builder, inputs] of builders) {
    requireIdle();
    const log = join(output, kind + ".log");
    const name = "wildfire_" + kind + "_win";
    console.log("Building", name, "·", log);
    // Keep graphics enabled for the editor's kernel and visual probes.
    execFileSync(editor, ["-batchmode", "-quit", "-projectPath", project, "-buildTarget", "Win64",
      "-executeMethod", "Wildfire.UnityBatchmode." + builder + ".Build", "-logFile", log, "--", ...inputs,
      "--output", join(output, "bundles"), "--target", "StandaloneWindows64", "--bundle", name]);
    const report = readFileSync(log, "utf8");
    if (!report.includes("phase=complete bundle=" + name) || /Shader error|phase=failure/i.test(report))
      throw new Error("Check the Windows build log at " + log);
  }
}

const [editor, output, ...extra] = Bun.argv.slice(2);
if (!editor || !output || extra.length) throw new Error("Expected the Unity executable and a new output directory");
requireIdle();
mkdirSync(dirname(layout.lock), { recursive: true });
mkdirSync(layout.lock);
try {
  build(resolve(editor), resolve(output));
} finally {
  rmdirSync(layout.lock);
}
