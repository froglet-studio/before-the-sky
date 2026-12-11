/* Tumult: Overland — input: keyboard and gamepad, read once a frame into the sim's input.

     const I = TO.Input.make()
     I.read()       → { throttle, steer, handbrake, act, focus, pause }   (act and pause fire once per press)

   Keys: W/S or arrows drive, A/D steer, Space handbrake, Shift boost, 1–4 the casts (Mass, Charge, Space, Time),
   Q Focus (slow time), R right the craft, Esc pause.
   Gamepad (standard layout): right trigger drive, left trigger brake, left stick steer, A handbrake, RB boost,
   X Mass, Y Charge, B Space, LB Time, right stick click Focus, View/Back right the craft, Start pause. */
(function (g) {
  'use strict';
  const TO = g.TO;
  function make() {
    const down = new Set();
    const pressed = [];
    const onDown = (e) => {
      if (e.repeat) return;
      const k = e.code;
      down.add(k);
      pressed.push(k);
      if (['Space', 'ArrowUp', 'ArrowDown', 'ArrowLeft', 'ArrowRight', 'Tab'].includes(k)) e.preventDefault();
    };
    const onUp = (e) => down.delete(e.code);
    window.addEventListener('keydown', onDown);
    window.addEventListener('keyup', onUp);
    window.addEventListener('blur', () => down.clear());
    let padPrev = [];
    let steerS = 0;
    let usingPad = false;
    const actOf = { Digit1: 'M', Digit2: 'C', Digit3: 'S', Digit4: 'T', Numpad1: 'M', Numpad2: 'C', Numpad3: 'S', Numpad4: 'T', ShiftLeft: 'boost', ShiftRight: 'boost', KeyR: 'right' };

    function read(dt) {
      const out = { throttle: 0, steer: 0, handbrake: false, act: null, focus: false, pause: false, any: false };
      const k = (c) => down.has(c);
      const fwd = k('KeyW') || k('ArrowUp');
      const back = k('KeyS') || k('ArrowDown');
      out.throttle = (fwd ? 1 : 0) - (back ? 1 : 0);
      const want = (k('KeyD') || k('ArrowRight') ? 1 : 0) - (k('KeyA') || k('ArrowLeft') ? 1 : 0);
      // keys steer through a short ramp, so a tap is a nudge
      const rate = want === 0 ? 7 : Math.sign(want) !== Math.sign(steerS) ? 9 : 4.5;
      steerS += TO.clamp(want - steerS, -rate * (dt || 1 / 60), rate * (dt || 1 / 60));
      out.steer = steerS;
      out.handbrake = k('Space');
      out.focus = k('KeyQ');
      for (const p of pressed) {
        if (p === 'Escape' || p === 'KeyP') out.pause = true;
        else if (actOf[p] && !out.act) out.act = actOf[p];
        out.any = true;
      }
      if (pressed.length) usingPad = false;
      pressed.length = 0;

      // the first connected gamepad
      const pads = (navigator.getGamepads && navigator.getGamepads()) || [];
      const gp = Array.from(pads).find((x) => x && x.connected);
      if (gp) {
        const b = gp.buttons.map((x) => x.pressed);
        const v = (i) => (gp.buttons[i] ? gp.buttons[i].value : 0);
        const hit = (i) => b[i] && !padPrev[i];
        const lx = Math.abs(gp.axes[0]) > 0.12 ? gp.axes[0] : 0;
        const thr = v(7) - v(6);
        if (Math.abs(thr) > 0.05 || lx || b.some(Boolean)) usingPad = true;
        if (usingPad) {
          out.throttle = thr;
          out.steer = Math.sign(lx) * Math.pow(Math.abs(lx), 1.6);
          steerS = out.steer;
          out.handbrake = out.handbrake || b[0];
          out.focus = out.focus || b[11];
        }
        if (hit(5)) out.act = 'boost';
        if (hit(2)) out.act = 'M';
        if (hit(3)) out.act = 'C';
        if (hit(1)) out.act = 'S';
        if (hit(4)) out.act = 'T';
        if (hit(8)) out.act = 'right';
        if (hit(9)) out.pause = true;
        if (b.some((x, i) => x && !padPrev[i])) out.any = true;
        padPrev = b;
      }
      return out;
    }
    return { read, down, padConnected: () => Array.from((navigator.getGamepads && navigator.getGamepads()) || []).some((x) => x && x.connected), usingPad: () => usingPad };
  }
  TO.Input = { make };
})(typeof window !== 'undefined' ? window : globalThis);
