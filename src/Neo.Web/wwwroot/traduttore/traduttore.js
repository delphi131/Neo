// Neo · traduttore simultaneo: audio (PC o microfono) → motore scelto → testo inglese e italiano.
(() => {
  const $ = id => document.getElementById(id);
  const app = $('tr-app'), text = $('tr-text'), status = $('tr-status'), toggle = $('tr-toggle');
  const STORE = 'neo-traduttore', MAX_BUFFER = 300, MAX_RETRY = 6, SWITCH_AFTER = 3;   // 300 blocchi = 30 secondi
  const load = (k, d) => { try { return JSON.parse(localStorage.getItem(k)) ?? d; } catch { return d; } };
  const store = (k, v) => { try { localStorage.setItem(k, JSON.stringify(v)); } catch { } };
  const checked = name => document.querySelector(`[name=${name}]:checked`)?.value;

  // I motori utilizzabili qui, prima i gratuiti. Se uno si ferma si passa al successivo.
  const usable = ['azure', 'browser', 'soniox'].filter(k => k === 'browser' ? Motori.browser.supported : app.dataset[k]);
  const chosen = () => { const k = load(STORE + '-motore', 'auto'); return usable.includes(k) ? k : usable[0]; };
  let tried = new Set();

  const lines = load(STORE, []);          // frasi concluse: { at, en, it }
  let draft = { en: '', it: '' };         // frase in corso
  let running = false, kind = null, engine = null, ready = false, queue = [], retries = 0, retryTimer = 0;
  let ctx = null, streams = [], track = null, analyser = null, lock = null, silentSince = 0, startedAt = 0;

  const say = (msg, bad = false) => { if (status.textContent !== msg) status.textContent = msg; status.classList.toggle('bad', bad); };
  const save = () => store(STORE, lines);

  // ---- testo
  const row = () => {
    const el = document.createElement('article');
    el.innerHTML = '<small></small><p lang="en"></p><p lang="it"></p>';
    return { el, who: el.firstChild, en: el.children[1], it: el.lastChild };
  };
  const fill = (r, l) => { r.who.textContent = l.who || ''; r.en.textContent = l.en; r.it.textContent = l.it || '…'; };
  const live = row();
  live.el.className = 'live';
  const pinned = change => {
    const stick = text.scrollHeight - text.scrollTop - text.clientHeight < 80;
    change();
    if (stick) text.scrollTop = text.scrollHeight;
  };
  const showDraft = () => pinned(() => {
    if (!draft.en) return live.el.remove();
    fill(live, draft);
    if (text.lastChild !== live.el) text.append(live.el);
  });
  let words = 0;
  function addLine(l) {
    pinned(() => { const r = l.row = row(); fill(r, l); text.insertBefore(r.el, live.el.parentNode === text ? live.el : null); });
    Object.defineProperty(l, 'row', { enumerable: false });
    words += l.en.split(/\s+/).filter(Boolean).length;
    $('tr-words').textContent = words.toLocaleString('it-IT');
  }
  lines.forEach(addLine);

  const events = () => {
    const mine = {};
    const on = f => (...a) => engine === mine.engine ? f(...a) : undefined;
    return Object.assign(mine, {
      partial: on((en, it, who) => { if (en) retries = 0; draft = { en, who, it: it ?? (en.startsWith(draft.en.slice(0, 12)) ? draft.it : '') }; showDraft(); }),
      final: on((en, it, who) => {
        retries = 0;
        draft = { en: '', it: '' }; showDraft();
        const l = { at: Date.now(), en, it: typeof it === 'string' ? it : '', who };
        lines.push(l); addLine(l); save(); buttons();
        if (typeof it !== 'string') it.then(t => revise(l, en, t));
        return l;
      }),
      revise: on(revise),
      ready: on(() => {
        if (!running) return;
        ready = true; silentSince = 0;
        queue.forEach(b => engine.audio(b)); queue = [];
        say('In ascolto');
      }),
      lost: on(msg => { if (running) { keepDraft(); if (retries >= SWITCH_AFTER && next()) return; retry(msg); } }),
      fatal: on(msg => { if (running) { keepDraft(); if (!next(msg)) stop(msg, true); } }),
    });
  };
  function revise(l, en, it) { l.en = en; l.it = it; pinned(() => fill(l.row, l)); save(); }
  /** Passa al prossimo motore non ancora provato in questa call. */
  function next(msg = `${Motori[kind].label} non risponde.`) {
    tried.add(kind);
    const k = usable.find(x => !tried.has(x));
    if (!k) return false;
    kind = k; retries = 0;
    connect();
    say(`${msg} Passo a ${Motori[k].label}.`, true);
    return true;
  }
  function keepDraft() { if (draft.en) { const { en, it, who } = draft; draft = { en: '', it: '' }; showDraft(); const l = { at: Date.now(), en, it, who }; lines.push(l); addLine(l); save(); } }

  // ---- audio
  async function openAudio(mode) {
    if (mode === 'pc') {
      // Le due richieste partono insieme: valgono solo subito dopo il tocco.
      const screen = navigator.mediaDevices.getDisplayMedia({ video: true, audio: true, systemAudio: 'include' });
      prepareBrowser();
      streams.push(await screen);
      const audio = streams[0].getAudioTracks()[0];
      if (!audio) throw new Error("Non è arrivato l'audio. Riprova, scegli Schermo intero e attiva «Condividi anche l'audio di sistema».");
      audio.addEventListener('ended', () => running && stop('Condivisione interrotta.'));
    } else {
      // Deve sentire un altoparlante: i filtri pensati per la voce vicina toglierebbero parole.
      const mic = navigator.mediaDevices.getUserMedia({ audio: { echoCancellation: false, noiseSuppression: false, autoGainControl: true } });
      prepareBrowser();
      streams.push(await mic);
      const t = streams[0].getAudioTracks()[0];
      t.addEventListener('mute', () => running && say('Un\'altra app sta usando il microfono.', true));
      t.addEventListener('unmute', () => running && say('In ascolto'));
      t.addEventListener('ended', () => running && stop('Il microfono si è interrotto. Tocca per riprendere.', true));
    }
    track = streams[0].getAudioTracks()[0];
    await ctx.audioWorklet.addModule('/traduttore/pcm-worklet.js');
    const pcm = new AudioWorkletNode(ctx, 'pcm', { numberOfOutputs: 1, channelCount: 1, channelCountMode: 'explicit' });
    pcm.port.onmessage = e => onAudio(e.data);
    const src = ctx.createMediaStreamSource(new MediaStream([track]));
    analyser = ctx.createAnalyser(); analyser.fftSize = 256; analyser.smoothingTimeConstant = .75;
    src.connect(analyser);
    src.connect(pcm).connect(ctx.destination);   // l'uscita è silenzio: serve solo a tenere attivo il nodo
  }
  const prepareBrowser = () => {
    if (Motori.browser.supported) Motori.browser.prepare(p => { if (p < 1 && kind === 'browser') say(`Scarico il traduttore di Chrome: ${Math.round(p * 100)}%`); }).catch(() => { });
  };

  function onAudio({ pcm, level }) {
    if (!running) return;
    if (level > 0.0005) silentSince = 0;
    else if (!silentSince) silentSince = Date.now();
    else if (Date.now() - silentSince > 10000 && ready) say('Non sento nulla. Controlla il volume e da dove arriva la call.', true);
    if (!silentSince && status.textContent.startsWith('Non sento')) say('In ascolto');
    if (ready) engine.audio(pcm);
    else if (kind !== 'browser') { queue.push(pcm); if (queue.length > MAX_BUFFER) queue.shift(); }
  }

  function closeAudio() {
    streams.forEach(s => s.getTracks().forEach(t => t.stop()));
    streams = []; track = analyser = null;
    if (ctx) ctx.close().catch(() => { });
    ctx = null;
  }

  // ---- collegamento
  function connect() {
    ready = false;
    const on = events();
    engine = on.engine = new Motori[kind](on, track);
    $('tr-engine').textContent = Motori[kind].label;
    engine.start();
  }
  function retry(msg) {
    ready = false;
    if (++retries > MAX_RETRY) return stop('Collegamento perso. Controlla internet e tocca Inizia.', true);
    say(`${msg} Mi ricollego…`, true);
    clearTimeout(retryTimer);
    retryTimer = setTimeout(connect, Math.min(8000, 500 * 2 ** (retries - 1)));
  }

  // ---- comandi
  const wake = async () => { try { if (running && navigator.wakeLock) lock = await navigator.wakeLock.request('screen'); } catch { } };
  const buttons = () => { $('tr-save').hidden = !lines.length; $('tr-clear').hidden = !lines.length || running; };
  function ui() {
    $('tr-label').textContent = running ? 'Ferma' : lines.length ? 'Riprendi' : 'Inizia';
    $('tr-setup').hidden = running;
    app.classList.toggle('on', running);
    buttons();
    text.scrollTop = text.scrollHeight;   // il riquadro cambia altezza: resto sull'ultima frase
  }

  async function start() {
    const mode = checked('mode');
    kind = chosen(); tried = new Set();
    if (!kind) {
      location.hash = 'impostazioni';
      return say('Su questo dispositivo serve la chiave di un motore: inseriscila nelle impostazioni.', true);
    }
    toggle.disabled = true;
    say('Apro l\'audio…');
    try {
      // Il contesto nasce subito dopo il tocco, altrimenti Safari lo lascia sospeso.
      ctx = new AudioContext(); ctx.resume();
      await openAudio(mode);
    } catch (e) {
      closeAudio();
      return say(e.name === 'NotAllowedError' ? 'Permesso negato: consenti l\'audio e riprova.'
        : e.name === 'NotFoundError' ? 'Non trovo un microfono su questo dispositivo.' : e.message, true);
    } finally { toggle.disabled = false; }
    running = true; retries = 0; queue = []; silentSince = 0; startedAt = Date.now();
    $('tr-source').textContent = mode === 'pc' ? 'Computer' : 'Microfono';
    say('Mi collego…');
    ui(); wake(); connect(); draw();
  }

  async function stop(msg = 'Fermato. Il testo resta su questo dispositivo.', bad = false) {
    if (!running) return;
    running = false; ready = false;
    clearTimeout(retryTimer);
    toggle.disabled = true;
    say(msg, bad);
    await engine.stop();
    keepDraft();
    engine = null;
    closeAudio();
    if (lock) { lock.release().catch(() => { }); lock = null; }
    toggle.disabled = false;
    save(); ui();
  }

  toggle.onclick = () => running ? stop() : start();
  document.addEventListener('visibilitychange', () => {
    if (document.hidden || !running) return;
    wake();
    if (ctx && ctx.state !== 'running') ctx.resume();
  });
  addEventListener('beforeunload', e => { if (running) e.preventDefault(); });
  addEventListener('pagehide', save);
  setInterval(() => {
    if (!running) return;
    const s = Math.floor((Date.now() - startedAt) / 1000), p = n => String(n).padStart(2, '0');
    $('tr-time').textContent = (s >= 3600 ? Math.floor(s / 3600) + ':' : '') + p(Math.floor(s / 60) % 60) + ':' + p(s % 60);
  }, 500);

  // ---- anello che segue la voce
  const canvas = $('tr-canvas'), g = canvas.getContext('2d'), BARS = 96;
  const calm = matchMedia('(prefers-reduced-motion: reduce)').matches;
  function draw() {
    const bins = analyser && new Uint8Array(analyser.frequencyBinCount);
    if (bins) analyser.getByteFrequencyData(bins);
    g.clearRect(0, 0, 640, 640);
    let sum = 0;
    for (let i = 0; i < BARS; i++) {
      const v = bins ? bins[2 + Math.round(Math.abs(i - BARS / 2) * .9)] / 255 : 0, a = i / BARS * 2 * Math.PI + Math.PI / 2;
      sum += v;
      const r0 = 222, r1 = r0 + 6 + v * 62, c = Math.cos(a), s = Math.sin(a);
      g.strokeStyle = v > .72 ? '#ffc46b' : `rgba(94,226,255,${.28 + v * .72})`;
      g.lineWidth = 5;
      g.beginPath(); g.moveTo(320 + c * r0, 320 + s * r0); g.lineTo(320 + c * r1, 320 + s * r1); g.stroke();
    }
    toggle.style.setProperty('--v', (sum / BARS).toFixed(2));
    if (running) calm ? setTimeout(draw, 400) : requestAnimationFrame(draw);
  }

  // ---- opzioni
  const pc = navigator.mediaDevices && 'getDisplayMedia' in navigator.mediaDevices && !matchMedia('(pointer: coarse)').matches;
  if (pc) {
    const el = document.querySelector('[data-pc]');
    el.hidden = false; el.querySelector('input').checked = true;
  }
  const help = () => document.querySelectorAll('[data-help]').forEach(d => d.hidden = d.dataset.help !== checked('mode'));
  document.querySelectorAll('[name=mode]').forEach(r => r.onchange = help);
  help();
  const showEngine = () => { if (!running) $('tr-engine').textContent = chosen() ? Motori[chosen()].label : 'Da collegare'; };
  document.querySelectorAll('[name=engine]').forEach(r => {
    r.checked = r.value === load(STORE + '-motore', 'auto');
    r.disabled = r.value !== 'auto' && !usable.includes(r.value);
    if (r.value === 'browser' && r.disabled) r.closest('label').querySelector('em').textContent = 'Solo in Chrome o Edge su PC';
    r.onchange = () => { store(STORE + '-motore', r.value); showEngine(); };
  });
  if (!checked('engine') || document.querySelector('[name=engine]:checked').disabled) document.querySelector('[name=engine][value=auto]').checked = true;
  showEngine();

  // Le tre schede. La call continua anche mentre scrivi o cambi impostazioni.
  const tabs = [...document.querySelectorAll('.tr-tabs a')];
  const showTab = () => {
    const id = tabs.some(t => t.hash === location.hash) ? location.hash.slice(1) : 'call';
    tabs.forEach(t => { const on = t.hash === '#' + id; on ? t.setAttribute('aria-current', 'page') : t.removeAttribute('aria-current'); });
    document.querySelectorAll('[data-tab]').forEach(s => s.hidden = s.dataset.tab !== id);
    if (id === 'call') text.scrollTop = text.scrollHeight;
  };
  if (app.dataset.error && location.hash !== '#impostazioni') history.replaceState(null, '', '#impostazioni');
  addEventListener('hashchange', showTab);
  showTab();

  const prefs = load(STORE + '-pref', { view: 'both', size: 1 });
  const applyPrefs = () => {
    text.dataset.view = $('tr-view').value = prefs.view;
    text.style.setProperty('--k', [1, 1.3, 1.7][prefs.size % 3]);
    $('tr-size').textContent = prefs.size % 3 === 2 ? 'Testo normale' : 'Testo più grande';
    store(STORE + '-pref', prefs);
  };
  prefs.size = prefs.size % 3 || 0;
  $('tr-view').onchange = e => { prefs.view = e.target.value; applyPrefs(); };
  $('tr-size').onclick = () => { prefs.size = (prefs.size + 1) % 3; applyPrefs(); };
  applyPrefs();

  $('tr-clear').onclick = () => {
    if (!confirm('Cancello il testo di questa call?')) return;
    lines.length = 0; words = 0; text.replaceChildren(); localStorage.removeItem(STORE);
    $('tr-words').textContent = '0'; $('tr-time').textContent = '00:00'; say(''); ui();
  };
  $('tr-save').onclick = async () => {
    const body = lines.map(l => `[${new Date(l.at).toLocaleTimeString('it-IT', { hour: '2-digit', minute: '2-digit' })}]${l.who ? ' ' + l.who : ''}\nEN: ${l.en}\nIT: ${l.it}\n`).join('\n');
    const file = new File([body], `call-${new Date().toLocaleDateString('sv')}.txt`, { type: 'text/plain' });
    if (matchMedia('(pointer: coarse)').matches && navigator.canShare && navigator.canShare({ files: [file] })) {
      try { await navigator.share({ files: [file] }); } catch { }
      return;
    }
    const a = document.createElement('a');
    a.href = URL.createObjectURL(file); a.download = file.name; a.click();
    setTimeout(() => URL.revokeObjectURL(a.href), 10000);
  };

  // Finestrella sempre sopra Zoom (Chrome ed Edge su PC).
  if ('documentPictureInPicture' in window && pc) {
    $('tr-pip').hidden = false;
    $('tr-pip').onclick = async () => {
      if (documentPictureInPicture.window) return documentPictureInPicture.window.close();
      const win = await documentPictureInPicture.requestWindow({ width: 560, height: 280 });
      document.querySelectorAll('link[rel=stylesheet]').forEach(l => win.document.head.append(l.cloneNode()));
      win.document.body.className = 'translator pip';
      win.document.body.append(text);
      text.scrollTop = text.scrollHeight;
      win.addEventListener('pagehide', () => { $('tr-host').append(text); text.scrollTop = text.scrollHeight; });
    };
  }

  say(lines.length ? 'Ho ritrovato il testo dell\'ultima call.' : 'Pronto');
  ui(); draw();
  text.scrollTop = text.scrollHeight;
})();
