"use client";

import { useSearchParams } from "next/navigation";
import { Suspense, useMemo, useState } from "react";
import { ErrorBox } from "@/components/ui";
import { apiBlob } from "@/lib/api";
import { Agent360Drawer } from "@/components/admin/agent360";
import { Dial, Funnel, Tint } from "@/components/agent/graphics";
import { Band, BAND_LABEL, CohortPicker, inr, Modal, PerfBadge, useAdminLoad, words } from "@/components/admin/kit";

type Summary = { agents: number; activeToday: number; reportedToday: number; reportingRate: number; assessmentsDone: number; goalsLocked: number; verifiedPremium: number;
  verifiedPolicies: number; pendingVerification: number; openQueries: number; pendingPosts: number; pendingLeave: number; avgDiscipline: number; activityLast7Days: Record<string, number>; bands?: Record<Band, number> };
type Row = { agentId: string; name: string; cohort?: string; city?: string; discipline?: number; streak: number; missed: number; verifiedPremium: number; verifiedPolicies: number;
  goalPremium: number; goalPercent: number; assessment: string; goalLocked: boolean; lessons: number; score?: number; band?: Band };
type Col = [keyof Row, string, (r: Row) => React.ReactNode];
const COLS: Col[] = [
  ["name", "Agent", (r) => <><strong>{r.name}</strong><div className="muted" style={{ fontSize: "0.82rem" }}>{[r.city, r.cohort].filter(Boolean).join(", ")}</div></>],
  ["score", "Performance", (r) => <PerfBadge score={r.score} band={r.band} />],
  ["discipline", "Discipline", (r) => r.discipline ?? "–"], ["streak", "Streak", (r) => r.streak], ["missed", "Missed", (r) => r.missed || ""],
  ["verifiedPremium", "Verified premium", (r) => inr(r.verifiedPremium)], ["verifiedPolicies", "Policies", (r) => r.verifiedPolicies],
  ["goalPercent", "Of goal", (r) => (r.goalPremium ? <div className="row nowrap" style={{ gap: 6, flexWrap: "nowrap" }}><div className="bar" style={{ width: 60 }}><div style={{ width: `${Math.min(100, r.goalPercent)}%` }} /></div>{r.goalPercent}%</div> : "–")],
  ["assessment", "Assessment", (r) => ({ not_started: "Not started", in_progress: "In progress", done: "Done", not_assigned: "Not assigned" } as Record<string, string>)[r.assessment] ?? r.assessment], ["goalLocked", "Goals", (r) => (r.goalLocked ? "Locked" : "–")], ["lessons", "Lessons", (r) => r.lessons],
];

/** Reports: the programme on one screen. Sort any column, click a row for the full agent view, export CSV in one click. */
export default function ReportsPage() { return <Suspense><Reports /></Suspense>; }

function Reports() {
  const params = useSearchParams();
  const [band, setBand] = useState<Band | "">((params.get("band") as Band) ?? "");
  const [exporting, setExporting] = useState(false);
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
    return (rows.data ?? []).filter((r) => !band || r.band === band).filter((r) => !find || r.name.toLowerCase().includes(find.toLowerCase()) || (r.city ?? "").toLowerCase().includes(find.toLowerCase()))
      .sort((a, b) => { const x = a[k] ?? -1, y = b[k] ?? -1; return (x < y ? -1 : x > y ? 1 : 0) * dir; });
  }, [rows.data, sort, find, band]);

  const exports = useAdminLoad<{ code: string; title: string; description: string }[]>("/v1/admin/reports/exports");
  const [report, setReport] = useState("agents");
  const [from, setFrom] = useState("");
  const [to, setTo] = useState("");
  const download = async (format: "csv" | "xlsx") => {
    setErr(null);
    try {
      const query = new URLSearchParams({ report, format });
      if (cohort) query.set("cohortId", cohort);
      if (from) query.set("from", from);
      if (to) query.set("to", to);
      const blob = await apiBlob(`/v1/admin/reports/export?${query}`);
      const url = URL.createObjectURL(blob);
      const a = document.createElement("a"); a.href = url; a.download = `sureshot-${report}-${new Date().toISOString().slice(0, 10)}.${format}`; a.click(); URL.revokeObjectURL(url); setExporting(false);
    } catch (e) { setErr(e); }
  };
  const s = sum.data;
  const acts = Object.entries(s?.activityLast7Days ?? {});
  const tint = (n: number): Tint => (n >= 80 ? "green" : n >= 50 ? "amber" : "red");
  const share = (n: number, of: number) => (of > 0 ? Math.round((100 * n) / of) : 0);
  const TONE: Record<string, [string, string]> = { calls: ["phone", "blue"], prospects: ["userplus", "purple"], meetings: ["handshake", "teal"], presentations: ["present", "amber"], policies: ["policy", "green"] };

  return (
    <>
      <div className="row"><h1>Reports</h1><span className="spacer" /><CohortPicker value={cohort} onChange={setCohort} /><button className="secondary" onClick={() => setExporting(true)}>Download</button></div>
      <ErrorBox error={sum.error || rows.error || err} />
      {exporting && (
        <Modal title="Download a report" onClose={() => setExporting(false)}>
          <label>Report<select value={report} onChange={(e) => setReport(e.target.value)}>{(exports.data ?? []).map((x) => <option key={x.code} value={x.code}>{x.title}</option>)}</select></label>
          <p className="muted" style={{ margin: 0 }}>{exports.data?.find((x) => x.code === report)?.description}</p>
          <div className="grid-2"><label>From (optional)<input type="date" value={from} onChange={(e) => setFrom(e.target.value)} /></label><label>To (optional)<input type="date" value={to} onChange={(e) => setTo(e.target.value)} /></label></div>
          <ErrorBox error={err} />
          <div className="row"><button onClick={() => download("xlsx")}>Excel</button><button className="secondary" onClick={() => download("csv")}>CSV</button><span className="muted" style={{ fontSize: "0.86rem" }}>Downloads are kept in the audit log.</span></div>
        </Modal>
      )}
      {s && (
        <div className="health">
          <section className="card stack">
            <div className="dials">{([["Reported today", s.reportingRate, `${s.reportedToday} of ${s.activeToday}`], ["Discipline", Math.round(s.avgDiscipline), "average"], ["Assessment", share(s.assessmentsDone, s.agents), `${s.assessmentsDone} done`], ["Goals set", share(s.goalsLocked, s.agents), `${s.goalsLocked} locked`]] as [string, number, string][]).map(([l, n, sub]) => (
              <div key={l}><Dial percent={n} text={l === "Discipline" ? `${n}` : `${n}%`} tint={tint(n)} size={78} /><span>{l}<small>{sub}</small></span></div>))}</div>
            <div className="figures"><div><b>{inr(s.verifiedPremium)}</b><span>verified premium</span></div><div><b>{s.verifiedPolicies}</b><span>verified policies</span></div>
              {s.activityLast7Days.premium > 0 && <div><b>{inr(s.activityLast7Days.premium)}</b><span>reported this week, not checked</span></div>}</div>
          </section>
          <section className="card stack"><strong>Activity in the last 7 days</strong>
            <Funnel steps={acts.filter(([k]) => TONE[k]).map(([k, v]) => ({ icon: TONE[k][0], tone: TONE[k][1], label: words(k), value: v.toLocaleString("en-IN"), yearly: v }))} /></section>
        </div>
      )}
      <h2>Agents</h2>
      <div className="toolbar" style={{ marginTop: 0 }}>
        <input type="search" placeholder="Name or city" aria-label="Find an agent" value={find} onChange={(e) => setFind(e.target.value)} />
        {s?.bands && (["", "red", "amber", "green"] as const).map((b) => <button key={b} className={`chip-btn ${band === b ? "on" : ""}`} aria-pressed={band === b} onClick={() => setBand(b)}>{b ? `${BAND_LABEL[b]} ${s.bands![b]}` : "All"}</button>)}
      </div>
      <div style={{ overflowX: "auto" }}>
        <table className="boxed">
          <thead><tr>{COLS.map(([k, l]) => <th key={k} className={["lessons", "goalLocked"].includes(k) ? "w-hide" : undefined} style={{ cursor: "pointer", whiteSpace: "nowrap" }} onClick={() => setSort([k, sort[0] === k ? -sort[1] : -1])}>{l}{sort[0] === k ? (sort[1] > 0 ? " ↑" : " ↓") : ""}</th>)}</tr></thead>
          <tbody>{list.map((r) => <tr key={r.agentId} className={`click ${r.band ? `band-${r.band}` : ""}`} onClick={() => setAgent(r.agentId)}>{COLS.map(([k, , f]) => <td key={k} className={["lessons", "goalLocked", "assessment", "verifiedPolicies"].includes(k) ? `m-hide ${["lessons", "goalLocked"].includes(k) ? "w-hide" : ""}` : undefined}>{f(r)}</td>)}</tr>)}</tbody>
        </table>
      </div>
      {agent && <Agent360Drawer agentId={agent} onClose={() => setAgent(null)} />}
    </>
  );
}
