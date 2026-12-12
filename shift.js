{
  const root = document.querySelector('#shift')
  const slider = root.querySelector('input')
  const time = root.querySelector('output')
  const plans = root.querySelectorAll('tbody tr')
  slider.max = windShifts.length - 1

  function select() {
    const [tick, ...outcomes] = windShifts[slider.valueAsNumber]
    const label = (tick * .6).toFixed(1) + ' s'
    time.value = label
    slider.setAttribute('aria-valuetext', label)
    plans.forEach((row, i) => {
      const [lost, burning] = outcomes[i]
      const difference = outcomes[0][0] - lost
      row.cells[1].textContent = lost
      row.cells[2].textContent = burning
      row.cells[3].classList.toggle('full', difference < 0)
      row.cells[3].textContent = i === 0 ? '—' : difference === 0 ? 'Same' :
        Math.abs(difference) + (difference > 0 ? ' fewer' : ' more')
    })
  }

  slider.addEventListener('input', select)
  root.querySelectorAll('button').forEach(button => {
    button.addEventListener('click', () => {
      slider.value = windShifts.findIndex(([t]) => t === Number(button.dataset.shift))
      select()
    })
  })
  root.querySelector('[data-shift="367"]').click()
}
