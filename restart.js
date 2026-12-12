const byId = id => document.getElementById(id);
const when = step => step == null ? "—" : (step * .15).toFixed(1);
let selected = "send";
let ending = false;

function picture() {
  const file = "restart-" + selected + (ending ? "-aftermath.jpg" : "-plan.jpg");
  const image = document.querySelector("figure img");
  image.src = file;
  image.alt = ending
    ? "End of the reloaded trial with " + restarted[selected].deaths + " pines lost."
    : "Saved return walk at the paused " + restarted[selected].post + " flag. Backup " +
      (selected === "send" ? "allowed." : "disabled.");
  byId("full").href = file;
  byId("scene").textContent = ending ? "After the fire" : "Paused on reload";
  byId("flip").textContent = ending ? "Back to the save" : "See the outcome";
}

function show(key) {
  selected = key;
  const run = restarted[key];
  const send = key === "send";
  const other = run.post === "North" ? "South" : "North";
  for (const id of ["send","hold"]) byId(id).setAttribute("aria-pressed", String(id === key));
  picture();
  byId("paid").textContent = send ? "1" : "0";
  byId("lost").textContent = run.deaths;
  byId("alive").textContent = 120 - run.deaths;
  byId("story").textContent = "The " + run.post + " worker put the bucket back. " + (send
    ? "Only then did the " + other + " flag send a worker. The replacement checked the reserve again, carried one unit of water to the fire and returned to work."
    : "The other flag stayed on ordinary duties. No second withdrawal went through and the fire kept spreading.");
  const rows = document.querySelector("tbody");
  rows.replaceChildren();
  for (const [label, first, second = first] of [
    ["Water returned",run.refund],["Backup accepted",run.accepted],["Backup pickup",run.pickup],["Water poured",run.pour],
    ["North logs",run.before.north,run.after.north],["South logs",run.before.flag,run.after.flag]
  ]) {
    const row = rows.insertRow();
    for (const value of [label,when(first),when(second)]) row.insertCell().textContent = value;
  }
  byId("drift").textContent = "The bucket reached the tank on the same tick. Maximum difference in the first worker’s position during the return was " + run.drift.toFixed(3) + " tiles.";
  byId("evidence").textContent = "After loading, all 104,300 tree readings and 7,680 ash readings matched the uninterrupted run for this policy. Both policies started with the same settlement and wind. " + restarted.matched.toLocaleString("en-US") + " tree readings matched before water reached the roots.";
  const ms = n => n.toFixed(3) + " ms";
  byId("cost").textContent = "Across " + run.replay.count + " simulation samples after the restart, the median was " + ms(run.replay.median) + ". The 95th percentile was " + ms(run.replay.p95) + ". " +
    (send ? "Choosing the backup route took " + ms(run.routeMs) + " for " + run.routePaths + " path queries." : "There was no backup route search.");
  byId("capture").textContent = "Capturing the fire took " + run.saveMs.toFixed(1) + " ms. This one-time cost is large enough to warrant a closer look.";
}
byId("flip").onclick = () => { ending = !ending; picture(); };
for (const id of ["send","hold"]) byId(id).onclick = () => show(id);
show(selected);
