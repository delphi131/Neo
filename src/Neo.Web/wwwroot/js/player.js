// Allenamento guidato: timer per ogni fase, figura animata, istruzioni, promemoria per bere, voce.
(function () {
  const D = JSON.parse(document.getElementById('pl-data').textContent);
  const $ = id => document.getElementById(id);
  const KEY = 'neo-player-' + D.id;
  const steps = D.steps;
  const fmt = s => { s = Math.max(0, Math.round(s)); const h = Math.floor(s / 3600), m = Math.floor(s % 3600 / 60), x = s % 60; return (h ? h + ':' + String(m).padStart(2, '0') : m) + ':' + String(x).padStart(2, '0'); };

  // Stato salvato: si può ricaricare la pagina senza perdere l'allenamento.
  let st = JSON.parse(localStorage.getItem(KEY) || 'null') || { idx: 0, mode: 'idle', stepStart: 0, stepAcc: 0, totalStart: 0, totalAcc: 0, log: [], lastDrink: 0 };
  const save = () => localStorage.setItem(KEY, JSON.stringify(st));
  const now = () => Date.now();
  const stepElapsed = () => (st.stepAcc + (st.mode === 'run' ? now() - st.stepStart : 0)) / 1000;
  const totalElapsed = () => (st.totalAcc + (st.mode === 'run' || st.mode === 'get' ? now() - st.totalStart : 0)) / 1000;

  // ---------- audio, vibrazione, voce, schermo acceso
  let ac, voice = localStorage.getItem('neo-voice') !== '0', wake;
  const beep = (f = 880, d = .15) => { try { ac = ac || new (window.AudioContext || window.webkitAudioContext)(); const o = ac.createOscillator(), g = ac.createGain(); o.frequency.value = f; g.gain.value = .25; o.connect(g); g.connect(ac.destination); o.start(); o.stop(ac.currentTime + d); } catch { } };
  const buzz = p => { try { navigator.vibrate && navigator.vibrate(p); } catch { } };
  const say = t => { if (!voice || !window.speechSynthesis) return; const u = new SpeechSynthesisUtterance(t); u.lang = 'it-IT'; speechSynthesis.cancel(); speechSynthesis.speak(u); };
  const lock = async () => { try { wake = await navigator.wakeLock?.request('screen'); } catch { } };
  document.addEventListener('visibilitychange', () => { if (document.visibilityState === 'visible' && st.mode === 'run') lock(); });
  const vl = () => $('pl-voice').textContent = voice ? 'Voce sì' : 'Voce no';
  vl();
  $('pl-voice').onclick = () => { voice = !voice; localStorage.setItem('neo-voice', voice ? '1' : '0'); vl(); };

  const toast = (t, ms = 5000) => { const el = document.createElement('div'); el.className = 'toast'; el.textContent = t; document.body.appendChild(el); setTimeout(() => el.remove(), ms); };

  const speakStep = s => {
    let t = s.name;
    if (s.level) t += `. Livello ${s.level.replace('–', ' a ')}` + (s.spm ? `, ${s.spm.replace('–', ' ')} ${s.key === 'elliptical' ? 'passi' : 'colpi'} al minuto` : '');
    if (s.sec) t += `. ${s.sec >= 60 ? Math.round(s.sec / 60) + ' minuti' : s.sec + ' secondi'}`;
    else if (s.reps) t += `. ${s.reps} ripetizioni`;
    say(t);
  };

  // ---------- disegno
  function render() {
    const s = steps[st.idx];
    const card = $('pl-card');
    card.className = 'pl-card z' + (s.zone || 2);
    $('pl-pos').textContent = `Fase ${st.idx + 1} di ${steps.length}`;
    $('pl-bar').style.width = (100 * st.idx / steps.length) + '%';
    $('pl-round').textContent = s.rounds ? `Giro ${s.round} di ${s.rounds}` : '';
    $('pl-zone').textContent = D.kind === 'Calisthenics' || D.kind === 'Stretching' ? '' : (s.zoneName || '');
    $('pl-name').textContent = s.name;
    let meta = '';
    if (s.level) meta += `<span class="pill z${s.zone}">Livello ${s.level}</span>` + (s.spm ? `<span class="pill z${s.zone}">${s.spm} ${s.key === 'elliptical' ? 'passi' : 'colpi'}/min</span>` : '');
    else if (s.zoneName && (D.kind === 'Run' || D.kind === 'Race')) meta += `<span class="pill z${s.zone}">${s.zoneName}</span>`;
    if (s.sec) meta += `<span class="pill">${fmt(s.sec)}</span>`;
    $('pl-meta').innerHTML = meta;
    $('pl-instr').innerHTML = s.instructions ? `<p>${s.instructions}</p>` : '';
    $('pl-hydr').hidden = !s.hydration;
    $('pl-hydr').textContent = s.hydration ? s.hydration : '';
    const ex = D.lib[s.key];
    $('pl-how').hidden = !ex || s.key === 'rest';
    if (ex) $('pl-howbody').innerHTML = `<ul>${ex.howTo.map(h => `<li>${h}</li>`).join('')}</ul>` +
      (ex.mistakes.length ? `<p><b>Errori:</b> ${ex.mistakes.join(' ')}</p>` : '') + `<p><b>Respirazione:</b> ${ex.breathing}</p>`;
    const n = steps[st.idx + 1];
    $('pl-next').textContent = n ? `Dopo: ${n.name}${n.sec ? ' · ' + fmt(n.sec) : n.reps ? ' · ' + n.reps : ''}${n.level ? ' · liv. ' + n.level : ''}` : 'Ultima fase!';
    const spm = s.spm ? parseInt(s.spm) : 22;
    $('pl').classList.toggle('running', st.mode === 'run' || st.mode === 'get');
    $('pl-orb').style.setProperty('--beat', (s.key === 'row' ? 60 / spm : s.key === 'run' || s.key === 'elliptical' ? 0.7 : 4) + 's');
    $('pl-orb').style.animationPlayState = st.mode === 'run' ? 'running' : 'paused';
    if (st.mode === 'run' || st.mode === 'get') NeoFig.animate($('pl-fig'), s.fig, spm); else { NeoFig.stop($('pl-fig')); $('pl-fig').innerHTML = NeoFig.svg(s.fig); }
    $('pl-prev').disabled = st.idx === 0;
    tick();
  }

  function tick() {
    const s = steps[st.idx];
    $('pl-total').textContent = fmt(totalElapsed());
    const clock = $('pl-clock'), reps = $('pl-reps'), main = $('pl-main');
    clock.classList.toggle('get', st.mode === 'get');
    if (st.mode === 'get') {
      const left = 5 - (now() - st.getStart) / 1000;
      clock.textContent = Math.ceil(left);
      reps.textContent = '';
      main.textContent = 'Pronto…'; main.classList.remove('pause');
      if (left <= 0) { st.mode = 'run'; st.stepStart = now(); st.stepAcc = 0; save(); beep(1200, .3); buzz(300); render(); }
      return;
    }
    if (s.sec) {
      const left = s.sec - stepElapsed();
      clock.textContent = fmt(left);
      reps.textContent = '';
      if (st.mode === 'run') {
        const sl = Math.ceil(left);
        if (sl <= 3 && sl > 0 && sl !== tick.last) { beep(660, .12); tick.last = sl; }
        if (left <= 0) return next(true);
      }
      main.textContent = st.mode === 'run' ? 'Pausa' : st.mode === 'paused' ? 'Riprendi' : 'Inizia';
      main.classList.toggle('pause', st.mode === 'run');
    } else {
      clock.textContent = st.mode === 'idle' ? '' : fmt(stepElapsed());
      clock.style.fontSize = s.reps ? '32px' : '';
      reps.textContent = s.reps ? '× ' + s.reps : '';
      main.textContent = st.mode === 'idle' ? 'Inizia' : st.mode === 'paused' ? 'Riprendi' : 'Fatto';
      main.classList.remove('pause');
    }
    if (s.sec) clock.style.fontSize = '';
    // promemoria acqua durante vogatore e corsa
    if (D.drinkEvery && st.mode === 'run') {
      const mins = Math.floor(totalElapsed() / 60);
      if (mins > 0 && mins % D.drinkEvery === 0 && mins !== st.lastDrink) {
        st.lastDrink = mins; save();
        toast('Bevi 2–3 sorsi d\'acqua'); beep(520, .2); buzz([100, 80, 100]); say('Bevi qualche sorso d\'acqua');
      }
    }
  }

  function start() {
    lock();
    if (!st.totalStart || st.mode === 'idle') { st.totalStart = now(); }
    const s = steps[st.idx];
    // 5 secondi per prepararsi prima di plank e fasi a tempo del corpo libero
    if (s.sec && st.mode === 'idle' && (D.kind === 'Calisthenics' || st.idx === 0) && !s.rest) {
      st.mode = 'get'; st.getStart = now(); save(); speakStep(s); render(); return;
    }
    st.mode = 'run'; st.stepStart = now(); save(); render();
  }

  function pause() {
    st.stepAcc += now() - st.stepStart; st.totalAcc += now() - st.totalStart; st.mode = 'paused'; save(); render();
  }
  function resume() { st.stepStart = now(); st.totalStart = now(); st.mode = 'run'; save(); lock(); render(); }

  function logStep(done) {
    const s = steps[st.idx];
    st.log = st.log.filter(l => l.i !== st.idx);
    st.log.push({ i: st.idx, name: s.name, planned: s.sec || null, actual: Math.round(stepElapsed()), done });
  }

  function next(done) {
    logStep(done);
    if (st.idx >= steps.length - 1) return finish();
    st.idx++;
    st.stepAcc = 0; st.stepStart = now();
    const s = steps[st.idx];
    beep(done ? 990 : 440, .25); buzz(200);
    if (st.mode === 'run' || st.mode === 'get') {
      if (s.sec && D.kind === 'Calisthenics' && !s.rest && steps[st.idx - 1] && !steps[st.idx - 1].sec) { st.mode = 'get'; st.getStart = now(); }
      else st.mode = 'run';
    }
    if (s.hydration) toast(s.hydration, 6000);
    speakStep(s);
    save(); render();
  }

  function prev() {
    if (st.idx === 0) return;
    st.idx--; st.stepAcc = 0; st.stepStart = now(); save(); render();
  }

  function finish() {
    if (st.mode === 'run' || st.mode === 'get') { st.totalAcc += now() - st.totalStart; }
    st.mode = 'done'; save();
    clearInterval(timer);
    NeoFig.stop($('pl-fig'));
    try { wake && wake.release(); } catch { }
    beep(1200, .5); buzz([200, 100, 200, 100, 400]); say('Allenamento finito. Ottimo lavoro!');
    showEnd();
  }

  function showEnd() {
    $('pl').hidden = true; $('pl-end').hidden = false;
    const done = st.log.filter(l => l.done).length;
    $('end-time').textContent = fmt(st.totalAcc / 1000);
    $('end-steps').textContent = `${done} / ${steps.length}`;
  }

  $('pl-main').onclick = () => {
    const s = steps[st.idx];
    if (st.mode === 'idle') start();
    else if (st.mode === 'paused') resume();
    else if (st.mode === 'run') { if (s.sec) pause(); else next(true); }
  };
  $('pl-skip').onclick = () => { if (st.mode === 'idle') { st.totalStart = now(); st.mode = 'paused'; } next(false); };
  $('pl-prev').onclick = prev;

  $('end-form').onsubmit = async e => {
    e.preventDefault();
    const f = new FormData(e.target);
    const done = st.log.filter(l => l.done).length;
    const body = {
      status: done >= steps.length * .8 ? 'Done' : 'Partial',
      feeling: f.get('feeling') ? +f.get('feeling') : null,
      rpe: f.get('rpe') ? +f.get('rpe') : null,
      notes: f.get('notes') || null,
      actualDurationSec: Math.round(st.totalAcc / 1000),
      stepsCompleted: done, stepsTotal: steps.length,
      stepLog: JSON.stringify(st.log.sort((a, b) => a.i - b.i)),
    };
    try {
      const r = await neoPost(`/api/voci/${D.id}/resoconto`, body);
      localStorage.removeItem(KEY);
      location.href = r.url;
    } catch (err) { alert('Non riesco a salvare: ' + err.message); }
  };

  let timer = setInterval(() => { if (st.mode !== 'done') tick(); }, 250);
  if (st.mode === 'done') showEnd(); else render();
})();
