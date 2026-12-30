"use client";

/** Short sounds and vibrations. Sounds are made on the phone, so nothing is downloaded and they work offline. */
export type Cue = "tap" | "success" | "celebrate" | "error" | "notify";
type Kind = "sound" | "vibration";

const KEY: Record<Kind, string> = { sound: "sureshot.sound", vibration: "sureshot.vibration" };
export function isOn(kind: Kind): boolean {
  try { return localStorage.getItem(KEY[kind]) !== "off"; } catch { return true; }
}
export function setOn(kind: Kind, on: boolean) {
  try { localStorage.setItem(KEY[kind], on ? "on" : "off"); } catch { /* private mode: stays on for this visit */ }
}
/** iPhones have no vibration for web pages, so the switch is shown as not available there. */
export const canVibrate = () => typeof navigator !== "undefined" && typeof navigator.vibrate === "function";

// [frequency in Hz, start in ms, length in ms]
const NOTES: Record<Cue, [number, number, number][]> = {
  tap: [[880, 0, 45]],
  success: [[659, 0, 110], [988, 90, 170]],
  celebrate: [[523, 0, 130], [659, 110, 130], [784, 220, 130], [1047, 330, 340]],
  error: [[233, 0, 130], [175, 120, 200]],
  notify: [[784, 0, 120], [1047, 140, 220]],
};
const PATTERN: Record<Cue, number | number[]> = { tap: 10, success: [18, 40, 28], celebrate: [30, 50, 30, 50, 90], error: [60, 50, 60], notify: [25, 60, 25] };

let audio: AudioContext | null = null;
const touched = () => navigator.userActivation?.hasBeenActive ?? true;

export function vibrate(cue: Cue) {
  if (canVibrate() && isOn("vibration") && touched()) navigator.vibrate(PATTERN[cue]);
}

export function sound(cue: Cue) {
  // Browsers block sound until the first touch, and a cue that arrives late is worse than none.
  if (!isOn("sound") || !touched() || document.hidden) return;
  try {
    audio ??= new AudioContext();
    if (audio.state === "suspended") audio.resume();
    const loud = cue === "tap" ? 0.05 : 0.12;
    for (const [hz, at, ms] of NOTES[cue]) {
      const start = audio.currentTime + at / 1000, end = start + ms / 1000;
      const osc = audio.createOscillator(), gain = audio.createGain();
      osc.type = cue === "error" ? "triangle" : "sine";
      osc.frequency.value = hz;
      gain.gain.setValueAtTime(0, start);
      gain.gain.linearRampToValueAtTime(loud, start + 0.01);
      gain.gain.exponentialRampToValueAtTime(0.0001, end);
      osc.connect(gain).connect(audio.destination);
      osc.start(start);
      osc.stop(end + 0.02);
    }
  } catch { /* no audio on this device */ }
}

export function cue(c: Cue) { sound(c); vibrate(c); }
