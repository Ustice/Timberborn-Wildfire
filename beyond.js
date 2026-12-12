{
  const {heights,scenes,runs}=beyondData
  const $=s=>document.querySelector(s)
  const labels=['Original 66','More air','Real slopes','90 pines','124 pines','More air again','140 pines']
  $('tbody').innerHTML=scenes.map(([,n,...counts],i)=>
    `<tr><th>${labels[i]}</th>${counts.map(c=>`<td>${c}</td>`).join('')}</tr>`).join('')
  const x=i=>i%32*20+10, y=i=>310-Math.floor(i/32)*20
  const colors=['#0b151b','#14252f','#172e38','#1d403c','#2c5149','#375753','#47645a','#507261','#5c7a62']
  const base=heights.map((h,i)=>`<rect x="${x(i)-10}" y="${y(i)-10}" width="19" height="19" fill="${colors[h]}"/>`).join('')+
    '<rect x="180" y="140" width="280" height="120" fill="none" stroke="#f0d2ab" stroke-width="2" stroke-dasharray="6 4"/>'
  const ring=18+32*4
  let domain='Full',plan='none'
  function choose(group, options, select) {
    const buttons=[...$(group).querySelectorAll('button')]
    buttons.forEach((button,i)=>button.onclick=()=>{
      buttons.forEach((b,j)=>b.setAttribute('aria-pressed',i===j))
      select(options[i])
      $('#time').dispatchEvent(new Event('input'))
    })
  }
  choose('#plans',['none','east','north','upper'],p=>plan=p)
  choose('#domain',['Ridge','Full'],d=>domain=d)
  fireClock(t=>{
    $('#cards').hidden=domain!=='Full'||plan!=='none'
    $('#cardCount').textContent=drawnCards[t].toLocaleString('en-US')+' of 77,152 smoke and flame rectangles'
    $('#cards meter').value=drawnCards[t]
    let touched=0,lost=0
    const marks=runs[domain+plan].map(([i,dead,start,end,exhausted])=>{
      const hit=start>0 && start<=4*t
      const gone=exhausted && end<=4*t
      if(hit) touched++
      if(gone) lost++
      const c=gone?'#f26851':hit?'#ffcb60':dead?'#a6a5a1':'#82d5a4'
      return `<circle cx="${x(i)}" cy="${y(i)}" r="${hit?8:6}" fill="${c}"/>`
    }).join('')
    const highlight=plan==='none'?`<circle cx="${x(ring)}" cy="${y(ring)}" r="10" stroke-width="3" stroke="white" fill="none"/>`:''
    const cut=plan==='east'?111:plan==='north'?142:0
    const gap=cut?`<path d="M${x(cut)-6} ${y(cut)-6}l12 12m0-12l-12 12" stroke="white" stroke-width="3"/>`:''
    $('svg').innerHTML=base+marks+highlight+gap
    $('#result').textContent=`${touched} reached · ${lost} lost`+(cut?' · × marks the cut':'')
  })
}
