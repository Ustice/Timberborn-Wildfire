{
  const get = id => document.getElementById(id)
  const label = id => document.querySelector('output[for="' + id + '"]')
  const figures = [...document.querySelectorAll('figure')]
  const time = get('time')
  const play = get('play')
  const seconds = ticks => (ticks * .6).toFixed(1) + ' s'
  let routes, timer

  function draw(canvas, crew, tick) {
    const width = canvas.clientWidth
    const height = Math.max(62, crew.length * 16)
    const scale = window.devicePixelRatio || 1
    canvas.width = width * scale
    canvas.height = height * scale
    canvas.style.height = height + 'px'
    const ctx = canvas.getContext('2d')
    ctx.scale(scale, scale)
    const px = x => 9 + (width - 18) * x / get('tiles').valueAsNumber
    crew.forEach(({path}, i) => {
      const y = (i + .5) * height / crew.length
      ctx.fillStyle = '#35505e'
      ctx.fillRect(9, y - 1, width - 18, 2)
      const left = path.findLast(p => p.time <= tick)
      const right = path.find(p => p.time > tick)
      const x = right ? left.x + (right.x - left.x) * (tick - left.time) / (right.time - left.time) : left.x
      ctx.fillStyle = left.full ? '#70d7ff' : '#f3bf77'
      ctx.beginPath()
      ctx.arc(px(x), y, left.full ? 7 : 4.5, 0, Math.PI * 2)
      ctx.fill()
    })
  }

  function show() {
    const t = time.valueAsNumber
    label('time').value = seconds(t)
    time.setAttribute('aria-valuetext', seconds(t))
    routes.forEach(({crew,arrivals}, i) => {
      const fig = figures[i]
      const amount = 5 * arrivals.filter(x => Math.ceil(x) <= t).length
      fig.querySelector('.water').textContent = amount + ' / 30 delivered'
      fig.querySelector('div span:nth-child(2)').textContent =
        'Last pour at ' + seconds(Math.ceil(arrivals.at(-1)))
      draw(fig.querySelector('canvas'), crew, t)
    })
  }

  function stop() {
    clearInterval(timer)
    timer = undefined
    play.textContent = 'Play'
  }
  function change() {
    stop()
    const [tiles, crew, swap] = ['tiles','crew','swap'].map(id => get(id).valueAsNumber)
    label('tiles').value = tiles
    label('crew').value = crew
    label('swap').value = swap + (swap === 1 ? ' tick' : ' ticks')
    routes = bucketRoutes(tiles, crew, swap)
    const [a,b] = routes.map(r => r.arrivals.map(Math.ceil))
    time.max = Math.max(a.at(-1), b.at(-1))
    const faster = (i, event) => {
      const delta = a.at(i) - b.at(i)
      if (!delta) return event + ' arrives at the same time.'
      return event + ' arrives ' + seconds(Math.abs(delta)) + ' sooner with ' + (delta > 0 ? 'the relay.' : 'the runners.')
    }
    get('summary').textContent = faster(0,'The first load') + ' ' + faster(-1,'The last load')
    show()
  }
  function jump(tick) {
    stop()
    time.value = tick
    show()
  }
  play.onclick = () => {
    if (timer !== undefined) return stop()
    if (time.value === time.max) jump(0)
    play.textContent = 'Pause'
    timer = setInterval(() => {
      time.stepUp()
      show()
      if (time.value === time.max) stop()
    }, 90)
  }
  get('start').onclick = () => jump(0)
  get('last').onclick = () => jump(time.max)
  get('example').onclick = () => {
    get('tiles').value = 23
    get('crew').value = 5
    get('swap').value = .75
    change()
    jump(71)
  }
  get('reset').onclick = () => {
    document.querySelectorAll('input').forEach(input => { input.value = input.defaultValue })
    change()
    jump(31)
  }
  for (const id of ['tiles','crew','swap']) get(id).oninput = change
  time.oninput = () => jump(time.value)
  window.addEventListener('resize', show)
  document.addEventListener('visibilitychange', () => { if (document.hidden) stop() })
  change()
}
