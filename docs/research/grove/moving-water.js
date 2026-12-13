const trials = { early: "Early · step 5", late: "Late · step 25", dry: "Dry ground", pulse: "Small · step 5" }
const heights = ["Crown", "Middle", "Base"]
const captions = {
  25: "Both early fires are out. In the other two groves the fire has already climbed. The late release starts now, one tile to the right of the spark.",
  45: "Look at the late release. There’s water around the trunks, but flames are still consuming dry fuel higher up.",
  58: "The late flood has protected some fuel in every trunk. In the dry grove the fire is still spending that last reserve.",
  80: "One upper cell is still burning in the late trial. All three watered groves have four live trees each, but the late one has lost most of its fuel."
}
const sumFuel = frame => frame.layers.reduce((n, layer) => n + layer.fuel, 0)

function show(step) {
  for (const button of document.querySelectorAll("nav button")) {
    button.setAttribute("aria-pressed", String(button.textContent === step))
  }
  document.querySelector("main").innerHTML = Object.entries(trials).map(([key, title]) => {
    const frame = flow[key][step]
    const bars = frame.layers.map(({ lit, wet, fuel }, i) => {
      const state = lit ? "lit" : wet ? "wet" : ""
      const label = lit ? ` · ${lit} lit` : wet ? ` · ${wet} wet` : ""
      return `<dt>${heights[i]}</dt><dd class="${state}"><i style="width:${100 * fuel / 32}%"></i><span>${fuel}${label}</span></dd>`
    }).join("")
    return `<figure><figcaption><strong>${title}</strong><span>${sumFuel(frame)} / 96 fuel</span></figcaption>
      <img src="flow-${key}-${step}.webp" width="672" height="540" alt="${title}, grove at fire step ${step}">
      <dl>${bars}</dl></figure>`
  }).join("")
  document.querySelector("output").textContent = captions[step]
}

document.querySelector("tbody").innerHTML = Object.entries(trials)
  .map(([key, title]) => {
    const frame = flow[key][120]
    return `<tr><th scope="row">${title}</th><td>${frame.alive}</td><td>${sumFuel(frame)}</td><td>${frame.flooded}</td></tr>`
  }).join("")
for (const button of document.querySelectorAll("nav button")) {
  button.onclick = () => show(button.textContent)
}
show("45")
