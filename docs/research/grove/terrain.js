{
  const $ = s => document.querySelector(s)
  const {heights, trees, deaths, frames} = terrainData
  const blank = Array(128).fill(0)
  const start = {burning:[], flat:blank, relief:blank, flatTotal:0, reliefTotal:0}
  const svg = $('svg')
  const layers = [...document.querySelectorAll('#layers button')]
  let selected = 38, reverse = false, mode = 0
  const low = [30,73,75], high = [255,209,112], cool = [97,196,255]
  const rgb = color => 'rgb(' + color + ')'
  const signed = n => (n > 0 ? '+' : '') + n.toFixed(3)
  function tint(mass) {
    const tip = mass < 0 ? cool : high
    const scale = Math.min(1, Math.sqrt(Math.abs(mass) / (mode === 2 ? .22 : 4.1)))
    return rgb(low.map((v,i) => Math.round(v + (tip[i]-v)*scale)))
  }

  function symbol(i, t, frame) {
    if (mode === 1 || !trees.includes(i)) return ''
    if (frame.burning.includes(i))
      return '<path d="M0 1Q-14 -1 -6 -16L-4 -10Q2 -17 -1 -25Q16 -6 0 1" fill="#ff633e" stroke="#712714" stroke-width="1.4"/><path d="M0 0Q-6 -3 1 -12Q7 -2 0 0" fill="#fff1a2"/>'
    if (deaths[i] <= t)
      return '<path d="M-5 1L-4 -8H4L5 1Z" fill="#462917"/><ellipse cy="-8" rx="5" ry="2.5" fill="#f4bb83" stroke="#492b20"/>'
    return '<path d="M0 1V-9" stroke="#462917" stroke-width="4"/><path d="M0 -28L-7 -14H-4L-10 -5H10L4 -14H7Z" fill="#80dec0" stroke="#0a3938" stroke-width="2"/>'
  }

  function draw(t) {
    const frame = t ? frames[t/50-1] : start
    const {flat, relief} = frame
    let html = ''
    for (let k = 0; k < 128; k++) {
      const i = reverse ? 127-k : k
      const x = k % 16, y = k >> 4
      const h = mode === 1 ? 3 : heights[i]
      const mass = [relief[i],flat[i],relief[i]-flat[i]][mode]
      const wall = h*15
      const fill = h ? tint(mass) : '#101c24'
      const stroke = i === selected ? '#fff' : '#112a32'
      html += `<g data-cell="${i}" transform="translate(${180+29*x-20*y} ${92+10*x+19*y-wall})">
        <path d="M-20 19L9 29v${wall}l-29 -10Z" fill="#63513d" stroke="#382e29"/>
        <path d="M29 10L9 29v${wall}l20 -19Z" fill="#443527" stroke="#382e29"/>
        <path d="M0 0L29 10L9 29L-20 19Z" fill="${fill}" stroke="${stroke}" stroke-width="${i===selected?3:1}"/>
        <g transform="translate(5 16)">${symbol(i,t,frame)}</g></g>`
    }
    svg.innerHTML = html
    const delta = mode === 2
    $('#ramp').style.background = 'linear-gradient(to right,' +
      (delta ? rgb(cool)+',' : '') + rgb(low) + ',' + rgb(high) + ')'
    $('#key span').textContent = delta ? '−0.22 or less' : '0'
    $('#key span:last-child').textContent = delta ? '+0.22 or more' : '4.1 ash'
    const h = heights[selected]
    const terrain = h ? 'height '+h : 'no land'
    const a = flat[selected], b = relief[selected]
    $('#detail').innerHTML = `Tile ${selected} · ${terrain} · ${trees.includes(selected) ? 'pine' : 'outside stand'}<br>Flat ${a.toFixed(3)}　Terrain ${b.toFixed(3)}　${signed(b-a)}`
    const lost = Object.values(deaths).filter(step=>step<=t).length
    $('#summary').textContent = mode === 1 ? 'Flat ground at height 3' : frame.burning.length+' burning · '+lost+' lost'
    function row(label, a, b) {
      return `<tr><th>${label}</th><td>${a.toFixed(2)}</td><td>${b.toFixed(2)}</td><td>${signed(b-a)}</td></tr>`
    }
    $('tbody').innerHTML = row('Grove', frame.flatTotal, frame.reliefTotal) + row('Tile '+selected, a, b)
  }
  const redraw = () => draw($('#time').valueAsNumber)
  layers.forEach((button,i) => button.onclick = () => {
    mode = i
    layers.forEach((b,j) => b.setAttribute('aria-pressed',i === j))
    redraw()
  })
  $('#rotate').onclick = () => { reverse = !reverse; redraw() }
  svg.onclick = event => {
    const tile = event.target.closest('[data-cell]')
    if (tile) { selected = Number(tile.dataset.cell); redraw() }
  }
  svg.onkeydown = event => {
    const step = {ArrowLeft:-1,ArrowRight:1,ArrowUp:-16,ArrowDown:16}[event.key]
    if (!step) return
    event.preventDefault()
    const next = selected + (reverse ? -step : step)
    if (next < 0 || next > 127 || Math.abs(next%16-selected%16)>1) return
    selected = next
    redraw()
  }
  fireClock(draw)
}
