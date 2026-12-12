{
  const trial = document.querySelector('#containment')
  const time = trial.querySelector('input')
  const maps = Object.entries({dry:'Dry', open:'Open ground', channel:'Channel'}).map(([key, label]) => {
    const figure = document.createElement('figure')
    const title = document.createElement('figcaption')
    const grid = document.createElement('div')
    grid.className = 'grove-map'
    grid.setAttribute('aria-hidden','true')
    const trees = []
    for (let y = 6; y >= 1; y--) {
      for (let x = 1; x <= 14; x++) {
        const tick = groveDeaths[key][16*y + x]
        const tile = document.createElement('span')
        if (x === 7 && key !== 'dry') tile.className = 'strip'
        grid.append(tile)
        if (tick !== undefined) trees.push({tile, tick})
      }
    }
    figure.append(title, grid)
    trial.querySelector('.stands').append(figure)
    return seconds => {
      let alive = 0
      for (const {tile, tick} of trees) {
        const dead = tick !== null && tick <= seconds * 40
        tile.textContent = dead ? '×' : '●'
        tile.classList.toggle('lost', dead)
        if (!dead) alive++
      }
      title.textContent = label + ' · ' + alive + ' alive'
    }
  })
  function showSurvivors() {
    const seconds = Number(time.value)
    trial.querySelector('output').value = seconds.toFixed(1) + ' s'
    maps.forEach(draw => draw(seconds))
  }
  time.addEventListener('input', showSurvivors)
  showSurvivors()
}
