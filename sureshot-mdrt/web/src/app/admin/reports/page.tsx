"use client";

import { useMemo, useState } from "react";
import { ErrorBox } from "@/components/ui";
import { api } from "@/lib/api";
import { Agent360Drawer } from "@/components/admin/agent360";
import { Band, CohortPicker, inr, PerfBadge, useAdminLoad } from "@/components/admin/kit";

type Summary = { agents: number; activeToday: number; reportedToday: number; reportingRate: number; assessmentsDone: number; goalsLocked: number; verifiedPremium: number;
  verifiedPolicies: number; pendingVerification: number; openQueries: number; pendingPosts: number; pendingLeave: number; avgDiscipline: number; activityLast7Days: Record<string, number>; bands?: Record<Band, number> };
type Row = { agentId: string; name: string; cohort?: string; city?: string; discipline?: number; streak: number; missed: number; verifiedPremium: number; verifiedPolicies: number;
  goalPremium: number; goalPercent: number; assessment: string; goalLocked: boolean; lessons: number; score?: number; band?: Band };
type Col = [keyof Row, string, (r: Row) => React.ReactNode];
const COLS: Col[] = [
  ["name", "Agent", (r) => <><strong>{r.name}</strong><div className="muted" style={{ fontSize: "0.75rem" }}>{[r.cohort, r.city].filter(Boolean).join(" · ")}</div></>],
  ["score", "Performance", (r) => <PerfBadge score={r.score} band={r.band} />],
  ["discipline", "Discipline", (r) => r.discipline ?? "–"], ["streak", "Streak", (r) => r.streak], ["missed", "Missed", (r) => r.missed || ""],
  ["verifiedPremium", "Verified premium", (r) => inr(r.verifiedPremium)], ["verifiedPolicies", "Policies", (r) => r.verifiedPolicies],
  ["goalPercent", "Of goal", (r) => (r.goalPremium ? <div className="row" style={{ gap: 6 }}><div className="bar" style={{ width: 60 }}><div style={{ width: `${Math.min(100, r.goalPercent)}%` }} /></div>{r.goalPercent}%</div> : "–")],
  ["assessment", "Assessment", (r) => ({ not_started: "Not started", in_progress: "In progress", done: "Done", not_assigned: "Not assigned" } as Record<string, string>)[r.assessment] ?? r.assessment], ["goalLocked", "Goals", (r) => (r.goalLocked ? "Locked" : "–")], ["lessons", "Lessons", (r) => r.lessons],
];

/** Reports: the programme on one screen. Sort any column, click a row for the full agent view, export CSV in one click. */
export default function ReportsPage() {
  const [cohort, setCohort] = useState("");
  const q = cohort ? `?cohortId=${cohort}` : "";
  const sum = useAdminLoad<Summary>(`/v1/admin/reports/summary${q}`);
  const rows = useAdminLoad<Row[]>(`/v1/admin/reports/agents${q}`);
  const [sort, setSort] = useState<[keyof Row, number]>(["score", 1]);
  const [find, setFind] = useState("");
  const [agent, setAgent] = useState<string | null>(null);
  const [err, setErr] = useState<unknown>(null);

  const list = useMemo(() => {
    const [k, dir] = sort;
    return (rows.data ?? []).filter((r) => !find || r.name.toLowerCase().includes(find.toLowerCase()) || (r.city ?? "").toLowerCase().includes(find.toLowerCase()))
      .sort((a, b) => { const x = a[k] ?? -1, y = b[k] ?? -1; return (x < y ? -1 : x > y ? 1 : 0) * dir; });
  }, [rows.data, sort, find]);

  const csv = async () => {
    setErr(null);
    try {
      const text = await api<string>(`/v1/admin/reports/agents.csv${q}`);
      const url = URL.createObjectURL(new Blob([text], { type: "text/csv" }));
      const a = document.createElement("a"); a.href = url; a.download = `sureshot-agents-${new Date().toISOString().slice(0, 10)}.csv`; a.click(); URL.revokeObjectURL(url);
    } catch (e) { setErr(e); }
  };
  const s = sum.data;
  const acts = Object.entries(s?.activityLast7Days ?? {});
  const max = Math.max(1, ...acts.filter(([k]) => k !== "premium").map(([, v]) => v));

  return (
    <>
      <div className="row"><h1 style={{ margin: 0 }}>Reports</h1><span className="spacer" /><CohortPicker value={cohort} onChange={setCohort} /><button className="secondary small" onClick={csv}>Download CSV</button></div>
      <ErrorBox error={sum.error || rows.error || err} />
      {s && (
        <div className="kpis">
          <div className="card kpi"><div className="value">{s.reportingRate}%</div><div className="muted">reported today ({s.reportedToday} of {s.activeToday})</div></div>
          <div className="card kpi"><div className="value">{s.avgDiscipline}</div><div className="muted">average discipline</div></div>
          <div className="card kpi"><div className="value">{inr(s.verifiedPremium)}</div><div className="muted">verified premium, {s.verifiedPolicies} policies</div></div>
          <div className="card kpi"><div className="value">{s.assessmentsDone}/{s.agents}</div><div className="muted">assessments done</div></div>
          <div className="card kpi"><div className="value">{s.goalsLocked}/{s.agents}</div><div className="muted">goals locked</div></div>
        </div>
      )}
      {s?.bands && (
        <div className="bands">
          {(["green", "amber", "red"] as Band[]).map((b) => <button key={b} className={b} style={{ font: "inherit", textAlign: "left", cursor: "pointer" }} onClick={() => setSort(["score", b === "red" ? 1 : -1])}>
            <b>{s.bands![b]}</b><div><strong>{b === "green" ? "On track" : b === "amber" ? "Average" : "Needs attention"}</strong><div className="muted" style={{ fontSize: "0.8rem" }}>{b === "green" ? "Score 80 or more" : b === "amber" ? "Score 50 to 79" : "Score under 50"}</div></div></button>)}
        </div>
      )}
      {acts.length > 0 && (
        <div className="card" style={{ marginBottom: 14 }}>
          <strong>Reported activity, last 7 days</strong>
          <div className="stack" style={{ gap: 6, marginTop: 8 }}>
            {acts.filter(([k]) => k !== "premium").map(([k, v]) => (
              <div key={k} className="row" style={{ gap: 8 }}><span style={{ width: 110, textTransform: "capitalize" }}>{k}</span><div className="bar" style={{ flex: 1 }}><div style={{ width: `${(100 * v) / max}%` }} /></div><span style={{ width: 70, textAlign: "right" }}>{v.toLocaleString("en-IN")}</span></div>
            ))}
            {s?.activityLast7Days.premium != null && <div className="muted">Premium reported (not yet verified): {inr(s.activityLast7Days.premium)}</div>}
          </div>
        </div>
      )}
      <div className="row" style={{ marginBottom: 8 }}><input placeholder="Find agent or city" value={find} onChange={(e) => setFind(e.target.value)} style={{ maxWidth: 260 }} /><span className="muted">{list.length} agents. Click a heading to sort.</span></div>
      <div style={{ overflowX: "auto" }}>
        <table>
          <thead><tr>{COLS.map(([k, l]) => <th key={k} style={{ cursor: "pointer", whiteSpace: "nowrap" }} onClick={() => setSort([k, sort[0] === k ? -sort[1] : -1])}>{l}{sort[0] === k ? (sort[1] > 0 ? " ↑" : " ↓") : ""}</th>)}</tr></thead>
          <tbody>{list.map((r) => <tr key={r.agentId} className={`click ${r.band ? `band-${r.band}` : ""}`} onClick={() => setAgent(r.agentId)}>{COLS.map(([k, , f]) => <td key={k}>{f(r)}</td>)}</tr>)}</tbody>
        </table>
      </div>
      {agent && <Agent360Drawer agentId={agent} onClose={() => setAgent(null)} />}
    </>
  );
}
