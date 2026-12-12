{
  const el=id=>document.getElementById(id)
  const names=['Near left','Near middle','Near right','Far left','Far middle','Far right']
  let choice=0
  const buttons=names.map((name,i)=>{
    const b=document.createElement('button')
    b.onclick=()=>{choice=i;update()}
    return b
  })
  for(const id of [3,4,5,0,1,2])el('pond').appendChild(buttons[id])
  const trial=i=>outletStudy[12*Number(el('start').value)+6*Number(el('units').value)+i]
  function render(t) {
    const run=trial(choice)
    const view=pondState(run,t)
    drawStand(document.querySelector('figure'),view,choice)
    buttons.forEach((b,i)=>b.classList.toggle('wet',!!(view.water&(1<<i))))
  }
  function jump(t) {
    el('time').value=t
    el('time').dispatchEvent(new Event('input'))
  }
  function update() {
    buttons.forEach((b,i)=>{
      b.setAttribute('aria-pressed',String(choice===i))
      b.innerHTML=names[i]+'<strong>'+trial(i).lost+' <span>lost</span></strong>'
    })
    const run=trial(choice)
    const end=run.pond[run.pond.length-1][0]
    el('position').textContent=names[choice]+' · now'
    el('result').textContent='At its peak, this outlet supplied '+run.peak+' root positions. The pond dried at '+(end*.6).toFixed(1)+' s. By the end, '+(120-run.lost)+' of 120 pines survived.'
    jump(el('time').value)
  }
  el('water').onclick=()=>jump(trial(choice).arrivals[0]+1)
  el('roots').onclick=()=>jump(trial(choice).arrivals[0]+22)
  document.querySelectorAll('select').forEach(s=>s.onchange=update)
  for(const i of uptakeStudy.plans){
    const row=document.querySelector('#supply tbody').insertRow()
    const label=(i%12===6?'2 L':i%12===1?'1 M':'1 L')+' · '+['now','+30 s','+60 s'][Math.floor(i/12)]
    row.innerHTML='<th>'+label+'</th>'+uptakeStudy.cases[i].map(([lost])=>{
      const mark=lost>48?'bad':lost>10?'warn':''
      return '<td class="'+mark+'">'+lost+'</td>'
    }).join('')
  }
  fireClock(render)
  update()
}
