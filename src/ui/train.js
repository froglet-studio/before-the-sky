/* The first drive: a tier 1 country with a card of steps that tick off as the player does each thing.
   It only watches the mission's events; the mission itself is an ordinary one with a long day. */
(function () {
  const TO = (window.TO = window.TO || {});

  // [title, keyboard, pad, done(m, e)]; e is an event, or null for a per-frame check
  const STEPS = [
    ["Drive", "Hold <b>W</b> to drive, <b>A D</b> to steer. Reach 50 km/h.", "Hold <b>RT</b> to drive, the <b>left stick</b> steers. Reach 50 km/h.", (m) => Math.hypot(m.craft.v[0], m.craft.v[2]) > 14],
    ["Hop", "Press <b>Space</b> to hop.", "Press <b>A</b> to hop.", (m, e) => e && (e.t === "hop" || e.t === "dash" || e.t === "stomp")],
    ["Boost", "Press <b>Shift</b> to boost. It costs one AP die.", "Press <b>RB</b> to boost. It costs one AP die.", (m, e) => e && e.t === "boost"],
    ["Ride a pad", "Drive over the glowing chevrons on the ground.", "Drive over the glowing chevrons on the ground.", (m, e) => e && e.t === "pad"],
    ["Raise a ramp", "Press <b>1</b> for Upheaval: a ramp rises ahead. It costs a Mass die (red) or Omni.", "Press <b>Y</b> for Upheaval: a ramp rises ahead. It costs a Mass die (red) or Omni.", (m, e) => e && e.t === "cast" && e.el === "M"],
    ["Trick", "In the air, <b>W S</b> tip the craft and <b>A D</b> spin it. Land upright.", "In the air, the <b>left stick</b> tips and spins the craft. Land upright.", (m, e) => e && e.t === "trick"],
    ["Fell a foe", "Your gun fires by itself at what is ahead. Ram or shoot a foe down.", "Your gun fires by itself at what is ahead. Ram or shoot a foe down.", (m, e) => e && e.t === "die"],
    ["Slip a mark", "Red circles land on the drum. Be outside one (or in the air) as it falls.", "Red circles land on the drum. Be outside one (or in the air) as it falls.", (m, e) => e && (e.t === "close" || e.t === "dodge")],
    ["Light a post", "Be inside a cyan ring as the drum falls.", "Be inside a cyan ring as the drum falls.", (m, e) => e && e.t === "post"],
  ];

  function make(root) {
    const box = document.createElement("div");
    box.className = "train";
    root.appendChild(box);
    let on = false;
    let done = [];
    let shownAt = -1;
    let finished = false;

    function nearestPad(m) {
      const c = m.craft;
      let d = Infinity;
      for (const p of m.pads) d = Math.min(d, Math.hypot(p.x - c.p[0], p.z - c.p[2]));
      return d;
    }
    function render(m, pad) {
      const next = done.indexOf(false);
      const extra = STEPS[next] && STEPS[next][0] === "Ride a pad" && m ? ` <em>Nearest: ${Math.round(nearestPad(m))} m</em>` : "";
      box.innerHTML = `<div class="train-head">First drive · ${done.filter(Boolean).length} / ${STEPS.length}</div>${STEPS.map(
        (s, i) =>
          `<div class="train-step ${done[i] ? "done" : i === next ? "now" : ""}"><i>${done[i] ? "✓" : i + 1}</i><div><b>${s[0]}</b>${i === next ? `<span>${pad ? s[2] : s[1]}${extra}</span>` : ""}</div></div>`,
      ).join("")}`;
    }
    return {
      begin() {
        on = true;
        finished = false;
        done = STEPS.map(() => false);
        box.classList.add("show");
        render(null, false);
      },
      stop() {
        on = false;
        box.classList.remove("show");
      },
      get on() {
        return on;
      },
      /** Tick steps off from this frame's events; returns true once, when the last step is done. */
      update(m, evs, pad, t) {
        if (!on) return false;
        let changed = false;
        // steps may be done in any order; the card shows the first one left
        STEPS.forEach((s, i) => {
          if (done[i]) return;
          if (s[3](m, null) || evs.some((e) => s[3](m, e))) {
            done[i] = true;
            changed = true;
          }
        });
        if (changed || t - shownAt > 0.5) {
          shownAt = t;
          render(m, pad);
        }
        if (!finished && done.every(Boolean)) {
          finished = true;
          try {
            localStorage.setItem("overland_trained", "1");
          } catch (e) {
            /* fine */
          }
          return true;
        }
        return false;
      },
    };
  }
  const trained = () => {
    try {
      return !!localStorage.getItem("overland_trained");
    } catch (e) {
      return false;
    }
  };

  TO.Train = { make, STEPS, trained };
})();
