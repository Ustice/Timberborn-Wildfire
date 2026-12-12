{
  const el=id=>document.getElementById(id)
  const figures=Array.from(document.querySelectorAll('figure'))
  const {limits,starts,trials}=splashStudy
  for(const n of limits)el('budget').add(new Option(n+' water',n))
  function pair(start=el('start').selectedIndex,budget=el('budget').selectedIndex){
    const id=2*(start*limits.length+budget)+el('method').selectedIndex
    const pond=deliveryStudy.cases['plan'+id]
    return [{...pond,lost:pond.continued??pond.lost},trials[id]]
  }
  function draw(t){
    const runs=pair()
    runs.forEach((run,i)=>drawStand(figures[i],pondState(run,t),i===0?0:-1))
    const cells=new Set(runs[1].spread.map(e=>e[1])).size
    el('summary').textContent='Final count · '+runs[0].lost+' lost at the pond and '+runs[1].lost+' at the spark. Water reached '+cells+' tiles in the open plot.'
  }
  function jump(t){
    el('time').value=t
    el('time').dispatchEvent(new Event('input'))
  }
  el('arrival').onclick=()=>jump(pair()[1].arrivals[0]+2)
  el('flow').onclick=()=>jump(pair()[1].arrivals[0]+6)
  function update(){
    document.querySelector('tbody').innerHTML=limits.map((limit,b)=>'<tr><th>'+limit+'</th>'+starts.map((_,s)=>{
      const [p,d]=pair(s,b)
      return '<td class="'+(p.lost>d.lost?'low':'')+'">'+p.lost+' / '+d.lost+'</td>'
    }).join('')+'</tr>').join('')
    jump(el('time').value)
  }
  document.querySelectorAll('select').forEach(field=>field.onchange=update)
  fireClock(draw)
  update()
}
{
  const {delays,cases}=responseStudy
  const el=id=>document.getElementById(id)
  const presets=document.querySelectorAll('[data-delay]')
  const current=()=>delays[el('delay').valueAsNumber]
  function render(){
    const delay=current()
    const run=cases['delay'+delay]
    const t=el('late-time').valueAsNumber
    const lag=delay*.6+' s'
    el('lag').value=lag
    el('delay').setAttribute('aria-valuetext',lag)
    el('late-clock').value=(t*.6).toFixed(1)+' s'
    el('eta').textContent='Arrives at '+(run.arrivals[0]*.6).toFixed(1)+' s'
    presets.forEach(b=>b.setAttribute('aria-pressed',String(Number(b.dataset.delay)===delay)))
    drawStand(document.querySelector('#late article'),pondState(run,t))
  }
  presets.forEach(b=>b.onclick=()=>{
    el('delay').value=delays.indexOf(Number(b.dataset.delay))
    render()
  })
  el('delay').oninput=render
  el('late-time').oninput=render
  function jump(t){
    el('late-time').value=t
    render()
  }
  el('at-fire').onclick=()=>jump(200)
  el('at-pour').onclick=()=>jump(cases['delay'+current()].arrivals[0]+2)
  el('at-end').onclick=()=>jump(800)
  for(const [label,key] of [['Both','delay'],['Contact','contact'],['Roots','root'],['Neither','dry']]){
    const row=el('effects').insertRow()
    row.innerHTML='<th>'+label+'</th>'+[0,50,100].map(t=>'<td>'+cases[key==='dry'?key:key+t].lost+'</td>').join('')
  }
  render()
}
