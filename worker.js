{
  const $=id=>document.getElementById(id)
  const canvas=document.querySelector('canvas'), ctx=canvas.getContext('2d')
  const options=[...document.querySelectorAll('#switch button')]
  const clock=$('time')
  const mint='#acf1d8', blue='#76caff', gold='#ffc578', text='#e5efed'
  const x=v=>(v+12)*14,y=v=>436-v*14
  const dot=(a,b,r,c)=>{
    ctx.fillStyle=c
    ctx.beginPath()
    ctx.arc(x(a),y(b),r,0,2*Math.PI)
    ctx.fill()
  }
  let data,fire,timer
  ctx.scale(2,2)
  function caption(t) {
    if(!fire) return t>=data.end?'One log at the flag':t>=data.pickup?'Carrying one log':t>=270?'At the burned pine':'Before pickup'
    if(t>=data.delivered) return 'Two logs at the flag'
    if(t>=data.resumed) return 'Carrying two logs'
    if(t>=data.mark) return 'A healthy pine is marked'
    if(t>=data.home) return 'Back at the flag'
    if(t>=data.pour) return 'Water poured · returning'
    if(t>=data.pickup) return 'Carrying one water'
    if(t>=data.accepted) return 'Alarm accepted'
    return 'Waiting for the worker'
  }
  function draw(){
    const i=clock.valueAsNumber, [t,a,b]=data.path[i]
    $('clock').value=((t-(fire?data.alarm:0))*(fire ? .15 : .6)).toFixed(1)+' s'
    $('status').textContent=caption(t)
    ctx.clearRect(0,0,420,420)
    for (const [cx,cy,dead] of workerPaths.trees) dot(cx+.5,cy+.5,4,dead?'#303e41':'#235148')
    const color=at=>fire&&at>data.pickup&&at<=data.pour?blue:at>=(fire?data.resumed:data.pickup)?gold:'#759b9f'
    for(let j=1;j<data.path.length;j++){
      const [,px,py]=data.path[j-1], [at,qx,qy]=data.path[j]
      ctx.lineWidth=j<=i?3.5:1.6
      ctx.strokeStyle=j<=i?color(at):'#32424e'
      ctx.beginPath();ctx.moveTo(x(px),y(py));ctx.lineTo(x(qx),y(qy));ctx.stroke()
    }
    function label(u,v,name,c,dx,dy){
      dot(u,v,6,c)
      ctx.font='bold 15px system-ui'
      ctx.lineWidth=5;ctx.strokeStyle='#0b181e';ctx.lineJoin='round'
      ctx.strokeText(name,x(u)+dx,y(v)+dy)
      ctx.fillStyle=c;ctx.fillText(name,x(u)+dx,y(v)+dy)
    }
    if(fire){
      label(-.5,17.5,'Tank',blue,-50,3)
      if(t>=data.mark) label(-2.5,11.5,'Healthy pine',gold,-107,6)
    }
    label(-.5,15.5,'Flag',mint,12,4)
    label(14.5,3.5,fire?'First pine':'Burned pine',fire?'#ff9268':gold,-90,-11)
    dot(a,b,10,'#08171f');dot(a,b,7,text);dot(a,b,4,color(t))
  }
  function stop(){clearInterval(timer);timer=null;$('play').textContent='Play'}
  function seek(value){stop();clock.value=data.path.findIndex(p=>p[0]>=value);draw()}
  function choose(first){
    fire=first;data=first?workerPaths.fire:workerPaths.wood
    options.forEach((button,i)=>button.setAttribute('aria-pressed',first===(i===0)))
    clock.max=data.path.length-1
    $('pickup').hidden=!first;$('pour').hidden=!first
    $('note').textContent=first?'Time from the alarm. Blue tracks the full bucket and gold tracks the two logs.':'Time from the cutting order. This separate trial starts after reloading the burned forest.'
    seek(data.path[0][0])
  }
  options.forEach((o,i)=>o.onclick=()=>choose(i===0))
  $('pickup').onclick=()=>seek(data.pickup)
  $('pour').onclick=()=>seek(data.pour)
  $('logs').onclick=()=>seek(fire?data.resumed:data.pickup)
  $('end').onclick=()=>seek(data.path.at(-1)[0])
  clock.oninput=()=>{stop();draw()}
  $('play').onclick=()=>{
    if(timer){stop();return}
    if(+clock.value===+clock.max) clock.value=0
    $('play').textContent='Pause'
    timer=setInterval(()=>{
      clock.value=+clock.value+1
      draw()
      if(+clock.value===+clock.max)stop()
    },60)
  }
  const clip=document.querySelector('video')
  for(const button of document.querySelectorAll('[data-event]')){
    button.onclick=()=>{
      stop()
      clip.currentTime=Number(button.dataset.event)
      clip.play().catch(()=>{})
    }
  }
  $('switch').addEventListener('click',()=>clip.pause())
  $('play').addEventListener('click',()=>clip.pause())
  choose(true)
}
