/* Tumult: Overland — the game: states, the fixed-step loop, and the glue between sim, view, HUD, sound and menus.

   The sim steps at 120 Hz whatever the frame rate; Focus (hold Q) slows the clock the sim is fed, never the sim
   itself, so a mission plays the same at any speed. Behind the title the autopilot drives a mission of its own. */
(function (g) {
  "use strict";
  const TO = g.TO;
  const DT = 1 / TO.Mission.HZ;

  function boot() {
    const canvas = document.getElementById("view");
    let view;
    try {
      view = TO.View.make(canvas, { lowPower: /low/.test(location.hash) });
    } catch (e) {
      document.getElementById("fatal").innerHTML =
        "<h2>This browser could not start WebGL.</h2><p>Tumult: Overland draws its land in 3D. Try a recent Chrome, Edge, Firefox or Safari with hardware acceleration on.</p>";
      document.getElementById("fatal").style.display = "flex";
      return;
    }
    const input = TO.Input.make();
    const audio = TO.Audio.make();
    // touch screens get pedals and a steering strip, and the HUD's cast buttons become tappable
    const touchRoot = document.getElementById("touch");
    const goTouch = () => {
      if (input.touch.on) return;
      input.attachTouch(touchRoot);
    };
    if (g.matchMedia && g.matchMedia("(pointer: coarse)").matches) goTouch();
    window.addEventListener("touchstart", goTouch, {
      once: true,
      passive: true,
    });
    document.getElementById("hud").addEventListener("pointerdown", (e) => {
      const c = e.target.closest(".cast");
      if (c && state === "play") input.tap(c.dataset.a);
    });
    const hud = TO.Hud.make(document.getElementById("hud"), view);
    const train = TO.Train.make(document.getElementById("hud"));
    let state = "title";
    let m = null; // the mission on screen
    let bot = null; // drives it on the title screen
    let acc = 0;
    let count = 0;
    let endT = 0;
    let briefT = 0;
    let lastInput = { throttle: 0, steer: 0 };
    const focus = { meter: 1, on: false, shown: false };
    let slow = 1;
    let hitStop = 0; // seconds the sim holds still after a heavy blow, so it lands
    const auto = /autopilot/.test(location.hash);

    let run = null; // the expedition, when on one
    const saveRun = () => {
      try {
        localStorage.setItem("overland_run", JSON.stringify(run));
      } catch (e) {
        /* fine */
      }
    };
    const startLeg = () => {
      briefT = 0;
      newMission(TO.Run.missionOpts(run));
      state = "brief";
      hud.show(true);
      menu.brief(m);
      audio.music("drive");
    };
    let lastOpts = null;
    let havenOf = null; // what the haven says about the leg just run
    const menu = TO.Menu.make(document.getElementById("menu"), {
      audio,
      input,
      start(o) {
        run = null;
        if (o.train) train.begin();
        else train.stop();
        briefT = 0;
        lastOpts = Object.assign({}, o);
        newMission(o);
        state = "brief";
        hud.show(true);
        menu.brief(m);
        audio.music("drive");
      },
      expedition(o) {
        train.stop();
        run = TO.Run.make({
          pilot: o.pilot,
          seed: o.seed,
          vehicle: o.vehicle,
          heat: o.heat || 0,
        });
        if (o.daily) run.daily = o.daily;
        const xp = (menu.records().xp || {})[o.pilot] || 0;
        TO.Run.master(run, TO.Run.levelOf(xp));
        saveRun();
        startLeg();
      },
      continueRun() {
        try {
          run = JSON.parse(localStorage.getItem("overland_run"));
        } catch (e) {
          run = null;
        }
        if (!run) return menu.title();
        if (run.offer) {
          state = "haven";
          havenOf = {
            why: "Back at the haven.",
            stats: { kills: 0, tricks: 0 },
          };
          menu.haven(run, havenOf);
        } else startLeg();
      },
      event(i) {
        if (!run || !run.offer || !TO.Run.resolve(run, i))
          return audio.sfx("switch", 0.5, 0.7);
        audio.sfx("goal", 0.6);
        saveRun();
        menu.haven(run, havenOf);
      },
      road(i) {
        if (!run || !run.offer) return;
        TO.Run.road(run, i);
        audio.sfx("switch", 0.5, 1.1);
        saveRun();
        menu.haven(run, havenOf);
      },
      buy(k) {
        if (!run || !run.offer || !TO.Run.buy(run, k))
          return audio.sfx("switch", 0.5, 0.7);
        audio.sfx("crystal", 0.6, 1.1);
        saveRun();
        menu.haven(run, havenOf);
      },
      choose(i) {
        if (!run || !run.offer) return;
        TO.Run.choose(run, i);
        saveRun();
        if (run.offer) return menu.haven(run, havenOf);
        startLeg();
      },
      restart() {
        if (run) startLeg();
        else this.start(lastOpts || menu.opts());
      },
      go() {
        menu.hide();
        state = "count";
        count = 3.2;
        hud.banner("3", "", "big");
        audio.sfx("lets-go", 0.7);
      },
      resume() {
        menu.hide();
        state = "play";
      },
      quit() {
        toTitle();
      },
    });

    function newMission(o) {
      m = TO.Mission.make(o);
      bot = null;
      acc = 0;
      focus.meter = 1;
      view.setMission(m, { paint: menu.opts().paint || "" });
      hud.setMission(m);
      g.TO_GAME = {
        get m() {
          return m;
        },
        get state() {
          return state;
        },
      };
    }
    function demo() {
      const pilots = Object.keys(TO.Mission.PILOTS);
      m = TO.Mission.make({
        seed: 1 + Math.floor(Math.random() * 999),
        tier: 2,
        pilot: pilots[Math.floor(Math.random() * pilots.length)],
        leg: Math.floor(Math.random() * 5),
      });
      bot = TO.Bot.make();
      view.setMission(m);
      hud.setMission(m);
    }
    function toTitle() {
      state = "title";
      train.stop();
      hud.show(false);
      demo();
      menu.title();
      audio.music("menu");
    }

    // unlock sound on the first gesture
    const unlock = () => {
      audio.unlock();
      if (!audio._started) {
        audio._started = true;
        audio.music(
          state === "play" || state === "brief" || state === "count"
            ? "drive"
            : "menu",
        );
      }
    };
    window.addEventListener("pointerdown", unlock);
    window.addEventListener("keydown", unlock);

    // the controller feels the game: the drum, the hits, the landings
    function feel(mm, evs) {
      for (const e of evs) {
        if (e.t === "downbeat") input.rumble(0.35, 0.05, 90);
        else if (e.t === "hurt") input.rumble(0.9, 0.7, 260, true);
        else if (e.t === "ram") input.rumble(0.55, 0.4, 140, true);
        else if (e.t === "slam")
          input.rumble(e.armed ? 1 : 0.6, 0.5, e.armed ? 320 : 180, true);
        else if (e.t === "od") input.rumble(1, 1, 600, true);
        else if (e.t === "turbo") input.rumble(0.2, 0.6, 120 + e.tier * 80);
        else if (e.t === "pad") input.rumble(0.15, 0.5, 140);
        else if (e.t === "smash") input.rumble(0.25, 0.3, 90);
        else if (e.t === "relic") input.rumble(0.6, 0.5, 220);
        else if (e.t === "pod") input.rumble(0.7, 0.6, 200);
        else if (e.t === "ring") input.rumble(0.3, 0.5, 120);
        else if (e.t === "draft") input.rumble(0.2, 0.4, 100);
        else if (e.t === "glide") input.rumble(0.05, 0.3, 160);
        else if (e.t === "rage") input.rumble(1, 0.6, 700, true);
        else if (e.t === "dash") input.rumble(0.1, 0.5, 90);
        else if (e.t === "stomp") input.rumble(0.4, 0.2, 120);
        else if (e.t === "shot" && e.kind !== "bolt")
          input.rumble(e.kind === "scatter" ? 0.4 : 0.15, 0.3, 70);
        else if (e.t === "shot") input.rumble(0, 0.12, 30);
        else if (
          e.t === "die" &&
          (e.kind === "brute" ||
            e.kind === "nest" ||
            TO.Mission.FOES[e.kind].boss)
        )
          input.rumble(
            0.8,
            0.6,
            TO.Mission.FOES[e.kind].boss ? 900 : 300,
            true,
          );
        else if (e.t === "strike") input.rumble(0.3, 0.5, 80);
      }
      const c = mm.craft;
      if (c.landed > 5)
        input.rumble(Math.min(1, (c.landed - 5) / 8), 0.3, 120, true);
      // a drift hums in the hands, rising with its tier
      if (mm.drift > 0.25)
        input.rumble(0, 0.15 + Math.min(0.35, mm.drift * 0.12), 60);
    }

    let last = performance.now();
    function loop(now) {
      requestAnimationFrame(loop);
      let dt = Math.min(0.1, (now - last) / 1000);
      last = now;
      const inp = input.read(dt);
      let events = [];
      if (state !== "play" && state !== "count") menu.pad(inp);
      const step = (n, inputFor) => {
        for (let i = 0; i < n && !m.over; i++) {
          TO.Mission.step(m, inputFor(i), DT);
          if (m.events.length) events = events.concat(m.events);
        }
      };

      if (state === "title") {
        acc += dt;
        const n = Math.min(12, Math.floor(acc / DT));
        acc -= n * DT;
        step(n, () => TO.Bot.input(bot, m, DT));
        if (m.over) demo();
        view.frame(m, events, dt, "orbit");
        audio.update(m, null, dt, false);
      } else if (state === "brief") {
        briefT += dt;
        if (inp.any && !inp.pause && briefT > 0.7)
          (menu.hide(),
            (state = "count"),
            (count = 3.2),
            hud.banner("3", "", "big"),
            audio.sfx("lets-go", 0.7));
        view.frame(m, [], dt, "chase");
        hud.update(m, [], dt, focus);
      } else if (state === "count") {
        const before = Math.ceil(count);
        count -= dt;
        const after = Math.ceil(count);
        if (after !== before && after > 0)
          (hud.banner(String(after), "", "big"), audio.sfx("click", 0.8));
        if (count <= 0) {
          state = "play";
          hud.banner(
            "GO",
            (TO.Mission.KINDS[m.kind] || {}).go || "light the posts",
            "big",
          );
          const keys = input.usingPad()
            ? "<b>RT</b> drive · <b>A</b> hop · <b>RB</b> boost · <b>X Y B LB</b> casts."
            : "<b>W</b> drive · <b>Space</b> hop · <b>Shift</b> boost · <b>1–4</b> casts.";
          const aim = {
            posts:
              'Head for the <b class="cy">cyan ring</b> and be inside it when the drum falls.',
            salvage: "Drive through every glowing cache.",
            hunt: "Find the nests and break them.",
            convoy:
              "Stay near the <b>convoy</b>: it rolls only while you are close.",
            boss: 'Light the anchors in their <b class="cy">cyan rings</b> at the drum, then bring the boss down.',
          }[m.kind];
          // the keys once; after that, what each new kind of mission asks, the first time it comes up
          if (!hud.hint("drive", `${keys} ${aim || ""}`) && aim)
            hud.hint("aim-" + m.kind, aim);
        }
        view.frame(m, [], dt, "chase");
        hud.update(m, [], dt, focus);
      } else if (state === "play") {
        if (inp.pause) {
          state = "pause";
          menu.pause(m);
        } else {
          // Focus: hold to slow the clock, while the meter lasts
          focus.on = inp.focus && focus.meter > 0.02;
          focus.meter = TO.clamp(
            focus.meter + (focus.on ? -dt / 3 : dt / 12),
            0,
            1,
          );
          focus.shown = focus.on || focus.meter < 1;
          slow += ((focus.on ? 0.33 : 1) - slow) * Math.min(1, dt * 10);
          if (hitStop > 0) hitStop -= dt;
          else acc += dt * slow;
          const n = Math.min(12, Math.floor(acc / DT));
          acc -= n * DT;
          let act = inp.act;
          lastInput = inp;
          if (auto) {
            // #autopilot: the bot drives the player's mission (for looking at the game, and for the page check)
            if (!bot) bot = TO.Bot.make();
            step(n, () => (lastInput = TO.Bot.input(bot, m, DT)));
            act = null;
          } else
            step(n, (i) => {
              // brake while steering at speed: a drift, not a stop
              const c = m.craft;
              const fwdSpeed = TO.V.dot(c.v, TO.Q.rot(c.q, [0, 0, 1]));
              const drift =
                inp.handbrake ||
                (inp.brake && Math.abs(inp.steer) > 0.35 && fwdSpeed > 12);
              const x = {
                throttle:
                  drift && !inp.handbrake
                    ? Math.max(0, inp.throttle)
                    : inp.throttle,
                steer: inp.steer,
                pitch: inp.pitch,
                handbrake: drift,
                act: i === 0 ? act : null,
              };
              return x;
            });
          if (n === 0 && act) {
            // the act waits for the next step rather than being lost
            TO.Mission.act(m, act);
            events = events.concat(m.events);
            m.events = [];
          }
          // a heavy kill, a big slam or a shatter holds the world for a few frames
          for (const e of events) {
            if (e.t === "die" && /brute|shellback|nest|maw|crown|coil/.test(e.kind))
              hitStop = Math.max(
                hitStop,
                /maw|crown|coil/.test(e.kind) ? 0.25 : 0.07,
              );
            else if (e.t === "slam" && e.n >= 3)
              hitStop = Math.max(hitStop, 0.06);
            else if (e.t === "od") hitStop = Math.max(hitStop, 0.1);
          }
          if (m.over) {
            state = "end";
            endT = 0;
            const met = TO.Goals.check(m);
            if (m.won && !run)
              m.record = menu.saveRecord(`${m.pilot}:${m.tier}`, m.beat.n);
            if (run) {
              TO.Run.finish(run, m);
              saveRun();
              if (run.over) met.push(...TO.Goals.checkRun(run));
            }
            menu.setGoals(met);
            hud.banner(
              m.won ? "THE WAY IS OPEN" : "DOWN",
              m.why,
              m.won ? "big good" : "big bad",
            );
          }
          // first-time hints as things happen
          if (m.beat.n === 2 && m.beat.t < 0.1)
            hud.hint(
              "dice",
              "<b>Dice.</b> Four roll each beat. <b>AP</b> pays for a Boost; an element pays for its cast (keys <b>1–4</b>). Omni pays for any cast.",
            );
          if (m.zones.length && !m.beat.planted)
            hud.hint(
              "marks",
              "<b>Dashed circles</b> are where the foes are aiming. When they turn solid they are set, and they land on the downbeat.",
            );
        }
        if (train.update(m, events, input.usingPad(), m.t)) {
          hud.banner("FIRST DRIVE DONE", "the land is yours: try an expedition", "big good");
          audio.sfx("score", 0.8);
        }
        view.look(inp.lookX, inp.lookY);
        view.frame(m, events, dt * slow, "chase");
        hud.root.classList.toggle("pad", input.usingPad());
        hud.update(m, events, dt, focus);
        audio.update(m, lastInput, dt, state === "play");
        audio.events(m, events);
        feel(m, events);
        m.craft.landed = 0;
      } else if (state === "pause") {
        if (inp.pause) {
          menu.hide();
          state = "play";
        }
        view.frame(m, [], 0, "chase");
        audio.update(m, null, dt, false);
      } else if (state === "end") {
        endT += dt;
        if (endT > 2.2 && !menu._endShown) {
          menu._endShown = true;
          if (run && run.over) menu.runEnd(run);
          else if (run) {
            havenOf = {
              why: m.why,
              stats: { kills: m.stats.kills, tricks: m.stats.tricks },
              score: m.score,
            };
            menu.haven(run, havenOf);
            hud.show(false);
          } else menu.end(m, m.record);
        }
        view.frame(m, events, dt * 0.5, endT > 2.2 ? "orbit" : "chase");
        hud.update(m, [], dt, focus);
        audio.update(m, null, dt, false);
      }
      if (state !== "end") menu._endShown = false;
    }

    toTitle();
    document.getElementById("loading").remove();
    requestAnimationFrame(loop);
  }

  if (document.readyState === "loading")
    document.addEventListener("DOMContentLoaded", boot);
  else boot();
})(typeof window !== "undefined" ? window : globalThis);
