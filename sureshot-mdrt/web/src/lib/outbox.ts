"use client";

import { api, isServerDown } from "./api";

/** Daily reports sent without a connection wait on the phone and go out when it is back. One per date: the latest wins. */
type Waiting = Record<string, Record<string, number>>;
const key = (userId: string) => `sureshot.outbox.${userId}`;
export const REPORT_SENT = "sureshot:report-sent";

export function waiting(userId: string): Waiting {
  try { return JSON.parse(localStorage.getItem(key(userId)) ?? "{}"); } catch { return {}; }
}
function save(userId: string, w: Waiting) {
  if (Object.keys(w).length) localStorage.setItem(key(userId), JSON.stringify(w));
  else localStorage.removeItem(key(userId));
}

/** Returns false when the phone cannot keep it, so the person is told the truth. */
export function keepReport(userId: string, date: string, values: Record<string, number>): boolean {
  try { save(userId, { ...waiting(userId), [date]: values }); return true; } catch { return false; }
}
export function dropReport(userId: string, date: string) {
  try { const w = waiting(userId); delete w[date]; save(userId, w); } catch { /* storage blocked */ }
}

let busy = false;
/** Sends what is waiting. A report the server refuses (for example after the day has closed) is removed and reported back. */
export async function flushReports(userId: string): Promise<{ sent: number; refused: unknown }> {
  const out = { sent: 0, refused: null as unknown };
  if (busy) return out;
  busy = true;
  try {
    for (const [date, values] of Object.entries(waiting(userId))) {
      try {
        await api("/v1/daily/report", { method: "PUT", json: { date, values } });
        out.sent++;
      } catch (e) {
        if (isServerDown(e)) break;
        out.refused = e;
      }
      // Taps made while this was being sent stay in the queue.
      if (JSON.stringify(waiting(userId)[date]) === JSON.stringify(values)) dropReport(userId, date);
    }
  } finally {
    busy = false;
  }
  if (out.sent || out.refused) window.dispatchEvent(new CustomEvent(REPORT_SENT, { detail: { sent: !out.refused } }));
  return out;
}
