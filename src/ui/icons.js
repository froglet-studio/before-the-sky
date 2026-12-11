/* Tumult: Overland — the element symbols, as SVG paths on a 24 grid.
   Mass, Charge, Space and Time are Cosmic Shore's element petals and Omni its omnicrystal (froglet-studio/cosmic-shore,
   MIT, © Froglet Inc.), as traced for Tumult (froglet-studio/TumultTTG src/ui/icons.js). */
(function (g) {
  "use strict";
  const TO = g.TO;
  const P = {
    M: "M1 19.6 12 4.4 23 19.6z",
    C: "M1 7.9 5 1h14l4 6.9L12.1 23z",
    S: "M1.7 8.5 12.1 1l10.2 7.5L12.1 23z",
    T: "M3.9 12.1 12.1 1l8 11.1-8 10.9z",
    O: "M12 7.98 15.64 10.62 14.25 14.90 9.75 14.90 8.36 10.62zM14.64 4.34 18.76 2.51 18.28 6.98zM19.92 12.02 22.93 15.36 18.53 16.29zM14.25 19.40 12 23.30 9.75 19.40zM5.47 16.29 1.07 15.36 4.08 12.02zM5.72 6.98 5.24 2.51 9.36 4.34zM12 7.98 9.36 4.34 12 0.70 14.64 4.34zM15.64 10.62 18.28 6.98 22.56 8.38 19.92 12.02zM14.25 14.90 18.53 16.29 18.53 20.79 14.25 19.40zM9.75 14.90 9.75 19.40 5.47 20.79 5.47 16.29zM8.36 10.62 4.08 12.02 1.44 8.38 5.72 6.98z",
    A: "M4 4h16v16H4zM8 8v8h8V8z",
  };
  const NAME = {
    M: "Mass",
    C: "Charge",
    S: "Space",
    T: "Time",
    O: "Omni",
    A: "AP",
  };
  const COLOUR = {
    M: "#e0533d",
    C: "#f2c14e",
    S: "#5ec8d8",
    T: "#b07cf0",
    O: "#eef3f8",
    A: "#d9dce6",
  };
  const icon = (k, size, cls) =>
    `<svg class="ico ${cls || ""}" width="${size || 20}" height="${size || 20}" viewBox="0 0 24 24" aria-label="${NAME[k]}"><path fill="${COLOUR[k]}" fill-rule="evenodd" d="${P[k]}"/></svg>`;
  TO.Icons = { P, NAME, COLOUR, icon };
})(typeof window !== "undefined" ? window : globalThis);
