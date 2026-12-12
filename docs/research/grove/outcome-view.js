(() => {
  const byId = id => document.getElementById(id)
  const start = byId('openAt'), time = byId('moment')
  const canvas = byId('forest'), ctx = canvas.getContext('2d')
  const symbol = new Path2D('M0 -25 L12 -5 L7 -5 L17 12 L-17 12 L-7 -5 L-12 -5 Z')
  const colors = {P:'#77ce9e', S:'#e5ad66', F:'#ff6943', X:'#819099'}
  let timer, marked=false
  function tree([index, initial], code) {
    ctx.save()
    ctx.translate((index%14)*60+30, Math.floor(index/14)*60+32)
    const scale = .44 + .56*Math.sqrt(initial/14)
    ctx.scale(scale,scale)
    ctx.fillStyle = colors[code]
    ctx.fillRect(-3,9,6,12)
    if (code==='X') ctx.fillRect(-10,7,20,7)
    else ctx.fill(symbol)
    if (code==='F') {
      ctx.fillStyle='#ffe073'
      ctx.beginPath()
      ctx.arc(0,1,7,0,Math.PI*2)
      ctx.fill()
    }
    ctx.restore()
  }
  function draw() {
    const s = Number(start.value), t = Number(time.value)
    const [codes,lost] = outcomes.trials[s][t]
    ctx.clearRect(0,0,840,360)
    const wet = s>=0 && t>=s && t<s+12
    if (s>=0) {
      ctx.fillStyle=wet?'#176d9f':'#203642'
      ctx.fillRect(360,0,60,360)
    }
    outcomes.trees.forEach((tile,i)=>tree(tile,codes[i]))
    if (marked) {
      ctx.strokeStyle='#f6effa'
      ctx.lineWidth=3
      ctx.strokeRect(601,61,58,118)
    }
    const count = c => codes.split(c).length-1
    byId('timeLabel').textContent=t+' s'
    byId('water').textContent=s<0?'Dry':wet?'Flooded':t<s?'Waiting':'Drained'
    byId('report').textContent=count('P')+' intact · '+count('F')+' burning · '+count('S')+' scorched · '+count('X')+' spent'
    const saved=outcomes.trials[-1][t][1]-lost
    byId('spent').textContent=lost.toFixed(1)+' fuel consumed'+(s<0?'': ' · '+Math.abs(saved).toFixed(1)+(saved<0?' more':' less')+' than dry')
  }
  function pause() {
    clearInterval(timer)
    timer=null
    byId('toggle').textContent='Play'
  }
  byId('toggle').onclick=()=>{
    if(timer){pause();return}
    if(time.value==='120')time.value=0
    draw()
    byId('toggle').textContent='Pause'
    timer=setInterval(()=>{
      time.stepUp()
      draw()
      if(time.value==='120')pause()
    },200)
  }
  function jump(schedule, second) {
    pause()
    marked=true
    start.value=schedule
    time.value=second
    draw()
    canvas.scrollIntoView({block:'center'})
  }
  byId('dryPair').onclick=()=>jump(-1,37)
  byId('wetPair').onclick=()=>jump(8,45)
  start.onchange=()=>{marked=false;draw()}
  time.oninput=()=>{pause();draw()}
  byId('end').onclick=()=>{pause();time.value=120;draw()}
  draw()
})()
