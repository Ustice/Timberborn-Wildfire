// Motion sketch for one shared tap, one receiving point and identical loads.
// Units are game ticks and path tiles. Time is continuous during a trip.
// Only the application to the native water service rounds up to a whole tick.
function bucketRoutes(tiles, staff, exchange) {
  const empty = 1.62, loaded = .8505
  const loads = 6
  function worker() {
    const path = [{time: 0, x: 0, full: false}]
    return {
      path,
      get free() { return path.at(-1).time },
      at(time, x, full = false) {
        path.push({time, x, full})
        return time
      }
    }
  }
  function route() {
    return {crew: Array.from({length: staff}, worker), arrivals: []}
  }

  const runners = route()
  let tap = 0, outlet = 0
  for (let i = 0; i < loads; i++) {
    const actor = runners.crew[i % staff]
    tap = actor.at(Math.max(tap, actor.free) + 1, 0, true)
    const reached = actor.at(tap + tiles / loaded, tiles, true)
    outlet = actor.at(Math.max(reached, outlet) + 1, tiles)
    runners.arrivals.push(outlet)
    if (i + staff < loads) actor.at(outlet + tiles / empty, 0)
  }

  const relay = route()
  const leg = (tiles - staff + 1) / staff
  const home = i => i * (leg + 1)
  relay.crew.forEach((actor, i) => actor.at(home(i) / empty, home(i)))
  for (let load = 0; load < loads; load++) {
    const crew = relay.crew
    crew[0].at(crew[0].free + 1, 0, true)
    crew.forEach((actor, i) => {
      const end = home(i) + leg
      const reached = actor.at(actor.free + leg / loaded, end, true)
      const next = crew[i + 1]
      if (next) {
        const pass = Math.max(next.free, reached) + exchange
        actor.at(pass, end)
        next.at(pass, home(i + 1), true)
      } else {
        relay.arrivals.push(actor.at(reached + 1, end))
      }
      if (load + 1 < loads) actor.at(actor.free + leg / empty, home(i))
    })
  }
  return [runners, relay]
}
