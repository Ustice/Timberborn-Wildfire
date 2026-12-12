function showNativeTrial(root, samples, trigger, fire) {
  const time = root.querySelector('input')
  const plans = [[0, 'Blocked'], [12, 'Open after 12 s'], [72, 'Open after 72 s']]
  const render = plans.map(([delay, label]) => {
    const ticks = samples[delay]
    const losses = {}
    ticks.forEach(([, , dead], index) => {
      dead.forEach(tile => { losses[tile] = index + 1 })
    })
    const figure = document.createElement('figure')
    const title = document.createElement('figcaption')
    title.textContent = label
    figure.append(title)
    const draw = pineMap(figure, losses, true, fire?.[delay])
    const outcome = document.createElement('div')
    const water = document.createElement('div')
    figure.append(outcome, water)
    root.querySelector('.stands').append(figure)
    return tick => {
      const alive = draw(tick)
      const [burning, depth] = ticks[tick - 1] ?? [0,0]
      outcome.textContent = (59 - alive) + ' lost · ' + burning + ' burning · ' + alive + ' standing'
      water.textContent = 'Mean depth ' + depth.toFixed(2) + ' · ' + (tick >= trigger && delay ? 30 : 0) + ' water spent'
    }
  })

  function showTick() {
    const tick = Number(time.value)
    root.querySelector('output').value = (tick * .6).toFixed(1) + ' s'
    render.forEach(draw => draw(tick))
  }

  time.addEventListener('input', showTick)
  root.querySelectorAll('button').forEach(button => {
    button.addEventListener('click', () => {
      time.value = button.dataset.tick
      showTick()
    })
  })
  showTick()
}

showNativeTrial(document.querySelector('#matched'), nativeTicks, 243)
showNativeTrial(document.querySelector('#reversal'), edgeTicks, 181, edgeFire)
