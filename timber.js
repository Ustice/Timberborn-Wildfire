{
  let river=0, salvageOnly=0
  function toggle(id,change) {
    const buttons=Array.from(document.querySelectorAll('#'+id+' button'))
    buttons.forEach((button,index)=>button.onclick=()=>{
      buttons.forEach((b,i)=>b.setAttribute('aria-pressed',i===index))
      change(index)
      draw()
    })
  }
  toggle('river',i=>river=i)
  toggle('harvest',i=>salvageOnly=i)

  function stand(card,index) {
    const lost=new Set(timberData.lost[2*river+index])
    const marks=[]
    let living=0, young=0, burned=0
    for(const [tile,mature] of timberData.trees) {
      const dead=lost.has(tile)
      if (mature && dead) burned++
      if (!dead && mature) living++
      if (!dead && !mature) young++
      const x=11+13*(tile%32),y=155-13*Math.floor(tile/32)
      const color=dead?(mature?'#ffa75f':'#df695f'):(mature?'#78dcb3':'#5d8895')
      const shape=dead?(mature?'M-2 5V-6L2-4V5Z':'M-3-3L3 3M-3 3L3-3'):
        (mature?'M0-7L5 3H1V6H-1V3H-5Z':'M0-4L3 3H-3Z')
      const style=dead&&!mature?'fill="none" stroke="'+color+'" stroke-width="1.7"':'fill="'+color+'"'
      marks.push('<path transform="translate('+x+' '+y+')" d="'+shape+'" '+style+
        ' opacity="'+(salvageOnly&&!dead?0.34:1)+'"/>')
    }
    const amount=burned+(salvageOnly?0:living*2)
    const svg=card.querySelector('svg')
    svg.innerHTML=marks.join('')
    const details=living+' mature and '+young+' young survive'
    svg.setAttribute('aria-label',details+'. '+burned+' mature pines burned.')
    card.querySelector('output').textContent=amount+(amount===1?' log':' logs')
    card.querySelector('p').textContent=details
    return {amount,young}
  }
  function draw() {
    const [fill,hold]=Array.from(document.querySelectorAll('main figure'),stand)
    const diff=Math.abs(fill.amount-hold.amount)
    const wood=diff+(diff===1?' log':' logs')
    const future=fill.young-hold.young
    document.querySelector('#result').textContent=salvageOnly?
      'Keeping the water increases salvage by '+wood+', because more mature trees died. The surviving trees stay standing.':
      'Filling the pond preserves '+wood+' of harvestable wood and '+(future?future+' more saplings.':'the same number of saplings.')
  }
  draw()
}
