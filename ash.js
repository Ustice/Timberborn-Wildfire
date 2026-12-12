{
  const grid = document.querySelector('#grid')
  const plan = document.querySelector('#plan')
  const time = document.querySelector('#time')
  const controls = [...document.querySelectorAll('nav button')]
  const palettes = [[253,200,122],[213,167,245],[113,242,209]]
  const limit = Math.ceil(Math.max(...[...plan.options].flatMap(o => fallout[o.value].at(-1).tiles[0])) / 1e6)
  let selected = 101
  let layer = 0

  function color(value) {
    const start = [21,43,55]
    return 'rgb(' + palettes[layer].map((v,i) => Math.round(start[i] + (v-start[i])*value)).join(',') + ')'
  }

  const cells = []
  for (let y = 7; y >= 0; y--) {
    for (let x = 0; x < 16; x++) {
      const i = x + 16*y
      const button = document.createElement('button')
      button.textContent = i === 101 ? '✦' : fallout.sites.includes(i) ? '●' : ''
      button.onclick = () => { selected = i; render() }
      button.onkeydown = event => {
        const next = {ArrowLeft:x>0?-1:0,ArrowRight:x<15?1:0,ArrowUp:16,ArrowDown:-16}[event.key]
        if (next === undefined) return
        event.preventDefault()
        const target = cells[i + next]
        if (target) { target.click(); target.focus() }
      }
      cells[i] = button
      grid.append(button)
    }
  }

  const totals = ['All','Tagged'].map(label => {
    const row = document.querySelector('tbody').insertRow()
    const th = document.createElement('th')
    th.textContent = label
    row.append(th)
    return ['fuel','air','ash','escape'].map(key => [row.insertCell(), label === 'All' ? key : 'tagged_'+key])
  })

  function render() {
    const frame = fallout[plan.value][time.valueAsNumber-1]
    const clock = time.valueAsNumber * 30 + ' s'
    time.setAttribute('aria-valuetext',clock)
    document.querySelector('output').value = clock
    controls.forEach((b,i) => b.setAttribute('aria-pressed', String(layer === i)))
    document.querySelector('#gradient').style.background = 'linear-gradient(to right,'+color(0)+','+color(1)+')'
    document.querySelector('#max').textContent = layer === 2 ? '100%' : limit+' units'
    cells.forEach((button,i) => {
      const all = frame.tiles[0][i]/1e6
      const tag = frame.tiles[1][i]/1e6
      const share = all >= .001 ? tag/all : 0
      const intensity = layer === 2 ? share : Math.sqrt((layer === 0 ? all : tag)/limit)
      button.style.backgroundColor = color(intensity)
      button.style.color = intensity > .45 ? '#0b151b' : '#a2b6bc'
      const label = (i === 101 ? 'First pine' : fallout.sites.includes(i) ? 'Pine' : 'Tile') +
        ' (' + (i%16) + ', ' + Math.floor(i/16) + ') · ' + all.toFixed(4) + ' ash · ' +
        tag.toFixed(4) + ' tagged' + (all >= .001 ? ' (' + (100*share).toFixed(1) + '%)' : '')
      button.setAttribute('aria-label',label)
      button.setAttribute('aria-current',String(i === selected))
      button.tabIndex = i === selected ? 0 : -1
      if (i === selected) document.querySelector('#detail').value = label
    })
    for (const row of totals) for (const [cell,key] of row) cell.textContent = frame[key].toFixed(2)
    const elsewhere = 100*(1-frame.tiles[1][101]/1e6/frame.tagged_ash)
    document.querySelector('#spread').textContent = elsewhere.toFixed(1) + '% of the tagged ash on the ground landed outside the first pine’s tile.'
  }
  controls.forEach((b,i) => b.onclick = () => { layer = i; render() })
  plan.onchange = time.oninput = render
  render()
}
