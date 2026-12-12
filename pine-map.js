// Both native studies follow the same original cohort in the copied save.
function pineMap(parent, deathTimes, channel, fire) {
  const grid = document.createElement('div')
  grid.className = 'grove-map'
  grid.setAttribute('aria-hidden', 'true')
  const pines = []
  for (let y = 6; y >= 1; y--) {
    for (let x = 1; x <= 14; x++) {
      const tile = x + 16 * y
      const cell = document.createElement('span')
      if (channel && x === 7) cell.className = 'strip'
      grid.append(cell)
      if (tile in groveDeaths.dry) pines.push([cell, deathTimes[tile] ?? Infinity, fire?.[tile]])
    }
  }
  parent.append(grid)
  return time => {
    let alive = 0
    for (const [cell, end, intervals] of pines) {
      const lost = end <= time
      cell.classList.toggle('lost', lost)
      const burning = intervals?.some(([start, stop]) => start <= time && time <= stop)
      if (intervals) cell.classList.toggle('burning', burning)
      cell.textContent = lost ? '×' : burning ? '▲' : '●'
      if (!lost) alive++
    }
    return alive
  }
}
