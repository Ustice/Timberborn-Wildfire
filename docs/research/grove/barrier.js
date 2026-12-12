"use strict";
const {trials, ticks, side, costs} = barrierStudy;
const curves = atob(barrierStudy.curves);
const byId = id => document.getElementById(id);
const slider = byId("time");
const figures = [...document.querySelectorAll("figure")];
const selectors = [byId("left"), byId("right")];
const names = {
  TightCorner:"Corner gap", Tight:"Closed ring", TightGate:"Side gap", Cross:"Four sides",
  Ring:"Wide ring", Gate:"Wide + gate", Corner:"Wide + corner", Line:"Short wall",
  "3-40":"No wall", "3-15":"Clear at 15", "3-5":"Clear at 5",
  "2-40":"Medium ash", "1-40":"Light ash", "0-40":"No ash",
};
const plural = (n,unit) => n+" "+unit+(n===1?"":"s");
const goods = {Log:"log",Plank:"plank",TreatedPlank:"treated plank",MetalBlock:"metal block"};
const palette = Array.from({length:256}, (_,i)=>{
  const t=Math.sqrt(i/255);
  return i ? 'hsl('+(269+20*t)+' '+(43+32*t)+'% '+(36+42*t)+'%)' : '#233e40';
});

function draw(figure, trial, tick) {
  const canvas = figure.querySelector("canvas"), ctx = canvas.getContext("2d");
  ctx.fillStyle = "#10232c";
  ctx.fillRect(0,0,544,544);
  let count=0;
  trial.columns.forEach((curve,i)=>{
    const level=curves.charCodeAt(curve*ticks+tick);
    if (level) count++;
    const x=i%side*32, y=(side-1-Math.floor(i/side))*32;
    ctx.fillStyle=palette[level];
    ctx.fillRect(x+1,y+1,30,30);
    if (trial.blocked.includes(i)) {
      ctx.fillStyle="#ffcf7c";
      ctx.fillRect(x+2,y+2,28,28);
      ctx.fillStyle="#724626";
      ctx.fillRect(x+10,y+10,12,12);
    }
  });
  const present=trial.strength>0 && tick<trial.cutoff;
  if (present) {
    ctx.save();
    ctx.translate(272,272);
    ctx.rotate(Math.PI/4);
    ctx.fillStyle="#fff";
    ctx.strokeStyle="#51273d";
    ctx.lineWidth=3;
    ctx.fillRect(-12,-12,24,24);
    ctx.strokeRect(-12,-12,24,24);
    ctx.restore();
  }
  const status=trial.strength ? (present ? "Ash present" : "Ash removed") : "No source";
  const label=plural(count,"tile");
  figure.querySelector("strong").textContent=label;
  figure.querySelector("span").textContent=status;
  figure.querySelector("p").textContent=plural(trial.blocked.length,"barrier")+" · Peak "+trial.peak;
  canvas.setAttribute("aria-label",label+" contaminated. "+status+".");
}

function update() {
  const tick=Number(slider.value);
  document.querySelector("output").textContent=tick+" · "+(tick*.6).toFixed(1)+" s";
  selectors.forEach((select,i)=>draw(figures[i],trials[select.value],tick));
}

function describe(trial) {
  if (!trial.peak) return "The soil stays clear.";
  return "Peak "+trial.peak+" at tick "+trial.peakAt+". Clear at "+trial.clear+".";
}

function bill(trial) {
  const count=trial.blocked.length;
  if (!count) return "No barriers.";
  return Object.entries(costs[byId("faction").value]).map(([id,n])=>plural(n*count,goods[id])).join(" and ")+".";
}

function compare() {
  const [left,right]=selectors.map(s=>trials[s.value]);
  byId("result").textContent="Left · "+describe(left)+" Right · "+describe(right);
  document.querySelector("#bill p").textContent="Left · "+bill(left)+" Right · "+bill(right);
  update();
}

let timer;
function stop() {
  clearInterval(timer);
  timer=undefined;
  byId("play").textContent="Play";
}
function preset(left,right,tick) {
  stop();
  selectors[0].value=left;
  selectors[1].value=right;
  slider.value=tick;
  compare();
}
for (const select of selectors) {
  for (const [key,name] of Object.entries(names)) select.add(new Option(name,key));
  select.onchange=()=>{stop();compare()};
}
byId("faction").onchange=compare;
slider.oninput=()=>{stop();update()};
byId("play").onclick=()=>{
  if (timer) return stop();
  if (slider.valueAsNumber>=Number(slider.max)) slider.value=0;
  timer=setInterval(()=>{
    slider.stepUp();
    update();
    if (slider.valueAsNumber>=Number(slider.max)) stop();
  },100);
  byId("play").textContent="Pause";
};
byId("gap").onclick=()=>preset("TightCorner","Tight",35);
byId("early").onclick=()=>preset("3-15","3-40",15);
byId("dose").onclick=()=>preset("1-40","3-40",40);
preset("TightCorner","Tight",35);
