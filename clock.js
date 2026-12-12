{
  const {track,heat,counts}=harvestClock
  const $=s=>document.querySelector(s)
  const x=u=>17*(6+u), y=v=>17*(24-v)
  const flag=`<path d="M${x(-.5)} ${y(16.5)}v-30h28l-7 8 7 8h-28" stroke="#ffca7a" stroke-width="3" fill="#ffca7a"/>
              <text x="132" y="119">Flag</text>`
  const trees=beyondData.runs.Fullnone.filter(([i])=>i%32<18 && Math.floor(i/32)>0)
  const base=trees.filter(([i])=>i!==110 && i!==111).map(([i,dead])=>
      `<circle cx="${x(i%32+.5)}" cy="${y(Math.floor(i/32)+.5)}" r="6" fill="${dead?'#555e5e':'#36665a'}"/>`).join('')
  const trail=track.map(([u,v])=>x(u)+','+y(v))
  function total(t,name,series) {
    const n=series.deaths.filter(k=>k<=t).length
    $('#'+name).textContent=n+(n===1?' pine lost':' pines lost')
    $('#'+name+'Count').textContent=(series.burning[t-1]||0)+' burning'
  }
  fireClock(t=>{
    total(t,'early',counts[0])
    total(t,'late',counts[1])
    const n=Math.min(t,track.length-1)
    const [u,v,logs,stored]=track[n]
    const filled=logs?'#70dcff':'#ffe6bf'
    const seed=t<=10?'#82d5a4':t<172?'#ff863a':'#8d5141'
    const marked=t<121?'#82d5a4':'#10202a'
    const route=trail.slice(0,n+1).join(' ')
    const state=stored?'':logs?'Two logs':'Lumberjack'
    const right=u>4
    const tx=x(u)+(right?-14:14)
    const ty=y(v)+(v>17?21:-12)
    $('svg').innerHTML=base+flag+
      `<polyline points="${route}" stroke="#c9ecdb" stroke-width="3" stroke-linejoin="round" fill="none"/>
       <circle cx="${x(14.5)}" cy="${y(3.5)}" r="8" fill="${seed}"/>
       <circle cx="${x(15.5)}" cy="${y(3.5)}" r="7" stroke="#fff" stroke-width="2" fill="${marked}"/>
       <text x="244" y="377">Spark</text><text x="330" y="377">Target</text>
       <circle cx="${x(u)}" cy="${y(v)}" r="8" fill="${filled}" stroke="#10202a" stroke-width="2"/>
       <text x="${tx}" y="${ty}" text-anchor="${right?'end':'start'}">${state}</text>`
    $('#cargo').textContent=stored?'Early order · Both logs reached the flag.':logs?'Early order · Both logs are moving. The tree is out of the fire model.':'Early order · The marked pine still holds its wood.'
    $('#goal').textContent=t>=142?'Later order · Work cancelled when the fire reached the target.':
      'Later order · Heat in the target pine is '+(heat[t-1]||0).toFixed(3)+' model units.'
  })
}
