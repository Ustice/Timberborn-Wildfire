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
