// Neo · traduttore simultaneo: audio (PC o microfono) → Soniox → testo inglese e italiano.
(() => {
  const $ = id => document.getElementById(id);
  const text = $('tr-text'), status = $('tr-status'), toggle = $('tr-toggle'), level = $('tr-level');
  const STORE = 'neo-traduttore', MAX_BUFFER = 300, MAX_RETRY = 6;   // 300 blocchi = 30 secondi
  const load = (k, d) => { try { return JSON.parse(localStorage.getItem(k)) ?? d; } catch { return d; } };
  const store = (k, v) => { try { localStorage.setItem(k, JSON.stringify(v)); } catch { } };

  const captions = new Captions(load(STORE, []));
  let running = false, ws = null, ready = false, queue = [], retries = 0, retryTimer = 0;
  let ctx = null, streams = [], lock = null, silentSince = 0, onFinished = null;

  const say = (msg, bad = false) => { if (status.textContent !== msg) status.textContent = msg; status.classList.toggle('bad', bad); };

  // ---- testo
  const nodes = [];
  function render() {
    const box = text, stick = box.scrollHeight - box.scrollTop - box.clientHeight < 80;
    const view = captions.view;
    while (nodes.length > view.length) nodes.pop().el.remove();
    // Le battute vecchie non cambiano più: aggiorno solo le ultime.
    for (let i = Math.max(0, Math.min(nodes.length, view.length) - 6); i < view.length; i++) {
      let n = nodes[i];
      if (!n) {
        const el = document.createElement('article');
        el.innerHTML = '<small></small><p lang="en"><span></span><i></i></p><p lang="it"><span></span><i></i></p>';
        box.append(el);
        const [en, enD, it, itD] = el.querySelectorAll('span,i');
        n = nodes[i] = { el, who: el.firstChild, en, enD, it, itD };
      }
      const s = view[i];
      n.who.textContent = s.speaker ? `Voce ${s.speaker}` : '';
      n.en.textContent = s.en; n.enD.textContent = s.enDraft; n.it.textContent = s.it; n.itD.textContent = s.itDraft;
    }
    $('tr-save').hidden = !view.length;
    $('tr-clear').hidden = !view.length || running;
    if (stick) box.scrollTop = box.scrollHeight;
  }
  setInterval(() => { if (running) store(STORE, captions.view); }, 5000);

  // ---- audio
  async function openAudio(mode) {
    // Il contesto nasce subito dopo il tocco, altrimenti Safari lo lascia sospeso.
    ctx = new AudioContext();
    ctx.resume();
    if (mode === 'pc') {
      const screen = await navigator.mediaDevices.getDisplayMedia({ video: true, audio: true, systemAudio: 'include' });
      streams.push(screen);
      if (!screen.getAudioTracks().length)
        throw new Error("Non è arrivato l'audio. Riprova, scegli Schermo intero e attiva «Condividi anche l'audio di sistema».");
      screen.getAudioTracks()[0].addEventListener('ended', () => running && stop('Condivisione interrotta.'));
      if ($('tr-voice').checked)
        streams.push(await navigator.mediaDevices.getUserMedia({ audio: { echoCancellation: true, noiseSuppression: true } }));
    } else {
      // Deve sentire un altoparlante: i filtri pensati per la voce vicina toglierebbero parole.
      const mic = await navigator.mediaDevices.getUserMedia({ audio: { echoCancellation: false, noiseSuppression: false, autoGainControl: true } });
      streams.push(mic);
      const track = mic.getAudioTracks()[0];
      track.addEventListener('mute', () => running && say('Un\'altra app sta usando il microfono.', true));
      track.addEventListener('unmute', () => running && say('In ascolto'));
      track.addEventListener('ended', () => running && stop('Il microfono si è interrotto. Tocca Inizia per riprendere.', true));
    }
    await ctx.audioWorklet.addModule('/traduttore/pcm-worklet.js');
    const pcm = new AudioWorkletNode(ctx, 'pcm', { numberOfOutputs: 1, channelCount: 1, channelCountMode: 'explicit' });
    pcm.port.onmessage = e => onAudio(e.data);
    for (const s of streams) ctx.createMediaStreamSource(new MediaStream(s.getAudioTracks())).connect(pcm);
    pcm.connect(ctx.destination);   // l'uscita è silenzio: serve solo a tenere attivo il nodo
  }

  function onAudio({ pcm, level: v }) {
    if (!running) return;
    level.style.width = Math.min(100, Math.sqrt(v) * 180) + '%';
    if (v > 0.0005) silentSince = 0;
    else if (!silentSince) silentSince = Date.now();
    else if (Date.now() - silentSince > 10000 && ready) say('Non sento nulla. Controlla il volume e da dove arriva la call.', true);
    if (!silentSince && status.textContent.startsWith('Non sento')) say('In ascolto');
    if (ready) ws.send(pcm);
    else { queue.push(pcm); if (queue.length > MAX_BUFFER) queue.shift(); }
  }

  function closeAudio() {
    streams.forEach(s => s.getTracks().forEach(t => t.stop()));
    streams = [];
    if (ctx) ctx.close().catch(() => { });
    ctx = null; level.style.width = 0;
  }

  // ---- collegamento a Soniox
  async function connect() {
    let session;
    try {
      const r = await fetch('/api/traduttore/sessione', { method: 'POST' });
      if (r.redirected || r.status === 401) return stop('La sessione di Neo è scaduta: ricarica la pagina.', true);
      session = await r.json();
      if (!r.ok) return retries ? retry() : stop(session.error, true);
    } catch { return retry(); }
    if (!running) return;
    const sock = ws = new WebSocket(session.url, ['soniox-api-key', session.key]);
    sock.onopen = () => {
      sock.send(JSON.stringify({
        model: session.model, audio_format: 'pcm_s16le', sample_rate: 16000, num_channels: 1,
        language_hints: ['en', 'it'], language_hints_strict: true, enable_language_identification: true,
        enable_speaker_diarization: true, enable_endpoint_detection: true,
        translation: { type: 'two_way', language_a: 'en', language_b: 'it' },
      }));
      queue.forEach(b => sock.send(b)); queue = [];
      ready = true; silentSince = 0;
      say('In ascolto');
    };
    sock.onmessage = e => {
      const m = JSON.parse(e.data);
      if (m.error_code) {
        console.warn('Soniox', m.error_code, m.error_message);
        if (m.error_code === 402) stop('Il credito Soniox è finito: ricaricalo su console.soniox.com.', true);
        else if (m.error_code === 400 || m.error_code === 401 || m.error_code === 403) stop(`Soniox ha rifiutato il collegamento: ${m.error_message}`, true);
        return;
      }
      if (m.tokens && m.tokens.length) { retries = 0; captions.apply(m.tokens); render(); }
      if (m.finished && onFinished) onFinished();
    };
    sock.onclose = () => {
      if (ws !== sock) return;
      ready = false; ws = null;
      if (onFinished) onFinished();
      if (running) { captions.commit(); render(); retry(); }
    };
  }

  function retry() {
    if (!running) return;
    if (++retries > MAX_RETRY) return stop('Collegamento perso. Controlla internet e tocca Inizia.', true);
    say('Mi ricollego…', true);
    clearTimeout(retryTimer);
    retryTimer = setTimeout(connect, Math.min(8000, 500 * 2 ** (retries - 1)));
  }

  // ---- comandi
  const wake = async () => { try { if (running && navigator.wakeLock) lock = await navigator.wakeLock.request('screen'); } catch { } };
  function ui() {
    toggle.textContent = running ? 'Ferma' : captions.view.length ? 'Riprendi' : 'Inizia';
    toggle.classList.toggle('hot', !running);
    $('tr-setup').hidden = running;
    $('tr-app').classList.toggle('on', running);
    render();
  }

  async function start() {
    toggle.disabled = true;
    say('Apro l\'audio…');
    try {
      await openAudio(document.querySelector('[name=mode]:checked').value);
    } catch (e) {
      closeAudio();
      say(e.name === 'NotAllowedError' ? 'Permesso negato: consenti l\'audio e riprova.'
        : e.name === 'NotFoundError' ? 'Non trovo un microfono su questo dispositivo.' : e.message, true);
      return;
    } finally { toggle.disabled = false; }
    running = true; retries = 0; queue = []; silentSince = 0;
    say('Mi collego…');
    ui(); wake(); connect();
  }

  async function stop(msg = 'Fermato. Il testo resta su questo dispositivo finché non lo cancelli.', bad = false) {
    if (!running) return;
    running = false;
    clearTimeout(retryTimer);
    closeAudio();
    if (lock) { lock.release().catch(() => { }); lock = null; }
    say(msg, bad);
    const sock = ws;
    if (sock && ready) {
      // Messaggio vuoto = fine dell'audio: aspetto le ultime parole prima di chiudere.
      toggle.disabled = true;
      sock.send('');
      await new Promise(r => { onFinished = r; setTimeout(r, 4000); });
      onFinished = null;
      toggle.disabled = false;
    }
    ws = null; ready = false;
    if (sock) sock.close();
    captions.commit(); store(STORE, captions.segs);
    ui();
  }

  toggle.onclick = () => running ? stop() : start();
  document.addEventListener('visibilitychange', () => {
    if (document.hidden || !running) return;
    wake();
    if (ctx && ctx.state !== 'running') ctx.resume();
  });
  addEventListener('beforeunload', e => { store(STORE, captions.view); if (running) e.preventDefault(); });
  addEventListener('pagehide', () => store(STORE, captions.view));

  // ---- opzioni
  const canCapture = navigator.mediaDevices && 'getDisplayMedia' in navigator.mediaDevices && !matchMedia('(pointer: coarse)').matches;
  const help = () => {
    const mode = document.querySelector('[name=mode]:checked').value;
    document.querySelectorAll('[data-help]').forEach(d => d.hidden = d.dataset.help !== mode);
  };
  if (canCapture) {
    const pc = document.querySelector('[data-mode-pc]');
    pc.hidden = false; pc.querySelector('input').checked = true;
  }
  document.querySelectorAll('[name=mode]').forEach(r => r.onchange = help);
  help();

  const prefs = load(STORE + '-pref', { view: 'both', size: 1 });
  const applyPrefs = () => {
    text.dataset.view = $('tr-view').value = prefs.view;
    text.style.setProperty('--k', [0.85, 1, 1.3, 1.7][prefs.size]);
    store(STORE + '-pref', prefs);
  };
  $('tr-view').onchange = e => { prefs.view = e.target.value; applyPrefs(); };
  $('tr-size').onclick = () => { prefs.size = (prefs.size + 1) % 4; applyPrefs(); };
  applyPrefs();

  $('tr-clear').onclick = () => {
    if (!confirm('Cancello il testo di questa call?')) return;
    captions.segs = captions.view = []; localStorage.removeItem(STORE); say(''); ui();
  };
  $('tr-save').onclick = async () => {
    const name = `call-${new Date().toLocaleDateString('sv')}.txt`;
    const file = new File([captions.toText()], name, { type: 'text/plain' });
    if (matchMedia('(pointer: coarse)').matches && navigator.canShare && navigator.canShare({ files: [file] })) {
      try { await navigator.share({ files: [file] }); } catch { }
      return;
    }
    const a = document.createElement('a');
    a.href = URL.createObjectURL(file); a.download = name; a.click();
    setTimeout(() => URL.revokeObjectURL(a.href), 10000);
  };

  // Finestrella sempre sopra Zoom (Chrome ed Edge su PC).
  if ('documentPictureInPicture' in window && canCapture) {
    $('tr-pip').hidden = false;
    $('tr-pip').onclick = async () => {
      if (documentPictureInPicture.window) return documentPictureInPicture.window.close();
      const win = await documentPictureInPicture.requestWindow({ width: 520, height: 260 });
      document.querySelectorAll('link[rel=stylesheet]').forEach(l => win.document.head.append(l.cloneNode()));
      win.document.body.className = 'translator pip';
      win.document.body.append(text);
      text.scrollTop = text.scrollHeight;
      win.addEventListener('pagehide', () => { $('tr-host').append(text); text.scrollTop = text.scrollHeight; });
    };
  }

  if (captions.segs.length) say('Ho ritrovato il testo dell\'ultima call.');
  ui();
  text.scrollTop = text.scrollHeight;
})();
