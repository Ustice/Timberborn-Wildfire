const el = id => document.getElementById(id)
const seconds = t => (t*.6).toFixed(1)+' s'
const methods = () => [el('cargo').value+'0', el('cargo').value+el('pass').value]
const times = length => methods().map(key => brigade.arrivals[length][key])
const final = a => a[a.length-1]
const gap = a => Math.max(...a.slice(1).map((v,i) => v-a[i]))
const labels = ['Runners','Brigade']

function drawCrew(canvas, key, tick, n) {
  const frames = brigade.tracks[key], deliveries = brigade.arrivals[23][key]
  const num = deliveries.filter(t => t<=tick).length
  canvas.parentElement.querySelector('span').textContent = num+' / 30 delivered'
  const width = canvas.clientWidth, h = canvas.clientHeight
  const ratio = Math.min(3,devicePixelRatio)
  if (canvas.width!==Math.round(width*ratio)||canvas.height!==Math.round(h*ratio)) {
    canvas.width = Math.round(width*ratio)
    canvas.height = Math.round(h*ratio)
  }
  const ctx = canvas.getContext('2d')
  ctx.setTransform(ratio,0,0,ratio,0,0)
  ctx.clearRect(0,0,width,h)
  const x = tile => 17+(width-34)*tile/23
  function box(left,top,w,height,color) {
    ctx.fillStyle = color
    ctx.fillRect(left,top,w,height)
  }
  function oval(x,y,a,b,color,angle=0) {
    ctx.beginPath()
    ctx.ellipse(x,y,a,b,angle,0,Math.PI*2)
    ctx.fillStyle = color
    ctx.fill()
  }
  for (const side of [0,23]) {
    box(x(side)-7,9,14,65,'#34515f')
    const water = side===0 ? 30-num-frames[Math.min(tick,frames.length-1)].filter(w=>w[1]).length : num
    const level = water*2
    box(x(side)-5,72-level,10,level,'#60c9f1')
  }
  const frame = Math.min(tick,frames.length-1)
  const crew = frames[frame]
  crew.forEach(([pos,loaded,action],i) => {
    const start = n ? i*8 : 0, end = n ? start+7 : 23, y = 18+i*23
    box(x(start),y,x(end)-x(start),2,'#57727d')
    for (const tile of [start,end]) box(x(tile)-1,y-5,2,12,'#92a9ad')
    ctx.save()
    ctx.translate(x(pos/100),y)
    const forward = action==='W' ? pos>frames[frame-1][i][0] : loaded||action==='P'
    ctx.scale(forward?1:-1,1)
    if ('PRH'.includes(action)) oval(0,0,13,11,'#8b6433')
    oval(-8,3,6,2.6,'#734934',-.3)
    oval(-2,0,7.3,6.4,'#bf734b')
    oval(4,-2,5.4,5.1,'#edac6c')
    oval(1,-6.5,2,2,'#aa6345')
    oval(6,-3,1.1,1.1,'#17272a')
    oval(9,-1,1.7,1.4,'#342b26')
    box(7,1,2.2,2.4,'#fff3db')
    if (loaded) {
      ctx.beginPath()
      ctx.moveTo(-4,-10)
      ctx.bezierCurveTo(-20,10,12,10,-4,-10)
      ctx.fillStyle = '#83e6ff'
      ctx.fill()
      ctx.strokeStyle = '#174a6a'
      ctx.stroke()
    }
    ctx.restore()
  })
  const scale = t => 3+(width-6)*t/Number(el('time').max)
  box(3,90,width-6,2,'#324952')
  for (const t of deliveries) oval(scale(t),91,2,3.5,t<=tick?'#88dcfb':'#638090')
  box(scale(tick)-1,82,2,17,'#f9bd73')
}
function draw(tick) {
  document.querySelectorAll('canvas').forEach((canvas,i)=>drawCrew(canvas,methods()[i],tick,i))
}
function table() {
  const length = el('tiles').value
  const pair = times(length)
  el('times').innerHTML = pair.map((arr,i) => '<tr><th>'+labels[i]+'</th>'+
    [arr[0],arr[5],final(arr)].map(t=>'<td>'+seconds(t)+'</td>').join('')+'</tr>').join('')
  const wins = Object.keys(brigade.arrivals).filter(l=>final(times(l)[1])<final(times(l)[0]))
  const diff = final(pair[0])-final(pair[1])
  const result = diff ? labels[+(diff>0)]+' won by '+seconds(Math.abs(diff))+'.' : 'The finish was a tie.'
  el('summary').textContent = result+' The brigade finished first on '+wins.length+' of 19 paths'+(wins.length?' ('+wins.join(', ')+' tiles)':'')+'.'
}
function configure() {
  const pair = times(23)
  el('time').max = Math.max(...pair.map(final))
  el('three').onclick = ()=>jump(pair[0][2])
  el('end').onclick = ()=>jump(el('time').max)
  el('gap').textContent = 'Longest gap between deliveries · '+seconds(gap(pair[0]))+' for runners, '+seconds(gap(pair[1]))+' for the brigade.'
  table()
}
for (const key in brigade.arrivals) el('tiles').add(new Option(key+' tiles',key,false,key==='23'))
el('tiles').onchange = table
configure()
fireClock(draw)
function jump(t) {
  el('time').value=t
  el('time').dispatchEvent(new Event('input'))
}
for (const id of ['pass','cargo']) el(id).onchange = () => {
  configure()
  jump(el('time').value)
}
window.addEventListener('resize',()=>draw(+el('time').value))
function stock(t) {
  const traces = brigade.stock, after = traces[el('order').value]
  el('round').max = 14+after.length
  el('round').value=t
  const i = +el('round').value
  const row = i<15 ? traces.brigade[i] : after[i-15]
  el('step').value = i===15?'Reload':i+' / '+el('round').max
  el('stock').innerHTML = row.map((v,j)=>'<div class="'+(v?'full':'')+'">'+['Tank','A','B','C','Outlet'][j]+'<strong>'+v+'</strong></div>').join('')
  el('balance').textContent = row[0]+' stored + '+(30-row[0]-row[4])+' carried + '+row[4]+' delivered = 30 water.'
}
el('round').oninput = e=>stock(e.target.value)
el('save').onclick = ()=>stock(15)
el('settle').onclick = ()=>stock(el('round').max)
el('order').onchange = ()=>stock(100)
stock(15)
