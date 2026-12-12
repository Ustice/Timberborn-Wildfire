{
  const find = id => document.getElementById(id)
  const {limits,cases,starts}=deliveryStudy
  const figures=[...document.querySelectorAll('figure')]
  const budgets=[find('a'),find('b')]
  const seconds=t=>(t*.6).toFixed(1)+' s'
  function trial(limit,start=+find('start').value) {
    if (!limit) return cases.dry
    const id = 2*(start*limits.length+limits.indexOf(limit)) + Number(find('method').value)
    return cases['plan'+id]
  }
  budgets.forEach((select,i)=>{
    for (const n of [0,...limits]) select.add(new Option(n+' water',n,false,n===i+1))
  })
  function state(run,t) {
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
    const water=run.arrivals[0]<t&&t<=run.lastWater
    return {active,lost,green,trees,water,arrived}
  }
  function draw(figure,{active,lost,green,trees,water,arrived}) {
    const ctx=figure.querySelector('canvas').getContext('2d')
    ctx.setTransform(2,0,0,2,0,0)
    ctx.clearRect(0,0,414,151)
    ctx.fillStyle=water?'#399ccd':'#193943'
    ctx.strokeStyle='#8acdeb'
    ctx.lineWidth=1
    ctx.fillRect(148,7,38,25)
    ctx.strokeRect(148,7,38,25)
    for(const {i,color,burning} of trees) {
      const x=11+13*(i%32),y=143-13*Math.floor(i/32)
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
  function render(t) {
    const pair=budgets.map(select=>trial(+select.value))
    const views=pair.map(run=>state(run,t))
    views.forEach((view,i)=>draw(figures[i],view))
    const alarm=starts[+find('start').value]
    const first=alarm+16
    const diff=views[0].lost-views[1].lost
    let status=pair.every(run=>!run.arrivals.length)?'Both plans leave the pond empty.':t<11?'The first flame appears at 6.6 s.':t<alarm?'The crew is waiting to leave.':
      t<first?'The first water can arrive at '+seconds(first)+'.':
      diff===0?'Both stands have lost the same number of pines.':
      'The '+(diff>0?'second':'first')+' plan has saved '+Math.abs(diff)+' more '+(Math.abs(diff)===1?'pine.':'pines.')
    if(t===800&&views.some(v=>v.active))status+=' Fire is still active. See the extended run below.'
    find('report').textContent=status
  }
  function update() {
    document.querySelector('tbody').innerHTML=limits.map(n=>'<tr><th>'+n+'</th>'+starts.map((_,index)=>{
      const run=trial(n,index)
      return '<td class="'+(run.lost>10?'late':'')+'">'+run.lost+(run.burning?'*':'')+'</td>'
    }).join('')+'</tr>').join('')
    find('time').dispatchEvent(new Event('input'))
  }
  find('first').onclick=()=>{
    find('time').value=starts[+find('start').value]+16
    update()
  }
  document.querySelectorAll('select').forEach(field=>field.onchange=update)
  fireClock(render)
  update()
}
