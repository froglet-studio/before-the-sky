/* Tumult: Overland — the screens around the drive: title, pilot and country, briefing, pause, the end.

     const M = TO.Menu.make(root, handlers)
     M.title() · M.pilots() · M.brief(m) · M.pause(m) · M.end(m, record) · M.hide()

   handlers: { start(opts), resume(), restart(), quit(), audio } */
(function (g) {
  'use strict';
  const TO = g.TO;
  const I = () => TO.Icons;
  const TIER_NAMES = { 1: ['Calm', 'Four posts, few foes. Learn the beat.'], 2: ['Rising', 'Five posts. Brutes walk the land.'], 3: ['Tumult', 'Six posts, four nests. The land fights back.'] };
  const CONTROLS = [
    ['Drive / brake', 'W S  or  ↑ ↓', 'RT / LT'],
    ['Steer', 'A D  or  ← →', 'left stick'],
    ['Hop (one a beat)', 'Space', 'A'],
    ['Drift', 'brake while steering, or Ctrl', 'LT while steering'],
    ['Boost (1 AP)', 'Shift', 'RB'],
    ['Upheaval (ramp)', '1', 'Y'],
    ['Arc (lightning)', '2  or  E', 'X'],
    ['Fold (blink)', '3', 'B'],
    ['Still (hold foes)', '4', 'LB'],
    ['Tricks in the air', 'W S tip · A D spin', 'left stick'],
    ['Focus (slow time)', 'hold Q', 'stick click'],
    ['Pause', 'Esc', 'Start'],
  ];


  function make(root, H) {
    let opts = { pilot: 'rosh', tier: 1, seed: 1 + Math.floor(Math.random() * 999) };
    try {
      Object.assign(opts, JSON.parse(localStorage.getItem('overland_opts') || '{}'));
    } catch (e) {
      /* fine */
    }
    const save = () => {
      try {
        localStorage.setItem('overland_opts', JSON.stringify(opts));
      } catch (e) {
        /* fine */
      }
    };
    const records = () => {
      try {
        return JSON.parse(localStorage.getItem('overland_records') || '{}');
      } catch (e) {
        return {};
      }
    };
    const show = (html, cls) => {
      root.innerHTML = html;
      root.className = 'menu show ' + (cls || '');
      root.querySelectorAll('[data-go]').forEach((b) => {
        b.addEventListener('mouseenter', () => H.audio.ui('hover'));
        b.addEventListener('click', (e) => {
          H.audio.unlock();
          H.audio.ui('click');
          go(b.dataset.go, b.dataset.arg, e);
        });
      });
    };
    const hide = () => {
      root.className = 'menu';
      root.innerHTML = '';
    };

    function controlsTable() {
      return `<table class="controls"><tr><th></th><th>Keyboard</th><th>Gamepad</th></tr>${CONTROLS.map((r) => `<tr><td>${r[0]}</td><td><kbd>${r[1]}</kbd></td><td><kbd>${r[2]}</kbd></td></tr>`).join('')}</table>`;
    }
    function sound() {
      const v = H.audio.vol;
      const row = (k, name) => `<label class="slider"><span>${name}</span><input type="range" min="0" max="1" step="0.05" value="${v[k]}" data-vol="${k}"></label>`;
      return `<div class="sound">${row('master', 'Volume')}${row('music', 'Music')}${row('sfx', 'Effects')}</div>`;
    }
    function bindSliders() {
      root.querySelectorAll('[data-vol]').forEach((s) => s.addEventListener('input', () => H.audio.setVol(s.dataset.vol, +s.value)));
    }

    function title() {
      show(
        `<div class="title-wrap">
          <div class="logo"><div class="logo-main">TUMULT</div><div class="logo-sub">OVERLAND</div></div>
          <p class="tagline">The land is alive. The beat is a drum. Every sixth second, what the foes have marked comes down.</p>
          <div class="title-btns">
            <button class="btn big" data-go="pilots">Drive</button>
            <button class="btn" data-go="controls">Controls</button>
            <button class="btn" data-go="sound">Sound</button>
          </div>
          <div class="title-foot">A Froglet game set on Tumult · music and effects from Cosmic Shore</div>
        </div>`,
        'title'
      );
    }

    function pilots() {
      const P = TO.Mission.PILOTS;
      const rec = records();
      const card = (k) => {
        const p = P[k];
        const C = TO.Mission.CASTS[p.el];
        const best = rec[`${k}:${opts.tier}`];
        return `<button class="pilot ${opts.pilot === k ? 'on' : ''}" data-go="pick" data-arg="${k}" style="--scene:url('assets/scenes/${p.art}.webp')">
          <div class="pilot-scene"></div>
          <img class="pilot-face" src="assets/pilots/${p.art}.jpg" alt="">
          <div class="pilot-body">
            <div class="pilot-name">${p.name}</div>
            <div class="pilot-title">${p.title}</div>
            <div class="pilot-stats"><span>${I().icon(p.el, 16)} ${I().NAME[p.el]}</span><span>Hull ${p.hull}</span></div>
            <div class="pilot-veh">${TO.Craft.VEHICLES[p.vehicle].name}</div>
            <div class="pilot-line">${TO.Craft.VEHICLES[p.vehicle].text}</div>
            <div class="pilot-cast">Element die favours <b>${C.name}</b></div>
            ${best ? `<div class="pilot-best">Best: lit in ${best} beats</div>` : ''}
          </div>
        </button>`;
      };
      show(
        `<div class="pick-wrap">
          <h2>Choose your pilot</h2>
          <div class="pilots">${Object.keys(P).map(card).join('')}</div>
          <div class="pick-row">
            <div class="tiers">${[1, 2, 3].map((t) => `<button class="tier ${opts.tier === t ? 'on' : ''}" data-go="tier" data-arg="${t}"><b>${TIER_NAMES[t][0]}</b><span>${TIER_NAMES[t][1]}</span></button>`).join('')}</div>
            <div class="country">
              <div class="country-lbl">Country</div>
              <div class="country-n">No. ${opts.seed}</div>
              <button class="btn small" data-go="reroll">New country</button>
            </div>
          </div>
          <div class="pick-btns">
            <button class="btn" data-go="title">Back</button>
            <button class="btn big" data-go="start">Set out</button>
          </div>
        </div>`,
        'pick'
      );
    }

    function brief(m) {
      const P = TO.Mission.PILOTS[m.pilot];
      show(
        `<div class="brief">
          <div class="brief-head">${TIER_NAMES[m.tier][0]} · Country No. ${m.seed}</div>
          <h2>Light ${m.posts.length} signal posts before nightfall</h2>
          <ol class="rules">
            <li><b>The beat.</b> Every 6 seconds the drum falls. You have ${m.clock} beats.</li>
            <li><b>Posts</b> light when you are inside their ring <i>at the downbeat</i>. Each heals your hull.</li>
            <li><b>Foes mark the ground</b> with circles. Two-thirds into the beat the marks are set; at the downbeat they land. Be out of every circle, or in the air.</li>
            <li><b>Dice.</b> Four roll each beat: AP for Boost, element dice for casts. ${P.name}'s element die favours ${I().icon(P.el, 14)} ${TO.Mission.CASTS[P.el].name}.</li>
          </ol>
          <div class="brief-casts">${['M', 'C', 'S', 'T']
            .map((e) => `<div class="bc"><div class="bc-h">${I().icon(e, 18)} <b>${['M', 'C', 'S', 'T'].indexOf(e) + 1} · ${TO.Mission.CASTS[e].name}</b></div><div>${TO.Mission.CASTS[e].text(1)}</div></div>`)
            .join('')}</div>
          <button class="btn big" data-go="go">Drive <span class="kbd-hint">(any key)</span></button>
        </div>`,
        'brief'
      );
    }

    function pause() {
      show(
        `<div class="pause">
          <h2>Paused</h2>
          <div class="pause-btns">
            <button class="btn big" data-go="resume">Resume</button>
            <button class="btn" data-go="restart">Restart</button>
            <button class="btn" data-go="quit">Quit to title</button>
          </div>
          ${sound()}
          ${controlsTable()}
        </div>`,
        'pause'
      );
      bindSliders();
    }

    function end(m, rec) {
      const s = m.stats;
      const head = m.won ? 'THE WAY IS OPEN' : /wreck/.test(m.why) ? 'WRECKED' : /sank/.test(m.why) ? 'SUNK' : 'NIGHTFALL';
      const lit = m.posts.filter((p) => p.lit).length;
      show(
        `<div class="end ${m.won ? 'won' : 'lost'}">
          <div class="end-head">${head}</div>
          <div class="end-why">${m.why}${rec ? ' <b class="newrec">New best!</b>' : ''}</div>
          <div class="end-stats">
            <div><b>${lit}/${m.posts.length}</b><span>posts lit</span></div>
            <div><b>${m.beat.n}</b><span>beats</span></div>
            <div><b>${s.kills}</b><span>foes felled</span></div>
            <div><b>${s.rams}</b><span>rams</span></div>
            <div><b>${s.casts}</b><span>casts</span></div>
            <div><b>${s.dodged}</b><span>marks dodged in the air</span></div>
            <div><b>${s.air.toFixed(1)} s</b><span>airtime</span></div>
            <div><b>${s.taken}</b><span>hull lost</span></div>
          </div>
          <div class="end-btns">
            <button class="btn" data-go="pilots">Pilots</button>
            <button class="btn" data-go="again">Same country</button>
            <button class="btn" data-go="newland">New country</button>
            ${m.won && m.tier < 3 ? '<button class="btn big" data-go="next">Next tier</button>' : '<button class="btn big" data-go="again">Again</button>'}
          </div>
        </div>`,
        'end'
      );
    }

    function go(what, arg) {
      if (what === 'pilots') pilots();
      else if (what === 'title') title();
      else if (what === 'controls') show(`<div class="pause"><h2>Controls</h2>${controlsTable()}<button class="btn" data-go="title">Back</button></div>`, 'pause');
      else if (what === 'sound') {
        show(`<div class="pause"><h2>Sound</h2>${sound()}<button class="btn" data-go="title">Back</button></div>`, 'pause');
        bindSliders();
      } else if (what === 'pick') {
        opts.pilot = arg;
        save();
        pilots();
      } else if (what === 'tier') {
        opts.tier = +arg;
        save();
        pilots();
      } else if (what === 'reroll') {
        opts.seed = 1 + Math.floor(Math.random() * 999);
        save();
        pilots();
      } else if (what === 'start' || what === 'again') H.start(opts);
      else if (what === 'newland') {
        opts.seed = 1 + Math.floor(Math.random() * 999);
        save();
        H.start(opts);
      } else if (what === 'next') {
        opts.tier = Math.min(3, opts.tier + 1);
        save();
        H.start(opts);
      } else if (what === 'go') H.go();
      else if (what === 'resume') H.resume();
      else if (what === 'restart') H.start(opts);
      else if (what === 'quit') H.quit();
    }

    // gamepad: move focus between buttons, A presses, B goes back
    function pad(inp) {
      if (!root.classList.contains('show')) return;
      const btns = Array.from(root.querySelectorAll('[data-go]'));
      if (!btns.length) return;
      let i = btns.indexOf(document.activeElement);
      if (inp.nav) {
        if (i < 0) i = Math.max(0, btns.findIndex((b) => b.classList.contains('big')));
        else {
          // the nearest button in the pressed direction
          const r0 = btns[i].getBoundingClientRect();
          const c0 = [r0.left + r0.width / 2, r0.top + r0.height / 2];
          const dir = { up: [0, -1], down: [0, 1], left: [-1, 0], right: [1, 0] }[inp.nav];
          let best = -1;
          let bd = 1e9;
          btns.forEach((b, j) => {
            if (j === i) return;
            const r = b.getBoundingClientRect();
            const dx = r.left + r.width / 2 - c0[0];
            const dy = r.top + r.height / 2 - c0[1];
            const along = dx * dir[0] + dy * dir[1];
            if (along <= 4) return;
            const d = along + Math.abs(dx * dir[1] + dy * dir[0]) * 2.5;
            if (d < bd) {
              bd = d;
              best = j;
            }
          });
          if (best >= 0) i = best;
        }
        btns[i].focus();
        H.audio.ui('hover');
      }
      if (inp.ok) {
        const b = i >= 0 ? btns[i] : btns.find((x) => x.classList.contains('big')) || btns[0];
        b.click();
      }
      if (inp.back) {
        const back = btns.find((b) => ['title', 'resume', 'pilots'].includes(b.dataset.go) && !b.classList.contains('big'));
        if (back) back.click();
      }
    }

    return { title, pilots, brief, pause, end, hide, pad, opts: () => opts, records, saveRecord: (k, v) => {
      const r = records();
      const better = !r[k] || v < r[k];
      if (better) r[k] = v;
      try {
        localStorage.setItem('overland_records', JSON.stringify(r));
      } catch (e) {
        /* fine */
      }
      return better;
    } };
  }
  TO.Menu = { make };
})(typeof window !== 'undefined' ? window : globalThis);
