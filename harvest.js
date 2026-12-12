{
  const $ = s=>document.querySelector(s)
  const {runs, heights} = harvestData
  const panels = [
    ['plan','Harvest plan in Timberborn','The forecast shows rising wind toward the east. Both marked pines are mature.'],
    ['active','Two pines burning on the lower level','At 90 seconds, a second tree has caught. Neither pine has burned out yet.'],
    ['outcome','Final count in the northern harvest trial','After eight minutes, 11 pines had burned out and 54 were still alive.']
  ]
  function tabs(id, show) {
    const buttons = [...$(id).querySelectorAll('button')]
    buttons.forEach((button,i)=>button.onclick=()=>{
      buttons.forEach((b,j)=>b.setAttribute('aria-pressed',i===j))
      show(i)
    })
  }
  function screen(i) {
    const [name,alt,caption] = panels[i]
    $('#zoom').href = $('img').src = name+'.jpg'
    $('img').alt = alt
    $('#caption').textContent = caption
  }
  screen(0)
  tabs('#tabs',screen)
  const x = u=>(13+u)*16, y = v=>(19-v)*16
  const colors = ['#0b1821','#133040','#1a3640','#214847','#345b4e','#54705a','#64775b']
  const background = heights.map((h,i)=>
    `<rect x="${i%29*16}" y="${(18-Math.floor(i/29))*16}" width="15" height="15" fill="${colors[Math.min(h,6)]}"/>`).join('')
    +`<path d="M${x(-8.5)} ${y(14.5)}v-29h21l-6 7 6 7h-21" stroke="#ffcb77" stroke-width="3" fill="#efb358"/>`
  let run=runs[1]
  const time=$('#time')
  function jump(t) { time.value=t; time.dispatchEvent(new Event('input')) }
  tabs('#choice',i=>{
    run=runs[i]
    time.max=279+run.trip.length
    jump(Math.min(time.valueAsNumber, Number(time.max)))
  })
  $('#pickup').onclick=()=>jump(run.prep)
  $('#return').onclick=()=>jump(Number(time.max))
  time.max=279+run.trip.length
  fireClock(t=>{
    const n=t-280
    const [u,v]=run.trip[n]
    const line=run.trip.slice(0,n+1).map(([a,b])=>[x(a),y(b)].join(',')).join(' ')
    const carrying=t>=run.prep && n<run.trip.length-1
    const color=carrying?'#70dcff':'#ffe4a9'
    $('svg').innerHTML=background+
      `<polyline points="${line}" stroke="#e2f1de" opacity=".8" fill="none" stroke-width="3" stroke-linejoin="round"/>
       <circle cx="${x(run.cut%16+.5)}" cy="${y(Math.floor(run.cut/16)+.5)}" r="12" stroke="#fff" stroke-width="3" fill="none"/>
       <circle cx="${x(u)}" cy="${y(v)}" r="8" stroke="#0b151b" stroke-width="3" fill="${color}"/>`
    $('#status').value=carrying ? 'Carrying two logs back to the flag' :
      t<run.prep ? 'Before pickup' : 'Two logs delivered'
  })
}
