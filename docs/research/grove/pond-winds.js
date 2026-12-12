{
  const {wind,plans,trials}=pondWinds
  const response=document.getElementById('response')
  const figures=Array.from(document.querySelectorAll('figure'))
  const starts=figures.map(f=>f.querySelector('select'))
  for(const [id,select] of starts.entries()){
    for(let i=0;i<trials.length;i++){
      const key=i===7+id
      select.add(new Option('Offset '+i*30+' s',i,key,key))
    }
  }
  const rows=trials.map((list,i)=>{
    const row=document.querySelector('tbody').insertRow()
    row.innerHTML='<th>'+i*30+' s</th>'+list.map(r=>'<td class="'+(r.lost>10?'bad':'')+'">'+r.lost+'</td>').join('')
    return row
  })
  function breeze(offset,t){
    const sample=50*offset+Math.max(0,Math.min(799,t-1))
    const [,x,y]=wind.filter(([at])=>at<=sample).pop()
    const arrow='→↗↑↖←↙↓↘'[(Math.round(4*Math.atan2(y,x)/Math.PI)+8)%8]
    return arrow+' '+Math.hypot(x,y).toFixed(2)
  }
  function draw(t){
    const slot=response.selectedIndex
    const plan=plans[slot]
    const water=plan===null?{roots:[],arrivals:[]}:outletStudy[plan]
    const offsets=starts.map(s=>Number(s.value))
    rows.forEach((row,i)=>row.classList.toggle('chosen',offsets.includes(i)))
    const results=offsets.map((i,id)=>{
      const run=trials[i][slot]
      const view=pondState({...water,...run},t)
      drawStand(figures[id],view,plan===null?-1:plan%6)
      figures[id].querySelector('span').textContent=breeze(i,t)
      return run.lost
    })
    const peak=offsets.map(i=>((502-50*i)*.6).toFixed(1))
    document.getElementById('result').textContent='The strongest eastward wind arrives at '+peak[0]+' s in the first trial and '+peak[1]+' s in the second. Final losses are '+results[0]+' and '+results[1]+'.'
  }
  fireClock(draw)
  for(const s of [response,...starts])s.onchange=()=>document.getElementById('time').dispatchEvent(new Event('input'))
}
