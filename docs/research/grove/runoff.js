const field = document.querySelector("canvas")
const ctx = field.getContext("2d")
const fuel = document.querySelectorAll("#fuel button")
const steps = document.querySelectorAll("#steps button")
let source = "whole"
let tick = 58

function tile(flags, x, y) {
  const water = flags & 1, soil = flags & 2, pollution = flags & 4
  ctx.fillStyle = soil ? "#ac624a" : "#254341"
  ctx.fillRect(x, y, 38, 38)
  if (water) {
    ctx.fillStyle = pollution ? "#e563bc" : "#2898c2"
    ctx.fillRect(x, y, 38, soil ? 29 : 38)
  }
  if (!(flags & 8)) return
  ctx.save()
  ctx.translate(x + 19, y + 19)
  ctx.beginPath()
  if (flags & 16) {
    ctx.fillStyle = "#ffdc71"
    ctx.rotate(Math.PI / 4)
    ctx.rect(-9, -9, 18, 18)
  } else {
    ctx.fillStyle = "white"
    ctx.arc(0, 0, 9, 0, 2 * Math.PI)
  }
  ctx.strokeStyle = "#0a1d24"
  ctx.lineWidth = 4
  ctx.stroke()
  ctx.fill()
  ctx.restore()
}

function show() {
  const frame = runoff[source][tick]
  ctx.clearRect(0, 0, field.width, field.height)
  for (let i = 0; i < 384; i++) {
    tile(parseInt(frame.tiles.slice(i * 2, i * 2 + 2), 16), 1 + 40 * (i % 24), 1 + 40 * Math.floor(i / 24))
  }
  ctx.strokeStyle = "#ffbe70"
  ctx.lineWidth = 7
  ctx.strokeRect(240, 240, 80, 80)
  for (const button of fuel) button.setAttribute("aria-pressed", String(button.dataset.mode === source))
  for (const button of steps) button.setAttribute("aria-pressed", String(Number(button.textContent) === tick))
  const pulsePassed = frame.washed > 0 && source === "whole" && frame.wet === 0
  let peak = "0%"
  if (frame.peak >= .01) peak = frame.peak.toFixed(2) + "%"
  else if (frame.peak || pulsePassed) peak = "<0.01%"
  document.querySelector("#soil").textContent = frame.soil
  document.querySelector("#washed").textContent = frame.washed
  document.querySelector("#peak").textContent = peak
  const ash = frame.ash ? frame.tainted + " of " + frame.ash + " ash units are tainted." : "The first smoke rises. No ash has settled."
  const water = frame.wet ? frame.wet + " water tiles are at or above 0.1% contamination."
    : pulsePassed ? "The pulse has passed this bend." : "The western water is clean."
  const text = ash + " " + water
  document.querySelector("output").textContent = text
  field.setAttribute("aria-label", "Western bend at step " + tick + ". " + frame.soil + " polluted soil tiles. " + text)
}

for (const button of fuel) button.onclick = () => { source = button.dataset.mode; show() }
for (const button of steps) button.onclick = () => { tick = Number(button.textContent); show() }
show()
