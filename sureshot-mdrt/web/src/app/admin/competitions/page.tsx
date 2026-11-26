"use client";

import { useState } from "react";
import { ErrorBox } from "@/components/ui";
import { api } from "@/lib/api";
import { Agent360Drawer } from "@/components/admin/agent360";
import { CohortPicker, day, inr, useAdminLoad } from "@/components/admin/kit";

type Metric = "VerifiedPremium" | "VerifiedPolicies" | "ReportingStreak" | "DisciplineScore" | "Activity";
type Comp = { id?: string; cohortId?: string; name: string; description: string; metric: Metric; activityCode?: string; startDate: string; endDate: string; prize?: string; isPublished: boolean; state?: string };
type Row = { rank: number; agentId: string; name: string; city?: string; value: number };
type Board = { competition: Comp; top: Row[] };
const METRICS: [Metric, string][] = [["VerifiedPremium", "Verified premium"], ["VerifiedPolicies", "Verified policies"], ["ReportingStreak", "Reporting streak"], ["DisciplineScore", "Discipline score"], ["Activity", "Reported activity"]];
const ACTS = ["calls", "prospects", "meetings", "presentations", "policies", "premium"];

/** Competitions: list, edit in place, and a live leaderboard (staff see the full list). */
export default function CompetitionsPage() {
  const { data, error, reload } = useAdminLoad<Comp[]>("/v1/admin/competitions");
  const [ed, setEd] = useState<Comp | null>(null);
  const [sel, setSel] = useState<string | null>(null);
  const [err, setErr] = useState<unknown>(null);
  const board = useAdminLoad<Board>(sel ? `/v1/admin/competitions/${sel}/leaderboard` : null);
  const [agent, setAgent] = useState<string | null>(null);

  const save = async () => {
    if (!ed) return;
    setErr(null);
    try {
      const { id, state: _s, ...b } = ed;
      await api(`/v1/admin/competitions${id ? `/${id}` : ""}`, { method: id ? "PUT" : "POST",
        json: { ...b, cohortId: b.cohortId || null, prize: b.prize || null, activityCode: b.metric === "Activity" ? b.activityCode || "meetings" : null } });
      setEd(null); reload(); if (sel) board.reload();
    } catch (e) { setErr(e); }
  };
  const today = new Date().toISOString().slice(0, 10);
  const fmt = (c: Comp | undefined, v: number) => (c?.metric === "VerifiedPremium" || (c?.metric === "Activity" && c.activityCode === "premium") ? inr(v) : v.toLocaleString("en-IN"));

  return (
    <>
      <h1>Competitions</h1>
      <button className="small" style={{ marginBottom: 10 }} onClick={() => setEd({ name: "", description: "", metric: "VerifiedPremium", startDate: today, endDate: today, isPublished: false })}>New competition</button>
      <ErrorBox error={error} />
      {ed && (
        <div className="card stack" style={{ maxWidth: 820, marginBottom: 12 }}>
          <div className="grid-2">
            <label>Name<input autoFocus value={ed.name} onChange={(e) => setEd({ ...ed, name: e.target.value })} /></label>
            <label>Ranked by<select value={ed.metric} onChange={(e) => setEd({ ...ed, metric: e.target.value as Metric })}>{METRICS.map(([k, l]) => <option key={k} value={k}>{l}</option>)}</select></label>
            {ed.metric === "Activity" && <label>Activity<select value={ed.activityCode ?? "meetings"} onChange={(e) => setEd({ ...ed, activityCode: e.target.value })}>{ACTS.map((a) => <option key={a}>{a}</option>)}</select></label>}
            <label>Starts<input type="date" value={ed.startDate} onChange={(e) => setEd({ ...ed, startDate: e.target.value })} /></label>
            <label>Ends<input type="date" value={ed.endDate} onChange={(e) => setEd({ ...ed, endDate: e.target.value })} /></label>
            <label>Prize<input value={ed.prize ?? ""} onChange={(e) => setEd({ ...ed, prize: e.target.value })} /></label>
            <label>Cohort<CohortPicker value={ed.cohortId ?? ""} onChange={(v) => setEd({ ...ed, cohortId: v || undefined })} allLabel="Every cohort" /></label>
          </div>
          <label>Rules<textarea rows={2} value={ed.description} onChange={(e) => setEd({ ...ed, description: e.target.value })} /></label>
          <label className="row"><input type="checkbox" checked={ed.isPublished} onChange={(e) => setEd({ ...ed, isPublished: e.target.checked })} /> Visible to agents</label>
          <ErrorBox error={err} />
          <div className="row"><button onClick={save} disabled={!ed.name.trim()}>Save</button><button className="secondary" onClick={() => setEd(null)}>Cancel</button></div>
        </div>
      )}
      <div className="split" style={{ gridTemplateColumns: sel ? "1fr 380px" : "1fr" }}>
        <table>
          <thead><tr><th>Name</th><th>Ranked by</th><th>Dates</th><th>State</th><th /></tr></thead>
          <tbody>{(data ?? []).map((c) => (
            <tr key={c.id} className="click" onClick={() => setSel(c.id!)} style={sel === c.id ? { background: "var(--surface)" } : undefined}>
              <td><strong>{c.name}</strong> {!c.isPublished && <span className="badge Draft">Hidden</span>}</td>
              <td>{METRICS.find(([k]) => k === c.metric)?.[1]}{c.activityCode ? `: ${c.activityCode}` : ""}</td>
              <td>{day(c.startDate)} – {day(c.endDate)}</td><td>{c.state}</td>
              <td><button className="secondary small" onClick={(e) => { e.stopPropagation(); setEd({ ...c }); }}>Edit</button></td>
            </tr>
          ))}</tbody>
        </table>
        {sel && (
          <div className="card">
            <div className="row"><strong>Leaderboard</strong><span className="spacer" /><button className="secondary small" onClick={() => setSel(null)}>Close</button></div>
            <ErrorBox error={board.error} />
            <table><tbody>{(board.data?.top ?? []).map((r) => (
              <tr key={r.agentId} className="click" onClick={() => setAgent(r.agentId)}><td style={{ width: 30 }}>{r.rank}</td><td>{r.name}<div className="muted" style={{ fontSize: "0.75rem" }}>{r.city}</div></td><td style={{ textAlign: "right" }}>{fmt(board.data?.competition, r.value)}</td></tr>
            ))}</tbody></table>
            {board.data?.top.length === 0 && <p className="muted">No entries yet.</p>}
          </div>
        )}
      </div>
      {data?.length === 0 && <p className="muted">No competitions yet.</p>}
      {agent && <Agent360Drawer agentId={agent} onClose={() => setAgent(null)} />}
    </>
  );
}
