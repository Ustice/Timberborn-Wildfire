{
  const slider = document.querySelector('#reserve')
  const choices = document.querySelectorAll('[data-floor]')
  function updateReserve() {
    const floor = Number(slider.value)
    const spend = 177 - floor >= 30
    document.querySelector('#protected').value = String(floor)
    document.querySelector('#allocation').textContent = spend
      ? 'Channel filled · 147 left in the tank · 31 pines survived.'
      : 'Water held back · 177 left in the tank · 12 pines survived.'
    for (const button of choices) button.setAttribute('aria-pressed', String(button.dataset.floor === slider.value))
  }
  for (const button of choices) button.addEventListener('click', () => {
    slider.value = button.dataset.floor
    updateReserve()
  })
  slider.addEventListener('input', updateReserve)
  updateReserve()
}
