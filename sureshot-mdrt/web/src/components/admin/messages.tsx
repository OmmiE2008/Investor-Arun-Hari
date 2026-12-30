"use client";

import { useEffect, useMemo, useState } from "react";
import { can, useAdminMe } from "@/components/admin/context";
import { CohortPicker, Modal, useAdminLoad } from "@/components/admin/kit";
import { Icon } from "@/components/icons";
import { ErrorBox } from "@/components/ui";
import { api } from "@/lib/api";

export type Template = { id: string; code: string; name: string; category: string; variants: Record<string, { title: string; body: string }>; link?: string; whatsAppTemplate?: string; isApproved: boolean };
export type Campaign = { id: string; name: string; templateId: string; templateName: string; status: string; recurrence: string; sendAt: string; date?: string; dayOfWeek?: number; dayOfMonth?: number;
  channels: string[]; condition: string; cohortId?: string; groupIds: string[]; locales: string[]; minYears?: number; maxYears?: number; bands: string[]; agentIds: string[]; lastRunAt?: string; lastRunRecipients: number };

export const WHO: Record<string, string> = {
  Everyone: "Everyone", NotReportedToday: "Not reported today", StreakAtRisk: "Streak ends tonight", InactiveThreeDays: "Quiet for 3 days", ReportedToday: "Reported today",
  TasksPending: "Tasks not done", GoalsNotSet: "Goals not set", AssessmentPending: "Assessment not done",
};
const OPENS: [string, string][] = [["", "Nothing, message only"], ["/home", "Home and daily report"], ["/more/tasks", "Tasks"], ["/plan", "Goals and business"], ["/assessment", "Assessment"], ["/learn", "Lessons"], ["/more/webinars", "Live sessions"], ["/more/competitions", "Competitions"], ["/more/rewards", "Points and rewards"], ["/community", "Community"]];
/** One-tap texts. Names are filled in for each agent when the message goes out. */
const READY: [string, string, string, string, string][] = [
  ["Remind to report", "NotReportedToday", "{name}, your report is waiting", "It takes one minute. Send today's report before the day closes.", "/home"],
  ["Save the streak", "StreakAtRisk", "Keep your {streak}-day streak", "{name}, send today's report and your streak goes on.", "/home"],
  ["We miss you", "InactiveThreeDays", "{name}, we miss you", "A fresh start is one tap away. Send one small report today.", "/home"],
  ["Well done", "ReportedToday", "Well done, {name}", "You reported today. Keep this going tomorrow.", "/more/rewards"],
  ["Set your goals", "GoalsNotSet", "Set your goals today", "{name}, your targets start when your goals are set. It takes five minutes.", "/plan"],
];
const TOKENS: [string, string][] = [["{name}", "Name"], ["{streak}", "Streak"], ["{day}", "Day number"], ["{calls_target}", "Calls target"]];
const BANDS: [string, string][] = [["green", "On track"], ["amber", "Average"], ["red", "Needs attention"]];
const flip = (list: string[], v: string) => (list.includes(v) ? list.filter((x) => x !== v) : [...list, v]);

export type Picked = { id: string; fullName: string };
export function AgentPicker({ value, onChange }: { value: Picked[]; onChange: (v: Picked[]) => void }) {
  const [search, setSearch] = useState("");
  const hits = useAdminLoad<{ items: Picked[] }>(search.trim().length >= 2 ? `/v1/admin/agents?search=${encodeURIComponent(search.trim())}&status=Active&pageSize=8` : null);
  const found = search.trim().length >= 2 ? (hits.data?.items ?? []).filter((h) => !value.some((v) => v.id === h.id)) : [];
  return (
    <div className="stack" style={{ gap: 8 }}>
      <input value={search} aria-label="Find an agent" placeholder="Find an agent by name or mobile" onChange={(e) => setSearch(e.target.value)} />
      {(value.length > 0 || found.length > 0) && <div className="row">
        {value.map((v) => <button key={v.id} type="button" className="chip-btn on" aria-label={`Remove ${v.fullName}`} onClick={() => onChange(value.filter((x) => x.id !== v.id))}>{v.fullName}<Icon name="close" size={16} /></button>)}
        {found.map((h) => <button key={h.id} type="button" className="chip-btn" onClick={() => { onChange([...value, { id: h.id, fullName: h.fullName }]); setSearch(""); }}><Icon name="plus" size={16} />{h.fullName}</button>)}
      </div>}
      {search.trim().length >= 2 && hits.data && found.length === 0 && <span className="muted">No other active agent matches.</span>}
    </div>
  );
}

function Audience({ who, setWho, bands, setBands, cohort, setCohort }: { who: string; setWho: (v: string) => void; bands: string[]; setBands: (v: string[]) => void; cohort: string; setCohort: (v: string) => void }) {
  return <>
    <div className="row" role="group" aria-label="Who gets it">{Object.entries(WHO).map(([k, l]) => <button key={k} type="button" aria-pressed={who === k} className={`chip-btn ${who === k ? "on" : ""}`} onClick={() => setWho(k)}>{l}</button>)}</div>
    <div className="row" role="group" aria-label="Performance colour">
      <button type="button" aria-pressed={bands.length === 0} className={`chip-btn ${bands.length === 0 ? "on" : ""}`} onClick={() => setBands([])}>All colours</button>
      {BANDS.map(([k, l]) => <button key={k} type="button" aria-pressed={bands.includes(k)} className={`chip-btn ${bands.includes(k) ? "on" : ""}`} onClick={() => setBands(flip(bands, k))}><span className={`perf-badge ${k}`}>{l}</span></button>)}
      <CohortPicker value={cohort} onChange={setCohort} />
    </div>
  </>;
}

type Count = { recipients: number; names: string[]; agentIds: string[]; withPhone: number };
/** Write a message, see exactly who gets it, send. Points can go with it. */
export function SendNow({ onSent }: { onSent: () => void }) {
  const me = useAdminMe();
  const [mode, setMode] = useState<"group" | "people">("group");
  const [who, setWho] = useState("NotReportedToday");
  const [bands, setBands] = useState<string[]>([]);
  const [cohort, setCohort] = useState("");
  const [people, setPeople] = useState<Picked[]>([]);
  const [m, setM] = useState({ title: "", body: "", link: "/home", push: true, points: "" });
  const [count, setCount] = useState<Count | null>(null);
  const [id, setId] = useState(() => crypto.randomUUID());
  const [busy, setBusy] = useState(false);
  const [err, setErr] = useState<unknown>(null);
  const [done, setDone] = useState<string | null>(null);

  const filter = useMemo(() => mode === "people"
    ? { condition: "Everyone", cohortId: null, groupIds: [], bands: [], agentIds: people.map((p) => p.id) }
    : { condition: who, cohortId: cohort || null, groupIds: [], bands, agentIds: [] }, [mode, who, cohort, bands, people]);
  useEffect(() => {
    let old = false;
    setCount(null);
    if (mode === "people" && people.length === 0) return;
    const timer = setTimeout(() => api<Count>("/v1/admin/engagement/quick/audience", { method: "POST", json: filter }).then((c) => { if (!old) setCount(c); }).catch((e) => { if (!old) setErr(e); }), 250);
    return () => { old = true; clearTimeout(timer); };
  }, [filter, mode, people.length]);

  const bonus = Number(m.points) || 0;
  async function send() {
    if (!count) return;
    setBusy(true); setErr(null); setDone(null);
    try {
      const r = await api<{ recipients: number }>("/v1/admin/engagement/quick", { method: "POST", json: { ...filter, requestId: id, title: m.title, body: m.body, link: m.link || null, push: m.push } });
      let text = `Sent to ${r.recipients} ${r.recipients === 1 ? "agent" : "agents"}.`;
      if (bonus > 0) {
        const g = await api<{ agents: number }>("/v1/admin/points/give", { method: "POST", json: { agentIds: count.agentIds, points: bonus, reason: plain(m.title), requestId: id } });
        text += ` ${bonus} points each to ${g.agents}.`;
      }
      setDone(text); setM({ ...m, title: "", body: "", points: "" }); setPeople([]); setId(crypto.randomUUID()); onSent();
    } catch (e) { setErr(e); } finally { setBusy(false); }
  }
  return (
    <div className="composer">
      <div className="stack">
        <h2>1. Who gets it</h2>
        <div className="row"><button type="button" aria-pressed={mode === "group"} className={`chip-btn ${mode === "group" ? "on" : ""}`} onClick={() => setMode("group")}>A group</button><button type="button" aria-pressed={mode === "people"} className={`chip-btn ${mode === "people" ? "on" : ""}`} onClick={() => setMode("people")}>Chosen agents</button></div>
        {mode === "group" ? <Audience {...{ who, setWho, bands, setBands, cohort, setCohort }} /> : <AgentPicker value={people} onChange={setPeople} />}
        <h2>2. What it says</h2>
        <div className="row">{READY.map(([l, w, title, body, link]) => <button key={l} type="button" className="chip-btn" onClick={() => { setM({ ...m, title, body, link }); if (mode === "group") setWho(w); }}>{l}</button>)}</div>
        <label>Title<input maxLength={120} value={m.title} onChange={(e) => setM({ ...m, title: e.target.value })} /></label>
        <label>Message<textarea rows={3} maxLength={1000} value={m.body} onChange={(e) => setM({ ...m, body: e.target.value })} /></label>
        <div className="row"><span className="muted">Add to message:</span>{TOKENS.map(([k, l]) => <button key={k} type="button" className="secondary small" onClick={() => setM({ ...m, body: m.body + (m.body && !m.body.endsWith(" ") ? " " : "") + k })}>{l}</button>)}</div>
        <div className="grid-2">
          <label>Tapping it opens<select value={m.link} onChange={(e) => setM({ ...m, link: e.target.value })}>{OPENS.map(([v, l]) => <option key={v} value={v}>{l}</option>)}</select></label>
          {can(me, "rewards.approve") && <label>Bonus points for each agent<input type="number" min={0} max={500} placeholder="None" value={m.points} onChange={(e) => setM({ ...m, points: e.target.value })} /></label>}
        </div>
        <label className="row"><input type="checkbox" checked={m.push} onChange={(e) => setM({ ...m, push: e.target.checked })} />Also alert their phones</label>
      </div>
      <aside className="card stack send-box">
        <div><b className="send-n">{mode === "people" && people.length === 0 ? 0 : count?.recipients ?? "…"}</b> will get this now</div>
        {count && count.recipients > 0 && <div className="muted">{count.names.slice(0, 5).join(", ")}{count.recipients > 5 ? ` and ${count.recipients - Math.min(5, count.names.length)} more` : ""}</div>}
        {count && m.push && count.recipients > 0 && <div className="muted">{count.withPhone} have phone alerts on. The others see it in the app.</div>}
        {(m.title || m.body) && <div className="bubble"><strong>{fill(m.title)}</strong><br />{fill(m.body)}</div>}
        <ErrorBox error={err} />
        {done && <div className="alert ok" role="status">{done}</div>}
        <button type="button" disabled={busy || !count?.recipients || m.title.trim().length < 2 || m.body.trim().length < 2 || bonus < 0 || bonus > 500} onClick={send}>
          {busy ? "Sending…" : `Send to ${count?.recipients ?? 0}${bonus > 0 ? ` with ${bonus} points` : ""}`}</button>
      </aside>
    </div>
  );
}
const fill = (s: string) => s.replaceAll("{name}", "Priya").replaceAll("{streak}", "6").replaceAll("{day}", "42").replaceAll("{calls_target}", "10").replaceAll("{discipline}", "82").replaceAll("{cohort}", "Your cohort");

/** The points history shows the title without its fill-in words. */
const plain = (s: string) => { const x = s.replace(/[\s,]*\{[a-z_]+\}[\s,]*/g, " ").trim(); return x.length >= 3 ? x.slice(0, 200) : "Bonus points"; };

const CATEGORIES = ["Motivation", "Reminder", "Recognition", "Report", "Announcement"];
export function TemplateForm({ item, onClose, onSaved }: { item: Template | null; onClose: () => void; onSaved: () => void }) {
  const langs = useAdminLoad<{ code: string; englishName: string }[]>("/v1/languages");
  const [f, setF] = useState({ name: item?.name ?? "", category: item?.category ?? "Motivation", link: item?.link ?? "/home", wa: item?.whatsAppTemplate ?? "" });
  const [texts, setTexts] = useState<Record<string, { title: string; body: string }>>(item?.variants ?? { en: { title: "", body: "" } });
  const [lang, setLang] = useState("en");
  const [busy, setBusy] = useState(false);
  const [err, setErr] = useState<unknown>(null);
  const v = texts[lang] ?? { title: "", body: "" };
  const save = async () => {
    setBusy(true); setErr(null);
    try {
      const variants = Object.fromEntries(Object.entries(texts).filter(([l, x]) => l === "en" || x.title.trim() || x.body.trim()));
      const code = item?.code ?? `${f.name.toLowerCase().replace(/[^a-z0-9]+/g, "_").slice(0, 40)}_${Date.now().toString(36)}`;
      const saved = await api<Template>(`/v1/admin/engagement/templates${item ? `/${item.id}` : ""}`, { method: item ? "PUT" : "POST", json: { code, name: f.name, category: f.category, variants, link: f.link || null, whatsAppTemplate: f.wa || null } });
      await api(`/v1/admin/engagement/templates/${saved.id}/approve`, { method: "POST" });
      onSaved(); onClose();
    } catch (e) { setErr(e); } finally { setBusy(false); }
  };
  return (
    <Modal title={item ? "Change message text" : "New message text"} onClose={onClose} wide>
      <div className="grid-2">
        <label>Name (only you see it)<input value={f.name} onChange={(e) => setF({ ...f, name: e.target.value })} /></label>
        <label>Type<select value={f.category} onChange={(e) => setF({ ...f, category: e.target.value })}>{CATEGORIES.map((c) => <option key={c}>{c}</option>)}</select></label>
        <label>Tapping it opens<select value={f.link} onChange={(e) => setF({ ...f, link: e.target.value })}>{!OPENS.some(([x]) => x === f.link) && <option value={f.link}>{f.link}</option>}{OPENS.map(([x, l]) => <option key={x} value={x}>{l}</option>)}</select></label>
        <label>Language<select value={lang} onChange={(e) => setLang(e.target.value)}>{(langs.data ?? [{ code: "en", englishName: "English" }]).map((l) => <option key={l.code} value={l.code}>{l.englishName}{texts[l.code]?.title ? " ✓" : ""}</option>)}</select></label>
      </div>
      <label>Title<input value={v.title} onChange={(e) => setTexts({ ...texts, [lang]: { ...v, title: e.target.value } })} /></label>
      <label>Message<textarea rows={3} maxLength={1000} value={v.body} onChange={(e) => setTexts({ ...texts, [lang]: { ...v, body: e.target.value } })} /></label>
      <div className="row"><span className="muted">Add:</span>{TOKENS.map(([k, l]) => <button key={k} type="button" className="secondary small" onClick={() => setTexts({ ...texts, [lang]: { ...v, body: `${v.body} ${k}`.trim() } })}>{l}</button>)}</div>
      <span className="muted">English is needed. A language without its own text gets the English one.</span>
      <details className="fold"><summary>WhatsApp</summary><label>Name of the template approved by WhatsApp<input value={f.wa} onChange={(e) => setF({ ...f, wa: e.target.value })} /></label></details>
      <ErrorBox error={err} />
      <div className="row"><button type="button" disabled={busy || !f.name.trim() || !texts.en?.title.trim() || !texts.en?.body.trim()} onClick={save}>Save and approve</button><button type="button" className="secondary" onClick={onClose}>Cancel</button></div>
    </Modal>
  );
}

const DAYS = ["Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday"];
export function CampaignForm({ item, templates, onClose, onSaved }: { item: Campaign | null; templates: Template[]; onClose: () => void; onSaved: () => void }) {
  const [f, setF] = useState({ name: item?.name ?? "", templateId: item?.templateId ?? templates[0]?.id ?? "", recurrence: item?.recurrence ?? "Daily", sendAt: item?.sendAt.slice(0, 5) ?? "19:00", date: item?.date ?? "", dayOfWeek: item?.dayOfWeek ?? 1, dayOfMonth: item?.dayOfMonth ?? 1, channels: item?.channels ?? ["in_app", "push"] });
  const [who, setWho] = useState(item?.condition ?? "Everyone");
  const [bands, setBands] = useState<string[]>(item?.bands ?? []);
  const [cohort, setCohort] = useState(item?.cohortId ?? "");
  const [busy, setBusy] = useState(false);
  const [err, setErr] = useState<unknown>(null);
  const t = templates.find((x) => x.id === f.templateId);
  const save = async () => {
    setBusy(true); setErr(null);
    try {
      await api(`/v1/admin/engagement/campaigns${item ? `/${item.id}` : ""}`, { method: item ? "PUT" : "POST", json: {
        name: f.name, templateId: f.templateId, cohortId: cohort || null, groupIds: item?.groupIds ?? [], locales: item?.locales ?? [], minYears: item?.minYears ?? null, maxYears: item?.maxYears ?? null, bands, agentIds: item?.agentIds ?? [],
        condition: who, channels: f.channels, recurrence: f.recurrence, sendAt: `${f.sendAt}:00`, date: f.recurrence === "Once" ? f.date || null : null, dayOfWeek: f.recurrence === "Weekly" ? f.dayOfWeek : null, dayOfMonth: f.recurrence === "Monthly" ? f.dayOfMonth : null } });
      onSaved(); onClose();
    } catch (e) { setErr(e); } finally { setBusy(false); }
  };
  return (
    <Modal title={item ? "Change automatic message" : "New automatic message"} onClose={onClose} wide>
      <div className="grid-2">
        <label>Name (only you see it)<input value={f.name} onChange={(e) => setF({ ...f, name: e.target.value })} /></label>
        <label>Message text<select value={f.templateId} onChange={(e) => setF({ ...f, templateId: e.target.value })}>{templates.map((x) => <option key={x.id} value={x.id}>{x.name}</option>)}</select></label>
        <label>How often<select value={f.recurrence} onChange={(e) => setF({ ...f, recurrence: e.target.value })}><option value="Daily">Every day</option><option value="Weekly">Every week</option><option value="Monthly">Every month</option><option value="Once">One time</option></select></label>
        <label>Time<input type="time" value={f.sendAt} onChange={(e) => setF({ ...f, sendAt: e.target.value })} /></label>
        {f.recurrence === "Weekly" && <label>Day<select value={f.dayOfWeek} onChange={(e) => setF({ ...f, dayOfWeek: Number(e.target.value) })}>{DAYS.map((d, i) => <option key={d} value={i + 1}>{d}</option>)}</select></label>}
        {f.recurrence === "Monthly" && <label>Day of the month<input type="number" min={1} max={31} value={f.dayOfMonth} onChange={(e) => setF({ ...f, dayOfMonth: Number(e.target.value) })} /></label>}
        {f.recurrence === "Once" && <label>Date<input type="date" value={f.date} onChange={(e) => setF({ ...f, date: e.target.value })} /></label>}
      </div>
      {t && <div className="bubble"><strong>{fill(t.variants.en?.title ?? "")}</strong> {fill(t.variants.en?.body ?? "")}</div>}
      <strong>Who gets it, checked each time it goes out</strong>
      <Audience {...{ who, setWho, bands, setBands, cohort, setCohort }} />
      <div className="row">{[["push", "Phone alert"], ["whatsapp", "WhatsApp"], ["email", "Email"]].map(([k, l]) => <label key={k} className="row"><input type="checkbox" checked={f.channels.includes(k)} onChange={() => setF({ ...f, channels: flip(f.channels, k) })} />{l}</label>)}</div>
      <ErrorBox error={err} />
      <div className="row"><button type="button" disabled={busy || !f.name.trim() || !f.templateId || !f.sendAt || (f.recurrence === "Once" && !f.date)} onClick={save}>Save</button><button type="button" className="secondary" onClick={onClose}>Cancel</button></div>
      {!item && <span className="muted">It is saved as a draft. Turn it on from the list.</span>}
    </Modal>
  );
}
export const timing = (c: Campaign) => `${c.recurrence === "Weekly" ? `Every ${DAYS[(c.dayOfWeek ?? 1) - 1]}` : c.recurrence === "Monthly" ? `Day ${c.dayOfMonth} of the month` : c.recurrence === "Once" ? c.date ?? "One time" : "Every day"}, ${c.sendAt.slice(0, 5)}`;
