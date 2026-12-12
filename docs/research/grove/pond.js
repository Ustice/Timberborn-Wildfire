{
  const pines=beyondData.runs.Fullnone
  const x=i=>11+13*(i%32), y=i=>151-13*Math.floor(i/32)
  const views=Array.from(document.querySelectorAll('.stand'))
  let mode=0
  const choices=Array.from(document.querySelectorAll('#springs button'))
  choices.forEach((button,i)=>button.onclick=()=>{
    mode=i
    choices.forEach((choice,j)=>choice.setAttribute('aria-pressed',i===j))
    document.querySelector('#time').dispatchEvent(new Event('input'))
  })
  function draw(t) {
    for (const [index,{roots,events,after}] of pondData[mode].entries()) {
      const moist=new Uint8Array(512), burn=new Uint8Array(512)
      for (const [tick,i,v] of roots) {
        if (tick>t) break
        moist[i]=v
      }
      for (const [tick,i,v] of events) {
        if (tick>t) break
        burn[i]=v
      }
      let reached=0,lost=0,active=0
      const pond=after<177&&t>0?'#409cc9':'#233943'
      const marks=[`<rect x="148" y="15" width="38" height="25" rx="4" fill="${pond}" stroke="#94cced"/>`]
      for(const [i,dead] of pines) {
        const gone=burn[i]&2
        if(!dead&&gone) lost++
        if(!dead&&!gone&&moist[i]) reached++
        if(burn[i]&4) active++
        const color=gone?'#ec7463':dead?'#5b6671':moist[i]?'#62dfab':'#d3a866'
        marks.push(`<circle cx="${x(i)}" cy="${y(i)}" r="4.6" fill="${color}"/>`)
        if(burn[i]&4) marks.push(`<path d="M${x(i)} ${y(i)-9}q-10 14 0 15q10-1 0-15" fill="#ffbd39" stroke="#aa370a" stroke-width="1.8"/>`)
      }
      marks.push(`<circle cx="${x(110)}" cy="${y(110)}" r="7" fill="none" stroke="#fff" stroke-width="1.4"/>`)
      const view=views[index]
      view.querySelector('svg').innerHTML=marks.join('')
      view.querySelector('p').textContent=`${reached} moist · ${active} burning · ${lost} lost`
    }
  }
  fireClock(draw)
}
