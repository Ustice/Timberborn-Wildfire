{
  const root = document.querySelector('#crew')
  const time = root.querySelector('input')
  const dead = {}
  edgeTicks[12].forEach(([, , losses], i) => {
    for (const tile of losses) dead[tile] = i + 1
  })
  const figure = root.querySelector('figure')
  const draw = pineMap(figure, dead, true, edgeFire[12])
  const grid = figure.querySelector('.grove-map')
  function show() {
    const tick = time.valueAsNumber
    const text = (tick * .6).toFixed(1) + ' s'
    time.setAttribute('aria-valuetext', text)
    root.querySelector('output').value = text
    draw(tick)
    grid.querySelectorAll('.worker').forEach(cell => cell.classList.remove('worker'))
    const positions = []
    for (const [index, frames] of [salvage.early, salvage.late].entries()) {
      const [, piles, logs, flag, tiles] = frames.findLast(row => row[0] <= tick) ?? [0,0,0,0,[]]
      const cells = root.querySelectorAll('tbody tr')[index].querySelectorAll('td')
      ;[piles, logs, flag].forEach((count, i) => { cells[i].textContent = count })
      positions.push(tiles)
      for (const id of tiles) {
        const cell = (6 - Math.floor(id / 16)) * 14 + id % 16 - 1
        grid.children[cell].classList.add('worker')
      }
    }
    const [early, late] = positions
    const here = early.length && late.length ? 'Both crews in grove' :
      early.length ? 'Immediate crew in grove' : late.length ? 'Delayed crew in grove' : 'No crew in grove'
    const note = salvage.encounters.includes(tick) ? ' · Near fire' : ''
    root.querySelector('figcaption').textContent = here + note
  }

  time.addEventListener('input', show)
  root.querySelectorAll('button').forEach(button => {
    button.addEventListener('click', () => {
      const action = button.dataset.at
      if (action === 'next') {
        time.value = salvage.encounters.find(t => t > time.valueAsNumber) ?? salvage.encounters[0]
      } else time.value = action
      show()
    })
  })
  time.value = salvage.encounters[0]
  show()
}
