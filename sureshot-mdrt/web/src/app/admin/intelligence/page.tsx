"use client";

import { useState } from "react";
import { ErrorBox } from "@/components/ui";
import { api } from "@/lib/api";
import { Agent360Drawer } from "@/components/admin/agent360";
import { CohortPicker, Decide, inr, Tabs, useAdminLoad, when } from "@/components/admin/kit";

type Alert = { id: string; agentId: string; agentName: string; kind: string; severity: "Low" | "Medium" | "High"; title: string; detail: string; suggestedAction?: string;
  status: string; createdAt: string; resolutionNote?: string };
type Signals = { agentId: string; name: string; cohort: string; discipline?: number; performanceScore?: number; band?: string; engagement: { score: number; level: string }; daysSinceReport?: number; verifiedPremium: number; mdrtPercent: number; openAlerts: number };
type CohortLine = { cohortId: string; name: string; agents: number; avgDiscipline?: number; verifiedPremium: number; onTrack: number; reportingRate: number };
type Exec = { agents: number; activeLast7Days: number; avgDiscipline?: number; avgEngagement?: number; verifiedPremium: number; verifiedPolicies: number; onTrackForMdrt: number;
  openAlerts: number; highAlerts: number; openQueries: number; querySlaMet: number; webinarAttendance: number; assessmentsDone: number; goalsLocked: number;
  cohorts: CohortLine[]; needAttention: Signals[]; mdrtCriterionVerified: boolean };
type Mentor = { mentorId: string; mentor: string; assignedAgents: number; coachingSessions: number; coachingPerAgent: number; queriesHandled: number; queriesResolved: number;
  medianFirstResponseHours?: number; slaMetPercent?: number; averageQueryRating?: number; planCompletionPercent?: number; atRiskAgents: number; interventionsClosed: number;
  improvementAfterInterventionPoints?: number; practiceSessions: number; verifiedPremiumOfAgents: number };
type Criterion = { id: string; year: number; basis: string; threshold: number; currency: string; source: string; notes?: string; verified: boolean; verifiedByName?: string };

const pct = (v: number) => `${Math.round(v * 100)}%`;

/** Intelligence: early-warning alerts, the founder view, mentor effectiveness and the official MDRT criteria. */
export default function IntelligencePage() {
  const [tab, setTab] = useState("alerts");
  const [cohort, setCohort] = useState("");
  const [agent, setAgent] = useState<string | null>(null);
  const alerts = useAdminLoad<Alert[]>("/v1/admin/intelligence/alerts?status=Open");
  const exec = useAdminLoad<Exec>(tab === "executive" ? `/v1/admin/intelligence/executive${cohort ? `?cohortId=${cohort}` : ""}` : null);
  const mentors = useAdminLoad<{ mentors: Mentor[]; explanation: string }>(tab === "mentors" ? "/v1/admin/intelligence/mentor-effectiveness" : null);
  const criteria = useAdminLoad<Criterion[]>(tab === "mdrt" ? "/v1/admin/intelligence/mdrt-criteria" : null);
  const [form, setForm] = useState({ year: new Date().getFullYear() + 1, basis: "FirstYearPremium", threshold: "", source: "", notes: "" });
  const [err, setErr] = useState<unknown>(null);
  const name = (id: string, n: string) => <button className="secondary small" style={{ border: "none", padding: 0, background: "none", fontWeight: 700 }} onClick={() => setAgent(id)}>{n}</button>;

  return (
    <>
      <div className="row"><h1 style={{ margin: 0 }}>Alerts and health</h1><span className="spacer" />
        <button className="secondary small" onClick={async () => { setErr(null); try { await api("/v1/admin/intelligence/scan", { method: "POST" }); alerts.reload(); } catch (e) { setErr(e); } }}>Run alert scan now</button></div>
      <Tabs tabs={[["alerts", "Alerts", alerts.data?.length], ["executive", "Programme health"], ["roster", "My agents"], ["segments", "Segments"], ["compare", "Compare"], ["mentors", "Mentor effectiveness"], ["mdrt", "MDRT criteria"]]} value={tab} onChange={setTab} />
      <ErrorBox error={err || alerts.error || exec.error || mentors.error || criteria.error} />

      {tab === "alerts" && (
        <div style={{ maxWidth: 900 }}>
          <p className="muted">Alerts are support signals, never penalties. Resolve or dismiss each one with a note.</p>
          {(alerts.data ?? []).map((a) => (
            <div key={a.id} className="qrow stack" style={{ gap: 6 }}>
              <div className="meta"><span>{name(a.agentId, a.agentName)}</span><span className={`badge ${a.severity === "High" ? "Rejected" : a.severity === "Medium" ? "Pending" : "Active"}`}>{a.severity}</span><span>{when(a.createdAt)}</span></div>
              <strong>{a.title}</strong><div>{a.detail}</div>
              {a.suggestedAction && <div className="muted">Suggested: {a.suggestedAction}</div>}
              <Decide approveLabel="Resolve" rejectLabel="Dismiss" needReasonToApprove
                onApprove={(note) => api(`/v1/admin/intelligence/alerts/${a.id}`, { method: "POST", json: { status: "Resolved", note } }).then(alerts.reload)}
                onReject={(note) => api(`/v1/admin/intelligence/alerts/${a.id}`, { method: "POST", json: { status: "Dismissed", note } }).then(alerts.reload)} />
            </div>
          ))}
          {alerts.data?.length === 0 && <p className="muted">No open alerts.</p>}
        </div>
      )}

      {tab === "executive" && (
        <>
          <div className="row" style={{ marginBottom: 8 }}><CohortPicker value={cohort} onChange={setCohort} /></div>
          {exec.data && (
            <>
              <div className="kpis">
                <div className="card kpi"><div className="value">{exec.data.activeLast7Days}/{exec.data.agents}</div><div className="muted">active in the last 7 days</div></div>
                <div className="card kpi"><div className="value">{exec.data.avgDiscipline ?? "–"}</div><div className="muted">average discipline</div></div>
                <div className="card kpi"><div className="value">{exec.data.avgEngagement ?? "–"}</div><div className="muted">average engagement</div></div>
                <div className="card kpi"><div className="value">{inr(exec.data.verifiedPremium)}</div><div className="muted">verified premium, {exec.data.verifiedPolicies} policies</div></div>
                <div className="card kpi"><div className="value">{exec.data.onTrackForMdrt}</div><div className="muted">on track for MDRT {exec.data.mdrtCriterionVerified ? "" : "(criterion not verified)"}</div></div>
                <div className="card kpi"><div className="value">{pct(exec.data.querySlaMet)}</div><div className="muted">queries answered within SLA</div></div>
                <div className="card kpi"><div className="value">{pct(exec.data.webinarAttendance)}</div><div className="muted">webinar attendance</div></div>
                <div className="card kpi"><div className="value">{exec.data.highAlerts}/{exec.data.openAlerts}</div><div className="muted">high / open alerts</div></div>
              </div>
              <h3>Cohorts</h3>
              <table><thead><tr><th>Cohort</th><th>Agents</th><th>Avg discipline</th><th>Reporting rate</th><th>On track</th><th>Verified premium</th></tr></thead>
                <tbody>{exec.data.cohorts.map((c) => <tr key={c.cohortId}><td>{c.name}</td><td>{c.agents}</td><td>{c.avgDiscipline ?? "–"}</td><td>{pct(c.reportingRate)}</td><td>{c.onTrack}</td><td>{inr(c.verifiedPremium)}</td></tr>)}</tbody></table>
              <h3>Needs attention</h3>
              <table><thead><tr><th>Agent</th><th>Cohort</th><th>Discipline</th><th>Engagement</th><th>Days since report</th><th>Open alerts</th></tr></thead>
                <tbody>{exec.data.needAttention.map((s) => <tr key={s.agentId}><td>{name(s.agentId, s.name)}</td><td>{s.cohort}</td><td>{s.discipline ?? "–"}</td><td>{s.engagement.score} ({s.engagement.level})</td><td>{s.daysSinceReport ?? "–"}</td><td>{s.openAlerts}</td></tr>)}</tbody></table>
            </>
          )}
        </>
      )}

      {tab === "mentors" && mentors.data && (
        <>
          <p className="muted">{mentors.data.explanation}</p>
          <div style={{ overflowX: "auto" }}>
            <table>
              <thead><tr><th>Mentor</th><th>Agents</th><th>Coaching sessions</th><th>Per agent</th><th>Queries (resolved)</th><th>Median first reply</th><th>SLA met</th><th>Rating</th><th>Plan done</th><th>At risk</th><th>Interventions closed</th><th>Improvement after</th><th>Practice</th><th>Agents&apos; premium</th></tr></thead>
              <tbody>{mentors.data.mentors.map((m) => (
                <tr key={m.mentorId}><td><strong>{m.mentor}</strong></td><td>{m.assignedAgents}</td><td>{m.coachingSessions}</td><td>{m.coachingPerAgent}</td><td>{m.queriesHandled} ({m.queriesResolved})</td>
                  <td>{m.medianFirstResponseHours != null ? `${m.medianFirstResponseHours} h` : "–"}</td><td>{m.slaMetPercent != null ? `${m.slaMetPercent}%` : "–"}</td><td>{m.averageQueryRating ?? "–"}</td>
                  <td>{m.planCompletionPercent != null ? `${m.planCompletionPercent}%` : "–"}</td><td>{m.atRiskAgents}</td><td>{m.interventionsClosed}</td>
                  <td>{m.improvementAfterInterventionPoints != null ? `${m.improvementAfterInterventionPoints > 0 ? "+" : ""}${m.improvementAfterInterventionPoints} pts` : "–"}</td><td>{m.practiceSessions}</td><td className="muted">{inr(m.verifiedPremiumOfAgents)}</td></tr>
              ))}</tbody>
            </table>
          </div>
          {mentors.data.mentors.length === 0 && <p className="muted">No mentors with assigned agents yet.</p>}
        </>
      )}

      {tab === "mdrt" && (
        <div style={{ maxWidth: 820 }}>
          <p className="muted">Enter the official MDRT requirement from the published source. Progress shows as provisional until a second person verifies it; any edit clears verification.</p>
          <table><thead><tr><th>Year</th><th>Basis</th><th>Threshold</th><th>Source</th><th>Status</th><th /></tr></thead>
            <tbody>{(criteria.data ?? []).map((c) => (
              <tr key={c.id}><td>{c.year}</td><td>{c.basis}</td><td>{inr(c.threshold)}</td><td className="muted">{c.source}</td>
                <td>{c.verified ? <span className="badge Approved">Verified by {c.verifiedByName}</span> : <span className="badge Pending">Not verified</span>}</td>
                <td>{!c.verified && <button className="small" onClick={async () => { setErr(null); try { await api(`/v1/admin/intelligence/mdrt-criteria/${c.id}/verify`, { method: "POST" }); criteria.reload(); } catch (e) { setErr(e); } }}>Verify</button>}</td></tr>
            ))}</tbody></table>
          <div className="card stack" style={{ marginTop: 12 }}>
            <strong>Add criterion</strong>
            <div className="row" style={{ flexWrap: "wrap" }}>
              <input type="number" value={form.year} onChange={(e) => setForm({ ...form, year: Number(e.target.value) })} style={{ width: 100 }} />
              <select value={form.basis} onChange={(e) => setForm({ ...form, basis: e.target.value })}><option>FirstYearPremium</option><option>FirstYearCommission</option><option>TotalIncome</option></select>
              <input type="number" placeholder="Threshold (₹)" value={form.threshold} onChange={(e) => setForm({ ...form, threshold: e.target.value })} style={{ width: 160 }} />
            </div>
            <input placeholder="Source (document, page, date)" value={form.source} onChange={(e) => setForm({ ...form, source: e.target.value })} />
            <input placeholder="Notes" value={form.notes} onChange={(e) => setForm({ ...form, notes: e.target.value })} />
            <button className="small" disabled={!form.threshold || !form.source} onClick={async () => {
              setErr(null);
              try { await api("/v1/admin/intelligence/mdrt-criteria", { method: "POST", json: { ...form, threshold: Number(form.threshold), currency: "INR" } }); setForm({ ...form, threshold: "", source: "", notes: "" }); criteria.reload(); } catch (e) { setErr(e); }
            }}>Save</button>
          </div>
        </div>
      )}
      {tab === "roster" && <Roster onAgent={setAgent} />}
      {tab === "segments" && <Segments cohort={cohort} setCohort={setCohort} onAgent={setAgent} />}
      {tab === "compare" && <Compare onAgent={setAgent} />}
      {agent && <Agent360Drawer agentId={agent} onClose={() => { setAgent(null); alerts.reload(); }} />}
    </>
  );
}

type Sig = { agentId: string; name: string; cohort: string; city?: string; years?: number; locale: string; programmeDay?: number; discipline?: number; trend?: number; performanceScore?: number; band?: string;
  engagement: { score: number; level: string }; daysSinceReport?: number; verifiedPremium: number; mdrtPercent: number; openAlerts: number; openQueries: number; assessmentDone: boolean; goalLocked: boolean; lastSignIn?: string };
const bandChip = (b?: string) => <span className={`perf-badge ${b ?? ""}`}>{b === "green" ? "On track" : b === "amber" ? "Push" : b === "red" ? "Help" : "–"}</span>;

function SigTable({ rows, onAgent }: { rows: Sig[]; onAgent: (id: string) => void }) {
  return (
    <table><thead><tr><th>Agent</th><th>Band</th><th>Discipline</th><th>Engagement</th><th>Last report</th><th>Verified</th><th>MDRT</th><th>Alerts</th><th>Setup</th></tr></thead>
      <tbody>{rows.map((r) => (
        <tr key={r.agentId} className="click" onClick={() => onAgent(r.agentId)}>
          <td><strong>{r.name}</strong><div className="muted">{r.cohort}{r.city ? ` · ${r.city}` : ""}{r.programmeDay ? ` · day ${r.programmeDay}` : ""}</div></td>
          <td>{bandChip(r.band)}</td><td>{r.discipline ?? "–"}{r.trend ? <span className="muted"> ({r.trend > 0 ? "+" : ""}{r.trend})</span> : null}</td>
          <td>{r.engagement.score} <span className="muted">{r.engagement.level}</span></td>
          <td>{r.daysSinceReport == null ? "never" : r.daysSinceReport === 0 ? "today" : `${r.daysSinceReport}d ago`}</td><td>{inr(r.verifiedPremium)}</td><td>{r.mdrtPercent}%</td>
          <td>{r.openAlerts || "–"}</td><td className="muted">{r.assessmentDone ? "✓ assessment" : "assessment pending"}{r.goalLocked ? " · ✓ goals" : " · goals pending"}</td>
        </tr>
      ))}</tbody></table>
  );
}

/** A mentor's own roster: the agents assigned to them (or in their scope), sorted with the ones needing help first. */
function Roster({ onAgent }: { onAgent: (id: string) => void }) {
  const { data, error } = useAdminLoad<{ agents: number; green: number; amber: number; red: number; openAlerts: number; openQueries: number; overdueQueries: number; roster: Sig[] }>("/v1/admin/intelligence/mentor-dashboard");
  return (
    <>
      <ErrorBox error={error} />
      {data && (
        <>
          <div className="kpis">
            <div className="card kpi"><div className="muted">Agents</div><div className="value">{data.agents}</div><div className="muted">{data.green} on track · {data.amber} push · {data.red} help</div></div>
            <div className="card kpi"><div className="muted">Open alerts</div><div className="value">{data.openAlerts}</div></div>
            <div className="card kpi"><div className="muted">Open questions</div><div className="value">{data.openQueries}</div><div className="muted">{data.overdueQueries} overdue</div></div>
          </div>
          <SigTable rows={data.roster} onAgent={onAgent} />
        </>
      )}
    </>
  );
}

function Segments({ cohort, setCohort, onAgent }: { cohort: string; setCohort: (v: string) => void; onAgent: (id: string) => void }) {
  const [by, setBy] = useState("band");
  const { data, error } = useAdminLoad<{ key: string; label: string; count: number; agentIds: string[] }[]>(`/v1/admin/intelligence/segments?by=${by}${cohort ? `&cohortId=${cohort}` : ""}`);
  const [open, setOpen] = useState<string | null>(null);
  const seg = data?.find((x) => x.key === open);
  const [list, setList] = useState<Sig[] | null>(null);
  const [err, setErr] = useState<unknown>(null);
  const show = async (key: string, ids: string[]) => { setOpen(key); setErr(null); try { setList(await api<Sig[]>("/v1/admin/intelligence/compare", { method: "POST", json: { agentIds: ids.slice(0, 50) } })); } catch (e) { setErr(e); } };
  return (
    <>
      <div className="row" style={{ marginBottom: 10 }}>
        <select value={by} onChange={(e) => { setBy(e.target.value); setOpen(null); setList(null); }} aria-label="Group by">
          <option value="band">Performance band</option><option value="experience">Experience</option><option value="language">Language</option><option value="engagement">Engagement</option><option value="risk">Risk</option>
        </select>
        <CohortPicker value={cohort} onChange={setCohort} />
      </div>
      <ErrorBox error={error || err} />
      <div className="kpis">{(data ?? []).map((g) => (
        <button key={g.key} className="card kpi" style={{ textAlign: "left", cursor: "pointer", outline: open === g.key ? "2px solid var(--brand)" : undefined }} onClick={() => show(g.key, g.agentIds)}>
          <div className="muted">{g.label}</div><div className="value">{g.count}</div>
        </button>
      ))}</div>
      {seg && list && <><h3>{seg.label}</h3><SigTable rows={list} onAgent={onAgent} /></>}
    </>
  );
}

/** Side by side comparison of up to 10 agents, picked by name. */
function Compare({ onAgent }: { onAgent: (id: string) => void }) {
  const [search, setSearch] = useState("");
  const hits = useAdminLoad<{ items: { id: string; fullName: string; cohortName?: string }[] }>(search.length >= 2 ? `/v1/admin/agents?search=${encodeURIComponent(search)}&pageSize=8` : null);
  const [picked, setPicked] = useState<{ id: string; name: string }[]>([]);
  const [rows, setRows] = useState<Sig[] | null>(null);
  const [err, setErr] = useState<unknown>(null);
  const run = async () => { setErr(null); try { setRows(await api<Sig[]>("/v1/admin/intelligence/compare", { method: "POST", json: { agentIds: picked.map((p) => p.id) } })); } catch (e) { setErr(e); } };
  return (
    <div className="stack">
      <div className="row"><input placeholder="Add an agent by name or mobile" value={search} onChange={(e) => setSearch(e.target.value)} style={{ maxWidth: 320 }} />
        <button className="small" disabled={picked.length < 2} onClick={run}>Compare {picked.length}</button></div>
      <div className="row" style={{ flexWrap: "wrap" }}>
        {(hits.data?.items ?? []).filter((h) => !picked.some((p) => p.id === h.id)).map((h) => <button key={h.id} className="secondary small" disabled={picked.length >= 10} onClick={() => setPicked([...picked, { id: h.id, name: h.fullName }])}>+ {h.fullName}</button>)}
      </div>
      <div className="row" style={{ flexWrap: "wrap" }}>{picked.map((p) => <span key={p.id} className="badge">{p.name} <button className="secondary small" style={{ border: "none", padding: "0 4px" }} onClick={() => setPicked(picked.filter((x) => x.id !== p.id))} aria-label={`Remove ${p.name}`}>×</button></span>)}</div>
      <ErrorBox error={err} />
      {rows && <SigTable rows={rows} onAgent={onAgent} />}
    </div>
  );
}
