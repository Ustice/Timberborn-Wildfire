const element = id => document.getElementById(id);
const seconds = tick => (tick * .15).toFixed(1);
const number = value => value.toLocaleString("en-US");
const moments = [...element("events").children];
let policy = "stay";
let current = 3;

function scene() {
  const trial = shiftTrial[policy];
  const {first, later, deaths} = trial;
  const stay = policy === "stay";
  const active = first.firstPost === 24 ? "North" : "South";
  const backup = first.firstPost === 24 ? "South" : "North";
  const label = ["First fire", "Second fire", "Third fire", "End of shift"][current];
  const file = "shift-" + policy + "-" + current + ".jpg";
  const img = document.querySelector("figure img");
  img.src = file;
  img.alt = label + " in Forest Watch, " + (stay ? "stay on watch" : "first fire only") + ".";
  element("full").href = element("zoom").href = file;
  element("moment").textContent = label + "　/　" + [66,201,255,480][current] + " s";
  moments.forEach((button,i) => button.setAttribute("aria-pressed",String(i===current)));
  element("story").textContent = [
    "The " + active + " flag paused at 33 seconds. Its worker put the bucket back at " + seconds(first.refund) + " seconds. The " + backup + " worker then took one bucket and poured it at " + seconds(first.pour) + " seconds. Both flags later received two logs.",
    stay
      ? "This pine burned out before the " + later[0].flag + " worker arrived. With the fire out, the worker turned back and returned the full bucket at " + seconds(later[0].returned) + " seconds."
      : "The first emergency was over. Both flags stayed off fire duty. This small pine burned out without a bucket.",
    stay
      ? "A new pine ignited at 240 seconds. The " + later[1].flag + " worker poured water at " + seconds(later[1].pour) + " seconds and reached the flag at " + seconds(later[1].home) + " seconds."
      : "A new pine ignited at 240 seconds. Neither flag sent a worker. The water stayed in storage.",
    stay
      ? "117 pines survived. The crew spent two buckets. None of the trees beside the third spark were scorched."
      : "117 pines survived. The crew spent one bucket. Three trees beside the third spark were scorched."
  ][current];
}

function choose(key) {
  policy = key;
  const trial = shiftTrial[key];
  for (const id of ["stay","once"]) element(id).setAttribute("aria-pressed",String(id===key));
  element("used").textContent = trial.used;
  element("scorched").textContent = trial.scorched;
  element("lost").textContent = trial.deaths;
  const rows = document.querySelector("tbody");
  rows.replaceChildren();
  const returned = trial.ledger.filter(([,a,b])=>a<b).length;
  element("balance").textContent = (trial.used+returned) + " withdrawals, " +
    returned + (returned===1 ? " return, " : " returns, ") + trial.used +
    (trial.used===1 ? " bucket poured." : " buckets poured.");
  for (const [step,before,after] of trial.ledger) {
    const row = rows.insertRow();
    for (const item of [before<after ? "Return" : "Pickup",seconds(step),before,after])
      row.insertCell().textContent = item;
  }
  const timing = trial.timing;
  element("cost").textContent = "For this order, the median simulation time was " + timing.median.toFixed(3) +
    " ms over " + timing.count + " samples. The 95th percentile was " + timing.p95.toFixed(3) +
    " ms. The slowest route choice took " + Math.max(...trial.routes.map(r=>r[1])).toFixed(2) +
    " ms. Capturing the fire during the save took " + trial.save.toFixed(1) + " ms.";
  scene();
}

element("compared").textContent = "The two policies started with the same settlement and wind. " +
  number(shiftTrial.matched) + " tree readings matched before the first water contact. Native work schedules varied. The first pour came at 69 seconds in the longer watch and 74.4 seconds in the shorter one.";
const restart = shiftTrial.stay.restart;
const prior = shiftTrial.stay.later[1];
const after = restart.later[1];
const delta = after.pour - prior.pour;
element("restart").textContent = "We also quit and reloaded the longer watch while the first worker was returning water. The first refund and pour stayed on time. For the third fire, " +
  prior.flag + " responded in the original trial and " + after.flag + " after reload. The new pour came " +
  (delta === 0 ? "at the same time" : seconds(Math.abs(delta)) + " seconds " + (delta<0 ? "earlier" : "later")) +
  ". All " + number(restart.trees.matched) + " tree and " + number(restart.ash.matched) +
  " ash readings before the first difference in water contact matched. After that point " +
  number(restart.trees.different) + " tree readings and " + number(restart.ash.different) +
  " ash readings differed. The same three trees died at the same times.";
for (const id of ["stay","once"]) element(id).onclick = () => choose(id);
moments.forEach((button,i) => button.onclick = () => { current=i; scene(); });
choose(policy);
