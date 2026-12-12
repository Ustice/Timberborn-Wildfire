(() => {
  const get = id => document.getElementById(id)
  const canvas = document.querySelector("canvas")
  const pen = canvas.getContext("2d")
  const slider = get("time")
  const colors = {north:"#ffc479",south:"#97e4da"}
  const x = local => 30 + (local+4)*14
  const y = local => 362 - local*14
  let trial, tick, playback

  function marker(px,py,color,radius) {
    pen.fillStyle = color
    pen.beginPath()
    pen.arc(x(px),y(py),radius,0,Math.PI*2)
    pen.fill()
  }

  function label(px,py,caption,color,align="left") {
    pen.textAlign = align
    pen.fillStyle = color
    pen.font = "600 14px system-ui"
    pen.fillText(caption,x(px),y(py)+5)
  }

  function drawMap() {
    pen.setTransform(2,0,0,2,0,0)
    pen.fillStyle = "#0b181e"
    pen.fillRect(0,0,360,380)
    for(const tile of pines) {
      if(tile%32<19)marker(tile%32+.5,Math.floor(tile/32)+.5,"#18332d",5)
    }
    for (const [name,oy] of [["North flag",24],["South flag",16],["Tank",18]]) {
      pen.strokeStyle="#98adb9"
      pen.strokeRect(x(-.5)-6,y(oy)-6,12,12)
      label(3.2,oy,name,"#c3d5dd")
    }
    marker(14.5,3.5,tick<trial.alarm?"#a47e54":tick<trial.pour?"#ff8647":"#8ecfff",7)
    label(13.4,2,"First pine","#ffb682","right")
    label(-5,7,"Logging","#a0b7bf")
    for(const side of ["north","south"]){
      const path = trial[side]
      pen.beginPath()
      pen.lineWidth=2
      pen.strokeStyle=colors[side]
      for(let i=0;i<tick/4;i++) pen.lineTo(x(path[i][0]),y(path[i][1]))
      pen.stroke()
    }
    for(const side of ["north","south"]){
      const [px,py,wood] = trial[side][tick/4-1]
      // Position samples precede native transfers. Show the transfer
      // on its recorded tick while retaining the measured position.
      const water = trial.donor===side && tick>=trial.pickup && tick<trial.pour
      const responding = trial.donor===side && tick>=trial.accepted && tick<trial.home
      get(side).textContent = water ? "1 water" : responding ?
        tick<trial.pickup ? "To tank" : "Returning" : wood ? "2 logs" : "Empty hands"
      marker(px,py,"#0b181e",9)
      marker(px,py,colors[side],7)
      if(water || (wood && !responding)) marker(px,py,water?"#1674bc":"#8d4528",4)
    }
  }

  function show(step) {
    tick = Math.min(step,Number(slider.max))
    slider.value = String(tick)
    get("clock").textContent = (tick*.15).toFixed(1)+" s"
    const donor = trial.donor==="south"?"South":"North"
    const hauling = trial[trial.donor==="south"?"north":"south"][tick/4-1][2]===2
    get("note").textContent = hauling && tick>=trial.pickup && tick<trial.pour ?
      "Both workers are carrying goods. The northern lumberjack keeps both logs while the southern one takes water to the fire." :
      tick<trial.alarm ? "The lumberjacks are on ordinary duty." :
      tick<trial.accepted ? "The alarm is open. Neither worker has taken the job yet." :
      tick<trial.pickup ? donor+" flag answers. Follow the worker to the tank." :
      tick<trial.pour ? "One unit leaves the tank. The carrier slows down." :
      tick<trial.home ? "One bucket poured. The worker heads back to the same flag." :
      tick<slider.max ? "The worker is back. Two more pines are marked for cutting." :
      "Both workers have delivered two more logs to their own flags."
    drawMap()
    if(tick===Number(slider.max)) pause()
  }

  function pause() {
    clearInterval(playback)
    playback=null
    get("play").textContent="Play"
  }

  function choose(index) {
    pause()
    trial=trials[index]
    slider.max=String(trial.north.length*4)
    get("one").setAttribute("aria-pressed",index===0)
    get("two").setAttribute("aria-pressed",index===1)
    show(index===1 ? 140 : trial.accepted)
  }

  get("one").onclick=()=>choose(0)
  get("two").onclick=()=>choose(1)
  get("play").onclick=()=>{
    if(playback)return pause()
    if(tick===Number(slider.max))show(4)
    get("play").textContent="Pause"
    playback=setInterval(()=>show(tick+4),140)
  }
  slider.oninput=()=>{pause();show(Number(slider.value))}
  get("alarm").onclick=()=>{pause();show(trial.alarm)}
  get("pour").onclick=()=>{pause();show(trial.pour)}
  get("logs").onclick=()=>{pause();show(Number(slider.max))}
  choose(1)
})()
