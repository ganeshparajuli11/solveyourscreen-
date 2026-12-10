/* Script Recorder site — animations with GSAP + ScrollTrigger + SplitText */
(() => {
  if (!window.gsap) return;
  gsap.registerPlugin(ScrollTrigger, SplitText);

  const mm = gsap.matchMedia();
  const $ = (s, r = document) => r.querySelector(s);
  const $$ = (s, r = document) => [...r.querySelectorAll(s)];

  /* Card spotlight follows the pointer (pure CSS vars, works without motion too). */
  $$(".card").forEach((card) => {
    card.addEventListener("pointermove", (e) => {
      const r = card.getBoundingClientRect();
      card.style.setProperty("--mx", `${e.clientX - r.left}px`);
      card.style.setProperty("--my", `${e.clientY - r.top}px`);
    });
  });

  /* Looping teleprompter in the hero mock-up. Distance = top of the first repeated line. */
  function loopPrompter(textEl, repeatFromIndex, secondsPerLine) {
    const lines = $$("p", textEl);
    const target = lines[repeatFromIndex];
    if (!target) return null;
    const distance = target.offsetTop;
    return gsap.to(textEl, {
      y: -distance,
      duration: secondsPerLine * repeatFromIndex,
      ease: "none",
      repeat: -1,
    });
  }

  mm.add(
    {
      motion: "(prefers-reduced-motion: no-preference)",
      reduced: "(prefers-reduced-motion: reduce)",
    },
    (ctx) => {
      const { motion } = ctx.conditions;

      if (!motion) {
        // Reduced motion: show the "recording" state of the mock-up statically and stop here.
        gsap.set(".is-them", { opacity: 1, position: "relative" });
        gsap.set(".is-you", { display: "none" });
        return;
      }

      /* ---------- Nav: hide on scroll down, show on scroll up ---------- */
      const nav = $("#nav");
      ScrollTrigger.create({
        start: 120,
        end: "max",
        onUpdate: (self) => {
          gsap.to(nav, { yPercent: self.direction === 1 ? -160 : 0, duration: 0.35, ease: "power2.out", overwrite: true });
        },
      });

      /* ---------- Hero intro ---------- */
      document.fonts.ready.then(() => {
        const split = SplitText.create(".hero-title", { type: "lines,words", mask: "lines" });
        gsap.timeline({ defaults: { ease: "expo.out" } })
          .from(".eyebrow", { y: 20, opacity: 0, duration: 0.8 })
          .from(split.words, { yPercent: 110, duration: 1.2, stagger: 0.06 }, "-=0.5")
          .from(".hero-sub", { y: 24, opacity: 0, duration: 1 }, "-=0.8")
          .from(".hero .hero-cta > *", { y: 20, opacity: 0, duration: 0.8, stagger: 0.08 }, "-=0.7")
          .from(".hero-note", { opacity: 0, duration: 0.8 }, "-=0.5");

        /* Section headings reveal word by word */
        $$(".section-head h2, .eyes-copy h2").forEach((h) => {
          const s = SplitText.create(h, { type: "lines,words", mask: "lines" });
          gsap.from(s.words, {
            yPercent: 110, duration: 1, ease: "expo.out", stagger: 0.04,
            scrollTrigger: { trigger: h, start: "top 85%" },
          });
        });
        ScrollTrigger.refresh();
      });

      /* ---------- Hero mock-up: teleprompter loop ---------- */
      loopPrompter($(".prompter-text"), 5, 2.2);

      /* ---------- Pinned compare: "your screen" -> "the recording" ---------- */
      gsap.set(".prompter, .controlbar", { xPercent: -50, x: 0 });
      gsap.set(".mac", { rotateX: 16, scale: 0.92, transformOrigin: "50% 100%" });
      gsap.to(".mac", {
        rotateX: 0, scale: 1, ease: "none",
        scrollTrigger: { trigger: ".stage", start: "top bottom", end: "top top", scrub: true },
      });

      const swap = gsap.timeline({
        defaults: { ease: "power2.inOut" },
        scrollTrigger: {
          trigger: ".stage",
          start: "top top",
          end: "+=160%",
          pin: ".stage-pin",
          scrub: 0.6,
          anticipatePin: 1,
        },
      });
      swap
        .to({}, { duration: 0.6 }) // hold on "your screen"
        .to(".is-you", { opacity: 0, y: -30, duration: 0.5 })
        .to(".private", {
          opacity: 0, filter: "blur(10px)", scale: 0.96, duration: 0.8, stagger: 0.12,
        }, "<")
        .to(".rec-frame", { opacity: 1, duration: 0.4 }, "-=0.3")
        .fromTo(".is-them", { opacity: 0, y: 30 }, { opacity: 1, y: 0, duration: 0.5 }, "<")
        .to(".bubble", { scale: 1.08, duration: 0.3, yoyo: true, repeat: 1 }, "<")
        .to({}, { duration: 0.6 }); // hold on "the recording"

      /* ---------- Eye-tracking demo ---------- */
      const demo = $("#eyesDemo");
      const gaze = $("#gaze");
      const edText = $("#edText");
      const edDot = $("#edDot");
      const edLabel = $("#edLabel");
      const scroller = loopPrompter(edText, 7, 1.9);
      const moveX = gsap.quickTo(gaze, "x", { duration: 0.35, ease: "power3.out" });
      const moveY = gsap.quickTo(gaze, "y", { duration: 0.35, ease: "power3.out" });
      let state = "";

      function setState(next) {
        if (next === state) return;
        state = next;
        const map = {
          contact: ["g", "Eye contact", 1],
          reading: ["a", "Reading · scrolling", 1],
          away: ["o", "Looking away · paused", 0],
        };
        const [cls, label, speed] = map[next];
        edDot.className = `dot ${cls}`;
        edLabel.textContent = label;
        if (scroller) gsap.to(scroller, { timeScale: speed, duration: 0.6, ease: "power2.out", overwrite: true });
        gsap.fromTo(".ed-status", { scale: 0.94 }, { scale: 1, duration: 0.4, ease: "back.out(3)" });
      }

      function classify(x, y) {
        const d = demo.getBoundingClientRect();
        const px = x / d.width, py = y / d.height;
        if (py < 0.09 && px > 0.38 && px < 0.62) return "contact";
        if (py < 0.43 && px > 0.16 && px < 0.84) return "reading";
        return "away";
      }

      function look(x, y) {
        moveX(x); moveY(y);
        setState(classify(x, y));
      }

      // Autopilot: when the visitor isn't pointing, the "eyes" wander between the script and the demo.
      const auto = gsap.timeline({ repeat: -1, paused: true });
      const pos = (fx, fy) => () => {
        const d = demo.getBoundingClientRect();
        return { x: d.width * fx, y: d.height * fy };
      };
      const points = [pos(0.5, 0.2), pos(0.45, 0.24), pos(0.5, 0.04), pos(0.55, 0.22), pos(0.35, 0.78), pos(0.62, 0.8), pos(0.5, 0.22)];
      const holds = [1.6, 1.4, 1.1, 1.4, 1.3, 1.2, 1.4];
      const proxy = { x: 0, y: 0 };
      points.forEach((p, i) => {
        auto.to(proxy, {
          duration: 0.6, ease: "power2.inOut",
          x: () => p().x, y: () => p().y,
          onUpdate: () => look(proxy.x, proxy.y),
        }).to({}, { duration: holds[i] });
      });

      let pointing = false;
      demo.addEventListener("pointerenter", (e) => { if (e.pointerType === "mouse") { pointing = true; auto.pause(); } });
      demo.addEventListener("pointermove", (e) => {
        if (!pointing) return;
        const d = demo.getBoundingClientRect();
        look(e.clientX - d.left, e.clientY - d.top);
      });
      demo.addEventListener("pointerleave", () => { pointing = false; auto.play(); });

      ScrollTrigger.create({
        trigger: demo, start: "top 90%", end: "bottom 10%",
        onToggle: (self) => { if (self.isActive && !pointing) auto.play(); else if (!self.isActive) auto.pause(); },
      });
      const first = pos(0.5, 0.2)();
      gsap.set(gaze, { x: first.x, y: first.y });
      setState("reading");

      gsap.from(demo, {
        y: 60, opacity: 0, duration: 1.2, ease: "expo.out",
        scrollTrigger: { trigger: demo, start: "top 85%" },
      });

      /* ---------- Feature cards ---------- */
      ScrollTrigger.batch(".card", {
        start: "top 88%",
        onEnter: (batch) => gsap.from(batch, { y: 50, opacity: 0, duration: 1, ease: "expo.out", stagger: 0.08 }),
        once: true,
      });
      $$(".card").forEach((card) => {
        const ico = $(".ico svg", card);
        card.addEventListener("pointerenter", () => gsap.fromTo(ico, { rotate: -6, scale: 0.92 }, { rotate: 0, scale: 1, duration: 0.6, ease: "elastic.out(1, 0.4)" }));
      });

      /* ---------- Steps: drawing line + active step ---------- */
      const timeline = $(".timeline");
      const bar = document.createElement("span");
      bar.className = "progress";
      timeline.prepend(bar);
      gsap.to(bar, {
        scaleY: 1, ease: "none",
        scrollTrigger: { trigger: timeline, start: "top 60%", end: "bottom 60%", scrub: true },
      });
      const svItems = $$(".sv-item");
      const svNum = $("#svNum");
      let svCurrent = 0;
      function showVisual(i) {
        if (i === svCurrent || !svItems[i]) return;
        const prev = svItems[svCurrent];
        svCurrent = i;
        svNum.textContent = String(i + 1).padStart(2, "0");
        gsap.to(prev, { opacity: 0, y: -24, scale: 0.97, duration: 0.4, ease: "power2.in", overwrite: true });
        gsap.fromTo(svItems[i], { opacity: 0, y: 30, scale: 0.97 }, { opacity: 1, y: 0, scale: 1, duration: 0.6, ease: "expo.out", delay: 0.15, overwrite: true });
        const sw = $(".sv-row.hl .sv-sw", svItems[i]);
        if (sw) { sw.classList.remove("on"); setTimeout(() => sw.classList.add("on"), 650); }
      }
      $$(".step").forEach((step, i) => {
        ScrollTrigger.create({
          trigger: step, start: "top 62%", end: "bottom 62%", toggleClass: "is-active",
          onEnter: () => showVisual(i), onEnterBack: () => showVisual(i),
        });
        gsap.from(step.children[1], {
          x: 40, opacity: 0, duration: 0.9, ease: "expo.out",
          scrollTrigger: { trigger: step, start: "top 80%" },
        });
      });

      /* ---------- FAQ: smooth open ---------- */
      $$("details").forEach((d) => {
        const p = $("p", d);
        d.querySelector("summary").addEventListener("click", (e) => {
          if (d.open) return; // let it close natively
          requestAnimationFrame(() => gsap.from(p, { height: 0, opacity: 0, duration: 0.45, ease: "power2.out", clearProps: "height" }));
        });
      });

      /* ---------- Final CTA ---------- */
      gsap.from(".final-title", {
        scale: 0.85, opacity: 0, duration: 1.4, ease: "expo.out",
        scrollTrigger: { trigger: ".final", start: "top 75%" },
      });

      return () => { auto.kill(); };
    }
  );
})();
