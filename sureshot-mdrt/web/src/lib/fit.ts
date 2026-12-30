"use client";

/** "Fit to screen": the whole app is sized to the phone, a little smaller on a small one and a little larger on a big one. */
const KEY = "sureshot.fit";
export const fitOn = () => { try { return localStorage.getItem(KEY) !== "off"; } catch { return true; } };
export function setFit(on: boolean) {
  try { localStorage.setItem(KEY, on ? "on" : "off"); } catch { /* private mode: lasts for this visit */ }
  applyFit(on);
}
export function applyFit(on = fitOn()) {
  const w = window.innerWidth, h = window.innerHeight;
  // Never so small that the text is hard to read. The width alone decides while the keyboard is open.
  const z = on && w < 560 ? Math.min(1.12, Math.max(0.92, Math.min(w / 390, h < w ? 9 : Math.max(h, w * 1.7) / 760))) : 1;
  document.documentElement.style.setProperty("zoom", String(Math.round(z * 100) / 100));
}
