const byId = id => document.getElementById(id)
const strategies = [...document.querySelectorAll("[data-key]")]
const checkpoints = [...document.querySelectorAll("#time button")]
const notes = {
  closed: "Leave the gate at full height. The pond stays full while the grove burns beside it.",
  open: "Lower to zero at step 5. Water reaches the first trunk before fire climbs into the branches.",
  late: "Lower to zero at step 25. The water reaches the bases but flames keep spreading overhead.",
  half: "Lower to half height at step 5. Watch the pond depth at step 7. A half-height gate didn’t save half the water.",
  pulse: "Lower to zero at step 5 and raise it again at step 6. Even this short opening empties most of the pond."
}
let mode = "late"
let index = 3
let timer
function show() {
  const step = checkpoints[index].textContent
  const frame = gates[mode][step]
  for (const button of strategies) button.setAttribute("aria-pressed", String(button.dataset.key === mode))
  for (const [i, button] of checkpoints.entries()) button.setAttribute("aria-pressed", String(i === index))
  byId("setting").textContent = `Step ${step} · Gate ${frame.height.toFixed(1)} m`
  byId("flame").textContent = frame.burning ? `${frame.burning} burning ${frame.burning === 1 ? "cell" : "cells"}` : "Fire out"
  const view = byId("view")
  view.src = `gate-${mode}-${step}.webp`
  view.alt = `${mode} gate trial, step ${step}. ${frame.alive} live pines. ${byId("flame").textContent}.`
  byId("pond").textContent = frame.pond.toFixed(3)
  byId("tree").textContent = frame.tree.toFixed(3)
  byId("wood").textContent = frame.wood + " / 96"
  byId("gate").textContent = frame.gate + " / 9"
  document.querySelector("output").textContent = notes[mode]
  const end = gates[mode][120]
  byId("outcome").textContent = `By step 120, ${end.alive} of 4 pines survived. The grove kept ${end.wood} of 96 fuel units and the gate kept ${end.gate} of 9.`
}
function stop() {
  clearInterval(timer)
  timer = undefined
  byId("play").textContent = "▶ Replay"
}
for (const button of strategies) button.onclick = () => { stop(); mode = button.dataset.key; show() }
for (const [i, button] of checkpoints.entries()) button.onclick = () => { stop(); index = i; show() }
byId("play").onclick = () => {
  if (timer) return stop()
  index = 0
  show()
  byId("play").textContent = "Ⅱ Pause"
  timer = setInterval(() => {
    index++
    show()
    if (index === checkpoints.length - 1) stop()
  }, 1350)
}
show()
