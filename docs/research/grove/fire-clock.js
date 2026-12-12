function fireClock(draw) {
  const time = document.querySelector('#time')
  const play = document.querySelector('#play')
  let timer
  function render() {
    const t = time.valueAsNumber
    const text = (t * .6).toFixed(1) + ' s'
    time.setAttribute('aria-valuetext',text)
    document.querySelector('output').value = text
    draw(t)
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
