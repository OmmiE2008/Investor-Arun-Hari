"use client";

import { useState } from "react";
import { ErrorBox } from "@/components/ui";
import { api } from "@/lib/api";
import { can, useAdminMe } from "@/components/admin/context";
import { CohortPicker, day, Decide, Tabs, useAdminLoad, when, words } from "@/components/admin/kit";

type Section = "Morning" | "Afternoon" | "Evening";
type TType = "Checkbox" | "Numeric" | "Duration" | "Notes" | "Evidence";
type Freq = "Daily" | "Weekly" | "Monthly";
type TaskDef = { id?: string; cohortId?: string | null; code: string; title: string; titleI18n: Record<string, string>; help?: string; section: Section; type: TType; frequency: Freq;
  days: number[]; dayOfMonth?: number | null; activityCode?: string | null; target?: number | null; unit?: string | null; weight: number; priority: "Low" | "Normal" | "High";
  dueTime?: string | null; maxCreditPercent: number; evidenceRequired: boolean; activeFrom?: string | null; activeTo?: string | null; isActive: boolean; sortOrder: number };
type Correction = { id: string; agentId: string; agentName: string; date: string; proposed: Record<string, number>; current?: Record<string, number>; original?: Record<string, number>;
  reason: string; status: "Pending" | "Approved" | "Rejected"; requestedAt: string; decisionNote?: string };

const ACTS = ["calls", "prospects", "meetings", "presentations", "followups", "proposals", "policies", "premium"];
const DAYS = ["Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun"];
const blank = (): TaskDef => ({ code: "", title: "", titleI18n: {}, section: "Morning", type: "Checkbox", frequency: "Daily", days: [], weight: 1, priority: "Normal", maxCreditPercent: 100, evidenceRequired: false, isActive: true, sortOrder: 0 });

/** Daily tasks the agents see each day, and corrections to closed days (the original stays on record). */
export default function DailyAdminPage() {
  const me = useAdminMe();
  const [tab, setTab] = useState(can(me, "calendar.manage") ? "tasks" : "corrections");
  const tabs: [string, string][] = [];
  if (can(me, "daily.view")) tabs.push(["tasks", "Task list"]);
  if (can(me, "leave.approve")) tabs.push(["corrections", "Corrections"]);
  return (
    <>
      <h1>Daily tasks</h1>
      <Tabs tabs={tabs} value={tab} onChange={setTab} />
      {tab === "tasks" && <Tasks />}
      {tab === "corrections" && <Corrections />}
    </>
  );
}

function Tasks() {
  const [cohort, setCohort] = useState("");
  const { data, error, reload } = useAdminLoad<TaskDef[]>(`/v1/admin/daily/tasks${cohort ? `?cohortId=${cohort}` : ""}`);
  const [ed, setEd] = useState<TaskDef | null>(null);
  const [err, setErr] = useState<unknown>(null);
  const save = async () => {
    if (!ed) return;
    setErr(null);
    try {
      const { id, ...b } = ed;
      await api(`/v1/admin/daily/tasks${id ? `/${id}` : ""}`, { method: id ? "PUT" : "POST", json: { ...b, cohortId: b.cohortId || null, activityCode: b.activityCode || null, dueTime: b.dueTime || null, unit: b.unit || null } });
      setEd(null); reload();
    } catch (e) { setErr(e); }
  };
  return (
    <>
      <p className="muted" style={{ marginTop: 0 }}>The weight of a task is its share of the discipline score. Changes start tomorrow; past days stay as they are.</p>
      <div className="row" style={{ marginBottom: 10 }}>
        <CohortPicker value={cohort} onChange={setCohort} allLabel="Every cohort" />
        <button className="small" onClick={() => setEd({ ...blank(), cohortId: cohort || null })}>Add task</button>
      </div>
      <ErrorBox error={error || err} />
      {ed && (
        <div className="card stack" style={{ maxWidth: 880, marginBottom: 12 }}>
          <div className="grid-2">
            <label>Code<input value={ed.code} onChange={(e) => setEd({ ...ed, code: e.target.value })} placeholder="plan_day" disabled={!!ed.id} /></label>
            <label>Title<input autoFocus value={ed.title} onChange={(e) => setEd({ ...ed, title: e.target.value })} /></label>
            <label>Hindi title<input value={ed.titleI18n.hi ?? ""} onChange={(e) => setEd({ ...ed, titleI18n: { ...ed.titleI18n, hi: e.target.value } })} /></label>
            <label>Help text<input value={ed.help ?? ""} onChange={(e) => setEd({ ...ed, help: e.target.value })} /></label>
            <label>Section<select value={ed.section} onChange={(e) => setEd({ ...ed, section: e.target.value as Section })}>{["Morning", "Afternoon", "Evening"].map((x) => <option key={x}>{x}</option>)}</select></label>
            <label>Type<select value={ed.type} onChange={(e) => setEd({ ...ed, type: e.target.value as TType })}>{["Checkbox", "Numeric", "Duration", "Notes", "Evidence"].map((x) => <option key={x}>{x}</option>)}</select></label>
            <label>Repeats<select value={ed.frequency} onChange={(e) => setEd({ ...ed, frequency: e.target.value as Freq })}>{["Daily", "Weekly", "Monthly"].map((x) => <option key={x}>{x}</option>)}</select></label>
            {ed.frequency === "Monthly" && <label>Day of month<input type="number" min={1} max={28} value={ed.dayOfMonth ?? ""} onChange={(e) => setEd({ ...ed, dayOfMonth: e.target.value ? Number(e.target.value) : null })} /></label>}
            <label>From activity<select value={ed.activityCode ?? ""} onChange={(e) => setEd({ ...ed, activityCode: e.target.value || null })}><option value="">No (agent ticks or enters it)</option>{ACTS.map((a) => <option key={a}>{a}</option>)}</select></label>
            <label>Target<input type="number" min={0} value={ed.target ?? ""} onChange={(e) => setEd({ ...ed, target: e.target.value ? Number(e.target.value) : null })} placeholder="Blank = from the agent's goals" /></label>
            <label>Unit<input value={ed.unit ?? ""} onChange={(e) => setEd({ ...ed, unit: e.target.value })} placeholder="min, calls…" /></label>
            <label>Weight<input type="number" min={0} step="0.5" value={ed.weight} onChange={(e) => setEd({ ...ed, weight: Number(e.target.value) })} /></label>
            <label>Priority<select value={ed.priority} onChange={(e) => setEd({ ...ed, priority: e.target.value as TaskDef["priority"] })}>{["Low", "Normal", "High"].map((x) => <option key={x}>{x}</option>)}</select></label>
            <label>Due by<input type="time" value={ed.dueTime?.slice(0, 5) ?? ""} onChange={(e) => setEd({ ...ed, dueTime: e.target.value ? `${e.target.value}:00` : null })} /></label>
            <label>Most credit (%)<input type="number" min={0} max={200} value={ed.maxCreditPercent} onChange={(e) => setEd({ ...ed, maxCreditPercent: Number(e.target.value) })} /></label>
            <label>Order<input type="number" value={ed.sortOrder} onChange={(e) => setEd({ ...ed, sortOrder: Number(e.target.value) })} /></label>
            <label>Active from<input type="date" value={ed.activeFrom ?? ""} onChange={(e) => setEd({ ...ed, activeFrom: e.target.value || null })} /></label>
            <label>Active until<input type="date" value={ed.activeTo ?? ""} onChange={(e) => setEd({ ...ed, activeTo: e.target.value || null })} /></label>
          </div>
          {ed.frequency === "Weekly" && (
            <div className="row" style={{ flexWrap: "wrap" }}>On:{DAYS.map((d, i) => (
              <label key={d} className="row" style={{ gap: 4 }}><input type="checkbox" checked={ed.days.includes(i + 1)} onChange={(e) => setEd({ ...ed, days: e.target.checked ? [...ed.days, i + 1] : ed.days.filter((x) => x !== i + 1) })} />{d}</label>
            ))}</div>
          )}
          <div className="row">
            <label className="row"><input type="checkbox" checked={ed.evidenceRequired} onChange={(e) => setEd({ ...ed, evidenceRequired: e.target.checked })} /> Evidence needed for credit</label>
            <label className="row"><input type="checkbox" checked={ed.isActive} onChange={(e) => setEd({ ...ed, isActive: e.target.checked })} /> Active</label>
          </div>
          <div className="row"><button onClick={save} disabled={!ed.code.trim() || !ed.title.trim()}>Save</button><button className="secondary" onClick={() => setEd(null)}>Cancel</button></div>
        </div>
      )}
      <table className="four">
        <thead><tr><th>Task</th><th>Section</th><th>Type</th><th>Repeats</th><th>Target</th><th>Weight</th><th>Due</th><th>Active</th></tr></thead>
        <tbody>{(data ?? []).map((t) => (
          <tr key={t.id} className="click" onClick={() => setEd({ ...t })}>
            <td><strong>{t.title}</strong><div className="muted" title={t.code}>{[t.cohortId && "One cohort only", t.activityCode && `Filled from ${words(t.activityCode).toLowerCase()} in the report`].filter(Boolean).join(". ")}</div></td>
            <td>{t.section}</td><td className="m-hide">{t.type}{t.evidenceRequired ? ", with proof" : ""}</td>
            <td className="m-hide">{t.frequency}{t.frequency === "Weekly" && t.days.length ? ` (${t.days.map((d) => DAYS[d - 1]).join(", ")})` : ""}{t.frequency === "Monthly" && t.dayOfMonth ? ` (day ${t.dayOfMonth})` : ""}</td>
            <td>{t.target ?? "goal"}{t.unit ? ` ${t.unit}` : ""}</td><td>{t.weight}</td><td>{t.dueTime?.slice(0, 5) ?? "–"}</td><td className={t.isActive ? "m-hide" : ""}>{t.isActive ? "Yes" : "No"}</td>
          </tr>
        ))}</tbody>
      </table>
    </>
  );
}

function Corrections() {
  const [status, setStatus] = useState("Pending");
  const { data, error, reload } = useAdminLoad<Correction[]>(`/v1/admin/daily/corrections${status ? `?status=${status}` : ""}`);
  const fmt = (v?: Record<string, number>) => (v ? Object.entries(v).filter(([, x]) => x).map(([k, x]) => `${k} ${x}`).join(", ") || "–" : "–");
  return (
    <>
      <p className="muted" style={{ marginTop: 0 }}>An approved correction updates the day&apos;s numbers and score. The original report is kept and shown beside it.</p>
      <select value={status} onChange={(e) => setStatus(e.target.value)} aria-label="Status" style={{ maxWidth: 200, marginBottom: 8 }}>
        <option value="Pending">Waiting</option><option value="Approved">Approved</option><option value="Rejected">Rejected</option><option value="">All</option>
      </select>
      <ErrorBox error={error} />
      <table><thead><tr><th>Agent</th><th>Day</th><th>Original</th><th>Asked for</th><th>Reason</th><th>Asked</th><th /></tr></thead>
        <tbody>{(data ?? []).map((c) => (
          <tr key={c.id}><td><strong>{c.agentName}</strong></td><td>{day(c.date)}</td><td className="muted">{fmt(c.original ?? c.current)}</td><td>{fmt(c.proposed)}</td><td>{c.reason}</td><td>{when(c.requestedAt)}</td>
            <td>{c.status === "Pending"
              ? <Decide onApprove={(n) => api(`/v1/admin/daily/corrections/${c.id}/approve`, { method: "POST", json: { note: n } }).then(reload)} onReject={(n) => api(`/v1/admin/daily/corrections/${c.id}/reject`, { method: "POST", json: { note: n } }).then(reload)} />
              : <span className="muted">{c.status}{c.decisionNote ? ` · ${c.decisionNote}` : ""}</span>}</td></tr>
        ))}</tbody></table>
      {data?.length === 0 && <p className="muted">Nothing here.</p>}
    </>
  );
}
