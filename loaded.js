{
  const $ = id => document.getElementById(id)
  const chart = document.querySelector('canvas').getContext('2d')
  chart.scale(2,2)
  const time = $('time')
  const end = drift.length-1
  const peak = drift.reduce((best,p,i)=>p[1]>drift[best][1] ? i : best,0)
  const pour = drift.findIndex(([step])=>step===280)
  time.max = end
  const x = i => 53 + 417*i/end
  const y = d => 152 - d*210
  const clock = i => (drift[i][0]*.15).toFixed(1)+' s'
  function draw(i) {
    time.value = i
    time.setAttribute('aria-valuetext',clock(i))
    const gap = drift[i][1]
    $('when').textContent = clock(i)
    $('gap').value = gap>0 && gap<.001 ? 'Under 0.001 tiles' : gap.toFixed(3)+' tiles apart'
    $('note').textContent = i===0 ? 'Both walks start at the same saved point.' :
      i<pour ? 'The bucket is still full. The tank has already supplied its one unit.' :
      i===pour ? 'Both workers pour at the same moment, beside the same tree.' :
      i===end ? 'Both workers are back at the flag. The trip is complete.' :
      'The worker is heading back to the lumberjack flag.'
    chart.clearRect(0,0,500,198)
    chart.font='18px system-ui'
    chart.lineWidth=1
    chart.strokeStyle='#315059'
    chart.fillStyle='#b6cdd0'
    for (const d of [0,.3,.6]) {
      chart.beginPath()
      chart.moveTo(x(0),y(d)); chart.lineTo(x(end),y(d)); chart.stroke()
      chart.fillText(d.toFixed(1),9,y(d)+5)
    }
    for (const j of [0,pour,end]) chart.fillText(clock(j),x(j)-25,183)
    chart.beginPath()
    chart.strokeStyle='#78dcc9'
    chart.lineWidth=4
    drift.forEach(([,d],j)=>j ? chart.lineTo(x(j),y(d)) : chart.moveTo(x(j),y(d)))
    chart.stroke()
    chart.beginPath()
    chart.lineWidth=2
    chart.strokeStyle='#f6be72'
    chart.moveTo(x(i),18);chart.lineTo(x(i),159);chart.stroke()
    chart.fillStyle='#ffd295'
    chart.beginPath()
    chart.arc(x(i),y(gap),7,0,2*Math.PI)
    chart.fill()
  }
  time.oninput=()=>draw(time.valueAsNumber)
  $('peak').onclick=()=>draw(peak)
  $('pour').onclick=()=>draw(pour)
  $('home').onclick=()=>draw(end)
  draw(peak)
}
