"use client";

import { useState } from "react";
import { ErrorBox } from "@/components/ui";
import { api } from "@/lib/api";
import { Agent360Drawer } from "@/components/admin/agent360";
import { CohortPicker, day, inr, useAdminLoad } from "@/components/admin/kit";

type Metric = "VerifiedPremium" | "VerifiedPolicies" | "ReportingStreak" | "DisciplineScore" | "Activity";
type Comp = { id?: string; cohortId?: string; name: string; description: string; metric: Metric; activityCode?: string; startDate: string; endDate: string; prize?: string; isPublished: boolean; state?: string;
  mode?: "Individual" | "Group"; groupIds?: string[]; pointsPerUnit?: number; capPerAgent?: number | null; tieBreak?: string; rules?: string; rulesVersion?: number; changeReason?: string };
type Row = { rank: number; agentId: string; name: string; city?: string; value: number; raw?: number; disqualified?: boolean; adjustment?: string };
type Board = { competition: Comp; top: Row[]; groups?: { rank: number; groupId: string; name: string; members: number; value: number }[] };
type Snapshot = { id: string; label: string; publishedAt: string; isFinal: boolean; rows: Row[] };
type GroupOpt = { id: string; name: string };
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
  const snaps = useAdminLoad<Snapshot[]>(sel ? `/v1/admin/competitions/${sel}/snapshots` : null);
  const groups = useAdminLoad<GroupOpt[]>("/v1/admin/groups");
  const [fix, setFix] = useState<{ agentId: string; points: string; disqualified: boolean; reason: string } | null>(null);
  const [snapLabel, setSnapLabel] = useState("");
  const correct = async () => {
    if (!fix || !sel) return;
    setErr(null);
    try { await api(`/v1/admin/competitions/${sel}/corrections`, { method: "POST", json: { agentId: fix.agentId, pointsAdjustment: Number(fix.points || 0), disqualified: fix.disqualified, reason: fix.reason } }); setFix(null); board.reload(); } catch (e) { setErr(e); }
  };
  const snapshot = async (isFinal: boolean) => {
    setErr(null);
    try { await api(`/v1/admin/competitions/${sel}/snapshots`, { method: "POST", json: { label: snapLabel || null, isFinal } }); setSnapLabel(""); snaps.reload(); } catch (e) { setErr(e); }
  };

  const save = async () => {
    if (!ed) return;
    setErr(null);
    try {
      const { id, state: _s, ...b } = ed;
      await api(`/v1/admin/competitions${id ? `/${id}` : ""}`, { method: id ? "PUT" : "POST",
        json: { ...b, cohortId: b.cohortId || null, prize: b.prize || null, activityCode: b.metric === "Activity" ? b.activityCode || "meetings" : null,
          capPerAgent: b.capPerAgent || null, groupIds: b.groupIds ?? [], changeReason: b.changeReason || null } });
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
            <label>Format<select value={ed.mode ?? "Individual"} onChange={(e) => setEd({ ...ed, mode: e.target.value as Comp["mode"] })}><option value="Individual">Individual</option><option value="Group">Teams (group average)</option></select></label>
            <label>Points per unit<input type="number" min={0} step="0.1" value={ed.pointsPerUnit ?? 1} onChange={(e) => setEd({ ...ed, pointsPerUnit: Number(e.target.value) })} /></label>
            <label>Cap per agent<input type="number" min={0} placeholder="No cap" value={ed.capPerAgent ?? ""} onChange={(e) => setEd({ ...ed, capPerAgent: e.target.value ? Number(e.target.value) : null })} /></label>
            <label>Tie-break<select value={ed.tieBreak ?? "verified_then_name"} onChange={(e) => setEd({ ...ed, tieBreak: e.target.value })}><option value="verified_then_name">Earlier verified total, then name</option><option value="name">Name</option></select></label>
          </div>
          <label>Groups taking part (none = everyone in the cohort)
            <select multiple value={ed.groupIds ?? []} onChange={(e) => setEd({ ...ed, groupIds: Array.from(e.target.selectedOptions).map((o) => o.value) })} style={{ minHeight: 70 }}>
              {(groups.data ?? []).map((g) => <option key={g.id} value={g.id}>{g.name}</option>)}
            </select></label>
          <label>Description<textarea rows={2} value={ed.description} onChange={(e) => setEd({ ...ed, description: e.target.value })} /></label>
          <label>Scoring rules agents see{ed.rulesVersion ? ` (v${ed.rulesVersion})` : ""}<textarea rows={3} value={ed.rules ?? ""} onChange={(e) => setEd({ ...ed, rules: e.target.value })} placeholder="Only verified business counts. 1 point per policy, max 50." /></label>
          {ed.id && ed.state !== "upcoming" && <label>Reason for changing rules after the start (recorded)<input value={ed.changeReason ?? ""} onChange={(e) => setEd({ ...ed, changeReason: e.target.value })} /></label>}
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
            <ErrorBox error={err} />
            <table><tbody>{(board.data?.top ?? []).map((r) => (
              <tr key={r.agentId} className="click" onClick={() => setAgent(r.agentId)}><td style={{ width: 30 }}>{r.rank}</td>
                <td>{r.name}{r.disqualified && <span className="badge Rejected" style={{ marginLeft: 4 }}>Disqualified</span>}<div className="muted" style={{ fontSize: "0.75rem" }}>{r.city}{r.adjustment ? ` · ${r.adjustment}` : ""}</div></td>
                <td style={{ textAlign: "right" }}>{fmt(board.data?.competition, r.value)}</td>
                <td><button className="secondary small" onClick={(e) => { e.stopPropagation(); setFix({ agentId: r.agentId, points: "", disqualified: !!r.disqualified, reason: "" }); }}>Correct</button></td></tr>
            ))}</tbody></table>
            {board.data?.top.length === 0 && <p className="muted">No entries yet.</p>}
            {board.data?.groups && board.data.groups.length > 0 && (
              <><strong>Teams</strong><table><tbody>{board.data.groups.map((g) => <tr key={g.groupId}><td style={{ width: 30 }}>{g.rank}</td><td>{g.name} <span className="muted">({g.members})</span></td><td style={{ textAlign: "right" }}>{g.value.toLocaleString("en-IN")}</td></tr>)}</tbody></table></>
            )}
            {fix && (
              <div className="stack" style={{ gap: 6, marginTop: 8 }}>
                <strong>Correction (recorded, shown to the agent)</strong>
                <input type="number" placeholder="Points + or −" value={fix.points} onChange={(e) => setFix({ ...fix, points: e.target.value })} />
                <label className="row"><input type="checkbox" checked={fix.disqualified} onChange={(e) => setFix({ ...fix, disqualified: e.target.checked })} /> Disqualify</label>
                <input placeholder="Reason" value={fix.reason} onChange={(e) => setFix({ ...fix, reason: e.target.value })} />
                <div className="row"><button className="small" disabled={fix.reason.trim().length < 5} onClick={correct}>Save correction</button><button className="secondary small" onClick={() => setFix(null)}>Cancel</button></div>
              </div>
            )}
            <div className="stack" style={{ gap: 6, marginTop: 10 }}>
              <strong>Published results</strong>
              {(snaps.data ?? []).map((sn) => <div key={sn.id} className="muted" style={{ fontSize: "0.85rem" }}>{sn.label} · {day(sn.publishedAt)}{sn.isFinal ? " · final" : ""} · leader {sn.rows[0]?.name ?? "–"}</div>)}
              {snaps.data?.length === 0 && <div className="muted">None yet.</div>}
              <div className="row"><input placeholder="Label, e.g. Week 2" value={snapLabel} onChange={(e) => setSnapLabel(e.target.value)} />
                <button className="secondary small" onClick={() => snapshot(false)}>Publish</button><button className="small" onClick={() => snapshot(true)}>Publish final</button></div>
            </div>
          </div>
        )}
      </div>
      {data?.length === 0 && <p className="muted">No competitions yet.</p>}
      {agent && <Agent360Drawer agentId={agent} onClose={() => setAgent(null)} />}
    </>
  );
}
