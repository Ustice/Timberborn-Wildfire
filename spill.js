{
  const time = document.querySelector('#time')
  const play = document.querySelector('#play')
  const {sites, runs} = bucketData

  function map(figure, run) {
    const grid = document.createElement('div')
    grid.className = 'grid'
    grid.setAttribute('aria-hidden', 'true')
    const trunks = []
    for (let y = 6; y >= 1; y--) {
      for (let x = 1; x <= 14; x++) {
        const id = x + 16 * y
        const cell = document.createElement('span')
        if (x === 7) cell.className = 'channel'
        grid.append(cell)
        if (sites.includes(id)) trunks.push([id,cell])
      }
    }
    const stats = document.createElement('div')
    figure.append(grid, stats)
    return tick => {
      const inRange = intervals => !!intervals?.some(([a,b]) => a <= tick && tick <= b)
      let lost = 0, burning = 0, wet = 0
      for (const [id, cell] of trunks) {
        const fire = inRange(run.fire[id])
        const water = inRange(run.wet[id])
        const dead = tick >= run.dead[id]
        cell.classList.toggle('wet',water)
        cell.classList.toggle('lost',dead)
        cell.classList.toggle('burning',fire)
        cell.textContent = fire ? '▲' : dead ? '×' : '●'
        if (water) wet++
        if (dead) lost++
        if (fire) burning++
      }
      stats.textContent = lost + ' lost · ' + burning + ' burning · ' + wet + ' wet'
      const count = run.charges.filter(t => t <= tick).length
      figure.querySelector('figcaption span').textContent = count + ' / 6 loads'
    }
  }

  const views = runs.map((run, i) => map(document.querySelectorAll('figure')[i],run))
  const labels = ['All wet tiles','Only the channel','Only outside','No water']
  for (const [i, label] of labels.entries()) {
    const row = document.querySelector('tbody').insertRow()
    const head = document.createElement('th')
    head.textContent = label
    row.append(head)
    for (const run of runs) row.insertCell().textContent = run.masks[i].length
  }
  let timer
  function render() {
    const t = time.valueAsNumber
    const text = (t * .6).toFixed(1) + ' s'
    time.setAttribute('aria-valuetext',text)
    document.querySelector('output').value = text
    views.forEach(draw => draw(t))
  }
  function stop() {
    clearInterval(timer)
    timer = undefined
    play.textContent = 'Play'
  }
  function jump(tick) {
    stop()
    time.value = tick
    render()
  }
  play.onclick = () => {
    if (timer !== undefined) return stop()
    if (time.value === time.max) jump(0)
    play.textContent = 'Pause'
    timer = setInterval(() => {
      time.stepUp()
      render()
      if (time.value === time.max) stop()
    },60)
  }
  time.oninput = () => jump(time.value)
  document.querySelectorAll('[data-t]').forEach(button => {
    button.onclick = () => jump(button.dataset.t)
  })
  document.addEventListener('visibilitychange', () => { if (document.hidden) stop() })
  render()
}
