{
  const trial = document.querySelector('#containment')
  const time = trial.querySelector('input')
  const maps = Object.entries({dry:'Dry', open:'Open ground', channel:'Channel'}).map(([key, label]) => {
    const figure = document.createElement('figure')
    const title = document.createElement('figcaption')
    figure.append(title)
    const draw = pineMap(figure, groveDeaths[key], key !== 'dry')
    trial.querySelector('.stands').append(figure)
    return seconds => {
      const alive = draw(seconds * 40)
      title.textContent = label + ' · ' + alive + ' alive'
    }
  })
  function showSurvivors() {
    const seconds = Number(time.value)
    trial.querySelector('output').value = seconds.toFixed(1) + ' s'
    maps.forEach(draw => draw(seconds))
  }
  time.addEventListener('input', showSurvivors)
  showSurvivors()
}
