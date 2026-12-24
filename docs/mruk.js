'use strict';
{
const $ = id => document.getElementById(id);
const el = (tag, props = {}, ...kids) => { const n = Object.assign(document.createElement(tag), props); n.append(...kids); return n; };

/* ---- The characters. Pictures: clips/{skin}-{clip}.json, made by scripts/build-site.py from the app's own frames. */

const FPS = 20;
const CLIPS = { idle: 40, peek: 56, unfold: 26, work_in: 11, work: 48, wait_in: 10, wait: 48, done_in: 11, done: 40, fail_in: 16, fail: 48 };
const MOODS = [
  { id: 'idle', name: 'Idle', eye: '#9fbeb7' }, { id: 'work', name: 'Working', eye: '#75dbd4', sound: 'wake' },
  { id: 'wait', name: 'Needs you', eye: '#ffb627', sound: 'waiting' }, { id: 'done', name: 'Finished', eye: '#91e196', sound: 'done' },
  { id: 'fail', name: 'Failed', eye: '#f0524f', sound: 'failed' }];
const SKINS = {
  kasztan: { name: 'Kasztan', meaning: 'Kind, Attentive, Slightly Zany Tinkerer, Always Nearby', word: 'chestnut', ground: '#cdd6a0', ink: '#1b1827', letters: ['Kind', 'Attentive', 'Slightly', 'Zany', 'Tinkerer', 'Always', 'Nearby'],
    about: 'A clockwork chestnut. He unfolds from his shell when there is work.' },
  ognik: { name: 'Ognik', meaning: 'Occasionally Grumpy, Nonetheless Incredibly Kind', word: 'little flame', ground: '#17343a', ink: '#ffffff', letters: ['Occasionally', 'Grumpy', 'Nonetheless', 'Incredibly', 'Kind'],
    about: 'A will-o\'-the-wisp under a candle snuffer. He glows in the colour of the mood.' },
  zjawa: { name: 'Zjawa', meaning: 'Zero Jumpscares, Awfully Well-mannered Apparition', word: 'apparition', ground: '#a8443b', ink: '#ffffff', letters: ['Zero', 'Jumpscares', 'Awfully', 'Well-mannered', 'Apparition'],
    about: 'An embroidered linen sheet with a wind-up key and one wheel.' },
  piksel: { name: 'Piksel', meaning: 'Politely Indicates Killed Sessions, Errors, Loops', word: 'pixel', ground: '#f2b991', ink: '#1b1827', letters: ['Politely', 'Indicates', 'Killed', 'Sessions', 'Errors', 'Loops'],
    about: 'A lacquered pixel imp that is always slightly coming apart.' },
};

const packs = new Map();
const load = (skin, clip) => {
  const key = `${skin}-${clip}`;
  if (!packs.has(key)) {
    const pack = { frames: null };
    pack.ready = fetch(`clips/${key}.json`).then(r => r.ok ? r.json() : Promise.reject(r.status))
      .then(list => { pack.frames = list; }).catch(() => packs.delete(key));
    packs.set(key, pack);
  }
  return packs.get(key);
};
const bitmap = base64 => createImageBitmap(new Blob([Uint8Array.from(atob(base64), c => c.charCodeAt(0))], { type: 'image/webp' }));

const calm = matchMedia('(prefers-reduced-motion: reduce)');
let held = false;
const still = () => held || calm.matches;

/* The same rules as SkinPlayer.cs: finish the loop at speed, go through the open standing pose, enter the next one. */
class Robot {
  constructor(canvas, skin, mood = 'idle') {
    Object.assign(this, { canvas, skin, pen: canvas.getContext('2d'), target: mood, pose: mood, step: 'loop', clip: mood, at: 0, back: false, peek: 2, seen: false, shown: '', busy: false });
    new IntersectionObserver(([e]) => { this.seen = e.isIntersecting; }, { rootMargin: '150px' }).observe(canvas);
  }
  set(mood) { this.target = mood; }
  wear(skin) { this.skin = skin; }
  len(clip) { return clip === 'stand' ? 1 : CLIPS[clip]; }
  play(step, clip, back = false) { Object.assign(this, { step, clip, back }); }
  entry(pose) { return pose === 'idle' ? 'unfold' : pose + '_in'; }
  next() {
    const to = this.target;
    if (this.step === 'loop' && to === this.pose) {
      this.clip = this.pose === 'idle' && --this.peek <= 0 ? 'peek' : this.pose;
      if (this.clip === 'peek') this.peek = 4 + Math.floor(Math.random() * 5);
    } else if (this.step === 'loop' && this.pose !== 'stand') this.play('leave', this.entry(this.pose), this.pose !== 'idle');
    else if (this.step !== 'enter' && to !== 'stand') { this.pose = to; this.play('enter', this.entry(to), to === 'idle'); }
    else if (this.step === 'leave') { this.pose = 'stand'; this.play('loop', 'stand'); }
    else this.play('loop', this.pose);
  }
  tick(seconds) {
    if (!this.seen) return;
    if (still()) {
      this.pose = this.target; this.at = 0; this.play('loop', this.pose);
      if (this.pose === 'stand') return this.draw('unfold', CLIPS.unfold - 1);
      return this.draw(this.pose, { idle: 0, work: 10, wait: 12, done: 15, fail: 30 }[this.pose] ?? 0);
    }
    // Wait for pictures that are still on their way, and fetch the next ones early.
    if (this.target !== this.pose) for (const clip of this.target === 'stand' ? ['unfold'] : [this.entry(this.target), this.target]) load(this.skin, clip);
    if (!load(this.skin, this.clip === 'stand' ? 'unfold' : this.clip).frames) return;
    this.at += Math.min(seconds, .25) * FPS * (this.step === 'loop' && this.target !== this.pose ? 3 : 1);
    while (this.at >= this.len(this.clip)) { this.at -= this.len(this.clip); this.next(); }
    if (this.clip === 'stand') return this.draw('unfold', CLIPS.unfold - 1);
    const i = Math.floor(this.at);
    this.draw(this.clip, this.back ? CLIPS[this.clip] - 1 - i : i);
  }
  async draw(clip, i) {
    const name = `${this.skin}/${clip}-${i}`;
    if (this.busy || name === this.shown) return;
    const { frames } = load(this.skin, clip);
    if (!frames) return;
    this.busy = true;
    try {
      const picture = await bitmap(frames[i]);
      this.pen.clearRect(0, 0, 440, 400);
      this.pen.drawImage(picture, 0, 0);
      picture.close();
      this.shown = name;
    } finally { this.busy = false; }
  }
}

const robots = [];
const robot = (canvas, skin, mood) => { const r = new Robot(canvas, skin, mood); robots.push(r); return r; };
let last = performance.now();
const loop = now => { const s = (now - last) / 1000; last = now; for (const r of robots) r.tick(s); sway(s); requestAnimationFrame(loop); };
requestAnimationFrame(loop);

// One player for everything: Safari only lets a player start by itself once a click has started it before.
const player = new Audio();
let speech = null;
const play = file => { speech = null; player.src = `sounds/${file}.mp3`; player.play().catch(e => { if (e.name !== 'AbortError') setSound(false, 'Sound is blocked here'); }); };

/* ---- Glass bubbles. */

const plain = text => el('div', { className: 'plain', textContent: text });
const hint = text => el('div', { className: 'hint', textContent: text });
const code = text => el('div', { className: 'code', textContent: text });
const point = text => el('div', { className: 'point' }, el('span', { textContent: text }));
const choices = (...list) => el('div', { className: 'choices' }, ...list.map(([text, strong, act]) =>
  el('button', { type: 'button', className: 'button' + (strong ? ' strong' : ''), textContent: text, onclick: act })));

/* ---- The replay in the hero. */

const hero = robot($('hero'), 'kasztan', 'idle');
const say = $('say'), lines = $('lines');
let sound = false, run = 0, asking = false, over = false, usage = 37;
const setSound = (on, text = on ? 'Turn sound off' : 'Turn sound on') => { sound = on; $('sound').classList.toggle('on', on); $('sound').querySelector('span').textContent = text; };
const heroSound = name => { if (sound) play(`${hero.skin}-${name}`); };

/* He talks while his answer can be read, and stretches a little with every syllable. The same as RobotWindow.Talk and RobotControl.cs. */
const moves = fetch('sounds/talk.json').then(r => r.json()).catch(() => ({}));
let phrase = 0, stretch = 0;
async function talk() {
  if (!sound) return;
  const { skin } = hero, count = 5;
  phrase = 1 + (phrase + Math.floor(Math.random() * (count - 1))) % count; // Never the same twice in a row.
  play(`${skin}-talk-${phrase}`);
  const mine = speech = { moves: [] };
  mine.moves = (await moves)[skin]?.[phrase - 1] ?? [];
}
function hush() { if (speech) player.pause(); speech = null; }
function sway(seconds) {
  const open = speech && !player.paused && !still() ? speech.moves[Math.floor(player.currentTime * FPS)] ?? 0 : 0;
  const next = stretch + (open - stretch) * (1 - .5 ** (seconds * FPS));
  stretch = next < .01 && !open ? 0 : next;
  hero.canvas.style.transform = stretch ? `scale(${1 - .015 * stretch}, ${1 + .035 * stretch})` : '';
}
const bubble = (...kids) => { say.hidden = kids.length === 0; say.replaceChildren(...kids); };
const line = (kind, text) => lines.append(el('div', { className: kind, textContent: text }));
const wait = ms => new Promise(r => setTimeout(r, ms));
const mood = (id, name) => { hero.set(id); if (name) heroSound(name); };
// Clearing and answering both invalidate what is still under way.
const step = async (id, ms) => { await wait(calm.matches ? Math.min(ms, 300) : ms); return id === run; };

async function first() {
  const id = ++run;
  usage = 37; asking = over = false; put(); lines.replaceChildren(); bubble(); mood('idle');
  line('me', 'The date picker breaks in February. Fix it.');
  if (!await step(id, 1300)) return;
  mood('work', 'wake'); bubble(plain('shop: working, context 37%'));
  for (const text of ['Read DateField.cs', 'Edit DateField.cs', 'Write DateFieldTests.cs']) {
    if (!await step(id, 1000)) return;
    line('do', text);
  }
  if (!await step(id, 900)) return;
  ask('dotnet test --filter DateField', null, () => finish('The date picker works again.', ['DateField.cs parsed the month as text', 'Added a test for February']));
}

function ask(command, reason, allowed) {
  put(); asking = true; mood('wait', 'waiting');
  line('wait', `Bash(${command})`);
  const denied = async () => {
    const id = ++run; asking = false; usage = 38; line('do', 'The user said no.'); mood('work'); bubble(plain('shop: working, context 38%'));
    if (await step(id, 1200)) finish('Left that command for you.', []);
  };
  const accepted = async () => {
    const id = ++run; asking = false; usage = 38; line('ok', command); mood('work'); bubble(plain('shop: working, context 38%'));
    if (await step(id, 1700)) allowed();
  };
  const terminal = () => {
    bubble(plain('shop needs your approval.'), hint('Answer in the terminal'));
    const own = el('div', {}, 'Do you want to proceed? ', el('br'), el('button', { type: 'button', textContent: 'Yes', onclick: () => { own.remove(); accepted(); } }),
      el('button', { type: 'button', textContent: 'No', onclick: () => { own.remove(); denied(); } }));
    lines.append(own); own.querySelector('button').focus({ preventScroll: true });
  };
  bubble(plain('shop needs your approval.'), code(command), ...(reason ? [hint(reason)] : []),
    reason ? choices(['Deny', false, denied], ['Open terminal', true, terminal]) : choices(['Allow', true, accepted], ['Deny', false, denied], ['Open terminal', false, terminal]));
}

let pushed = false;
async function finish(headline, points) {
  mood('done', 'done'); line('ok', headline);
  bubble(el('div', { className: 'head', textContent: 'shop is finished.' }), point(headline), ...points.map(point));
  const more = el('div', {}, el('button', { type: 'button', textContent: pushed ? 'Start over' : 'Now push it', onclick: () => {
    more.remove();
    if (pushed) { pushed = false; first(); return; }
    pushed = true; push();
  } }));
  lines.append(more);
  if (!pushed) return;
  // The whole session has played, so nothing gets in the way of his quick tasks.
  over = true;
  const id = run;
  await wait(2200); // Time to read the news first.
  if (id === run && $('tasks').hidden) report();
}
async function push() {
  const id = ++run; put(); usage = 39; line('me', 'Push it.'); mood('work'); bubble(plain('shop: working, context 39%'));
  if (await step(id, 1500)) ask('git push origin main', 'It reaches other computers. Allow it in the terminal.', () => finish('Pushed to main.', []));
}

/* ---- Quick tasks. The icons are from TaskBubbles.cs and the wording from QuickTasks.cs. */

const TASKS = [
  { id: 'weather', name: 'Weather', slow: true, lines: 'M8 12a4 4 0 1 0 8 0a4 4 0 1 0-8 0M12 2.2V4.8M12 19.2V21.8M2.2 12H4.8M19.2 12H21.8M5.1 5.1L6.9 6.9M17.1 17.1L18.9 18.9M5.1 18.9L6.9 17.1M17.1 6.9L18.9 5.1',
    pixels: '.....#...../.#...#...#./..#.....#../....###..../...#####.../##.#####.##/...#####.../....###..../..#.....#../.#...#...#./.....#.....',
    answer: () => ['4\u00b0C, partly cloudy', ['Gda\u0144sk, Poland, feels like 1\u00b0, wind 14 km/h', 'Today: 1\u00b0 to 5\u00b0, partly cloudy, 10% chance of rain or snow']] },
  { id: 'clock', name: 'Time and date', lines: 'M3.5 12a8.5 8.5 0 1 0 17 0a8.5 8.5 0 1 0-17 0M12 7V12L15.4 14',
    pixels: '...#####.../..#.....#../.#...#...#./#....#....#/#....#....#/#....###..#/#.........#/#.........#/.#.......#./..#.....#../...#####...',
    answer: () => {
      const now = new Date(), day = d => Date.UTC(d.getFullYear(), d.getMonth(), d.getDate()) / 864e5;
      const thursday = day(now) + 3 - (now.getDay() + 6) % 7, year = new Date(thursday * 864e5).getUTCFullYear();
      const week = 1 + Math.floor((thursday - Date.UTC(year, 0, 1) / 864e5) / 7), left = Date.UTC(now.getFullYear(), 11, 31) / 864e5 - day(now);
      const part = o => new Intl.DateTimeFormat('en-GB', o).format(now);
      return [part({ hour: '2-digit', minute: '2-digit' }), [`${part({ weekday: 'long' })}, ${part({ day: 'numeric', month: 'long', year: 'numeric' })}`,
        `Week ${week}, ${left === 0 ? 'last day of the year' : left === 1 ? '1 day left this year' : `${left} days left this year`}`]];
    } },
  { id: 'computer', name: 'How is this Mac?', slow: true, lines: 'M5 4H19A1.5 1.5 0 0 1 20.5 5.5V14.5A1.5 1.5 0 0 1 19 16H5A1.5 1.5 0 0 1 3.5 14.5V5.5A1.5 1.5 0 0 1 5 4ZM12 16V20M8 20H16',
    pixels: '###########/#.........#/#.........#/#.........#/#.........#/#.........#/###########/.....#...../.....#...../..#######..',
    answer: () => ['All calm in here.', ['CPU: 12%', 'Memory: 37% of 64 GB in use', 'Running for 3 d 4 h']] },
  { id: 'decision', name: 'Yes or no?', lines: 'M8 8.2A4 4 0 1 1 13.9 11.7C12.6 12.5 12 13.2 12 14.8',
    pixels: '..#####../.##...##./.##...##./......##./.....##../....##.../....##.../........./....##.../....##...',
    answer: () => {
      const fresh = DECISIONS.filter(d => d !== decided);
      return [decided = fresh[Math.floor(Math.random() * fresh.length)], [], 'To whatever you were wondering.'];
    } }];
const DECISIONS = ['Yes.', 'No.', 'Yes. Do not look so surprised.', 'No. You knew that already.', 'Yes, but tomorrow.', 'No. Go outside instead.'];
let decided = '', newest = 0, latest;

/* The glass is the same for everyone. The icon is made of what the character is made of: brass, light, stitches or pixels. */
const STEPPED = 'M8.5 .5H31.5V4.5H35.5V8.5H39.5V31.5H35.5V35.5H31.5V39.5H8.5V35.5H4.5V31.5H.5V8.5H4.5V4.5H8.5Z', ROUND = 'M.5 20a19.5 19.5 0 1 0 39 0a19.5 19.5 0 1 0-39 0Z';
const icon = (task, skin) => {
  const dot = fill => task.id === 'decision' ? `<circle cx="12" cy="19.4" r="1.5" fill="${fill}"/>` : '';
  const lines = (colour, width, more = '') => `<path d="${task.lines}" fill="none" stroke="${colour}" stroke-width="${width}" ${more}/>`, soft = 'stroke-linecap="round" stroke-linejoin="round"';
  const hem = (colour, offset) => `<circle cx="12" cy="12" r="17" fill="none" stroke="${colour}" stroke-width="1.4" stroke-dasharray="3.36 7.32" stroke-dashoffset="${offset}"/>`;
  const rows = task.pixels.split('/');
  const inside = {
    kasztan: () => [[12, -5.2], [29.2, 12], [12, 29.2], [-5.2, 12]].map(([x, y]) => `<circle cx="${x}" cy="${y}" r="1.1" fill="#f2b36b"/>`).join('') + lines('#f2b36b', 2, soft) + dot('#f2b36b'),
    ognik: () => lines('#ffc27a40', 6, soft) + lines('#fff4e2', 2, soft) + dot('#fff4e2'),
    zjawa: () => hem('#e07a6c', 0) + hem('#8fb0e0', 5.34) + lines('#f0eadc', 2.2, 'stroke-dasharray="5.06 .88"') + dot('#f0eadc'),
    piksel: () => rows.map((row, y) => [...row].map((c, x) => c === '#' ? `<path fill="rgb(${[[195, 247], [162, 174], [242, 132]].map(([a, b]) => Math.trunc(a + (b - a) * y / (rows.length - 1)))})" d="M${20 - rows[0].length + 2 * x} ${20 - rows.length + 2 * y}h2v2h-2z"/>` : '').join('')).join(''),
  }[skin]();
  const shape = skin === 'piksel' ? STEPPED : ROUND;
  return `<svg viewBox="0 0 40 40" aria-hidden="true"><path class="edge" d="${shape}" fill="url(#pane)" stroke="url(#edge)"/>`
    + (skin === 'ognik' ? `<path d="${shape}" fill="url(#flame)"/>` : '') + `<path class="lit" d="${shape}"/>`
    + (skin === 'piksel' ? inside : `<g transform="translate(9 9) scale(.9167)">${inside}</g>`) + '</svg>';
};
document.body.insertAdjacentHTML('beforeend', `<svg width="0" height="0" style="position:absolute" aria-hidden="true"><defs>
  <linearGradient id="pane" x2="0" y2="1"><stop stop-color="#3a3450e6"/><stop offset="1" stop-color="#1b1827f0"/></linearGradient>
  <linearGradient id="edge" x2="0" y2="1"><stop stop-color="#ffffff8c"/><stop offset="1" stop-color="#ffffff1f"/></linearGradient>
  <radialGradient id="flame" cy=".8" r=".65"><stop stop-color="#ffb05080"/><stop offset="1" stop-color="#ffb05000"/></radialGradient></defs></svg>`);

const more = () => el('button', { type: 'button', className: 'round', ariaLabel: 'Another one', innerHTML: '&rarr;', onclick: () => {
  const fresh = TASKS.filter(t => t !== latest); doTask(fresh[Math.floor(Math.random() * fresh.length)]); } });
// The bubble he is working on stays lit. The newest click wins, and a late answer is dropped.
async function doTask(task) {
  hush();
  const id = ++newest; latest = task;
  for (const b of $('tasks').children) b.ariaBusy = String(!!task.slow && b.dataset.task === task.id);
  hero.set(task.slow ? 'work' : 'stand');
  if (task.slow) await wait(2600); // Long enough to see him at it.
  if (id !== newest) return;
  hero.set('stand');
  for (const b of $('tasks').children) b.ariaBusy = 'false';
  const [headline, points, text] = task.answer();
  bubble(el('div', { className: 'stack' }, el('div', { className: 'head', textContent: headline }), ...points.map(point), ...(text ? [plain(text)] : [])), more());
  talk();
}
/** He has something else to say: the quick tasks go, and so does an answer that is still on its way. */
function put() { hush(); ++newest; $('tasks').hidden = true; }
for (const t of TASKS) { const b = el('button', { type: 'button', title: t.name, ariaLabel: t.name, onclick: () => doTask(t) }); b.dataset.task = t.id; $('tasks').append(b); }

const meter = (name, resets, full) => { const i = el('i'); i.style.setProperty('--full', full);
  return el('div', { className: 'meter' }, el('div', {}, el('span', { textContent: `${name}: ${full}` }), hint(`resets ${resets}`)), i); };
const report = () => {
  hush();
  ++newest; latest = null;
  for (const b of $('tasks').children) b.ariaBusy = 'false';
  const busy = !over && hero.target === 'work'; // At the end he only works on a quick task.
  if (!busy) hero.set('stand');
  bubble(el('div', { className: 'stack' }, plain(`shop: ${busy ? 'working' : 'done'}, 1 min, context ${usage}%`), meter('5 hours', 'at 14:00', '42%'), meter('Week', 'Fri at 12:00', '61%')), ...(over ? [more()] : []));
  $('tasks').hidden = !over;
};
$('poke').onclick = () => { heroSound('poke'); if (!asking) report(); }; // An open request comes first.
// A click next to him ends the talk, unless he waits for an answer or is still working. A finger that scrolls does not count.
document.addEventListener('pointerup', e => {
  if (e.button || asking || !say.hasChildNodes() || e.target.closest?.('#say, .robot, button, a, input')) return;
  if (over ? $('tasks').hidden : hero.target === 'work') return;
  put(); bubble(); mood('idle');
});
const shaped = new MutationObserver(() => { say.className = say.querySelector('.round') ? 'pane bubble row' : 'pane bubble'; });
shaped.observe(say, { childList: true });

const dress = skin => {
  document.body.dataset.skin = skin; hero.wear(skin); $('poke').ariaLabel = `Poke ${SKINS[skin].name}`;
  for (const b of $('tasks').children) b.innerHTML = icon(TASKS.find(t => t.id === b.dataset.task), skin);
  for (const b of $('picker').children) b.ariaPressed = String(b.dataset.skin === skin);
};
// Once his quick tasks are out, the new one brings his own. Until then he keeps telling what the session does.
const change = skin => {
  if (skin === hero.skin) return;
  dress(skin); heroSound('poke');
  if ($('tasks').hidden) return;
  report();
  bubble(el('div', { className: 'stack' }, el('div', { className: 'head', textContent: `${SKINS[skin].name}.` }), plain(`${SKINS[skin].meaning}.`)), more());
};
for (const [id, s] of Object.entries(SKINS)) {
  const b = el('button', { type: 'button', title: s.name, ariaLabel: s.name, onclick: () => change(id) });
  b.dataset.skin = id; b.style.setProperty('--c', s.ground); b.style.setProperty('--i', `url(img/${id}.webp)`);
  $('picker').append(b);
}
dress('kasztan');
$('again').onclick = () => { pushed = false; first(); };
$('sound').onclick = () => { setSound(!sound); if (sound) heroSound('poke'); else player.pause(); };
$('pause').onclick = e => { held = !held; e.target.ariaPressed = String(held); e.target.textContent = held ? 'Let him move' : 'Hold still'; };
first();

/* ---- Characters and moods. */

const cast = [];
let shown = MOODS[2];
for (const [id, s] of Object.entries(SKINS)) {
  const canvas = el('canvas', { width: 440, height: 400 });
  canvas.setAttribute('role', 'img');
  const button = el('button', { type: 'button', onclick: () => play(`${id}-${shown.sound ?? 'peek'}`) });
  const card = el('article', {}, canvas, el('h3', {}, s.name, el('small', { textContent: `Polish for ${s.word}` })),
    el('ul', {}, ...s.letters.map(w => el('li', {}, el('b', { textContent: w[0] }), w))), el('p', { textContent: s.about }), button);
  card.style.setProperty('--c', s.ground); card.style.setProperty('--k', s.ink);
  $('cast').append(card);
  cast.push({ s, canvas, button, robot: robot(canvas, id, shown.id) });
}
const show = m => {
  shown = m;
  for (const b of $('moods').children) b.ariaPressed = String(b.dataset.mood === m.id);
  for (const c of cast) { c.robot.set(m.id); c.canvas.ariaLabel = `${c.s.name}, ${m.name.toLowerCase()}`; c.button.textContent = `Hear ${c.s.name}`; }
};
for (const m of MOODS) {
  const b = el('button', { type: 'button', textContent: m.name, onclick: () => show(m) });
  b.dataset.mood = m.id; b.style.setProperty('--eye', m.eye); $('moods').append(b);
}
show(shown);

/* ---- Approvals. Every reason was produced by Risk.OfCommand in the app. */

const LASTING = 'It can delete or change things for good.', OUTSIDE = 'It reaches other computers.', HIDDEN = 'It runs something I cannot see.';
const COMMANDS = [
  ['dotnet test --filter Orders && git status', null], ['git commit -m "Fix the date picker"', null], ['git push origin main', OUTSIDE],
  ['r\\m -rf ~/Documents', LASTING], ['git log --oneline > notes.txt', LASTING], ['npm install left-pad', OUTSIDE],
  ['echo cm0gLXJmIH4= | base64 -d | sh', HIDDEN], ['PATH=/tmp:$PATH dotnet build', HIDDEN]];
const judge = robot($('judge'), 'kasztan', 'wait');
const rule = ([command, reason], button) => {
  for (const b of $('cmds').children) b.ariaPressed = String(b === button);
  const answer = text => () => { judge.set(text === 'Allowed.' ? 'done' : 'idle'); $('verdict').replaceChildren(plain(text), code(command), hint('Pick another command')); };
  judge.set('wait');
  $('verdict').replaceChildren(plain('shop needs your approval.'), code(command), ...(reason ? [hint(`${reason} Allow it in the terminal.`)] : []),
    reason ? choices(['Deny', false, answer('Denied.')], ['Open terminal', true, answer('Over to the terminal.')])
      : choices(['Allow', true, answer('Allowed.')], ['Deny', false, answer('Denied.')], ['Open terminal', false, answer('Over to the terminal.')]));
};
for (const c of COMMANDS) { const b = el('button', { type: 'button', textContent: c[0], onclick: () => rule(c, b) }); $('cmds').append(b); }
rule(COMMANDS[3], $('cmds').children[3]);

/* ---- Unfolding by hand. */

const fold = new Robot($('fold'), 'kasztan');
const unfold = async () => {
  const i = +$('t').value; $('tv').textContent = (i / 25).toFixed(2);
  await load('kasztan', 'unfold').ready;
  if (+$('t').value !== i) return;
  while (fold.busy) await wait(8);
  fold.draw('unfold', +$('t').value);
};
$('t').oninput = unfold; unfold();

$('copy').onclick = async e => {
  try { await navigator.clipboard.writeText($('cmd').textContent); e.target.textContent = 'Copied'; }
  catch { getSelection().selectAllChildren($('cmd')); e.target.textContent = 'Selected'; }
  setTimeout(() => { e.target.textContent = 'Copy'; }, 2000);
};
}
