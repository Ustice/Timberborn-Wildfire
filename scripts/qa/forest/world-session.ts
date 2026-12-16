// Native New Game opens no save. Check the world origin and the exact name
// entered at the prompt before accepting any subsequent save as evidence.
export function worldSession(text: string, target: string) {
  const opened = [...text.matchAll(/^Opening file: (.+)$/gm)];
  const starts = [...text.matchAll(/^Starting new game at /gm)];
  if (/^QA-Wildfire-[a-f0-9]{32}$/.test(target)) {
    if (opened.length || starts.length !== 1) throw new Error("Expected a single New Game");
    const session = text.slice(starts[0].index);
    if (!/^wildfire_owned_runtime_initialized origin=new_world tick=0 /m.test(session) ||
        !session.split("\n").includes("Initialized SettlementReference to " + target))
      throw new Error("Expected a fresh disposable settlement");
    return session;
  }
  if (starts.length || opened.length !== 1 || opened[0][1] !== target)
    throw new Error("Expected a single load of the disposable colony");
  return text.slice(opened[0].index);
}
