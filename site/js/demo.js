// Игра в браузере: те же карты, звук и оценка, что в программе для Windows.
(function () {
  'use strict';
  const S = window.Symphony, $ = id => document.getElementById(id);
  const DRUMS = [ // порядок как в ядре: бочка, малый, хай-хэт, том, крэш, напольный том, райд
    { key: 'A', color: [255, 92, 64], sides: 4, lane: 4 }, { key: 'S', color: [41, 178, 255], sides: 0, lane: 2 },
    { key: 'D', color: [255, 194, 51], sides: 3, lane: 0, cymbal: true }, { key: 'F', color: [158, 97, 255], sides: 6, lane: 3 },
    { key: 'G', color: [77, 255, 153], sides: 5, lane: 1, cymbal: true }, { key: 'H', color: [255, 92, 189], sides: 8, lane: 6 },
    { key: 'J', color: [199, 230, 255], sides: 10, lane: 5, cymbal: true }];
  const LANES = DRUMS.length, MIDDLE = (LANES - 1) / 2;
  const CODES = { KeyA: 0, KeyS: 1, KeyD: 2, KeyF: 3, KeyG: 4, KeyH: 5, KeyJ: 6 };
  const APPROACH = 1.7, LEAD = 2.4;
  const canvas = $('stage'), ctx = canvas.getContext('2d'), ui = { score: $('hudScore'), combo: $('hudCombo'), accuracy: $('hudAccuracy'), judge: $('hudJudge'), bar: $('hudBar') };
  const calm = matchMedia('(prefers-reduced-motion: reduce)').matches;
  const songs = {}, buffers = {};
  let audio, drums, master, engine, song, level = 'easy', chosen, source, startAt = 0, playing = false, loading = false, raf = 0;
  let flash = DRUMS.map(() => 9), sparks = [], judgeAt = -9, W = 0, H = 0, last = 0, music;

  S.addSong = (data, sound) => { songs[data.id] = Object.assign(data, { sound }); };
  const t = key => S.text(key);

  const load = src => new Promise((ok, no) => { const s = document.createElement('script'); s.src = src; s.onload = ok; s.onerror = () => no(new Error(src)); document.head.append(s); });
  async function decode(data) {
    const raw = atob(data.slice(data.indexOf(',') + 1)), bytes = new Uint8Array(raw.length);
    for (let i = 0; i < raw.length; i++) bytes[i] = raw.charCodeAt(i);
    return audio.decodeAudioData(bytes.buffer);
  }

  async function prepare() {
    if (!audio) {
      audio = new (window.AudioContext || window.webkitAudioContext)({ latencyHint: 'interactive' });
      master = audio.createDynamicsCompressor();
      master.connect(audio.destination);
    }
    if (audio.state === 'suspended') await audio.resume();
    if (!drums) { if (!S.drums) await load('songs/drums.js'); drums = await Promise.all(S.drums.map(decode)); }
  }

  function strikeSound(drum, volume) {
    const s = audio.createBufferSource(), g = audio.createGain();
    s.buffer = drums[drum]; g.gain.value = volume; s.connect(g).connect(master); s.start();
  }

  async function play() {
    if (loading) return;
    loading = true;
    stop();
    $('panel').hidden = true; $('results').hidden = true; $('wait').hidden = false;
    try {
      await prepare();
      if (!songs[chosen]) await load('songs/' + chosen + '.js');
      song = songs[chosen];
      buffers[chosen] = buffers[chosen] || await decode(song.sound);
    } catch (e) { loading = false; $('wait').hidden = true; $('panel').hidden = false; $('demoError').hidden = false; return; }
    const flat = song.levels[level], notes = [];
    for (let i = 0; i < flat.length; i += 3) notes.push({ time: flat[i], drum: flat[i + 1], strong: flat[i + 2] >= 0.9 });
    engine = new S.Engine(notes);
    source = audio.createBufferSource(); music = audio.createGain(); music.gain.value = 0.75;
    source.buffer = buffers[chosen]; source.connect(music).connect(master);
    startAt = audio.currentTime + LEAD;
    source.start(startAt);
    sparks = []; judgeAt = -9; playing = true; loading = false;
    $('wait').hidden = true; $('hud').hidden = false;
    canvas.focus({ preventScroll: true });
    canvas.parentElement.scrollIntoView({ block: 'center', behavior: calm ? 'auto' : 'smooth' });
    loop();
  }

  function stop() {
    if (source) { try { source.stop(); } catch (e) { /* ещё не начат */ } source = null; }
    playing = false;
    $('hud').hidden = true;
  }

  // Звук слышен позже, чем запланирован: задержка вывода вычитается и из картинки, и из ударов.
  const latency = () => (audio.outputLatency || audio.baseLatency || 0);
  function songTime(eventStamp) {
    const passed = eventStamp ? Math.max(0, Math.min(0.1, (performance.now() - eventStamp) / 1000)) : 0;
    return audio.currentTime - startAt - latency() - passed;
  }

  function strike(drum, stamp) {
    flash[drum] = 0;
    if (!drums) return;
    strikeSound(drum, 0.9);
    if (!playing || audio.state !== 'running') return;
    const r = engine.hit(drum, songTime(stamp));
    if (!r || r.grade === 'extra') return;
    judge(t(r.grade) + (r.grade === 'good' ? ' · ' + t(r.error < 0 ? 'early' : 'late') : ''), DRUMS[drum].color);
    if (!calm) for (let i = 0; i < 14; i++) sparks.push({ drum, a: Math.random() * Math.PI * 2, v: 0.4 + Math.random(), age: 0 });
  }
  function judge(text, c) { ui.judge.textContent = text; ui.judge.style.color = `rgb(${c.map(v => Math.min(255, v + 50))})`; judgeAt = performance.now(); ui.judge.classList.remove('pop'); void ui.judge.offsetWidth; ui.judge.classList.add('pop'); }

  function pauseToggle() {
    if (!playing) return;
    if (audio.state === 'running') { audio.suspend(); $('pause').hidden = false; } else { audio.resume(); $('pause').hidden = true; }
  }

  function finish() {
    engine.finish(); stop();
    const e = engine, mean = e.errors.length ? e.errors.reduce((a, b) => a + b, 0) / e.errors.length : 0;
    $('rRank').textContent = e.rank;
    const values = { rScore: e.score.toLocaleString('ru-RU'), rAccuracy: (e.accuracy * 100).toFixed(1) + '%', rCombo: e.maxCombo, rPerfect: e.perfect, rGood: e.good, rMiss: e.miss, rMean: Math.round(mean) + ' ' + t('ms') };
    for (const id in values) $(id).textContent = values[id];
    $('rTitle').textContent = S.songName(song.id);
    $('results').hidden = false;
    $('again').focus({ preventScroll: true });
  }

  // ---------- Рисование ----------

  function resize() {
    const r = canvas.getBoundingClientRect(), k = Math.min(2, devicePixelRatio || 1);
    W = r.width; H = r.height;
    canvas.width = Math.round(W * k); canvas.height = Math.round(H * k);
    ctx.setTransform(k, 0, 0, k, 0, 0);
    if (!playing) draw(0);
  }
  // depth 0 — барабан, 1 — горизонт
  function project(lane, depth) {
    const z = 1 / (1 + depth * 3.4), spread = Math.min(W * 0.92, H * 1.35);
    return { x: W / 2 + (lane - MIDDLE) * spread / LANES * z, y: H * 0.1 + (H * 0.69) * z, s: spread / LANES * z };
  }
  const rgba = (c, a) => `rgba(${c[0]},${c[1]},${c[2]},${a})`;

  function shape(sides, x, y, rx, ry) {
    ctx.beginPath();
    if (!sides) ctx.ellipse(x, y, rx, ry, 0, 0, Math.PI * 2);
    else for (let i = 0; i <= sides; i++) { const a = -Math.PI / 2 + i / sides * Math.PI * 2; ctx[i ? 'lineTo' : 'moveTo'](x + Math.cos(a) * rx, y + Math.sin(a) * ry); }
    ctx.closePath();
  }

  function draw(dt) {
    const now = playing ? songTime() : -9, beat = song && playing ? now * song.bpm / 60 : performance.now() / 700, pulse = Math.pow(1 - (beat - Math.floor(beat)), 3) * (playing && now > 0 && !calm ? 1 : 0.25);
    const g = ctx.createLinearGradient(0, 0, 0, H);
    g.addColorStop(0, '#0b0d22'); g.addColorStop(0.45, '#0a0a1a'); g.addColorStop(1, '#05050c');
    ctx.globalCompositeOperation = 'source-over';
    ctx.fillStyle = g; ctx.fillRect(0, 0, W, H);
    ctx.globalCompositeOperation = 'lighter';
    // прожекторы
    for (let i = 0; i < 6; i++) {
      const side = i < 3 ? -1 : 1, x = W / 2 + side * W * (0.14 + (i % 3) * 0.15), sway = Math.sin(beat * 0.39 + i * 1.7) * W * 0.12, c = i % 2 ? [120, 60, 255] : [40, 140, 255];
      const l = ctx.createLinearGradient(x, 0, x + sway, H * 0.8);
      l.addColorStop(0, rgba(c, 0.055 + pulse * 0.035)); l.addColorStop(1, rgba(c, 0));
      ctx.fillStyle = l;
      // Несколько вложенных клиньев дают мягкий край луча.
      for (let k = 1; k <= 6; k++) { const w = W * 0.016 * k; ctx.beginPath(); ctx.moveTo(x - k, 0); ctx.lineTo(x + k, 0); ctx.lineTo(x + sway + w, H * 0.8); ctx.lineTo(x + sway - w, H * 0.8); ctx.fill(); }
    }
    // дорожки
    DRUMS.forEach((d, i) => {
      const a = project(d.lane - 0.42, 0), b = project(d.lane + 0.42, 0), c = project(d.lane + 0.42, 1), e = project(d.lane - 0.42, 1), hit = Math.max(0, 1 - flash[i] * 5);
      const l = ctx.createLinearGradient(0, a.y, 0, c.y);
      l.addColorStop(0, rgba(d.color, 0.17 + hit * 0.3)); l.addColorStop(1, rgba(d.color, 0));
      ctx.fillStyle = l; ctx.beginPath(); ctx.moveTo(a.x, a.y); ctx.lineTo(b.x, b.y); ctx.lineTo(c.x, c.y); ctx.lineTo(e.x, e.y); ctx.fill();
      ctx.lineWidth = 1.5; ctx.strokeStyle = l; ctx.beginPath(); ctx.moveTo(a.x, a.y); ctx.lineTo(e.x, e.y); ctx.moveTo(b.x, b.y); ctx.lineTo(c.x, c.y); ctx.stroke();
    });
    // линии долей
    if (playing) for (let k = Math.ceil(beat); ; k++) {
      const depth = (k * 60 / song.bpm - now) / APPROACH;
      if (depth > 1) break;
      if (depth < 0) continue;
      const a = project(-0.42, depth), b = project(LANES - 0.58, depth);
      ctx.strokeStyle = `rgba(150,170,255,${(k % song.beats === 0 ? 0.42 : 0.15) * (1 - depth)})`; ctx.lineWidth = 1 + (1 - depth);
      ctx.beginPath(); ctx.moveTo(a.x, a.y); ctx.lineTo(b.x, b.y); ctx.stroke();
    }
    // барабаны
    ctx.globalCompositeOperation = 'source-over';
    DRUMS.forEach((d, i) => {
      const p = project(d.lane, 0), hit = Math.max(0, 1 - flash[i] * 5), cymbal = d.cymbal, r = p.s * 0.42, y = p.y + hit * 3, depth = cymbal ? 5 : r * 0.62;
      if (!cymbal) {
        const side = ctx.createLinearGradient(p.x - r, 0, p.x + r, 0);
        side.addColorStop(0, '#0c0818'); side.addColorStop(0.3, '#4a2b8f'); side.addColorStop(0.5, '#2a1658'); side.addColorStop(1, '#07050f');
        ctx.fillStyle = side; ctx.beginPath(); ctx.ellipse(p.x, y + depth, r, r * 0.36, 0, 0, Math.PI); ctx.lineTo(p.x - r, y); ctx.ellipse(p.x, y, r, r * 0.36, 0, Math.PI, 0, true); ctx.fill();
      }
      const skin = ctx.createRadialGradient(p.x - r * 0.25, y - r * 0.1, 0, p.x, y, r);
      if (cymbal) { skin.addColorStop(0, '#ffe9a8'); skin.addColorStop(0.5, '#c98e2c'); skin.addColorStop(1, '#6d4512'); } else { skin.addColorStop(0, '#f4f1ea'); skin.addColorStop(1, '#a9a6b4'); }
      ctx.fillStyle = skin; ctx.beginPath(); ctx.ellipse(p.x, y, r, r * 0.36, 0, 0, Math.PI * 2); ctx.fill();
      ctx.save(); ctx.shadowColor = rgba(d.color, 1); ctx.shadowBlur = 10 + hit * 26; ctx.strokeStyle = rgba(d.color, 0.95); ctx.lineWidth = 3 + hit * 3; ctx.stroke(); ctx.restore();
      ctx.fillStyle = rgba(d.color.map(v => Math.min(255, v + 60)), 0.95); ctx.font = `600 ${Math.max(13, r * 0.26)}px Bahnschrift, "Segoe UI", sans-serif`; ctx.textAlign = 'center';
      ctx.fillText(d.key, p.x, p.y + Math.max(depth, r * 0.36) + r * 0.36 + 18);
      flash[i] += dt;
    });
    // ноты: дальние рисуются первыми
    ctx.globalCompositeOperation = 'lighter';
    if (playing) for (let i = engine.notes.length - 1; i >= engine.first; i--) {
      const n = engine.notes[i], left = n.time - now;
      if (left > APPROACH || engine.states[i]) continue;
      const depth = Math.max(-0.02, left / APPROACH), d = DRUMS[n.drum], p = project(d.lane, depth), r = p.s * (n.strong ? 0.35 : 0.29), fade = Math.min(1, (1 - depth) * 5) * (left < 0 ? 0.4 : 1);
      const halo = ctx.createRadialGradient(p.x, p.y, 0, p.x, p.y, r * 1.9);
      halo.addColorStop(0, rgba(d.color, 0.5 * fade)); halo.addColorStop(1, rgba(d.color, 0));
      ctx.fillStyle = halo; ctx.fillRect(p.x - r * 2, p.y - r * 2, r * 4, r * 4);
      ctx.fillStyle = rgba(d.color, 0.85 * fade); shape(d.sides, p.x, p.y, r, r * 0.5); ctx.fill();
      ctx.fillStyle = `rgba(255,255,255,${0.55 * fade})`; shape(d.sides, p.x, p.y - r * 0.05, r * 0.5, r * 0.24); ctx.fill();
    }
    // искры
    sparks = sparks.filter(s => (s.age += dt) < 0.5);
    for (const s of sparks) {
      const p = project(DRUMS[s.drum].lane, 0), far = p.s * (0.35 + s.age * 2.2 * s.v), k = 1 - s.age * 2;
      ctx.strokeStyle = rgba(DRUMS[s.drum].color, k); ctx.lineWidth = 2.5 * k + 0.5;
      ctx.beginPath(); ctx.moveTo(p.x + Math.cos(s.a) * far, p.y + Math.sin(s.a) * far * 0.5); ctx.lineTo(p.x + Math.cos(s.a) * far * 1.18, p.y + Math.sin(s.a) * far * 0.59); ctx.stroke();
    }
    ctx.globalCompositeOperation = 'source-over';
    if (playing && now < 0 && now > -4 * 60 / song.bpm) { ctx.fillStyle = '#fff'; ctx.font = `700 ${H * 0.17}px Bahnschrift, "Segoe UI", sans-serif`; ctx.textAlign = 'center'; ctx.fillText(Math.ceil(-now * song.bpm / 60), W / 2, H * 0.42); }
  }

  function loop() {
    cancelAnimationFrame(raf);
    last = performance.now();
    const step = () => {
      if (!playing) return;
      const stamp = performance.now(), dt = Math.min(0.05, (stamp - last) / 1000), now = songTime();
      last = stamp;
      if (engine.advance(now - 0.05)) judge(t('miss'), [150, 155, 175]);
      if (now > song.duration) { finish(); draw(dt); return; }
      ui.score.textContent = engine.score.toLocaleString('ru-RU');
      ui.combo.textContent = engine.combo >= 5 ? engine.combo + '  ×' + S.multiplier(engine.combo) : '';
      ui.accuracy.textContent = (engine.accuracy * 100).toFixed(1) + '%';
      ui.bar.style.transform = `scaleX(${Math.max(0, Math.min(1, now / song.duration))})`;
      ui.judge.style.opacity = stamp - judgeAt < 480 ? 1 : 0;
      draw(dt);
      raf = requestAnimationFrame(step);
    };
    raf = requestAnimationFrame(step);
  }

  // ---------- Управление ----------

  addEventListener('keydown', e => {
    if (e.ctrlKey || e.metaKey || e.altKey) return;
    if (e.code in CODES) { if (playing && !e.repeat) { e.preventDefault(); strike(CODES[e.code], e.timeStamp); } }
    else if (e.code === 'Escape' && playing) { e.preventDefault(); pauseToggle(); }
  });
  canvas.addEventListener('pointerdown', e => {
    if (!playing) return;
    e.preventDefault();
    const r = canvas.getBoundingClientRect(), x = e.clientX - r.left, lane = Math.round((x - W / 2) / (Math.min(W * 0.92, H * 1.35) / LANES) + MIDDLE);
    const drum = DRUMS.findIndex(d => d.lane === Math.max(0, Math.min(LANES - 1, lane)));
    strike(drum, e.timeStamp);
  });
  document.addEventListener('visibilitychange', () => { if (document.hidden && playing && audio.state === 'running') pauseToggle(); });
  $('play').onclick = play; $('again').onclick = play; $('resume').onclick = pauseToggle;
  $('leave').onclick = () => { audio.resume(); $('pause').hidden = true; stop(); $('panel').hidden = false; draw(0); };
  $('other').onclick = () => { $('results').hidden = true; $('panel').hidden = false; };
  document.querySelectorAll('[data-song]').forEach((b, i) => { b.onclick = () => choose(b); if (!i) choose(b); });
  document.querySelectorAll('[data-level]').forEach(b => { b.onclick = () => { level = b.dataset.level; document.querySelectorAll('[data-level]').forEach(o => o.setAttribute('aria-pressed', o === b)); }; });
  function choose(b) { chosen = b.dataset.song; document.querySelectorAll('[data-song]').forEach(o => o.setAttribute('aria-pressed', o === b)); }
  new ResizeObserver(resize).observe(canvas);
  S.demo = { play, strike, time: songTime, get engine() { return engine; }, get playing() { return playing; } };
})();
