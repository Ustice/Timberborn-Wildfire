function pondState(run,t) {
  const wet=new Set(), burn=new Map()
  for(const [at,i,on] of run.roots) {
    if(at>t)break
    if(on)wet.add(i)
    else wet.delete(i)
  }
  for(const [at,i,bits] of run.events) {
    if(at+10>t)break
    burn.set(i,bits)
  }
  let active=0, lost=0, green=0
  const trees=beyondData.runs.Fullnone.map(([i,dead])=>{
    const flag=burn.get(i)||0
    if(!dead) {
      if(flag&2)lost++
      else if(wet.has(i))green++
    }
    if(flag&4)active++
    const color=dead?'#62747f':flag&2?'#ec7664':wet.has(i)?'#76e2b8':'#dcb97a'
    return {i,color,burning:flag&4}
  })
  const arrived=run.arrivals.filter(at=>at<=t).length
  let water=run.arrivals[0]<t&&t<=run.lastWater?63:0
  for(const [at,mask] of run.pond||[]) {
    if(at>t)break
    water=mask
  }
  let surface
  if(run.spread){
    surface=new Set()
    for(const [at,i,on] of run.spread){
      if(at>t)break
      if(on)surface.add(i)
      else surface.delete(i)
    }
  }
  return {active,lost,green,trees,water,arrived,surface}
}
function drawStand(figure,{active,lost,green,trees,water,arrived,surface},outlet=-1) {
  const ctx=figure.querySelector('canvas').getContext('2d')
  ctx.setTransform(2,0,0,2,0,0)
  const h=ctx.canvas.height/2
  ctx.clearRect(0,0,414,h)
  if(surface){
    ctx.fillStyle='#2f93bf'
    for(const i of surface)ctx.fillRect(5+13*(i%32),h-14-13*Math.floor(i/32),12,12)
  }else for(let i=0;i<6;i++){
    const x=148+i%3*13,y=h-151+(i<3?20:7)
    ctx.fillStyle=water&(1<<i)?'#399ccd':'#193943'
    ctx.fillRect(x,y,12,12)
    ctx.strokeStyle=i===outlet?'#ffd18c':'#8acdeb'
    ctx.lineWidth=i===outlet?2:0.7
    ctx.strokeRect(x,y,12,12)
  }
  for(const {i,color,burning} of trees) {
    const x=11+13*(i%32),y=h-8-13*Math.floor(i/32)
    ctx.beginPath()
    ctx.arc(x,y,4.8,0,2*Math.PI)
    ctx.fillStyle=color
    ctx.fill()
    if(burning) {
      ctx.beginPath()
      ctx.moveTo(x,y-10)
      ctx.bezierCurveTo(x-18,y+12,x+14,y+9,x,y-10)
      ctx.fillStyle='#ffca54'
      ctx.fill()
      ctx.lineWidth=1.8
      ctx.strokeStyle='#b34423'
      ctx.stroke()
    }
    if(i===110) {
      ctx.beginPath()
      ctx.arc(x,y,7.4,0,2*Math.PI)
      ctx.strokeStyle='#fff'
      ctx.lineWidth=1.4
      ctx.stroke()
    }
  }
  figure.querySelector('strong').textContent=lost+' lost'
  figure.querySelector('p').textContent=arrived+' delivered · '+green+' moist · '+active+' burning'
}
