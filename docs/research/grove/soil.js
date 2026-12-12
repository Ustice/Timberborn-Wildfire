{
  const {sites, flames, runs, water} = soilTrials
  const first = Math.min(...Object.values(runs[1].native))
  document.querySelector('#first').dataset.t = first
  document.querySelector('#time').value = first
  function map(figure, run) {
    const grid = document.createElement('div')
    grid.className = 'grid'
    grid.setAttribute('aria-hidden','true')
    const pines = []
    for (let y = 6; y > 0; y--) {
      for (let x = 1; x <= 14; x++) {
        const i = x + 16*y
        const cell = document.createElement('span')
        grid.append(cell)
        if (sites.includes(i)) pines.push([i,cell])
        if (i === 103) cell.className = 'pool'
      }
    }
    const stats = document.createElement('div')
    figure.append(grid, stats)
    return tick => {
      let roots = []
      for (const [t, flagged] of run.roots) {
        if (t>tick) break
        roots = flagged
      }
      let host = 0, fire = 0, burning = 0
      for (const [i, cell] of pines) {
        const lit = flames[i]?.some(([a,b]) => a<=tick && tick<=b)
        const native = run.native[i]<=tick
        const spent = run.fire[i]<=tick
        if (native) host++
        if (spent) fire++
        if (lit) burning++
        cell.classList.toggle('flagged', roots.includes(i))
        cell.classList.toggle('host',native)
        cell.classList.toggle('lost',native || spent)
        cell.classList.toggle('burning',!!lit)
        cell.textContent = lit ? '▲' : native || spent ? '×' : '●'
      }
      const alive = sites.length-host-fire
      stats.textContent = burning+' burning · '+roots.length+' roots flagged'
      figure.querySelector('figcaption span').textContent = alive+' alive'
      return [host,fire,host+fire]
    }
  }

  const views = runs.map((run,i) => map(document.querySelectorAll('figure')[i],run))
  const cells = ['Timberborn','Fire','Total'].map(label => {
    const row = document.querySelector('tbody').insertRow()
    const head = document.createElement('th')
    head.textContent = label
    row.append(head)
    return [row.insertCell(),row.insertCell()]
  })
  const earlier = Object.keys(runs[1].native).filter(i => runs[0].fire[i] >= runs[1].native[i])
  document.querySelector('#finding').textContent = 'By eight minutes, '+earlier.length+
    ' pines in the badwater grove had died before the fire used up their wood. Counting all burned-out trees as fire deaths would count those losses twice.'
  fireClock(tick => {
    views.forEach((draw,i) => draw(tick).forEach((value,k) => cells[k][i].textContent=value))
    document.querySelector('#pool').textContent = 'Pool depth in both trials · '+(water[tick-1]??0).toFixed(3)+
      ' tiles. All other pine bases were dry.'
    const n = Math.floor(tick/10)
    const totals = runs.map(r => r.ash[n-1]??[0,0])
    document.querySelector('#ash').textContent = 'At '+n*6+' seconds, '+totals[0][0].toFixed(2)+
      ' units had settled in each grove. Of that ash, '+totals[0][1].toFixed(2)+
      ' units carried the tag with clean water and '+totals[1][1].toFixed(2)+' with badwater.'
  })
}
