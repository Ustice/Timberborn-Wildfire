import { statfsSync } from "node:fs";
import { homedir } from "node:os";

// Bound only our process queries. A stalled probe cannot establish that a
// game has exited, even during recovery.
const processQuery = { timeout: 5000, killSignal: "SIGKILL" };

export function requireLaunchSpace({ bsize, bavail }: { bsize: number; bavail: number }) {
  const bytes = bsize * bavail;
  if (!Number.isSafeInteger(bsize) || !Number.isSafeInteger(bavail) || bsize <= 0 || bavail < 0)
    throw new Error("Cannot check Mac QA disk space");
  if (bytes < 16 * 1024 ** 3)
    throw new Error(`Mac QA requires 16 GiB available before launch. Only ${Math.floor(bytes / 1024 ** 2)} MiB available.`);
}

// A positive match only means the user has a Steam application open.
// Inspect executable paths, never the arguments, and keep them out of logs.
export function hasSteamApp(executables: string) {
  return /^[ \t]*\/[^\r\n]*\/steamapps\/common\/[^\r\n]+\.app\/Contents\/MacOS\//im.test(executables);
}

function findProcess(app: string) {
  const result = Bun.spawnSync(["/usr/bin/pgrep", "-x", app], processQuery);
  if (!result.signalCode && result.exitCode === 1) return undefined;
  if (!result.success) throw new Error(`Could not check ${app} (pgrep ${result.signalCode ?? result.exitCode})`);
  const pid = Number(result.stdout.toString().split("\n", 1)[0]);
  if (!Number.isSafeInteger(pid) || pid <= 0) throw new Error("Invalid process ID for " + app);
  return pid;
}

export function running(app: string) {
  return findProcess(app) !== undefined;
}

export function processExists(pid: number) {
  try {
    process.kill(pid, 0); // Signal zero checks existence without sending a signal.
    return true;
  } catch (error) {
    if (error instanceof Error && "code" in error && error.code === "ESRCH") return false;
    throw error;
  }
}

// Once Steam starts the game, avoid spawning pgrep on every poll. A cached
// PID can only prolong the wait. Always rescan for a replacement before exit.
export function trackTimberborn(find = findProcess, alive = processExists) {
  let pid: number | undefined;
  return () => {
    if (pid !== undefined && alive(pid)) return true;
    pid = find("Timberborn");
    return pid !== undefined;
  };
}

// Startup can stall several process queries. Only a fresh negative ends
// the wait. A confirmed running process starts a new retry budget.
export async function waitForTimberbornExit(probe: () => boolean, pause = () => Bun.sleep(1000)) {
  const retries = 2;
  let failures = 0;
  for (;;) {
    try {
      if (!probe()) return;
      failures = 0;
    } catch (error) {
      failures++;
      if (failures > retries) throw error;
      console.warn(`Retrying the Timberborn exit check (${failures}/${retries}).`, String(error));
    }
    await pause();
  }
}

// Recovery must still be possible if another game started during a trial.
export function requireGameAndEditorClosed() {
  if (process.platform !== "darwin") throw new Error("This fixture currently requires the Mac development setup");
  if (running("Timberborn") || running("Unity")) throw new Error("A game or editor is already running");
}

export function requireIdle() {
  requireGameAndEditorClosed();
  // Recovery uses requireGameAndEditorClosed alone. Never block the
  // original mod's return on the space needed to start another trial.
  requireLaunchSpace(statfsSync(import.meta.dir));
  requireLaunchSpace(statfsSync(homedir()));
  const uid = process.getuid?.();
  if (uid === undefined) throw new Error("Cannot identify the current Mac user");
  const result = Bun.spawnSync(["/bin/ps", "-ww", "-U", String(uid), "-o", "comm="], processQuery);
  if (!result.success || !result.stdout.length) throw new Error("Cannot check the Mac session");
  if (hasSteamApp(result.stdout.toString()))
    throw new Error("Another Steam application is running. Defer Mac playtests until it closes.");
}
