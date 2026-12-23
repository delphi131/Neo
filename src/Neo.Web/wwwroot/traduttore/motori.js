// Neo · traduttore: i motori della call. Tutti ricevono l'audio e chiamano:
//   partial(en, it, who)  bozza della frase in corso (it e who possono mancare)
//   final(en, it, who)    frase conclusa; it è un testo o una Promise. Restituisce la riga
//   revise(riga, en, it)  corregge una riga già conclusa
//   ready()          in ascolto
//   lost(messaggio)  collegamento caduto, si può riprovare
//   fatal(messaggio)  inutile riprovare con questo motore
(root => {
  const SDK = '/traduttore/lib/speech-sdk-1.53.0.min.js';
  let sdk;
  const loadSdk = () => sdk ??= new Promise((ok, ko) => {
    const s = document.createElement('script');
    s.src = SDK; s.onload = () => ok(root.SpeechSDK);
    s.onerror = () => { sdk = null; ko(new Error('SDK non caricato')); };
    document.head.append(s);
  });

  class SessionError extends Error { }
  async function session(provider) {
    const r = await fetch('/api/traduttore/sessione/' + provider, { method: 'POST' });
    if (r.redirected || r.status === 401) throw new SessionError('La sessione di Neo è scaduta: ricarica la pagina.');
    const body = await r.json();
    if (!r.ok) throw new SessionError(body.error);
    return body;
  }

  const refused = (engine, e) => {
    if (engine.closed) return;
    engine.closed = true;
    if (e instanceof SessionError) engine.on.fatal(e.message); else engine.on.lost('Collegamento non riuscito.');
  };

  /** Azure Speech, piano F0: 5 ore al mese gratis, funziona anche su iPhone. */
  class AzureEngine {
    static label = 'Azure';
    constructor(on) { this.on = on; }
    async start() {
      let S, access;
      try { [S, access] = await Promise.all([loadSdk(), session('azure')]); }
      catch (e) { return refused(this, e); }
      if (this.closed) return;
      const cfg = S.SpeechTranslationConfig.fromAuthorizationToken(access.token, access.target);
      cfg.speechRecognitionLanguage = 'en-US';
      cfg.addTargetLanguage('it');
      this.stream = S.AudioInputStream.createPushStream(S.AudioStreamFormat.getWaveFormatPCM(16000, 16, 1));
      const rec = this.rec = new S.TranslationRecognizer(cfg, S.AudioConfig.fromStreamInput(this.stream));
      const it = r => r.translations ? r.translations.get('it') || '' : '';
      rec.recognizing = (_, e) => this.on.partial(e.result.text, it(e.result));
      rec.recognized = (_, e) => { if (e.result.text) this.on.final(e.result.text, it(e.result)); };
      rec.canceled = (_, e) => {
        if (this.closed || e.reason !== S.CancellationReason.Error) return;
        this.closed = true;
        clearInterval(this.timer);
        console.warn('Azure', e.errorCode, e.errorDetails);
        const C = S.CancellationErrorCode, quota = e.errorCode === C.TooManyRequests || /quota|429/i.test(e.errorDetails || '');
        if (quota) this.on.fatal('Azure non accetta altro audio: ore gratis finite, oppure il traduttore è aperto anche altrove.');
        else if (e.errorCode === C.AuthenticationFailure || e.errorCode === C.Forbidden) this.on.fatal('Azure rifiuta la chiave: inseriscila di nuovo nelle impostazioni.');
        else this.on.lost('Collegamento perso.');
      };
      rec.startContinuousRecognitionAsync(() => { if (!this.closed) this.on.ready(); }, m => { if (!this.closed) { this.closed = true; this.on.lost(m); } });
      // Il gettone dura 10 minuti: lo rinnovo prima.
      this.timer = setInterval(async () => { try { rec.authorizationToken = (await session('azure')).token; } catch { } }, 8 * 60000);
    }
    audio(pcm) { if (this.stream && !this.closed) this.stream.write(pcm); }
    /** Chiude l'audio e aspetta l'ultima frase. */
    async stop() {
      clearInterval(this.timer);
      if (!this.rec || this.closed) { this.closed = true; return; }
      this.stream.close();
      await Promise.race([
        new Promise(r => { this.rec.sessionStopped = r; this.rec.stopContinuousRecognitionAsync(r, r); }),
        new Promise(r => setTimeout(r, 4000)),
      ]);
      this.closed = true;
      try { this.rec.close(); } catch { }
    }
  }

  /** Soniox, a pagamento: capisce inglese e italiano insieme e distingue chi parla. */
  class SonioxEngine {
    static label = 'Soniox';
    constructor(on) { this.on = on; this.segs = []; }
    async start() {
      let access;
      try { access = await session('soniox'); } catch (e) { return refused(this, e); }
      if (this.closed) return;
      const ws = this.ws = new WebSocket(access.target, ['soniox-api-key', access.token]);
      ws.onopen = () => {
        ws.send(JSON.stringify({
          model: 'stt-rt-v6', audio_format: 'pcm_s16le', sample_rate: 16000, num_channels: 1,
          language_hints: ['en', 'it'], language_hints_strict: true, enable_language_identification: true,
          enable_speaker_diarization: true, enable_endpoint_detection: true,
          translation: { type: 'two_way', language_a: 'en', language_b: 'it' },
        }));
        this.on.ready();
      };
      ws.onmessage = e => {
        const m = JSON.parse(e.data);
        if (m.error_code) {
          console.warn('Soniox', m.error_code, m.error_message);
          if (m.error_code === 402) this.fail('Il credito Soniox è finito.');
          else if ([400, 401, 403].includes(m.error_code)) this.fail('Soniox ha rifiutato il collegamento.');
          return;
        }
        if (m.tokens && m.tokens.length) this.apply(m.tokens);
        if (m.finished && this.finished) this.finished();
      };
      ws.onclose = () => {
        if (this.finished) this.finished();
        if (!this.closed) { this.closed = true; this.on.lost('Collegamento perso.'); }
      };
    }
    fail(msg) { if (!this.closed) { this.closed = true; this.ws.close(); this.on.fatal(msg); } }
    /** I token finali restano; gli altri sono una bozza che la risposta dopo sostituisce. */
    apply(tokens) {
      for (const t of tokens) if (t.is_final) this.add(this.segs, t);
      const view = this.segs.map(s => ({ ...s }));
      for (const t of tokens) if (!t.is_final) this.add(view, t);
      this.segs.forEach((s, i) => {
        if (i === this.segs.length - 1 && !s.ended) return;
        if (!s.line) s.line = this.on.final(s.en.trim(), s.it.trim(), s.who);
        else if (s.sent !== s.en + s.it) this.on.revise(s.line, s.en.trim(), s.it.trim());
        s.sent = s.en + s.it;
      });
      // Le righe vecchie non ricevono più traduzioni.
      while (this.segs.length > 8 && this.segs[0].line) this.segs.shift();
      const last = view[view.length - 1];
      if (last && !last.ended) this.on.partial(last.en.trim(), last.it.trim(), last.who); else this.on.partial('');
    }
    // Un token originale apre una riga nuova quando cambia chi parla, la lingua o dopo una pausa.
    // La traduzione arriva dopo, quindi torna alla riga da cui proviene.
    add(segs, t) {
      if (t.text === '<end>') { if (segs.length) segs[segs.length - 1].ended = true; return; }
      if (t.text === '<fin>') return;
      const lang = t.language === 'it' || t.language === 'en' ? t.language : null;
      let s = segs[segs.length - 1];
      if (t.translation_status === 'translation') {
        const src = t.source_language || (lang === 'it' ? 'en' : 'it');
        s = segs.findLast(x => x.lang === src && (t.speaker == null || x.speaker === t.speaker));
        if (s) s[src === 'en' ? 'it' : 'en'] += t.text;
        return;
      }
      const l = lang || (s && s.lang) || 'en', speaker = t.speaker ?? null;
      if (!s || s.ended || s.lang !== l || s.speaker !== speaker) {
        if (!t.text.trim()) return;
        s = { lang: l, speaker, who: speaker ? `Voce ${speaker}` : '', ended: false, en: '', it: '' };
        segs.push(s);
      }
      s[l] += t.text;
    }
    audio(pcm) { if (this.ws && this.ws.readyState === 1) this.ws.send(pcm); }
    async stop() {
      const open = this.ws && this.ws.readyState === 1 && !this.closed;
      this.closed = true;
      if (open) {
        // Messaggio vuoto = fine dell'audio: aspetto le ultime parole prima di chiudere.
        await new Promise(r => { this.finished = r; this.ws.send(''); setTimeout(r, 4000); });
      }
      if (this.ws) this.ws.close();
    }
  }

  const Recognition = root.SpeechRecognition || root.webkitSpeechRecognition;

  /** Riconoscimento e traduzione già dentro Chrome: nessun account, solo su PC. */
  class BrowserEngine {
    static label = 'Chrome';
    // Le versioni con Translator accettano anche l'audio di una traccia, non solo il microfono.
    static supported = !!Recognition && 'Translator' in root && !matchMedia('(pointer: coarse)').matches;
    /** Da chiamare subito dopo il tocco: la prima volta Chrome scarica il traduttore e lo permette solo lì. */
    static prepare(progress) {
      return BrowserEngine.translator ??= root.Translator.create({
        sourceLanguage: 'en', targetLanguage: 'it',
        monitor: m => m.addEventListener('downloadprogress', e => progress(e.loaded)),
      }).catch(e => { BrowserEngine.translator = null; throw e; });
    }
    constructor(on, track) { this.on = on; this.track = track; this.draft = 0; this.fails = 0; }
    async start() {
      try { this.tr = await BrowserEngine.prepare(() => { }); }
      catch { return this.closed || this.on.fatal('Chrome non riesce a preparare la traduzione. Tocca di nuovo Inizia o aggiorna Chrome.'); }
      if (!this.closed) this.listen();
    }
    listen() {
      const rec = this.rec = new Recognition();
      rec.lang = 'en-US'; rec.continuous = true; rec.interimResults = true;
      rec.onstart = () => this.on.ready();
      rec.onresult = e => {
        this.fails = 0;
        let live = '';
        for (let i = e.resultIndex; i < e.results.length; i++) {
          const text = e.results[i][0].transcript.trim();
          if (!text) continue;
          if (e.results[i].isFinal) this.finish(text);
          else live += (live ? ' ' : '') + text;
        }
        this.preview(live);
      };
      rec.onerror = e => {
        if (e.error === 'no-speech' || e.error === 'aborted') return;
        console.warn('Chrome', e.error);
        if (e.error === 'network') this.fails++;
        else if (!this.closed) { this.closed = true; this.on.fatal('Chrome non può usare il riconoscimento vocale. Controlla i permessi del sito.'); }
      };
      // Chrome chiude da solo le sessioni lunghe: riparto subito sulla stessa traccia.
      rec.onend = () => {
        if (this.live) { this.finish(this.live); this.preview(''); }
        if (this.ended) this.ended();
        if (this.closed) return;
        if (this.fails > 5) { this.closed = true; return this.on.lost('Chrome non raggiunge il riconoscimento vocale.'); }
        setTimeout(() => { if (!this.closed) this.listen(); }, this.fails * 800);
      };
      try { rec.start(this.track); }
      catch (e) { this.closed = true; this.on.fatal('Il riconoscimento di Chrome non parte: ' + e.message); }
    }
    finish(text) { this.on.final(text, this.tr.translate(text).catch(() => '(traduzione non riuscita)')); }
    async preview(text) {
      this.live = text;
      const n = ++this.draft;
      this.on.partial(text);
      if (!text || this.busy) return;
      // Una traduzione di bozza alla volta, sempre sull'ultimo testo.
      this.busy = true;
      try { const it = await this.tr.translate(text); if (this.live && this.live.startsWith(text)) this.on.partial(this.live, it); } catch { }
      this.busy = false;
      if (n !== this.draft && this.live) this.preview(this.live);
    }
    audio() { }
    async stop() {
      this.closed = true;
      if (!this.rec) return;
      await Promise.race([new Promise(r => { this.ended = r; try { this.rec.stop(); } catch { r(); } }), new Promise(r => setTimeout(r, 2500))]);
    }
  }

  root.Motori = { azure: AzureEngine, browser: BrowserEngine, soniox: SonioxEngine };
})(globalThis);
