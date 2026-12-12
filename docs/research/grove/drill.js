{
  const $=id=>document.getElementById(id)
  const choices=['none','east','north']
  let early=true
  function render(plan) {
    const seconds=early ? 55.2 : 85.2
    const x=10+seconds*2.4
    $('chart').innerHTML=`<path d="M10 43 H${x} V12 H300" stroke="#ffc271" stroke-width="4" fill="none"/>
      <text x="10" y="34">0.22 →</text><text x="298" text-anchor="end" y="34">0.57 →</text>
      <text x="10" y="68">Spark</text><text x="${x}" text-anchor="middle" y="68">+${seconds} s</text>`
    $('forecast').textContent=`The eastward wind rises from 0.22 to 0.57 tiles per second, ${seconds} seconds after ignition.`
    const selected=plan!==undefined
    const cut=plan==='east'?111:plan==='north'?142:null
    const run=beyondData.runs['Full'+(plan??'none')]
    let deaths=0
    const pos=i=>[11+13*(i%32),146-13*Math.floor(i/32)]
    const trees=run.map(([i,dead,start,end,exhausted])=>{
      const [x,y]=pos(i)
      // In the later gust only the spark lost any fuel, under all three plans.
      const lost=selected && (early?exhausted:i===110)
      if(lost) deaths++
      const fill=lost?'#fc7865':i===110?'#ffb348':dead?'#7c8181':'#76c7a3'
      return `<circle cx="${x}" cy="${y}" r="${i===110?6:4.7}" fill="${fill}"/>`
    })
    if(cut) {
      const [x,y]=pos(cut)
      trees.push(`<path d="M${x-5} ${y-5}l10 10m0-10l-10 10" stroke="#fff" stroke-width="2"/>`)
    }
    if(!selected) trees.push('<g fill="none" stroke="white" stroke-width="1.4"><circle cx="193" cy="94" r="6"/><circle cx="206" cy="107" r="6"/></g><path d="M193 87V44 M214 107H264" stroke="#fff" stroke-width="1.5"/><text x="193" y="38" text-anchor="middle">North</text><text x="267" y="112">East</text>')
    $('map').innerHTML=trees.join('')
    $('map').setAttribute('aria-label',selected ? 'Red marks fire deaths, white marks a harvest.' : 'The spark is orange with one candidate to the north and one to the east.')
    const living=120-deaths-Number(Boolean(cut))
    $('result').textContent=selected ? `${living} live pines · ${deaths} lost to fire` : ''
    $('detail').textContent=selected ? (cut?'The white cross marks one harvest. ':'No trees harvested. ')+'Red marks fire deaths.' : ''
    $('decision').textContent=selected?'Try another plan':'The spark is orange. Which pine would you cut?'
    Array.from($('actions').children).forEach((b,i)=>b.setAttribute('aria-pressed',plan===choices[i]))
    Array.from($('weather').children).forEach((b,i)=>b.setAttribute('aria-pressed',early===(i===0)))
  }
  Array.from($('weather').children).forEach((b,i)=>b.onclick=()=>{early=i===0;render()})
  Array.from($('actions').children).forEach((b,i)=>b.onclick=()=>render(choices[i]))
  render()
}
