/* Answers the app's API calls from recorded sample data. Changes last until the page is reloaded. */
import raw from "./data.json";

/* eslint-disable @typescript-eslint/no-explicit-any */
type Any = any;
const DB = raw as unknown as Record<string, Record<string, Any>>;
export let who = "rahul";
export const setWho = (w: string) => { who = w; };

// The sample data ends on 31 December 2026, so the demo's clock starts there.
const Real = Date, shift = Real.parse("2026-12-31T05:15:00Z") - Real.now();
class DemoDate extends Real {
  constructor(...a: Any[]) { if (a.length) super(...(a as [Any])); else super(Real.now() + shift); }
  static now() { return Real.now() + shift; }
}
(window as Any).Date = DemoDate;

const copy = (x: Any) => JSON.parse(JSON.stringify(x));
const json = (b: Any, status = 200) => new Response(status === 204 ? null : JSON.stringify(b), { status, headers: { "content-type": "application/json" } });
const id = () => Math.random().toString(16).slice(2, 10);
const band = (n: number) => (n >= 80 ? "green" : n >= 50 ? "amber" : "red");
const lists = (M: Any, start: string) => Object.keys(M).filter((k) => k === start || k.startsWith(`${start}?`));

function find(M: Any, key: string): Any {
  if (key in M) return M[key];
  const [path, q] = key.split("?");
  const same = Object.keys(M).filter((k) => k.split("?")[0] === path);
  if (path === "/v1/admin/agents" && same[0]) {
    const s = new URLSearchParams(q), all = copy(M[same[0]]), items = all.items ?? all, text = (s.get("search") ?? s.get("q") ?? "").toLowerCase(), st = s.get("status");
    const hit = items.filter((a: Any) => JSON.stringify(a).toLowerCase().includes(text) && (!st || a.status === st));
    return all.items ? { ...all, items: hit, total: hit.length } : hit;
  }
  if (path === "/v1/library") { const text = (new URLSearchParams(q).get("search") ?? "").toLowerCase(); return copy(M[same[0]]).filter((x: Any) => JSON.stringify(x).toLowerCase().includes(text)); }
  if (path === "/v1/daily/calendar" && same[0]) { const s = new URLSearchParams(q); const year = same.map((k) => M[k]).sort((a, b) => JSON.stringify(b).length - JSON.stringify(a).length)[0]; return trim(year, s.get("from") ?? "", s.get("to") ?? "9"); }
  if (path === "/v1/daily/tasks") return { date: new URLSearchParams(q).get("date"), editable: false, reported: false, earned: 0, possible: 0, tasks: [] };
  // A filter that was not recorded shows an empty list, never someone else's rows.
  if (same[0]) { const v = M[same[0]]; return /status=|kind=|search=|cohortId=/.test(q ?? "") && !/cohortId=/.test(q ?? "") ? (Array.isArray(v) ? [] : v.items ? { ...v, items: [], total: 0 } : v) : v; }
  return undefined;
}
function trim(v: Any, from: string, to: string): Any {
  const inRange = (x: Any) => !x?.date || (x.date >= from && x.date <= to);
  if (Array.isArray(v)) return v.filter(inRange);
  return Object.fromEntries(Object.entries(v).map(([k, x]) => [k, Array.isArray(x) ? x.filter(inRange) : x]));
}

function points(M: Any, n: number, rule: string | null, reason: string) {
  const p = M["/v1/points"]; if (!p) return;
  p.balance += n; if (n > 0) { p.earned += n; p.thisWeek += n; }
  p.history.unshift({ id: id(), kind: n < 0 ? "Spent" : "Earned", points: n, ruleCode: rule, reason, at: new Date().toISOString() });
}

/** A few writes change what the next screens show. Every other write is simply accepted. */
function write(method: string, path: string, q: string, b: Any): Any {
  const M = DB[who] ?? {};
  const seg = path.split("/");
  if (path === "/v1/daily/report") {
    const t = M["/v1/today"], first = t.reportState !== "done"; t.today_Values = b.values; t.reportState = "done";
    if (t.performance) {
      const goals = Object.keys(t.targets).filter((k) => t.targets[k] > 0), hit = goals.filter((k) => (b.values[k] ?? 0) >= t.targets[k]).length / Math.max(1, goals.length);
      t.performance.parts = t.performance.parts.map((p: Any) => (["tasks", "meetings", "discipline"].includes(p.key) ? { ...p, percent: Math.min(100, p.percent + Math.round(8 * hit) + (first ? 2 : 0)) } : p)).map((p: Any) => ({ ...p, band: band(p.percent) }));
      const s = Math.round(t.performance.parts.reduce((a: number, p: Any) => a + p.percent, 0) / t.performance.parts.length), bd = band(s);
      Object.assign(t.performance, { score: s, band: bd, toNextBand: bd === "green" ? null : (bd === "amber" ? 80 : 50) - s });
    }
    if (first) { t.discipline.streak += 1; points(M, 10, "report_on_time", "Daily report sent on time"); }
    return { award: { points: first ? 10 : 0, badges: 0 } };
  }
  if (path === "/v1/daily/tasks") {
    const d = M[`/v1/daily/tasks?date=${b.date}`];
    for (const i of b.tasks) { const x = d.tasks.find((y: Any) => y.id === i.taskId); if (!x) continue; Object.assign(x, i); x.completion = x.value != null ? Math.min(1, x.value / (x.target || 1)) : x.notes ? 1 : x.done ? 1 : 0; x.done = x.completion >= 1; }
    const on = d.tasks.filter((x: Any) => x.applicable); d.possible = on.reduce((a: number, x: Any) => a + x.weight, 0); d.earned = on.reduce((a: number, x: Any) => a + x.weight * (x.completion ?? 0), 0); d.score = Math.round((100 * d.earned) / d.possible);
    return d;
  }
  if (path === "/v1/business" && method === "POST") { const e = { ...b, id: id(), status: "Pending", reportedAt: new Date().toISOString() }; M["/v1/business"].unshift(e); return e; }
  if (path === "/v1/points/redeem") { const i = M["/v1/points"].shop.find((x: Any) => x.id === b.itemId); points(M, -i.cost, null, i.name); return M["/v1/points"]; }
  if (path === "/v1/me/preferences") return Object.assign(M["/v1/me/preferences"], b);
  if (path === "/v1/me/profile") { const { fullName, ...rest } = b; M["/v1/me"].fullName = fullName; Object.assign(M["/v1/me"].profile, rest); return M["/v1/me"]; }
  if (path === "/v1/me/language") { M["/v1/me"].locale = b.locale; return {}; }
  if (path === "/v1/notifications/read") { const n = M["/v1/notifications"], one = new URLSearchParams(q).get("id"); n.items.forEach((x: Any) => { if (!one || x.id === one) x.read = true; }); n.unread = n.items.filter((x: Any) => !x.read).length; return {}; }
  if (path === "/v1/coach/ask") { const a = (M.ASK ?? []).find((x: Any) => x[0].question === b.question) ?? M.ASK?.[0]; return a?.[1]; }
  if (path === "/v1/mentor/queries" && method === "POST") { const e = { ...copy(M["/v1/mentor/queries"][0]), ...b, id: id(), number: "Q-000009", status: "Submitted", messages: [{ id: id(), body: b.body ?? b.question, fromAgent: true, author: M["/v1/me"].fullName, createdAt: new Date().toISOString(), at: new Date().toISOString() }], createdAt: new Date().toISOString() }; M["/v1/mentor/queries"].unshift(e); return e; }
  if (path === "/v1/leave" && method === "POST") { const e = { id: id(), status: "Pending", ...b }; M["/v1/leave"].unshift(e); return e; }
  if (path.endsWith("/attend")) { M["/v1/today"].events.forEach((e: Any) => { if (e.id === seg[4]) e.attended = true; }); return {}; }
  if (path === "/v1/community/posts" && method === "POST") { const e = { ...copy(M["/v1/community/posts"].items?.[0] ?? M["/v1/community/posts"][0]), ...b, id: id(), author: M["/v1/me"].fullName, status: "Pending" }; (M["/v1/community/posts"].items ?? M["/v1/community/posts"]).unshift(e); return e; }
  if (/\/lessons\/.+\/complete$/.test(path)) return { passed: true, score: 100, correctIndexes: [], completed: true };

  // Admin: a decision takes the row off the waiting list, a switch keeps its new position.
  const S = M["/v1/admin/reports/summary"];
  if (/\/admin\/business\/.+\/verify$/.test(path)) { const k = "/v1/admin/business?status=Pending", r = M[k].find((x: Any) => x.id === seg[4]); M[k] = M[k].filter((x: Any) => x.id !== seg[4]); S.pendingVerification = M[k].length; if (b.verify && r) { S.verifiedPremium += r.firstYearPremium; S.verifiedPolicies++; } return {}; }
  if (/\/admin\/mentor\/queries\/[^/]+\/reply$/.test(path)) {
    for (const k of lists(M, "/v1/admin/mentor/queries")) { const L = M[k]; for (const x of L) if (x.id === seg[5]) { x.messages?.push({ ...copy(x.messages[0]), id: id(), body: b.body, fromAgent: false, internal: !!b.internal, authorId: "admin", authorName: "Super Admin", at: new Date().toISOString(), createdAt: new Date().toISOString() }); x.status = b.resolve ? "Resolved" : "Answered"; M[`/v1/admin/mentor/queries/${x.id}`] = x; } M[k] = L.filter((x: Any) => x.status !== "Resolved" && x.status !== "Answered"); S.openQueries = M[k].length; }
    return {};
  }
  if (/feature-flags/.test(path)) { const f = M["/v1/admin/feature-flags"].find((x: Any) => x.key === seg[4]); if (f) Object.assign(f, b); return f ?? {}; }
  if (/\/admin\/(settings|languages)/.test(path)) { const L = M[`/v1/admin/${seg[3]}`]; const f = (Array.isArray(L) ? L : []).find((x: Any) => x.key === decodeURIComponent(seg[4] ?? "") || x.code === seg[4]); if (f) Object.assign(f, b); return f ?? {}; }
  if (/\/engagement\/campaigns\/[^/]+/.test(path)) { const f = M["/v1/admin/engagement/campaigns"].find?.((x: Any) => x.id === seg[5]); if (f) { if (/(start|stop|pause|toggle|active)$/.test(path)) Object.assign(f, b); else Object.assign(f, b); } return f ?? {}; }
  if (/\/engagement\/quick(\/audience)?$/.test(path)) {
    const all = (M["/v1/admin/reports/agents"].items ?? M["/v1/admin/reports/agents"]) as Any[], ids = b.agentIds as string[] | undefined;
    const hit = all.filter((a) => (ids?.length ? ids.includes(a.agentId ?? a.id) : !b.band || (a.band ?? a.performance?.band) === b.band)), names = hit.map((a) => a.agentName ?? a.name ?? a.fullName);
    return { recipients: hit.length, names, agentIds: hit.map((a) => a.agentId ?? a.id), withPhone: 0, agents: hit.length };
  }
  return { id: id(), ...(typeof b === "object" ? b : {}) };
}

window.fetch = async (input: RequestInfo | URL, init: RequestInit = {}) => {
  const url = String(input instanceof Request ? input.url : input).replace(/^https?:\/\/[^/]+/, "");
  if (!url.startsWith("/api/proxy")) return new Response("", { status: 404 });
  const key = url.slice(10), [path, q = ""] = key.split("?"), method = (init.method ?? "GET").toUpperCase();
  const M = DB[who] ?? {};
  if (path.startsWith("/v1/auth/")) return json({ status: "ok", accessToken: "demo", nextStep: "complete" });
  if (path.startsWith("/v1/i18n/")) return json(DB.shared[path] ?? { strings: {} });
  if (method !== "GET") { let b: Any = {}; try { b = JSON.parse(String(init.body)); } catch { /* a file */ } const r = write(method, path, q, b); return json(copy(r ?? {})); }
  if (/export|download/.test(path) && !(key in M)) return new Response("Sample file\n", { headers: { "content-type": "text/csv" } });
  const v = find(M, key) ?? DB.shared[key];
  if (v === undefined) return json({ code: "demo", message: "This part has no sample data in the demo." }, 404);
  return json(copy(v));
};
