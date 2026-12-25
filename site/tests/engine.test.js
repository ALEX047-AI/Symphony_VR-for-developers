// node site/tests/engine.test.js <каталог команды symphony-cli site>
const fs = require('fs'), path = require('path'), { Engine } = require('../js/engine.js');
const dir = process.argv[2], vectors = JSON.parse(fs.readFileSync(path.join(dir, 'vectors.json'), 'utf8'));
let failed = 0;
for (const v of vectors) {
  const flat = JSON.parse(fs.readFileSync(path.join(dir, v.id + '.json'), 'utf8')).levels[v.level], notes = [];
  for (let i = 0; i < flat.length; i += 3) notes.push({ time: flat[i], drum: flat[i + 1] });
  const e = new Engine(notes);
  for (let i = 0; i < v.hits.length; i += 2) e.hit(v.hits[i + 1], v.hits[i]);
  e.finish();
  const got = { score: e.score, combo: e.maxCombo, perfect: e.perfect, good: e.good, miss: e.miss, extra: e.extra, rank: e.rank };
  for (const k in got) if (got[k] !== v[k]) { failed++; console.log(`ОШИБКА ${v.id} ${v.level}: ${k} ${got[k]}, ожидалось ${v[k]}`); }
  if (Math.abs(e.accuracy - v.accuracy) > 1e-9) { failed++; console.log(`ОШИБКА ${v.id} ${v.level}: точность`); }
}
console.log(failed ? `Расхождений: ${failed}` : `OK: ${vectors.length} прогонов совпали с ядром на C#`);
process.exit(failed || !vectors.length ? 1 : 0);
