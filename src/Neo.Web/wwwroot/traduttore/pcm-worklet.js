// Converte l'audio in PCM 16 bit mono a 16 kHz e lo manda a blocchi di 100 ms.
class PcmWorklet extends AudioWorkletProcessor {
  constructor() {
    super();
    this.ratio = sampleRate / 16000;
    this.sum = 0; this.count = 0; this.pos = 0;
    this.out = new Int16Array(1600); this.n = 0; this.energy = 0;
  }
  process(inputs) {
    const ch = inputs[0][0];
    const len = ch ? ch.length : 128;   // senza segnale manda silenzio, così il flusso resta aperto
    for (let i = 0; i < len; i++) {
      this.sum += ch ? ch[i] : 0; this.count++; this.pos++;
      if (this.pos < this.ratio) continue;
      this.pos -= this.ratio;
      const v = Math.max(-1, Math.min(1, this.sum / this.count));
      this.sum = 0; this.count = 0;
      this.out[this.n++] = v * 32767; this.energy += v * v;
      if (this.n === this.out.length) {
        this.port.postMessage({ pcm: this.out.buffer, level: Math.sqrt(this.energy / this.n) }, [this.out.buffer]);
        this.out = new Int16Array(1600); this.n = 0; this.energy = 0;
      }
    }
    return true;
  }
}
registerProcessor('pcm', PcmWorklet);
