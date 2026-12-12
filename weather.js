{
  const slider = document.querySelector('#startTime')
  const choices = document.querySelectorAll('[data-start]')
  const x = seconds => (14 + 322*seconds/300).toFixed(2)
  function forecast() {
    const start = Number(slider.value)
    const [ignited, dead, fires] = weatherData.windows[start/30]
    document.querySelector('#weatherStart').value = start + ' s'
    for (const button of choices) button.setAttribute('aria-pressed', String(button.dataset.start === slider.value))
    document.querySelector('#weatherResult').textContent =
      ignited+' ignited · '+dead+' dead · '+fires.at(-1)+' still burning at 300 s'
    let flow = ''
    for (const [i, [t,u,v]] of weatherData.flow.entries()) {
      const end = weatherData.flow[i+1]?.[0] ?? 720
      if (t >= start+300 || end <= start) continue
      flow += (flow ? 'V' : 'M14 ') + (70 - 70*Math.hypot(u,v)).toFixed(2)
      flow += 'H'+x(Math.min(300,end-start))
    }
    document.querySelector('#windProfile').setAttribute('d', flow)
    document.querySelector('#fireProfile').setAttribute('d',
      'M14 170'+fires.map((n,i)=>'H'+x((i+1)*.6)+'V'+(170-3*n)).join(''))
  }
  for (const button of choices) button.addEventListener('click', () => {
    slider.value = button.dataset.start
    forecast()
  })
  slider.addEventListener('input',forecast)
  forecast()
}
