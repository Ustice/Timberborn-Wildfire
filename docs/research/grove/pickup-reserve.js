const {keep, send, matched} = reserveTrial;
const el = id => document.getElementById(id);
const time = tick => tick === null ? "—" : (tick * .15).toFixed(1);
el("stock").textContent = keep.stock;
el("held").textContent = keep.held;
for (const [label, key] of [
  ["Small tank pickup", "pickup"], ["Poured", "pour"], ["Water at roots", "wet"],
  ["Back at flag", "home"], ["Two logs delivered", "delivered"]
]) {
  const row = document.querySelector("tbody").insertRow();
  for (const value of [label, time(keep[key]), time(send[key])]) row.insertCell().textContent = value;
}
el("cost").textContent = `We matched the starting worlds, 800 wind samples and ${matched.toLocaleString("en-US")} tree readings before the water reached the roots. Choosing again took ${keep.ms} ms with the higher reserve and ${send.ms} ms with the lower one. Those are individual searches in this settlement.`;
function select(key) {
  const run = reserveTrial[key];
  const sent = key === "send";
  for (const name of ["keep", "send"]) el(name).setAttribute("aria-pressed", String(name === key));
  const photo = el("full").querySelector("img");
  photo.src = "reserve-" + key + ".jpg";
  photo.alt = sent ? "A lumberjack carries water from the small tank toward the pine." : "A lumberjack heads back to the flag empty-handed.";
  el("full").href = photo.src;
  el("clock").textContent = (sent ? "35.4" : "30.6") + " game seconds";
  el("spent").textContent = sent ? "1 water" : "0 water";
  el("saved").textContent = 120 - run.losses;
  el("lost").textContent = run.losses;
  el("result").textContent = sent
    ? "Taking one from the first tank would leave only 19 free. The lumberjack walked to the small tank, took one there and left 29."
    : "Neither tank could spare a bucket and still leave 120 free. The lumberjack returned to the flag empty-handed.";
}
for (const name of ["keep", "send"]) el(name).onclick = () => select(name);
select("keep");
