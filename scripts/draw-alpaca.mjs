// Draws the alpaca of MacCrew into Resources/*.svg: `node scripts/draw-alpaca.mjs`.
// The same character reads in Mansoo Wiki (blue scarf) and writes in Teddistory (orange). Here it looks after the Mac, in green.
import { mkdirSync, writeFileSync } from 'node:fs';

const INK = '#54433b', WOOL = '#fffaf1', WOOL_SHADE = '#f3e6d3', FACE = '#f6dcc0', SNOUT = '#fdeedd', BLUSH = '#f7a99b', BLUE = '#3182f6', YELLOW = '#ffc53d';
const SCARF = '#1f9d78', SCARF_DEEP = '#14755a';
const f = (n) => Math.round(n * 100) / 100;

/** A woolly outline: `n` bumps around an ellipse. */
function wool(cx, cy, rx, ry, n, turn = 0) {
  const p = Array.from({ length: n }, (_, i) => { const a = turn + (i / n) * Math.PI * 2; return [cx + rx * Math.cos(a), cy + ry * Math.sin(a)]; });
  return `M${f(p[0][0])} ${f(p[0][1])}` + p.map(([x, y], i) => { const [nx, ny] = p[(i + 1) % n]; const r = f(Math.hypot(nx - x, ny - y) * 0.56); return `A${r} ${r} 0 0 1 ${f(nx)} ${f(ny)}`; }).join('') + 'Z';
}
const line = (w = 3) => `stroke="${INK}" stroke-width="${w}" stroke-linecap="round" stroke-linejoin="round"`;

/** The head in a 100×100 box. */
function head(mood) {
  const ear = (s, droop = 0) => `<g transform="translate(${50 + s * 21} 33) rotate(${s * (16 + droop)}) scale(${s} 1)"><path d="M-6 4C-9 -8 -5 -21 3 -25C10 -17 11 -5 7 5Z" fill="${WOOL}" ${line(2.6)}/><path d="M-1.5 0C-3 -7 -0.5 -14 3 -17.5C6 -12 6 -5 4 0Z" fill="${BLUSH}" opacity=".75"/></g>`;
  const eye = (x) => mood === 'asleep' ? `<path d="M${x - 4} 55q4 4 8 0" fill="none" ${line(2.4)}/>` : `<ellipse cx="${x}" cy="55" rx="3.3" ry="4" fill="${INK}"/><circle cx="${x + 1.2}" cy="53.4" r="1.25" fill="#fff"/>`;
  return [ear(-1, mood === 'asleep' ? 30 : 0), ear(1, mood === 'asleep' ? 30 : 0),
    `<path d="${wool(50, 53, 28, 26, 13, 0.12)}" fill="${WOOL}" ${line(2.6)}/>`, `<ellipse cx="50" cy="58" rx="19.5" ry="19" fill="${FACE}"/>`,
    `<path d="${wool(50, 33, 17.5, 9.5, 8, 0.2)}" fill="${WOOL}" ${line(2.6)}/>`, `<ellipse cx="50" cy="29.5" rx="15" ry="7" fill="${WOOL}"/>`, eye(40.5), eye(59.5),
    `<ellipse cx="33.8" cy="63" rx="3.8" ry="2.5" fill="${BLUSH}" opacity=".8"/><ellipse cx="66.2" cy="63" rx="3.8" ry="2.5" fill="${BLUSH}" opacity=".8"/>`,
    `<ellipse cx="50" cy="67.5" rx="10.5" ry="8.3" fill="${SNOUT}"/><path d="M46.4 62.8q3.6 -1.7 7.2 0q-.8 3.9 -3.6 4.7q-2.8 -.8 -3.6 -4.7Z" fill="${INK}"/>`,
    `<path d="M50 67.5v2.3M44.8 70q2.6 3.4 5.2 0q2.6 3.4 5.2 0" fill="none" ${line(2.2)}/>`].join('');
}
const svg = (w, h, body) => `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 ${w} ${h}" width="${w}" height="${h}">${body}</svg>`;
const hoof = (x, y, s) => `<g transform="translate(${x} ${y}) scale(${s} 1)"><path d="M-15 -14C-6 -17 7 -13 9 -4C10 3 4 8 -4 7C-11 6 -17 1 -18 -5Z" fill="${WOOL}" ${line()}/><path d="M9 -4C10 3 4 8 -4 7C-3 1 2 -3 9 -4Z" fill="${INK}"/></g>`;
const sitting = (mood, tilt = 0) =>
  `<ellipse cx="120" cy="215" rx="92" ry="9" fill="#0f172a" opacity=".07"/><path d="${wool(120, 168, 66, 42, 17, 0.1)}" fill="${WOOL}" ${line()}/><path d="${wool(120, 186, 48, 20, 13, 0.1)}" fill="${WOOL_SHADE}" opacity=".55"/>` +
  `<path d="M97 138C96 120 97 100 99 82H141C143 100 144 120 143 138Z" fill="${WOOL}"/><path d="M97 128C96 114 97 98 99 82M143 128C144 114 143 98 141 82" fill="none" ${line()}/>` +
  `<path d="M132 126l15 6l-1 25l-12 -3Z" fill="${SCARF_DEEP}" ${line()}/><path d="M94 116q26 17 52 0l2 14q-28 19 -56 0Z" fill="${SCARF}" ${line()}/>` +
  `<g transform="rotate(${tilt} 120 100) translate(120 60) scale(1.18) translate(-50 -53)">${head(mood)}</g>`;

/** Sweeping: the disk. */
const broom = svg(240, 226, sitting('smile', -3) +
  `<g transform="rotate(14 184 130)"><path d="M184 62V166" ${line(8)}/><path d="M184 62V166" stroke="#d9a066" stroke-width="4" stroke-linecap="round"/><path d="M171 166h26l8 38q-21 8 -42 0Z" fill="${YELLOW}" ${line()}/><path d="M176 180l-3 22M184 180v25M192 180l3 22" fill="none" ${line(2)}/><path d="M170 166h28v8h-28Z" fill="${SCARF}" ${line()}/></g>` +
  hoof(168, 158, -1) + hoof(70, 190, 1) +
  `<g fill="${BLUE}"><circle cx="216" cy="196" r="3.4"/><circle cx="226" cy="184" r="2.4"/><circle cx="206" cy="210" r="2.6"/></g>`);

/** A mug of coffee, wide awake: the lid may close. */
const awake = svg(240, 226, sitting('smile') +
  `<path d="M150 172h20a10 10 0 0 1 0 22h-20" fill="none" ${line(7)}/><path d="M150 172h20a10 10 0 0 1 0 22h-20" fill="none" stroke="${BLUE}" stroke-width="2.6"/><path d="M96 162h56v36a10 10 0 0 1 -10 10h-36a10 10 0 0 1 -10 -10Z" fill="${BLUE}" ${line()}/><ellipse cx="124" cy="163" rx="28" ry="5.5" fill="#6b4b3a" ${line()}/>` +
  hoof(92, 190, 1) + hoof(158, 194, -1) +
  `<g fill="none" stroke="#b8c6d8" stroke-width="3.4" stroke-linecap="round"><path d="M112 150q-5 -7 0 -13t0 -13"/><path d="M134 150q-5 -7 0 -13t0 -13"/></g><g fill="none" stroke="${YELLOW}" stroke-width="4.4" stroke-linecap="round"><path d="M196 44l12 -8M200 62h15M190 30l6 -13"/></g>`);

/** Asleep: closing the lid puts the Mac to sleep as usual. */
const asleep = svg(240, 226, sitting('asleep', 7) + hoof(84, 196, 1) + hoof(156, 196, -1) +
  `<g fill="none" stroke="${BLUE}" stroke-linecap="round" stroke-linejoin="round"><path d="M190 64h14l-14 16h14" stroke-width="5"/><path d="M212 34h18l-18 21h18" stroke-width="6"/></g>`);

const icon = (r) => `<svg xmlns="http://www.w3.org/2000/svg" width="1024" height="1024" viewBox="0 0 100 100"><defs><clipPath id="c"><rect x="${r ? 9.5 : 0}" y="${r ? 9.5 : 0}" width="${r ? 81 : 100}" height="${r ? 81 : 100}" rx="${r ? 18.2 : 0}"/></clipPath></defs><g clip-path="url(#c)"><rect width="100" height="100" fill="#d9f2e8"/><g transform="translate(50 54) scale(.94) translate(-50 -50)"><path d="${wool(50, 106, 31, 26, 14)}" fill="${WOOL}" ${line(2.6)}/><path d="M33 78q17 13 34 0l1.5 11q-18.5 14 -37 0Z" fill="${SCARF}" ${line(2.6)}/>${head('smile')}</g></g></svg>`;

/** The menu bar: one colour, macOS tints it. Eyes open while the Mac is kept awake. */
const glyph = (open) => {
  const k = 'stroke="#000" stroke-width="7" stroke-linecap="round" stroke-linejoin="round" fill="none"';
  const ear = (s) => `<g transform="translate(${50 + s * 20} 30) rotate(${s * 16}) scale(${s} 1)"><path d="M-7 4C-10 -8 -5 -20 3 -24C10 -16 11 -5 7 5" ${k}/></g>`;
  const eye = (x) => open ? `<circle cx="${x}" cy="55" r="6" fill="#000"/>` : `<path d="M${x - 6} 54q6 6 12 0" ${k}/>`;
  return `<svg xmlns="http://www.w3.org/2000/svg" viewBox="4 0 92 92" width="18" height="18">${ear(-1)}${ear(1)}<path d="${wool(50, 55, 31, 29, 11, 0.12)}" ${k}/>${eye(39)}${eye(61)}<path d="M45 69q5 4 10 0" ${k.replace('"7"', '"6"')}/></svg>`;
};

mkdirSync('Resources', { recursive: true });
for (const [name, text] of Object.entries({ broom, awake, asleep, icon: icon(true), 'menu-off': glyph(false), 'menu-on': glyph(true) })) writeFileSync(`Resources/${name}.svg`, text + '\n');
