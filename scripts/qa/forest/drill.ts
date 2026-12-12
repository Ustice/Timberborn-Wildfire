export type Drill =
  | { mode: "runner"; watch: boolean; film: boolean; challenge?: "recall" | "front" | "detour" | "pair" | "interrupt" | "busy" | "save-bucket"; resume?: string }
  | { mode: "salvage" }
  | { mode: "recover"; source: string }
  | { mode: "cut"; start: number }
  | { mode: "burn" }
  | { mode: "pond"; water: "river" | "isolated"; film: boolean; crew?: { start: number } }
  | { mode: "follow"; source: string };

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
      if (drill.film && !drill.watch) throw new Error("Recording needs the watch panel");
      if (drill.resume !== undefined && (drill.challenge || drill.film || !/^QA-Wildfire-[a-f0-9]{32}$/.test(drill.resume)))
        throw new Error("Expected an isolated bucket continuation");
      if (drill.challenge && drill.watch && (drill.challenge !== "busy" || drill.film))
        throw new Error("Only the two-flag job can be played as a challenge");
      const files = ["runner", "root-water", "trace-traffic"];
      if (drill.resume) files.push("resume-bucket");
      if (drill.challenge) files.push(drill.challenge);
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
    case "runner": return drill.watch
      ? (drill.resume ? "Choose Continue trip in Timberborn. Finish review closes the game." :
        "Choose a water policy in Timberborn. Finish review closes the game.")
      : "Responding with a native worker.";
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
