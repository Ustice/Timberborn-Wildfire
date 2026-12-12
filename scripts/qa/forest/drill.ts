const challenges = ["shift", "reserve", "demolition", "outage", "outage-delivery", "recall", "front", "detour", "pair", "interrupt", "backup", "busy", "save-bucket", "save-return"] as const;
type Challenge = typeof challenges[number];

export function isChallenge(value: string): value is Challenge {
  return challenges.some(name => name === value);
}

export type Drill =
  | { mode: "runner"; watch: boolean; film: boolean; challenge?: Challenge; resume?: string }
  | { mode: "salvage" }
  | { mode: "recover"; source: string }
  | { mode: "cut"; start: number }
  | { mode: "burn" }
  | { mode: "pond"; water: "river" | "isolated"; film: boolean; crew?: { start: number } }
  | { mode: "follow"; source: string };

export function interactive(value: string | undefined) {
  return value === "shift" || value === "front" || value === "detour" || value === "reserve" || value === "busy" || value === "backup" || value === "demolition" || value === "outage" || value === "outage-delivery";
}

export function twoFlags(drill: Drill) {
  return drill.mode === "runner" && (drill.challenge === "pair" || drill.challenge === "busy" || drill.challenge === "backup" || drill.challenge === "shift");
}

export function freshStart(drill: Exclude<Drill, { mode: "recover" | "follow" }>) {
  switch (drill.mode) {
    case "cut": return drill.start;
    case "pond": return drill.crew?.start ?? 240;
    case "burn": return 210;
    case "runner":
    case "salvage": return 240;
  }
}

export function markers(drill: Drill, followCrew: boolean) {
  switch (drill.mode) {
    case "runner": {
      const backup = drill.challenge === "backup" || drill.challenge === "shift";
      if (drill.challenge === "shift" && !drill.watch) throw new Error("The shift needs a watch policy");
      if (drill.film && !drill.watch) throw new Error("Recording needs the watch panel");
      if (drill.resume !== undefined) {
        const supported = !drill.challenge || drill.challenge === "save-return" ||
          (backup && drill.watch);
        if (!supported || drill.film || !/^QA-Wildfire-[a-f0-9]{32}$/.test(drill.resume))
          throw new Error("Expected an isolated bucket continuation");
      }
      if (drill.challenge && drill.watch && (!interactive(drill.challenge) || drill.film))
        throw new Error("Expected an interactive scenario");
      const files = ["runner", "root-water", "trace-traffic"];
      if (drill.resume) files.push("resume-bucket");
      if (backup && drill.watch && !drill.resume) files.push("save-bucket");
      if (drill.challenge === "shift") files.push("backup");
      if (drill.challenge === "save-return") {
        if (!drill.resume) files.push("save-bucket");
        files.push("interrupt");
      } else if (drill.challenge) files.push(drill.challenge);
      if (drill.watch) files.push("watch");
      if (drill.film) files.push("watch-film");
      return files;
    }
    case "salvage": return ["irrigation", "root-water"];
    case "recover": return ["verify-scars", "recover-log"];
    case "follow": return [followCrew ? "follow-crew" : "follow-burn"];
    case "pond": return ["plan-pond", "root-water", ...(drill.film ? ["pond-film"] : [])];
    case "burn": return ["trace-traffic", "plan-break", "plan-ignition"];
    case "cut": return ["trace-traffic", "plan-break"];
  }
}

export function instructions(drill: Drill) {
  switch (drill.mode) {
    case "runner":
      if (!drill.watch) return "Responding with a native worker.";
      if (drill.challenge === "shift" && !drill.resume) return "Choose how long to stay on watch. Finish review closes the game.";
      if (drill.challenge === "reserve") return "Choose a protected reserve. Finish review closes the game.";
      if (drill.challenge === "demolition") return "Remove the pickup tank in this disposable copy. Finish review closes the game.";
      if (drill.challenge === "outage" || drill.challenge === "outage-delivery") return "Start the storage drill. Finish review closes the game.";
      if (drill.challenge === "backup" && !drill.resume) return "Choose whether to send backup. Finish review closes the game.";
      if (drill.resume) return "Choose Continue trip in Timberborn. Finish review closes the game.";
      return "Choose a water policy in Timberborn. Finish review closes the game.";
    case "recover":
    case "salvage": return "Automatic standing timber trial.";
    case "follow": return "Continuing with the last recorded wind. The drill closes automatically.";
    default: return "Choose a plan in Timberborn. Finish review closes the drill.";
  }
}

// A disabled response must not quietly become a successful worker trial.
export function dispatched(log: string, watch: boolean) {
  const records = log.split(/\r?\n/);
  const selected = records.filter(row => row.startsWith("WATCH selected "));
  const held = records.filter(row => row.startsWith("RUNNER held "));
  const responding = records.some(row => /^RUNNER (alarm|accepted|walk|pickup|position|poured|recall|refund|mark|home|resumed) /.test(row));
  if (watch && selected.length === 1 && selected[0] === "WATCH selected allow=False") {
    if (held.length !== 1 || held[0] !== "RUNNER held 44" || responding)
      throw new Error("Unexpected response while protecting the tank");
    return false;
  }
  if (held.length || !responding || (watch
    ? selected.length !== 1 || selected[0] !== "WATCH selected allow=True"
    : selected.length !== 0))
    throw new Error("Missing or ambiguous response policy");
  return true;
}

// Both policies send the first carrier. The second dispatch must follow
// the player's decision and a completed first refund.
export function backupAudit(log: string, watch: boolean) {
  const records = log.split(/\r?\n/);
  const selected = records.filter(row => row.startsWith("WATCH "));
  if (watch ? selected.length !== 1 || !/^WATCH backup allow=(True|False)$/.test(selected[0] ?? "") : selected.length > 0)
    throw new Error("Missing or ambiguous backup policy");
  const enabled = !watch || selected[0] === "WATCH backup allow=True";
  const reopened = records.filter(row => row.startsWith("RUNNER reopened "));
  if (reopened.length !== Number(enabled)) throw new Error("Unexpected backup dispatch");
  return enabled ? "--backup" : "--stand-down";
}
