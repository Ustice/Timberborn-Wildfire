{
  const root = document.querySelector('#paired')
  const time = root.querySelector('input')
  const play = root.querySelector('[data-play]')
  const [early, late] = pairedFires
  const extra = Object.keys(late.dead).filter(id => !early.dead[id])
  const render = pairedFires.map(({dead,flames,spent}, i) => {
    const figure = root.querySelectorAll('figure')[i]
    const draw = pineMap(figure, dead, true, flames)
    const grid = figure.querySelector('.grove-map')
    for (const id of extra) {
      const cell = (6 - Math.floor(id / 16)) * 14 + id % 16 - 1
      grid.children[cell].classList.add('watched')
    }
    const counts = document.createElement('div')
    const fuel = document.createElement('div')
    figure.append(counts, fuel)
    return tick => {
      const alive = draw(tick)
      const burning = grid.querySelectorAll('.burning').length
      counts.textContent = (59 - alive) + ' lost · ' + burning + ' burning'
      fuel.textContent = 'Fuel spent in five pines · ' + spent[tick].toFixed(2)
    }
  })

  function show() {
    const tick = time.valueAsNumber
    const text = (tick * .6).toFixed(1) + ' s'
    root.querySelector('output').value = text
    time.setAttribute('aria-valuetext', text)
    render.forEach(draw => draw(tick))
  }

  let timer
  function stop() {
    clearInterval(timer)
    timer = undefined
    play.textContent = 'Play'
  }
  function jump(tick) {
    stop()
    time.value = tick
    show()
  }
  play.addEventListener('click', () => {
    if (timer !== undefined) return stop()
    if (time.valueAsNumber === 800) jump(0)
    play.textContent = 'Pause'
    timer = setInterval(() => {
      time.stepUp()
      show()
      if (time.valueAsNumber === 800) stop()
    }, 30)
  })
  document.addEventListener('visibilitychange', () => { if (document.hidden) stop() })
  time.addEventListener('input', () => jump(time.value))
  root.querySelectorAll('[data-moment]').forEach(button => {
    button.addEventListener('click', () => jump(button.dataset.moment))
  })
  show()
}
