// Русский текст находится в разметке, английский — здесь.
(function () {
  'use strict';
  const en = {
    'nav.demo': 'Play', 'nav.stages': 'Stages', 'nav.modes': 'Modes', 'nav.inside': 'How it works', 'nav.team': 'Team',
    'hero.title': 'The stage is yours. Keep the beat.', 'hero.text': 'Symphony VR puts you behind a virtual drum kit. Notes fly along the lanes, you strike in time, and the program measures every hit to the millisecond.', 'hero.play': 'Play in the browser', 'hero.download': 'Windows version',
    'demo.title': 'Try it right here', 'demo.text': 'The same songs, maps and scoring rules as in the Windows version. Use the A S D F G H J keys or tap the drums.', 'demo.songs': 'Songs', 'demo.level': 'Difficulty', 'demo.start': 'Play', 'demo.wait': 'Preparing the sound…', 'demo.pause': 'Paused', 'demo.resume': 'Resume', 'demo.leave': 'Finish', 'demo.again': 'Play again', 'demo.other': 'Another song', 'demo.error': 'The sound did not load. Refresh the page and try again.',
    'song.first-step': 'First Step', 'song.turkish-march': 'Turkish March', 'song.ode-to-joy': 'Ode to Joy', 'song.mountain-king': 'In the Hall of the Mountain King', 'song.korobeiniki': 'Korobeiniki', 'song.kalinka': 'Kalinka', 'song.neon-avenue': 'Neon Avenue', 'song.granite-reef': 'Granite Reef', 'song.midnight-swing': 'Midnight Swing', 'song.salty-breeze': 'Salty Breeze', 'song.rain-window': 'Rain on the Window', 'song.no-brakes': 'No Brakes',
    'genre.pop': 'pop', 'genre.synthwave': 'synthwave', 'genre.rock': 'rock', 'genre.jazz': 'jazz', 'genre.classic': 'classical', 'genre.folk': 'folk', 'genre.latin': 'latin', 'genre.lofi': 'lo-fi', 'level.easy': 'Easy', 'level.normal': 'Normal', 'level.hard': 'Hard',
    perfect: 'Perfect', good: 'Good', miss: 'Miss', early: 'early', late: 'late', ms: 'ms', 'r.score': 'Score', 'r.accuracy': 'Accuracy', 'r.combo': 'Best combo', 'r.mean': 'Mean error', 'r.miss': 'Missed',
    'stages.title': 'Three stages, each with its own sound', 'stages.hall': 'Concert hall', 'stages.hall.text': 'An organ, balconies and chandeliers. The drums ring with a warm, long reverb.', 'stages.arena': 'Arena', 'stages.arena.text': 'Spotlights move with the bars, the screen shows the music and the crowd jumps in time.', 'stages.studio': 'Practice studio', 'stages.studio.text': 'Calm light and a dry sound that reveals every inaccuracy.',
    'modes.title': 'More than playing a song', 'modes.composer': 'Composer', 'modes.composer.text': 'Pick a number from 0 to 99,999 and a style, and the program writes a song with a drum part. The same number always gives the same music.', 'modes.training': 'Training', 'modes.training.text': 'Twenty-two lessons from the first hit to bossa nova with demonstrations, slow practice of a fragment and a plan based on your mistakes.', 'modes.echo': 'Echo', 'modes.echo.text': 'The program plays a bar and you repeat it by ear. Nothing on stage gives a hint.', 'modes.concert': 'Concert', 'modes.concert.text': 'An evening programme on several stages with a total score. Arrange your own or just listen.', 'modes.rival': 'Rival and duet', 'modes.rival.text': 'A duel with a virtual drummer who adapts to you, or two players on one keyboard.', 'modes.create': 'Create', 'modes.create.text': 'A map editor for your own music and a workshop where steps become your own rhythm.',
    'inside.title': 'How the precision works', 'inside.text': 'The time of a hit comes from the input event, not from the frame. That is why the score is the same on a fast and on a slow computer.', 'inside.chart': 'Timing windows: perfect within 50 ms, good within 120 ms', 'inside.note': 'note', 'inside.perfect': 'within 50 ms, 100 points', 'inside.good': 'within 120 ms, 50 points',
    'facts.sound': 'Sound', 'facts.sound.text': 'Music and drums are synthesised by the program. No third-party recordings, classical melodies are in the public domain.', 'facts.models': 'Models', 'facts.models.text': 'The kit, people and stages are built from formulas, so the whole program stays small.', 'facts.tests': 'Testing', 'facts.tests.text': 'Automatic tests check the core, and a robot plays the finished build and compares the sound with the clock.', 'facts.vr': 'Headset', 'facts.vr.text': 'Stick control through OpenXR is written and checked on a motion model. Tests on Meta Quest 3 are still ahead.',
    'dl.title': 'Symphony VR for Windows', 'dl.text': 'Windows 10 or 11, 64-bit. No installation: unpack the archive and run SymphonyVR.exe.', 'dl.version': 'Version', 'dl.button': 'Download', 'dl.none': 'The archive is next to the site, in the Windows program folder.',
    'team.title': 'Team', 'team.s': 'Alexander Sukharev', 'team.s.role': 'Author and curator', 'team.t': 'Fyodor Telepnyov', 'team.o': 'Yaroslav Ozherelyev', 'team.p': 'Prokhor Sergeev', 'team.member': 'Team member', 'footer.top': 'Back to top',
    'alt.arena': 'A drum kit on the arena stage, facing musicians and the audience', 'alt.arena2': 'The arena with spotlights and a screen', 'alt.hall': 'The concert hall with an organ, balconies and chandeliers', 'alt.studio': 'The practice studio with a parquet floor and guitars on the wall', 'alt.composer': 'The composer screen', 'alt.results': 'The results screen', 'alt.canvas': 'Game field: seven lanes and seven instruments'
  };
  const ru = { miss: 'Мимо', early: 'рано', late: 'поздно' };
  const kinds = [['data-t', e => e.textContent, (e, v) => { e.textContent = v; }], ['data-ta', e => e.alt, (e, v) => { e.alt = v; }], ['data-tl', e => e.getAttribute('aria-label'), (e, v) => e.setAttribute('aria-label', v)]];
  for (const [attribute, get] of kinds) document.querySelectorAll(`[${attribute}]`).forEach(e => { ru[e.getAttribute(attribute)] = get(e); });
  let lang = 'ru';
  try { lang = localStorage.getItem('symphony-lang') || lang; } catch (e) { /* хранилище может быть закрыто */ }
  const button = document.getElementById('lang');
  function apply() {
    const words = lang === 'en' ? en : ru;
    document.documentElement.lang = lang;
    for (const [attribute, , set] of kinds) document.querySelectorAll(`[${attribute}]`).forEach(e => set(e, words[e.getAttribute(attribute)] || ru[e.getAttribute(attribute)]));
    button.textContent = lang === 'en' ? 'RU' : 'EN';
    button.setAttribute('aria-label', lang === 'en' ? 'Русская версия' : 'Switch to English');
  }
  button.onclick = () => { lang = lang === 'en' ? 'ru' : 'en'; try { localStorage.setItem('symphony-lang', lang); } catch (e) { /* не страшно */ } apply(); };
  apply();
  const get = document.getElementById('get');
  if (!get.getAttribute('href')) { get.hidden = true; document.getElementById('noget').hidden = false; }
  window.Symphony = Object.assign(window.Symphony || {}, { text: k => (lang === 'en' ? en : ru)[k] || ru[k] || k, songName: id => (lang === 'en' ? en : ru)['song.' + id] });
})();
