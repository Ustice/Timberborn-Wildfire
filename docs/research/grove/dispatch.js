{
  const $ = id => document.getElementById(id)
  const canvas = document.querySelector('canvas')
  const ctx = canvas.getContext('2d')
  ctx.scale(2, 2)
  const clock = $('time')
  const buttons = [...$('choice').children]
  const blue = '#79d2ff', gold = '#ffca80', mint = '#9ce0d8', rust = '#ff956e'
  const x = a => 126 + a * 15.5, y = b => 458 - b * 15.5
  let data, timer, back, retreat

  function dot(a, b, color, radius) {
    ctx.fillStyle = color
    ctx.beginPath()
    ctx.arc(x(a), y(b), radius, 0, Math.PI * 2)
    ctx.fill()
  }

  function label(a, b, text, color, dx, dy) {
    dot(a, b, color, 6)
    ctx.font = 'bold 16px system-ui'
    ctx.strokeStyle = '#0b181e'
    ctx.lineWidth = 6
    ctx.lineJoin = 'round'
    ctx.strokeText(text, x(a) + dx, y(b) + dy)
    ctx.fillStyle = color
    ctx.fillText(text, x(a) + dx, y(b) + dy)
  }

  function describe(t, count) {
    if (t > data.delivered) return [count + (count === 1 ? ' pine lost' : ' pines lost'),
      'The worker is off duty for the fire. The rest of the forest trial plays at higher speed.']
    if (t >= data.resumed) return [t === data.delivered ? 'Two logs delivered' : 'Carrying two logs',
      'The same worker cut a healthy pine outside the fire area and brought the logs to the flag.']
    if (t > data.mark) return ['On ordinary duty', 'The lumberjack flag is back in charge. The trial has marked a healthy pine for cutting.']
    if (t >= data.home) return ['Back at the flag', 'The flag gets its worker back. The trial marks a healthy tree for cutting.']
    if (back && t >= data.returned) return ['Water returned', 'The tank went from '+data.before+' to '+data.restored+'. The bucket is empty.']
    if (!back && t >= data.pour) return ['Water poured', 'The worker pours from beside the pine. The game moves the water over the terrain.']
    if (retreat && t >= data.turn) return ['Fire at the pouring spot', 'The worker sees the chosen spot ignite and carries the unused water back.']
    if (back && t >= data.turn) return ['Turning back', 'The test recalls the worker 7.2 game seconds after pickup. The bucket stays full.']
    if (t >= data.pickup) return ['Carrying water', 'Pickup took the tank from '+data.stock+' to '+data.after+'. The loaded walk is slower.']
    if (retreat && t > data.accepted) return ['Waiting at the tank', 'The test delays pickup so the fire has time to spread. The worker is still empty-handed.']
    if (t >= data.accepted) return ['Heading to the tank', 'The worker accepts the alarm. The selected tank has enough spare water.']
    return ['Waiting for a worker', 'A pine is burning. The flag waits until a worker can take the job.']
  }

  function draw() {
    const t = clock.valueAsNumber
    const lost = new Set(data.losses.filter(([step]) => step <= t).map(([,tile]) => tile))
    const [state, caption] = describe(t, lost.size)
    $('elapsed').value = ((t-data.alarm)*.15).toFixed(1)+' s'
    $('state').textContent = state
    $('caption').textContent = caption
    ctx.clearRect(0, 0, 500, 465)
    for (const tile of dispatchPaths.trees)
      dot(tile%32+.5, Math.floor(tile/32)+.5, lost.has(tile) ? rust : '#336858', 5)
    for (const [tile, start, end] of data.flames) {
      if (t < start || t > end) continue
      dot(tile%32+.5, Math.floor(tile/32)+.5, '#fa7232', 7)
      dot(tile%32+.5, Math.floor(tile/32)+.5, '#fff099', 3)
    }
    const color = step => step > data.pickup && step <= (data.returned ?? data.pour)
      ? blue : step >= data.resumed ? gold : '#83a2a7'
    for (let i=1; i<data.path.length; i++) {
      const [,a,b] = data.path[i-1], [step,c,d] = data.path[i]
      ctx.lineWidth = step <= t ? 4 : 1.5
      ctx.strokeStyle = step <= t ? color(step) : '#47626b'
      ctx.beginPath()
      ctx.moveTo(x(a), y(b))
      ctx.lineTo(x(c), y(d))
      ctx.stroke()
    }
    label(-.5, 17.5, 'Tank', blue, 12, 4)
    label(-2.5, 17.5, 'Small', '#91a8b5', -55, 4)
    label(-.5, 15.5, 'Flag', mint, -48, 6)
    if (retreat && t >= data.pickup && t <= data.returned) {
      ctx.strokeStyle = '#c1f9ec'
      ctx.lineWidth = 2
      ctx.strokeRect(x(14.5)-9, y(4.5)-9, 18, 18)
      ctx.fillStyle = mint
      ctx.font = 'bold 16px system-ui'
      ctx.strokeStyle = '#0b181e'
      ctx.lineWidth = 5
      ctx.strokeText('Pouring spot', x(14.5)+14, y(4.5)-12)
      ctx.fillText('Pouring spot', x(14.5)+14, y(4.5)-12)
    }
    if (t >= data.mark) label(-2.5, 11.5, 'Pine', gold, -49, 6)
    if (back && t >= data.turn) {
      const [,a,b] = data.path[(data.turn-data.accepted)/4]
      label(a, b, retreat ? 'Turn' : 'Recall', blue, -54, -8)
    }
    if (t >= data.accepted && t <= data.delivered) {
      const [,a,b] = data.path[(t-data.accepted)/4]
      dot(a, b, '#07151e', 11)
      dot(a, b, '#f0f6f4', 8)
      dot(a, b, color(t), 5)
    }
  }
  function pause() {
    clearInterval(timer)
    timer = null
    $('play').textContent = 'Play'
  }
  function seek(step) {
    pause()
    clock.value = step
    draw()
  }
  function select(index) {
    data = dispatchPaths[buttons[index].dataset.trip]
    retreat = data === dispatchPaths.retreat
    back = data.returned !== undefined
    buttons.forEach((b,i) => b.setAttribute('aria-pressed', String(i === index)))
    clock.min = data.alarm
    clock.max = 3200
    clock.step = 4
    $('turn').textContent = retreat ? 'Retreat' : back ? 'Recall' : 'Pickup'
    $('unload').textContent = back ? 'Refill' : 'Pour'
    $('depart').hidden = !retreat
    seek(data.turn ?? data.pour)
  }
  buttons.forEach((b,i) => b.onclick = () => select(i))
  clock.oninput = () => seek(clock.valueAsNumber)
  $('depart').onclick = () => seek(data.pickup)
  $('turn').onclick = () => seek(data.turn ?? data.pickup)
  $('unload').onclick = () => seek(data.returned ?? data.pour)
  $('logs').onclick = () => seek(data.resumed)
  $('end').onclick = () => seek(3200)
  $('play').onclick = () => {
    if (timer) return pause()
    if (clock.valueAsNumber === 3200) seek(data.alarm)
    $('play').textContent = 'Pause'
    timer = setInterval(() => {
      const t = clock.valueAsNumber
      const waiting = retreat && t >= data.accepted && t < data.pickup - 32
      clock.stepUp(waiting || t >= data.delivered ? 8 : 1)
      draw()
      if (clock.valueAsNumber === 3200) pause()
    }, 65)
  }
  select(0)
}
