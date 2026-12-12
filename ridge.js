{
  const $ = s => document.querySelector(s)
  const {trees, ridge, cuts, runs} = ridgeData
  const title = {flat:'Level ground', stand:'Ridge intact', east:'Cut east', north:'Cut north', corner:'Cut a corner', line:'Cut a line'}
  const options = Object.keys(title)
  const left = $('#left')
  const right = $('#right')
  const wind = $('#wind')
  const spark = $('#spark')
  let now = 500
  function optionsFor(plan, value) {
    plan.innerHTML = options.filter(id => spark.value === '22' || cuts[id].length === 0)
      .map(id => `<option value="${id}">${title[id]}</option>`).join('')
    plan.value = value
  }
  function state(offset, plan, time) {
    const flames = new Set(), dead = new Set(), hit = new Set()
    const key = [offset,spark.value,plan].join('-')
    for (const [t, i, burning, lost] of runs[key]) {
      if (time < t) break
      if (burning) {
        hit.add(i)
        flames.add(i)
      } else flames.delete(i)
      if (lost) dead.add(i)
    }
    const standing = trees.length - cuts[plan].length - dead.size
    return {flames,dead,hit,standing}
  }
  function show(plan, panel) {
    const {flames,dead,standing} = state(wind.value,plan,now)
    const cells = []
    for (let y=6; y>=1; y--) for (let x=1; x<=14; x++) {
      const i = x+16*y
      const removed = cuts[plan].includes(i)
      const kind = removed ? 'cut' : flames.has(i) ? 'burning' : dead.has(i) ? 'lost' : ''
      const shelf = plan !== 'flat' && ridge.includes(i)
      const mark = removed ? '–' : flames.has(i) ? '▲' : dead.has(i) ? '×' : trees.includes(i) ? '●' : ''
      cells.push(`<span class="${kind} ${shelf?'high':''} ${i===Number(spark.value)?'start':''}">${mark}</span>`)
    }
    panel.querySelector('.grid').innerHTML = cells.join('')
    panel.querySelector('figcaption').textContent = `${standing} alive · ${flames.size} burning · ${dead.size} lost · ${cuts[plan].length} cut`
  }
  function draw(t) {
    now=t
    show(left.value,$('#first'))
    show(right.value,$('#second'))
  }
  function compare() {
    const rows = []
    for (let offset=0; offset<=420; offset+=30) {
      const values = [left,right].map(select=>state(offset,select.value,500))
      const pick = Number(wind.value)===offset
      const cells = values.map(s=>`<td>${s.standing}${s.flames.size?' *':''}</td>`)
      rows.push(`<tr class="${pick?'current':''}"><th><button data-offset="${offset}" aria-pressed="${pick}">${offset} s</button></th>${cells.join('')}</tr>`)
    }
    $('#a').textContent = title[left.value]
    $('#b').textContent = title[right.value]
    $('tbody').innerHTML = rows.join('')
    draw(now)
  }
  for (let t=0;t<=420;t+=30) wind.add(new Option(t+' s',String(t)))
  wind.value='240'
  $('tbody').onclick = event => {
    const option=event.target.closest('[data-offset]')
    if (!option) return
    wind.value=option.dataset.offset
    compare()
    $('#study').scrollIntoView()
  }
  function reset() {
    optionsFor(left,spark.value==='21'?'stand':'east')
    optionsFor(right,spark.value==='21'?'flat':'north')
    compare()
  }
  spark.onchange=reset
  wind.onchange=left.onchange=right.onchange=compare
  reset()
  fireClock(draw)
}
