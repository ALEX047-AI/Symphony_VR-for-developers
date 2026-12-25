// Оценка ударов. Повторяет Assets/Symphony/Core/RhythmEngine.cs; совпадение проверяет site/tests/engine.test.js.
(function (root) {
  'use strict';
  const PERFECT = 0.05, GOOD = 0.12, EPS = 1e-6;
  const multiplier = combo => combo >= 50 ? 4 : combo >= 25 ? 3 : combo >= 10 ? 2 : 1;
  const rankFor = a => a >= 0.95 ? 'S' : a >= 0.9 ? 'A' : a >= 0.8 ? 'B' : a >= 0.7 ? 'C' : 'D';

  class Engine {
    /** notes: [{time, drum}] по возрастанию времени */
    constructor(notes) {
      this.notes = notes;
      this.states = new Uint8Array(notes.length); // 0 ждёт, 1 попадание, 2 пропуск
      this.first = 0;
      this.resolved = -Infinity;
      this.score = this.combo = this.maxCombo = this.perfect = this.good = this.miss = this.extra = 0;
      this.errors = [];
    }
    get accuracy() { const n = this.perfect + this.good + this.miss; return n ? (this.perfect * 100 + this.good * 50) / (n * 100) : 0; }
    get rank() { return rankFor(this.accuracy); }
    get done() { return this.perfect + this.good + this.miss === this.notes.length; }

    advance(time) {
      if (time <= this.resolved) return 0;
      this.resolved = time;
      let missed = 0;
      for (; this.first < this.notes.length; this.first++) {
        if (this.states[this.first]) continue;
        if (time <= this.notes[this.first].time + GOOD + EPS) break;
        this.fail(this.first); missed++;
      }
      return missed;
    }
    hit(drum, time) {
      if (time < this.resolved) return null;
      this.advance(time);
      let best = -1, bestError = 0;
      for (let i = this.first; i < this.notes.length; i++) {
        const error = time - this.notes[i].time;
        if (error < 0 && -error > GOOD + EPS) break;
        if (this.notes[i].drum !== drum || this.states[i] || Math.abs(error) > GOOD + EPS) continue;
        if (best < 0 || Math.abs(error) < Math.abs(bestError)) { best = i; bestError = error; }
      }
      if (best < 0) { this.extra++; return { grade: 'extra' }; }
      this.states[best] = 1;
      this.maxCombo = Math.max(this.maxCombo, ++this.combo);
      const perfect = Math.abs(bestError) <= PERFECT + EPS;
      if (perfect) this.perfect++; else this.good++;
      this.score += (perfect ? 100 : 50) * multiplier(this.combo);
      this.errors.push(bestError * 1000);
      return { grade: perfect ? 'perfect' : 'good', error: bestError * 1000 };
    }
    finish() { for (; this.first < this.notes.length; this.first++) if (!this.states[this.first]) this.fail(this.first); }
    fail(i) { this.states[i] = 2; this.miss++; this.combo = 0; }
  }
  const api = { Engine, multiplier, rankFor };
  if (typeof module !== 'undefined') module.exports = api; else root.Symphony = Object.assign(root.Symphony || {}, api);
})(this);
