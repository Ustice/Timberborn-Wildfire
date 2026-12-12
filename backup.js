(() => {
  const el = id => document.getElementById(id)
  const seconds = tick => (tick * .15).toFixed(1) + " s"
  const files = {on:"backup-on.jpg", off:"backup-off.jpg", back:"backup-return.jpg", out:"backup-trip.jpg"}
  let sending = true
  let showTrip = false
  function draw(){
    const run = sending ? response.send : response.hold
    const [first,second] = run.donors
    el("on").setAttribute("aria-pressed",sending)
    el("off").setAttribute("aria-pressed",!sending)
    const spent = run.transactions.reduce((sum,[,before,after])=>sum+before-after,0)
    el("alive").textContent = 120-run.losses.length
    el("lost").textContent = run.losses.length
    el("spent").textContent = spent
    const scene = showTrip ? (sending ? "out" : "back") : (sending ? "on" : "off")
    el("full").href = el("scene").src = files[scene]
    const caption = showTrip ? (sending ? second+" worker taking water to the fire." :
      first+" worker taking unused water back to the tank.") :
      "After eight game minutes. Tap for the full view."
    el("scene").alt = caption+" "+run.losses.length+" pines lost in this trial."
    el("caption").textContent = caption
    el("flip").textContent = showTrip ? "See the result" : "See the trip"
    el("decision").textContent = sending ?
      "The "+first.toLowerCase()+" flag’s worker returned the water at "+seconds(run.transactions[1][0])+
      ". The "+second.toLowerCase()+" flag took over. Its worker poured at "+seconds(run.pour)+"." :
      "The "+first.toLowerCase()+" flag’s worker returned the water at "+seconds(run.transactions[1][0])+
      ". No one else set out. The fire spread down the valley."
    el("ledger").replaceChildren()
    run.transactions.forEach(([tick,before,after],i)=>{
      const tr = document.createElement("tr")
      const action = [first+" takes 1",first+" returns 1",second+" takes 1"][i]
      for(const text of [seconds(tick),before+" → "+after,action]){
        const td=document.createElement("td")
        td.textContent=text
        tr.append(td)
      }
      el("ledger").append(tr)
    })
    el("bill").textContent=sending ?
      "Two withdrawals and one return cost the settlement one unit of water." :
      "The tank got the full unit back. Firefighting cost no water."
  }
  el("proof").textContent="The recorded winds matched, as did all "+response.matched.toLocaleString("en-US")+
    " tree readings before water reached the pine. Native worker schedules can vary, even in copies of the same settlement."
  el("on").onclick=()=>{sending=true; draw()}
  el("off").onclick=()=>{sending=false; draw()}
  el("flip").onclick=()=>{showTrip=!showTrip; draw()}
  draw()
})()
