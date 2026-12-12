{
  const $=id=>document.getElementById(id)
  const plans=['none','east','north']
  let choice=2, delay=5
  const time=$('time')
  const follow=$('follow')
  const end=document.querySelector('[data-t="790"]')
  const pos=i=>[11+13*(i%32),146-13*Math.floor(i/32)]
  const trees=beyondData.runs.Fullnone
  const map=document.querySelector('svg')
  const ring=i=>{
    const [x,y]=pos(i)
    return `<circle cx="${x}" cy="${y}" r="6" fill="none" stroke="#ffe5a5" stroke-width="1.4"/>`
  }
  const fire=(x,y)=>`<path d="M${x} ${y-9}q-9 13 0 14q9-1 0-14" fill="#ff993d" stroke="#612c13" stroke-width=".8"/><circle cx="${x}" cy="${y+1}" r="2.6" fill="#ffec92"/>`
  const cut=i=>{
    const [x,y]=pos(i)
    return `<path d="M${x-4} ${y-4}l8 8m0-8l-8 8" stroke="#fff" stroke-width="2"/>`
  }
  function show(t) {
    const state=new Uint8Array(512)
    const run=burnData[delay][plans[choice]]
    const events=t>790?run.events.concat(burnData[5].continued):run.events
    for(const [step,i,flag] of events) {
      if(step>t) break
      state[i]=flag
    }
    let lost=0,active=0,old=0
    const removed=[null,111,142][choice]
    const elements=trees.map(([i,dead])=>{
      if(i===removed) return cut(i)
      const [x,y]=pos(i)
      const gone=state[i]&2
      if(gone && dead) old++
      if(gone && !dead) lost++
      const color=dead?(gone?'#4a4542':'#868780'):gone?'#e76758':state[i]&1?'#adcf78':'#7ad19e'
      if(state[i]&4) {
        active++
        return fire(x,y)
      }
      return `<circle cx="${x}" cy="${y}" r="4.7" fill="${color}"/>`
    })
    map.innerHTML=elements.join('')+ring(110)
    $('living').textContent=120-lost-Number(Boolean(removed))
    $('lost').textContent=lost
    $('active').textContent=active
    const stop=t===790&&active>0?'Fire still active at cutoff. ':''
    const note=old ? `${old} previously dead pines burned out too.` : 'The ring marks the first pine.'
    $('foot').textContent=t>790?'After reload · holding the last recorded wind. '+note:stop+note
    follow.hidden=choice!==2||delay!==5||time.max!=='790'||t!==790
  }
  follow.onclick=()=>{
    end.dataset.t=time.max=burnData[5].continued.at(-1)[0]
    time.dispatchEvent(new Event('input'))
    $('play').click()
  }
  function select() {
    end.dataset.t=time.max=790
    for(const [name,value] of [['choices',choice],['timing',delay]]) {
      Array.from($(name).children).forEach((button,i)=>button.setAttribute('aria-pressed',i===value))
    }
    $('weather').textContent=`Moisture at spark ${burnData[delay].moisture.toFixed(3)}. The eastward wind strengthens ${(85.2-delay*6).toFixed(1)} seconds later.`
    $('time').dispatchEvent(new Event('input'))
  }
  Array.from($('choices').children).forEach((b,i)=>b.onclick=()=>{choice=i;select()})
  Array.from($('timing').children).forEach((b,i)=>b.onclick=()=>{delay=i;select()})
  fireClock(show)
  select()
}
