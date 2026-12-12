{
  const scenes = {
    plan: ['Plan view with six cyan crosses through the grove',
      'The game waits while you choose a site and a release rule. Tap the picture to enlarge it.'],
    release: ['Fire approaching the channel with water just released',
      'I switched to manual and released at 15 seconds. The panel shows one tile of water and an empty reserve.'],
    aftermath: ['The grove after the early release drained away',
      'At 120 seconds, nine pines survived the manual trial. The other 50 died in the game.']
  }
  const buttons = document.querySelectorAll('[data-scene]')
  for (const button of buttons) {
    button.addEventListener('click', () => {
      const key = button.dataset.scene
      const [alt, note] = scenes[key]
      const image = document.querySelector('#trialScene')
      image.alt = alt
      image.src = 'response-' + key + '.jpg'
      document.querySelector('#fullScene').href = image.src
      document.querySelector('#sceneNote').textContent = note
      for (const item of buttons) item.setAttribute('aria-pressed', String(item === button))
    })
  }
}
