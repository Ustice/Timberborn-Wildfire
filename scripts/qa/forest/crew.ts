// Reconcile recorded dispatch with the first observed flame and native
// stock mutations. The tank can also be used by unrelated workers.
export function checkCrew(log: string, routes: string, active: boolean) {
  const lines = log.split(/\r?\n/);
  const orders = lines.filter(line => line.startsWith("GROVE selected "));
  const order = orders[0]?.match(/^GROVE selected crew route=(run|pass) units=(0|1|2|3|5|10|30) delay=(0|50|100) floor=(120|160) outlet=([0-5]|spark)$/);
  if (orders.length !== 1 || !order) throw new Error("Missing or ambiguous crew order");
  const [, method, limitText, delayText, floorText, outletText] = order;
  const outlet = outletText === "spark" ? "spark" : Number(outletText);
  const tile = outlet === "spark" ? 110 : [299, 300, 301, 331, 332, 333][outlet];
  const ticks = routes.trim().split(/\r?\n/)[method === "pass" ? 1 : 0]?.split(",").slice(2).map(Number);
  if (ticks?.length !== 30 || ticks.some((t, i) => !Number.isInteger(t) || t <= (ticks[i - 1] ?? 0) || t > 688))
    throw new Error("Invalid recorded route");
  const limit = Number(limitText);
  const floor = Number(floorText);
  const start = 11 + Number(delayText);
  let step = 0, delivered = 0, paid = false, denied = false, receipt = false;
  let burning = 0, first = 0;
  for (const line of lines) {
    if (line.startsWith("STAND data ")) {
      const fields = line.split(" ");
      const next = Number(fields[3]);
      burning = Number(fields[5]);
      if (receipt || next !== step + 4 || !Number.isInteger(burning) || burning < 0)
        throw new Error("Incomplete crew tick");
      if (!first && burning) first = next / 4;
      step = next;
    } else if (line.startsWith("GROVE tank ")) {
      const row = line.match(/^GROVE tank stock=(\d+) free=(\d+) floor=(\d+) after=(\d+) volume=(0|0\.2)$/);
      if (!row || receipt || denied || delivered >= limit || step / 4 !== start + ticks[delivered])
        throw new Error("Unexpected pond withdrawal");
      const [stock, free, reserve, after, volume] = row.slice(1).map(Number);
      paid = free > floor;
      if (reserve !== floor || free > stock || after !== stock - Number(paid) || volume !== (paid ? .2 : 0))
        throw new Error("Pond discharge does not match available water");
      receipt = true;
    } else if (line.startsWith("GROVE pond delivery ")) {
      delivered += Number(paid);
      denied = !paid;
      if (!receipt || line !== `GROVE pond delivery tick=${step / 4} delivered=${delivered} denied=${denied ? "True" : "False"} tile=${tile}`)
        throw new Error("Unmatched pond delivery");
      receipt = false;
    }
  }
  if (first !== 11 || step !== 3200 || receipt || (!denied && delivered !== limit) || active !== (burning > 0))
    throw new Error("Incomplete crew result or wrong archive type");
  return { method, limit, outlet, delivered, denied, burning };
}

export function windOffset(value = "240") {
  if (!/^(0|30|60|90|120|150|180|210|240)$/.test(value))
    throw new Error("Expected a forecast offset in seconds from 0 through 240 in steps of 30");
  return Number(value);
}

// The game logs a wind vector at the beginning of each exchange. The
// recording uses the end of that exchange for its sample timestamp.
export function checkWind(log: string, recording: string, seconds: number, continuation = false) {
  const offset = windOffset(String(seconds)) / 30 * 50;
  const source = recording.trim().split(/\r?\n/).slice(1);
  const applied = log.split(/\r?\n/).filter(line => line.startsWith("GROVE wind "));
  if (source.length !== 1200 || applied.length !== 800) throw new Error("Incomplete wind history");
  for (const [t, row] of applied.entries()) {
    const sample = offset + (continuation ? 799 : t);
    const [at, ...wind] = source[sample].split(",");
    const [step, ...actual] = row.slice("GROVE wind ".length).split(" ");
    if (step !== String(4 * (continuation ? t + 800 : t)) || at !== String(4 * (sample + 1)) || actual.length !== 5 ||
      actual.some((v, i) => !v || !Number.isFinite(Number(v)) || !wind[i] || Math.fround(Number(v)) !== Math.fround(Number(wind[i]))))
      throw new Error("Incorrect applied wind at tick " + t);
  }
}
