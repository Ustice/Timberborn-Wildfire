{
  const get = id => document.getElementById(id)
  const plans = ['Dry', 'After 12 s', 'After 72 s']
  const weather = get('weather')
  const pines = new Map()
  const all = []
  for (const [site, windows] of Object.entries(sweepData)) {
    for (const [offset, rows] of Object.entries(windows)) {
      const [dry, early = dry, late = dry] = rows.map(([tick, caught, lost, burning, , , tiles]) =>
        ({tick, caught, lost, burning, tiles: new Set(tiles)}))
      all.push({site, offset, rows: [dry, early, late], dry, early, late})
    }
  }

  let addressTimer
  let horizon = 0
  const params = new URLSearchParams(location.search)
  let current = all.find(c => c.site === params.get('pine') && c.offset === params.get('wind'))
    ?? all.find(c => c.site === '67' && c.offset === '300')
  let plan = [0, 1, 2].find(n => String(n) === params.get('plan')) ?? 2

  function button(label, choose) {
    const element = document.createElement('button')
    element.textContent = label
    element.addEventListener('click', choose)
    return element
  }

  for (let y = 6; y >= 1; y--) {
    for (let x = 1; x <= 14; x++) {
      const id = 16 * y + x
      let cell = document.createElement('span')
      if (sweepData[id]) {
        cell = button('', () => select(String(id), current.offset))
        pines.set(id, cell)
      }
      if (x === 7) cell.classList.add('channel')
      get('map').append(cell)
    }
  }
  const table = plans.map((label, i) => {
    const tr = get('options').insertRow()
    const choose = button(label, () => show(current, i, horizon))
    tr.insertCell().append(choose)
    return {choose, caught: tr.insertCell(), lost: tr.insertCell(), burning: tr.insertCell()}
  })

  const bars = Array.from({length: 15}, (_, index) => {
    const offset = String(index * 30)
    const pick = button('', () => select(current.site, offset))
    const dry = document.createElement('span')
    const wet = document.createElement('span')
    wet.className = 'wet'
    const label = document.createElement('b')
    if (index % 2 === 0) label.textContent = offset
    pick.append(dry, wet, label)
    get('windows').append(pick)
    return {pick, offset, dry, wet}
  })

  function timing(site, selected) {
    const samples = all.filter(c => c.site === site)
    const losses = samples.map(c => c.dry.lost)
    const min = Math.min(...losses), max = Math.max(...losses)
    const range = min === max ? 'always ' + min : min + ' to ' + max
    const delay = plan === 1 ? 12 : 72
    get('pattern').textContent = 'With this spark, dry losses were ' + range +
      ' across the 15 starts. Orange shows dry losses. Mint shows losses after a ' + delay + '-second hold.'
    for (const {pick, offset, dry, wet} of bars) {
      const result = samples.find(c => c.offset === offset)
      const d = result.dry.lost, w = result.rows[plan || 2].lost
      pick.setAttribute('aria-pressed', offset === selected)
      pick.setAttribute('aria-label', offset + ' s. Dry losses ' + d + ', after ' + delay + ' s hold ' + w)
      dry.style.height = d * 1.25 + 'px'
      wet.style.height = w * 1.25 + 'px'
    }
  }

  function select(site, offset) {
    show(all.find(c => c.site === site && c.offset === offset), plan)
  }

  const follow = windowNumber => show(current, plan, windowNumber)
  const periods = ['5 min', 'End of wind', '12 min'].map((name, i) => {
    const pick = button(name, () => follow(i))
    get('periods').append(pick)
    return pick
  })

  function horizonRows(trial, index) {
    const longer = followData[trial.site + '-' + trial.offset]
    horizon = longer && (index === 1 || index === 2) ? index : 0
    get('periods').hidden = !longer
    periods.forEach((element, i) => element.setAttribute('aria-pressed', i === horizon))
    const end = 720 - Number(trial.offset)
    periods[1].textContent = end + ' s'
    get('horizon').textContent = horizon === 2 ? '12 min · Wind repeats after ' + end + ' s.'
      : horizon === 1 ? end + ' s · End of continuous wind record.'
      : longer ? '5 min · This fire has a longer replay.' : '5 min · Only this cutoff was tested.'
    if (!horizon) return trial.rows
    return longer[horizon - 1].map(([caught, burning, tiles]) =>
      ({tick: trial.dry.tick, caught, lost: tiles.length, burning, tiles: new Set(tiles)}))
  }

  function show(trial, choice, index = 0) {
    current = trial
    plan = choice
    const {site, offset} = trial
    const rows = horizonRows(trial, index)
    const dry = rows[0]
    const result = rows[choice]
    weather.value = offset
    timing(site, offset)
    get('offset').value = offset + ' s'
    get('site').textContent = 'Pine ' + (site % 16) + ', ' + Math.floor(site / 16)
    let spared = 0, extra = 0
    for (const [id, cell] of pines) {
      const lost = result.tiles.has(id)
      const saved = dry.tiles.has(id) && !lost
      const added = !dry.tiles.has(id) && lost
      if (saved) spared++
      if (added) extra++
      cell.classList.toggle('ash', lost)
      cell.classList.toggle('spared', saved)
      cell.classList.toggle('extra', added)
      cell.setAttribute('aria-pressed', String(id) === site)
      const state = saved ? 'spared' : added ? 'new loss' : lost ? 'lost' : 'standing'
      cell.setAttribute('aria-label', 'Pine ' + id % 16 + ', ' + Math.floor(id / 16) + ', ' + state)
      cell.textContent = saved ? '◆' : added ? '+' : lost ? '×' : '●'
    }
    document.querySelector('.key .extra').hidden = extra === 0
    table.forEach(({choose, caught, lost, burning}, i) => {
      choose.setAttribute('aria-pressed', choice === i)
      caught.textContent = rows[i].caught
      lost.textContent = rows[i].lost
      burning.textContent = rows[i].burning
    })
    const comparison = choice && dry.tick ? ' ' + spared + ' spared vs dry' + (extra ? ', ' + extra + ' new losses.' : '.') : ''
    get('result').textContent = (pines.size - result.lost) + ' of ' + pines.size + ' standing.' + comparison
    const trigger = (dry.tick * 0.6).toFixed(1)
    const release = !dry.tick ? 'The strip never burned. No water used.'
      : choice ? 'Flood triggered at ' + trigger + ' s.'
      : 'No release. The strip caught at ' + trigger + ' s.'
    get('trigger').textContent = release + (result.burning ? ' Fire still active at cutoff.' : ' Fire out at cutoff.')
    if (/^https?:$/.test(location.protocol)) {
      clearTimeout(addressTimer)
      addressTimer = setTimeout(() => {
        history.replaceState(null, '', '?pine=' + site + '&wind=' + offset + '&plan=' + choice + '&time=' + horizon)
      }, 200)
    }
  }

  weather.addEventListener('input', () => select(current.site, weather.value))
  function example(label, condition, score, choice = 2) {
    const cases = all.filter(condition).sort((a,b) => score(b) - score(a))
    if (cases.length) get('examples').append(button(label, () => show(cases[0], choice)))
  }
  const reversal = all.find(c => c.site === '101' && c.offset === '240')
  get('examples').append(button('More lost after flooding', () => show(reversal, 1, 1)))
  example('No release', c => !c.dry.tick, c => c.dry.lost)
  example('Biggest gap', c => c.dry.tick && Number(c.site) % 16 !== 7, c => c.dry.lost - c.late.lost)
  example('Same losses', c => c.dry.tick && c.dry.lost === c.late.lost, c => c.dry.lost)
  example('Fires out', c => c.dry.tick && !c.dry.burning && !c.late.burning, c => c.dry.lost - c.late.lost)
  example('Still burning', c => c.dry.tick && c.late.burning, c => c.late.burning)
  example('Hold longer', c => c.early.lost > c.late.lost, c => c.early.lost - c.late.lost)
  example('Drain sooner', c => c.early.lost < c.late.lost, c => c.late.lost - c.early.lost, 1)
  example('New losses', c => [...c.late.tiles].some(id => !c.dry.tiles.has(id)), c => c.late.lost - c.dry.lost)
  const releases = all.filter(c => c.dry.tick)
  const outside = releases.filter(c => Number(c.site) % 16 !== 7)
  const fewer = outside.filter(c => c.late.lost < c.dry.lost)
  const settled = fewer.filter(c => !c.dry.burning && !c.late.burning)
  get('overall').textContent = 'The channel flooded in ' + releases.length + ' of ' + all.length +
    ' trials. In ' + (releases.length - outside.length) + ' of those, the spark started inside the channel. Of the ' +
    outside.length + ' releases triggered by fire arriving from outside, the 72-second hold reduced losses in ' +
    fewer.length + ' at five minutes. ' + (settled.length === 0 ? 'Every one of those comparisons still had at least one active fire.'
    : 'Both fires had ended in ' + settled.length + ' of those comparisons.')
  show(current, plan, Number(params.get('time')))
}
