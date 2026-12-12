{
  const find = id => document.getElementById(id)
  const {limits,cases,starts}=deliveryStudy
  const figures=[...document.querySelectorAll('figure')]
  const budgets=[find('a'),find('b')]
  const seconds=t=>(t*.6).toFixed(1)+' s'
  function trial(limit,start=+find('start').value) {
    if (!limit) return cases.dry
    const id = 2*(start*limits.length+limits.indexOf(limit)) + Number(find('method').value)
    return cases['plan'+id]
  }
  budgets.forEach((select,i)=>{
    for (const n of [0,...limits]) select.add(new Option(n+' water',n,false,n===i+1))
  })
  function render(t) {
    const pair=budgets.map(select=>trial(+select.value))
    const views=pair.map(run=>pondState(run,t))
    views.forEach((view,i)=>drawStand(figures[i],view))
    const alarm=starts[+find('start').value]
    const first=alarm+16
    const diff=views[0].lost-views[1].lost
    let status=pair.every(run=>!run.arrivals.length)?'Both plans leave the pond empty.':t<11?'The first flame appears at 6.6 s.':t<alarm?'The crew is waiting to leave.':
      t<first?'The first water can arrive at '+seconds(first)+'.':
      diff===0?'Both stands have lost the same number of pines.':
      'The '+(diff>0?'second':'first')+' plan has saved '+Math.abs(diff)+' more '+(Math.abs(diff)===1?'pine.':'pines.')
    if(t===800&&views.some(v=>v.active))status+=' Fire is still active. See the extended run below.'
    find('report').textContent=status
  }
  function update() {
    document.querySelector('tbody').innerHTML=limits.map(n=>'<tr><th>'+n+'</th>'+starts.map((_,index)=>{
      const run=trial(n,index)
      return '<td class="'+(run.lost>10?'late':'')+'">'+run.lost+(run.burning?'*':'')+'</td>'
    }).join('')+'</tr>').join('')
    find('time').dispatchEvent(new Event('input'))
  }
  find('first').onclick=()=>{
    find('time').value=starts[+find('start').value]+16
    update()
  }
  document.querySelectorAll('select').forEach(field=>field.onchange=update)
  fireClock(render)
  update()
}
