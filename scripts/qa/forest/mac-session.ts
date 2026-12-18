// A positive match only means the user has a Steam application open.
// Inspect executable paths, never the arguments, and keep them out of logs.
export function hasSteamApp(executables: string) {
  return /^[ \t]*\/[^\r\n]*\/steamapps\/common\/[^\r\n]+\.app\/Contents\/MacOS\//im.test(executables);
}

export function running(app: string) {
  const result = Bun.spawnSync(["/usr/bin/pgrep", "-x", app]);
  if (result.exitCode === 1) return false;
  if (!result.success) throw new Error("Could not check " + app);
  return true;
}

// Recovery must still be possible if another game started during a trial.
export function requireGameAndEditorClosed() {
  if (process.platform !== "darwin") throw new Error("This fixture currently requires the Mac development setup");
  if (running("Timberborn") || running("Unity")) throw new Error("A game or editor is already running");
}

export function requireIdle() {
  requireGameAndEditorClosed();
  const uid = process.getuid?.();
  if (uid === undefined) throw new Error("Cannot identify the current Mac user");
  const result = Bun.spawnSync(["/bin/ps", "-ww", "-U", String(uid), "-o", "comm="]);
  if (!result.success || !result.stdout.length) throw new Error("Cannot check the Mac session");
  if (hasSteamApp(result.stdout.toString()))
    throw new Error("Another Steam application is running. Defer Mac playtests until it closes.");
}
