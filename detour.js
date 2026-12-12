{
  const $ = id => document.getElementById(id)
  const ctx = document.querySelector('canvas').getContext('2d')
  ctx.scale(2,2)
  const time = $('time')
  const last = Math.max(walks.direct.length, walks.around.length)-1
  time.max = last
  const point = ([a,b]) => [68+a*31, 35+(17.5-b)*31]
  const tile = i => point([i%32+.5, Math.floor(i/32)+.5])
  const blue = '#79d2ff', warm = '#d2beb1', mint = '#9ce0d8'
  function dot([x,y],color,r) {
    ctx.fillStyle=color
    ctx.beginPath()
    ctx.arc(x,y,r,0,2*Math.PI)
    ctx.fill()
  }
  function text([x,y],msg,color,dx,dy) {
    ctx.font='bold 18px system-ui'
    ctx.lineJoin='round'
    ctx.lineWidth=6
    ctx.strokeStyle='#0b181e'
    ctx.strokeText(msg,x+dx,y+dy)
    ctx.fillStyle=color
    ctx.fillText(msg,x+dx,y+dy)
  }
  function trail(path,step,color,dash) {
    ctx.setLineDash(dash)
    for(const [end,opacity] of [[path.length-1,.3],[step,1]]) {
      ctx.globalAlpha=opacity
      ctx.beginPath()
      path.slice(0,end+1).forEach((p,i)=>i ? ctx.lineTo(...point(p)) : ctx.moveTo(...point(p)))
      ctx.strokeStyle=color
      ctx.lineWidth=4
      ctx.stroke()
    }
    ctx.globalAlpha=1
    ctx.setLineDash([])
  }
  function draw() {
    const i=time.valueAsNumber
    const burning=i>=walks.change
    ctx.clearRect(0,0,500,410)
    for(const t of walks.trees) dot(tile(t),'#28544a',8)
    trail(walks.direct,i,warm,[6,5])
    trail(walks.around,i,blue,[])
    const tank=point([-.5,17.5])
    dot(tank,mint,10)
    text(tank,'Tank',mint,18,6)
    text(point(walks.direct[0]),'Retreat',mint,14,0)
    if(burning) {
      dot(tile(walks.tile),'#fa7232',13)
      dot(tile(walks.tile),'#fff099',6)
      text(tile(walks.tile),'Second fire','#ff996c',-48,38)
      dot(tile(walks.via),mint,6)
      text(tile(walks.via),'Turn here',mint,21,-9)
    }
    dot(point(walks.direct[Math.min(i,walks.direct.length-1)]),warm,12)
    dot(point(walks.around[Math.min(i,walks.around.length-1)]),'#08171f',10)
    dot(point(walks.around[Math.min(i,walks.around.length-1)]),blue,7)
    const [state,detail] = i===last
      ? ['Both buckets returned','Both workers went back to logging. Neither poured water on the fire.']
      : i>=walks.around.length-1
      ? ['First bucket back','The blue route reached the tank two game ticks earlier.']
      : i>=walks.reached
      ? ['Around the flames','At the turning point the worker checked the remaining walk to the tank again.']
      : burning
      ? ['A tree ignites','Only the blue walk has a second fire. The dotted path shows where the worker went when this tree was safe.']
      : ['Time to retreat','The same worker position in both trials. The bucket is still full.']
    $('state').textContent=state
    $('event').textContent=detail
    $('elapsed').value=(i*.6).toFixed(1)+' s'
    time.setAttribute('aria-valuetext',$('elapsed').value)
  }
  let timer
  function seek(step) {
    clearInterval(timer)
    timer=null
    $('play').textContent='Play'
    time.value=step
    draw()
  }
  $('play').onclick=()=>{
    if(timer) return seek(time.valueAsNumber)
    seek(0)
    $('play').textContent='Pause'
    timer=setInterval(()=>{
      time.stepUp()
      if(time.valueAsNumber===last) seek(last)
      else draw()
    },350)
  }
  $('spark').onclick=()=>seek(walks.change)
  $('bend').onclick=()=>seek(walks.reached)
  $('end').onclick=()=>seek(last)
  time.oninput=()=>seek(time.valueAsNumber)
  seek(walks.reached)
}
