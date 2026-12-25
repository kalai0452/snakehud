// Page side only: canvas, mouse, keys and panel. The snake runs in C# (SnakeWeb, built from the desktop's own files).
import { dotnet } from './_framework/dotnet.js';

const $ = id => document.getElementById(id);
const canvas = $("c"), g = canvas.getContext("2d");
const sprite = document.createElement("canvas"), sg = sprite.getContext("2d");
const scratch = document.createElement("canvas"), tg = scratch.getContext("2d", { willReadFrequently: true });
const SESSIONS = ["Web app", "API tests", "Docs"];
const font = em => `600 ${em}px Bahnschrift, "Roboto Condensed", "Arial Narrow", sans-serif`;
let dpr = 1, box = null, image = null, zoom = 1;
// a small screen gets a wider stage drawn smaller, so the snake is not cut off
const stage = () => { zoom = Math.min(1, innerWidth / 900); return [innerWidth / zoom, innerHeight / zoom, dpr * zoom]; };

const imports = {
  measure: (text, em) => { tg.font = font(em); return tg.measureText(text).width; },
  mask: (text, em, w, h, x, baseline) => {
    scratch.width = w; scratch.height = h;
    tg.font = font(em); tg.fillStyle = "#fff"; tg.fillText(text, x, baseline);
    const d = tg.getImageData(0, 0, w, h).data, a = new Array(w * h);
    for (let i = 0; i < w * h; i++) a[i] = d[i * 4 + 3];
    return a;
  },
  present: (view, x, y, w, h) => {
    box = w ? { x, y, w, h } : null;
    if (!box) return;
    if (!image || image.width !== w || image.height !== h) { image = sg.createImageData(w, h); sprite.width = w; sprite.height = h; }
    view.copyTo(new Uint8Array(image.data.buffer));
    sg.putImageData(image, 0, 0);
  },
};

function fail(err){ console.error(err); const l = $("load"); l.style.display = "grid"; l.textContent = "The snake could not start: " + (err.message || err); }

try {
  const { setModuleImports, getAssemblyExports, getConfig, runMain } = await dotnet.create();
  setModuleImports("main", imports);
  await runMain();
  const api = (await getAssemblyExports(getConfig().mainAssemblyName)).SnakeHud.Api;
  const fly = await fetch("./fly.txt").then(r => { if (!r.ok) throw new Error("fly.txt " + r.status); return r.text(); });
  await document.fonts.ready;

  function fit(){
    dpr = Math.min(2, devicePixelRatio || 1);
    canvas.width = innerWidth * dpr; canvas.height = innerHeight * dpr;
    canvas.style.width = innerWidth + "px"; canvas.style.height = innerHeight + "px";
  }
  fit();
  api.Start(fly, ...stage(), (Math.random() * 1e6) | 0);
  addEventListener("resize", () => { fit(); api.Resize(...stage()); });
  $("load").style.display = "none";

  // ---------- panel ----------
  const set = { skin: 5, size: 100, names: 100, move: 0, smooth: 0, brain: 2, corner: 3, calm: 1, sound: 1, dodge: 1 };
  const skins = api.Skins_().split(";").map(s => s.split("|"));
  const states = ["Working", "Working", "Working"];
  const SETS = [
    ["Snake", "skin", skins.map(([name, color], i) => [i, `<i class="dot" style="background:#${color}"></i>${name}`])],
    ["Size", "size", [[0, "− smaller"], [1, null], [2, "+ bigger"]]],
    ["Names", "names", [[0, "− smaller"], [1, null], [2, "+ bigger"]]],
    ["Out", "calm", [[1, "Until needed"], [0, "Always"]], { 1: "Rests in a corner until needed", 0: "Always out, moving the way picked under Move" }],
    ["Sound", "sound", [[1, "On"], [0, "Off"]]],
    ["Move", "move", [[0, "Roam"], [3, "Edges"], [4, "Coil"]], { 0: "Wanders the whole screen, dodging your pointer", 3: "Patrols the screen edges, clear of work", 4: "Curls up and rests in one corner" }],
    ["Motion", "smooth", [[0, "Wavy"], [1, "Smooth"]]],
    ["Mouse", "dodge", [[1, "Dodge"], [0, "Ignore"]], { 1: "Moves out of your mouse's way", 0: "Your mouse is left alone, unnoticed" }],
    ["Brain", "brain", [[0, "Classic"], [1, "Fly brain"], [2, "Snake CPG"]], { 0: "Simple wandering and dodging, the original way", 1: "A fruit fly's escape circuit steers it", 2: "Snake-like wave that bows aside for you" }],
    ["Corner", "corner", [[0, "Top left"], [1, "Top right"], [2, "Bottom left"], [3, "Bottom right"]]],
  ];
  function buildPanel(){
    $("sets").innerHTML = "";
    for (const [title, key, options, tips] of SETS){
      if (key === "corner" && set.move !== 4 && !set.calm) continue;
      const row = document.createElement("div"); row.className = "set"; row.innerHTML = `<span>${title}</span>`;
      for (const [value, label] of options){
        const b = document.createElement("button"), stepper = key === "size" || key === "names";
        b.innerHTML = label === null ? set[key] + "%" : label;
        b.setAttribute("aria-pressed", stepper ? value === 1 : set[key] === value);
        b.onclick = () => { set[key] = key === "sound" || key === "dodge" ? value : api.Set(key, value); if (!set.dodge) api.Pointer(0, 0, false); buildPanel(); };
        if (tips){ b.onmouseenter = () => $("tip").textContent = tips[value]; b.onmouseleave = () => $("tip").textContent = ""; }
        row.appendChild(b);
      }
      $("sets").appendChild(row);
    }
    const waiting = states.filter(s => s === "Needs").length, working = states.filter(s => s === "Working").length;
    $("count").textContent = `${working} working, ${waiting} waiting for you`;
    $("need").textContent = waiting ? "Answer it" : "Make a session need you";
    $("rows").innerHTML = "";
    states.forEach((st, i) => {
      const row = document.createElement("div"); row.className = "row " + st.toLowerCase();
      row.innerHTML = `<div class="bar"></div><div class="name">${SESSIONS[i]}<small>demo session, click to change</small></div><div class="state">${st === "Needs" ? "needs you" : st.toLowerCase()}</div>`;
      row.onclick = () => put(i, st === "Working" ? "Needs" : st === "Needs" ? "Done" : "Working");
      $("rows").appendChild(row);
    });
  }
  // a browser allows sound only after a click or a key press
  let audio = null;
  const unlock = () => { audio = audio || new AudioContext(); audio.resume().catch(err => console.error("sound:", err)); };
  addEventListener("pointerdown", unlock, true); addEventListener("keydown", unlock, true);
  function beep(){
    if (!set.sound || !audio) return;
    const o = audio.createOscillator(), v = audio.createGain();
    o.frequency.value = 880; v.gain.setValueAtTime(.08, audio.currentTime); v.gain.exponentialRampToValueAtTime(.001, audio.currentTime + .35);
    o.connect(v).connect(audio.destination); o.start(); o.stop(audio.currentTime + .35);
  }
  function put(i, state){ const fresh = state === "Needs" && states[i] !== "Needs"; states[i] = state; if (fresh) beep(); changed(); }
  function changed(){ api.Sessions(...states.map(s => api.StateNumber(s))); buildPanel(); }
  const togglePanel = () => { const p = $("panel"); p.style.display = p.style.display === "block" ? "none" : "block"; };
  buildPanel();

  // ---------- keys and pointer ----------
  addEventListener("keydown", e => {
    if (e.ctrlKey && e.altKey && e.shiftKey && e.code === "KeyH"){ e.preventDefault(); togglePanel(); return; }
    if (e.ctrlKey || e.altKey || e.metaKey) return;
    const i = ["1", "2", "3"].indexOf(e.key);
    if (i >= 0) put(i, states[i] === "Needs" ? "Working" : "Needs");
    else if (e.code === "KeyD"){ states.fill(states.every(s => s === "Done") ? "Working" : "Done"); changed(); }
    else if (e.code === "KeyH") togglePanel();
    else if (e.code === "KeyX") $("hint").style.opacity = $("hint").style.opacity === "0" ? 1 : 0;
    else if (e.code === "KeyF") document.fullscreenElement ? document.exitFullscreen() : document.documentElement.requestFullscreen().catch(err => { console.error(err); alert("Full screen failed: " + err.message); });
  });
  $("open").onclick = togglePanel;
  // one session needs you, or, pressed again, is answered
  $("need").onclick = () => { const i = states.indexOf("Needs"); if (i >= 0) put(i, "Working"); else put(0, "Needs"); };
  const point = e => api.Pointer(e.clientX / zoom, e.clientY / zoom, set.dodge === 1 && e.target === canvas);
  addEventListener("pointermove", point);
  addEventListener("pointerdown", point);
  addEventListener("pointerup", e => { if (e.pointerType === "touch") api.Pointer(0, 0, false); });
  addEventListener("pointerout", e => { if (!e.relatedTarget) api.Pointer(0, 0, false); });
  $("head").addEventListener("pointerdown", e => {
    const p = $("panel"), r = p.getBoundingClientRect(), ox = e.clientX - r.left, oy = e.clientY - r.top;
    const move = m => { p.style.left = Math.max(0, Math.min(innerWidth - r.width, m.clientX - ox)) + "px"; p.style.top = Math.max(0, Math.min(innerHeight - r.height, m.clientY - oy)) + "px"; p.style.right = p.style.bottom = "auto"; };
    const up = () => { removeEventListener("pointermove", move); removeEventListener("pointerup", up); };
    addEventListener("pointermove", move); addEventListener("pointerup", up);
  });

  // ---------- run ----------
  const sky = () => { const s = g.createLinearGradient(0, 0, 0, canvas.height); s.addColorStop(0, "#0c0e14"); s.addColorStop(1, "#181d28"); return s; };
  window.snakeWhere = () => api.Where();
  window.snakeTrace = () => api.Trace_();
  window.snakeMeasure = imports.measure;
  requestAnimationFrame(function frame(now){
    try { api.Frame(now / 1000); } catch (err) { fail(err); return; }
    g.fillStyle = sky(); g.fillRect(0, 0, canvas.width, canvas.height);
    if (box) g.drawImage(sprite, box.x, box.y);
    requestAnimationFrame(frame);
  });
} catch (err) { fail(err); }
