/* Tumult: Overland — input: keyboard and gamepad, read once a frame into the sim's input.

     const I = TO.Input.make()
     I.read()       → { throttle, steer, handbrake, act, focus, pause }   (act and pause fire once per press)

   Keys: W/S or arrows drive (and tip the craft in the air), A/D steer, Space hop, Shift boost, Ctrl or C drift,
   1–4 the casts (Upheaval, Arc, Fold, Still; E is Arc too), Q Focus (slow time), R right the craft, Esc pause.
   Gamepad (standard layout): RT drive, LT brake, left stick steer and tip, A hop, X Arc, Y Upheaval, B Fold,
   LB Still, RB Boost, stick click Focus, View right the craft, Start pause. Brake while steering fast to drift.
   In menus the d-pad or stick moves, A presses, B goes back. */
(function (g) {
  "use strict";
  const TO = g.TO;
  function make() {
    const down = new Set();
    const pressed = [];
    const onDown = (e) => {
      if (e.repeat) return;
      const k = e.code;
      down.add(k);
      pressed.push(k);
      if (
        [
          "Space",
          "ArrowUp",
          "ArrowDown",
          "ArrowLeft",
          "ArrowRight",
          "Tab",
        ].includes(k)
      )
        e.preventDefault();
    };
    const onUp = (e) => down.delete(e.code);
    window.addEventListener("keydown", onDown);
    window.addEventListener("keyup", onUp);
    window.addEventListener("blur", () => down.clear());
    // touch: a steering strip on the left, pedals on the right; casts are the HUD's own buttons
    const touch = {
      on: false,
      steer: 0,
      gas: false,
      brake: false,
      slide: false,
      acts: [],
      pause: false,
    };
    function attachTouch(root) {
      touch.on = true;
      document.body.classList.add("touch");
      root.innerHTML = `
        <div class="t-steer" id="tSteer"><div class="t-knob" id="tKnob"></div></div>
        <div class="t-pedals">
          <button class="t-btn t-slide" data-t="slide">slide</button>
          <button class="t-btn t-brake" data-t="brake">brake</button>
          <button class="t-btn t-gas" data-t="gas">drive</button>
        </div>
        <button class="t-pause" data-t="pause">II</button>`;
      const strip = root.querySelector("#tSteer");
      const knob = root.querySelector("#tKnob");
      let sid = null;
      let x0 = 0;
      strip.addEventListener("pointerdown", (e) => {
        sid = e.pointerId;
        x0 = e.clientX;
        strip.setPointerCapture(sid);
        e.preventDefault();
      });
      strip.addEventListener("pointermove", (e) => {
        if (e.pointerId !== sid) return;
        touch.steer = TO.clamp((e.clientX - x0) / 70, -1, 1);
        knob.style.transform = `translateX(${touch.steer * 60}px)`;
      });
      const endSteer = (e) => {
        if (e.pointerId !== sid) return;
        sid = null;
        touch.steer = 0;
        knob.style.transform = "";
      };
      strip.addEventListener("pointerup", endSteer);
      strip.addEventListener("pointercancel", endSteer);
      root.querySelectorAll("[data-t]").forEach((b) => {
        const k = b.dataset.t;
        b.addEventListener("pointerdown", (e) => {
          e.preventDefault();
          b.setPointerCapture(e.pointerId);
          b.classList.add("on");
          if (k === "pause") touch.pause = true;
          else touch[k] = true;
        });
        const up = () => {
          b.classList.remove("on");
          if (k !== "pause") touch[k] = false;
        };
        b.addEventListener("pointerup", up);
        b.addEventListener("pointercancel", up);
      });
    }
    const tap = (a) => touch.acts.push(a);

    let padPrev = [];
    let navPrev = null;
    let steerS = 0;
    let usingPad = false;
    let navNext = 0;
    const actOf = {
      Space: "hop",
      KeyE: "C",
      Digit1: "M",
      Digit2: "C",
      Digit3: "S",
      Digit4: "T",
      Numpad1: "M",
      Numpad2: "C",
      Numpad3: "S",
      Numpad4: "T",
      ShiftLeft: "boost",
      ShiftRight: "boost",
      KeyR: "right",
      KeyF: "od",
    };

    function read(dt) {
      const out = {
        throttle: 0,
        steer: 0,
        handbrake: false,
        act: null,
        focus: false,
        pause: false,
        any: false,
      };
      const k = (c) => down.has(c);
      const fwd = k("KeyW") || k("ArrowUp");
      const back = k("KeyS") || k("ArrowDown");
      out.throttle = (fwd ? 1 : 0) - (back ? 1 : 0);
      const want =
        (k("KeyD") || k("ArrowRight") ? 1 : 0) -
        (k("KeyA") || k("ArrowLeft") ? 1 : 0);
      // keys steer through a short ramp, so a tap is a nudge
      const rate =
        want === 0 ? 7 : Math.sign(want) !== Math.sign(steerS) ? 9 : 4.5;
      steerS += TO.clamp(
        want - steerS,
        -rate * (dt || 1 / 60),
        rate * (dt || 1 / 60),
      );
      out.steer = steerS;
      out.handbrake = k("ControlLeft") || k("ControlRight") || k("KeyC");
      out.brake = back;
      out.pitch = out.throttle;
      out.focus = k("KeyQ");
      for (const p of pressed) {
        if (p === "Escape" || p === "KeyP") out.pause = true;
        else if (actOf[p] && !out.act) out.act = actOf[p];
        out.any = true;
      }
      if (pressed.length) usingPad = false;
      pressed.length = 0;

      if (touch.on) {
        if (touch.gas || touch.brake)
          out.throttle = (touch.gas ? 1 : 0) - (touch.brake ? 1 : 0);
        if (touch.steer)
          out.steer =
            Math.sign(touch.steer) * Math.pow(Math.abs(touch.steer), 1.3);
        out.handbrake = out.handbrake || touch.slide;
        if (touch.acts.length && !out.act) out.act = touch.acts.shift();
        if (touch.pause) out.pause = true;
        touch.pause = false;
        touch.acts.length = 0;
      }
      // the first connected gamepad
      const pads = (navigator.getGamepads && navigator.getGamepads()) || [];
      const gp = Array.from(pads).find((x) => x && x.connected);
      if (gp) {
        const b = gp.buttons.map((x) => x.pressed);
        const v = (i) => (gp.buttons[i] ? gp.buttons[i].value : 0);
        const hit = (i) => b[i] && !padPrev[i];
        const lx = Math.abs(gp.axes[0]) > 0.12 ? gp.axes[0] : 0;
        const ly = Math.abs(gp.axes[1]) > 0.2 ? gp.axes[1] : 0;
        const thr = v(7) - v(6);
        if (Math.abs(thr) > 0.05 || lx || b.some(Boolean) || Math.abs(gp.axes[2] || 0) > 0.3 || Math.abs(gp.axes[3] || 0) > 0.3) usingPad = true;
        if (usingPad) {
          out.throttle = thr;
          out.steer = Math.sign(lx) * Math.pow(Math.abs(lx), 1.6);
          out.pitch = ly ? -ly : null;
          steerS = out.steer;
          out.focus = out.focus || b[10];
          out.brake = v(6) > 0.3;
          // the right stick looks about: the camera swings round the craft and springs back when let go
          const rx = gp.axes.length > 2 && Math.abs(gp.axes[2]) > 0.2 ? gp.axes[2] : 0;
          const ry = gp.axes.length > 3 && Math.abs(gp.axes[3]) > 0.2 ? gp.axes[3] : 0;
          out.lookX = rx;
          out.lookY = ry;
        }
        // A hop · X Arc · Y Upheaval · B Fold · LB Still · RB Boost · View right · Start pause
        if (hit(0)) out.act = "hop";
        if (hit(2)) out.act = "C";
        if (hit(3)) out.act = "M";
        if (hit(1)) out.act = "S";
        if (hit(4)) out.act = "T";
        if (hit(5)) out.act = "boost";
        if (hit(8)) out.act = "right";
        if (hit(11) || hit(12)) out.act = "od"; // R3, or d-pad up: the stick is busy looking about
        if ([0, 1, 2, 3, 4, 5, 8, 11, 12].some((k) => b[k])) out.padAct = true;
        if (hit(9)) out.pause = true;
        // menus
        const ay = Math.abs(gp.axes[1]) > 0.6 ? Math.sign(gp.axes[1]) : 0;
        const ax = Math.abs(gp.axes[0]) > 0.6 ? Math.sign(gp.axes[0]) : 0;
        const navNow =
          b[12] || ay < 0
            ? "up"
            : b[13] || ay > 0
              ? "down"
              : b[14] || ax < 0
                ? "left"
                : b[15] || ax > 0
                  ? "right"
                  : null;
        // a held direction repeats after a beat, so long lists scroll without a press per line
        const now = performance.now();
        if (navNow && navNow !== navPrev) {
          out.nav = navNow;
          navNext = now + 420;
        } else if (navNow && now >= navNext) {
          out.nav = navNow;
          navNext = now + 110;
        }
        navPrev = navNow;
        if (hit(4)) out.tab = -1;
        if (hit(5)) out.tab = 1;
        if (hit(0)) out.ok = true;
        if (hit(1)) out.back = true;
        if (b.some((x, i) => x && !padPrev[i])) out.any = true;
        padPrev = b;
      }
      return out;
    }
    /** Shake the controller: strong (low motor) and weak (high motor) 0..1, for ms. Quietly does nothing without one. */
    let rumbleUntil = 0;
    function rumble(strong, weak, ms, force) {
      if (!usingPad || rumbleOff) return;
      const now = performance.now();
      if (!force && now < rumbleUntil - 30) return; // a stronger one is playing
      rumbleUntil = now + ms;
      const pads = (navigator.getGamepads && navigator.getGamepads()) || [];
      for (const gp of pads) {
        const a = gp && gp.vibrationActuator;
        if (!a || !a.playEffect) continue;
        try {
          a.playEffect("dual-rumble", {
            duration: ms,
            strongMagnitude: Math.min(1, strong),
            weakMagnitude: Math.min(1, weak),
          });
        } catch (e) {
          /* not every pad rumbles */
        }
      }
    }
    let rumbleOff = false;
    try {
      rumbleOff = localStorage.getItem("overland_rumble") === "off";
    } catch (e) {
      /* fine */
    }
    return {
      rumble,
      setRumble: (on) => (
        (rumbleOff = !on),
        (() => {
          try {
            localStorage.setItem("overland_rumble", on ? "on" : "off");
          } catch (e) {
            /* fine */
          }
        })()
      ),
      rumbleOn: () => !rumbleOff,
      read,
      down,
      attachTouch,
      tap,
      touch,
      padConnected: () =>
        Array.from(
          (navigator.getGamepads && navigator.getGamepads()) || [],
        ).some((x) => x && x.connected),
      usingPad: () => usingPad,
    };
  }
  TO.Input = { make };
})(typeof window !== "undefined" ? window : globalThis);
