// The little room at the top: a phone that really moves the laptop next to it.
{
const $ = q => document.querySelector(q), wait = ms => new Promise(r => setTimeout(r, ms))
const list = [
  { id: 'files', name: 'Open Downloads', icon: 'down', color: '#ffc05c', say: 'Opening Downloads' },
  { id: 'film', name: 'Watch a film', icon: 'film', color: '#ff7a66', say: 'Starting the film' },
  { id: 'music', name: 'Evening music', icon: 'music', color: '#c08cff', say: 'Playing Evening mix' },
  { id: 'photos', name: 'Family photos', icon: 'image', color: '#74b4ff', say: 'Opening Family photos' },
]
const hero = $('#hero'), screen = $('#screen'), pt = $('#pt'), pad = $('#pad'), now = $('#now'), still = matchMedia('(prefers-reduced-motion:reduce)').matches
$('#tiles').innerHTML = list.map(c => `<button class="tile" data-run="${c.id}" aria-pressed="false" style="--c:${c.color}"><svg class="i" aria-hidden="true"><use href="#${c.icon}"/></svg>${c.name}</button>`).join('')
const hills = [['#ffd08a', '#e8785a', '#8a3f5c'], ['#a9d3ff', '#5aa06c', '#2f6b52'], ['#ffc2d6', '#b583d8', '#6a4fa0'], ['#bfe6ff', '#f2cf8e', '#d79a55'], ['#ffe6a8', '#7fb86a', '#3f7a4e'], ['#c9c6ff', '#6f86d6', '#39498f']]
$('#photos').innerHTML = hills.map(([a, b, c], n) => `<svg viewBox="0 0 60 40" preserveAspectRatio="xMidYMid slice"><path fill="${a}" d="M0 0h60v40H0z"/><circle cx="${14 + n * 7 % 34}" cy="${11 + n % 3 * 2}" r="5" fill="#fff7e0"/><path fill="${b}" d="M0 ${24 + n % 2 * 3}q15-12 30-3t30-5v24H0z"/><path fill="${c}" d="M0 33q18-9 34-2t26-4v13H0z"/></svg>`).join('')

const apps = ['#ffc05c', '#ff7a66', '#74b4ff', '#a6db6c', '#c08cff', '#4fd8c4', '#ff9cc2', '#f0f2f7', '#ffd58a', '#8fb4ff', '#ef5e4a', '#6fe3a5']
$('.apps').innerHTML = apps.map(c => `<i style="background:${c}"></i>`).join('')

let x = 44, y = 46, turn = 0
const put = (nx, ny, free) => { x = Math.max(0, Math.min(98, nx)); y = Math.max(0, Math.min(97, ny)); pt.classList.toggle('free', !!free); pt.style.left = x + '%'; pt.style.top = y + '%' }
const tap = () => { pt.classList.remove('tap'); void pt.offsetWidth; pt.classList.add('tap') }
const show = id => {
  for (const w of document.querySelectorAll('.win')) w.classList.toggle('on', w.id === 'w-' + id)
  for (const t of document.querySelectorAll('.tile')) t.setAttribute('aria-pressed', t.dataset.run === id)
  const c = list.find(v => v.id === id); hero.style.setProperty('--glow', c ? c.color : '#8fb4ff'); return c
}
async function run(id) {
  hero.classList.add('live'); void hero.offsetWidth
  const me = ++turn, c = list.find(v => v.id === id), s = screen.getBoundingClientRect(), d = document.querySelector(`[data-open=${id}]`).getBoundingClientRect()
  for (const w of document.querySelectorAll('.win')) w.classList.remove('on')
  for (const t of document.querySelectorAll('.tile')) t.setAttribute('aria-pressed', t.dataset.run === id)
  now.textContent = c.say; hero.style.setProperty('--glow', c.color)
  put((d.left + d.width * .45 - s.left) / s.width * 100, (d.top + d.height * .45 - s.top) / s.height * 100)
  if (!still) await wait(600); if (me !== turn) return
  tap(); if (!still) await wait(160); if (me !== turn) return
  show(id); await wait(1500); if (me === turn) now.textContent = 'Living room laptop'
}
$('#tiles').addEventListener('click', e => { const b = e.target.closest('[data-run]'); if (b) run(b.dataset.run) })

// The mouse pad: slide to move, tap to click whatever is under the pointer.
let from = null, moved = 0
pad.addEventListener('pointerdown', e => { hero.classList.add('live'); turn++; now.textContent = 'Living room laptop'; pad.setPointerCapture(e.pointerId); from = [e.clientX, e.clientY]; moved = 0; pad.classList.add('on'); glow(e) })
const glow = e => { const r = pad.getBoundingClientRect(), i = pad.firstElementChild; i.style.left = e.clientX - r.left + 'px'; i.style.top = e.clientY - r.top + 'px' }
pad.addEventListener('pointermove', e => {
  if (!from) return; const dx = e.clientX - from[0], dy = e.clientY - from[1], s = screen.getBoundingClientRect(), k = 1.5 + Math.min(1.6, Math.hypot(dx, dy) / 9)
  from = [e.clientX, e.clientY]; moved += Math.hypot(dx, dy); put(x + dx * k / s.width * 100, y + dy * k / s.height * 100, true); glow(e)
})
pad.addEventListener('pointerup', () => {
  if (from && moved < 6) {
    tap(); const s = screen.getBoundingClientRect(), px = s.left + s.width * x / 100, py = s.top + s.height * y / 100
    const icon = [...document.querySelectorAll('[data-open]')].find(b => { const r = b.getBoundingClientRect(); return px >= r.left - 3 && px <= r.right + 3 && py >= r.top - 3 && py <= r.bottom + 3 }); show(icon ? icon.dataset.open : '')
  }
  from = null; pad.classList.remove('on')
})
pad.addEventListener('pointercancel', () => { from = null; pad.classList.remove('on') })
show('files')

// The first button fits the device you are on.
const ua = navigator.userAgent, first = $('#first')
if (/iPhone|iPad|iPod/.test(ua) || /Macintosh/.test(ua) && navigator.maxTouchPoints > 1) document.body.classList.add('apple')
else if (/Android/.test(ua)) { first.querySelector('span').textContent = 'Get the Android app'; first.href = '#droid' }
else if (/Windows/.test(ua)) { first.querySelector('span').textContent = 'Download for Windows'; first.href = '#win' }
}
