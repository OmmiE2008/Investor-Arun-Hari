"use client";

import { useEffect, useState } from "react";
import { ErrorBox } from "@/components/ui";
import { api } from "@/lib/api";
import { can, useAdminMe } from "./context";
import { Target } from "@/components/agent/graphics";
import { Band, BAND_LABEL, Clear, day, inr, useAdminLoad, when, words } from "./kit";
import { AgentTools } from "./agent-tools";

type A360 = {
  agentId: string; name: string; mobile?: string; email?: string; status: string; cohort?: string; programmeDay?: number; city?: string; agencyCode?: string;
  skills?: { scores: { dimension: string; score: number; evidence: string }[]; strengths: string[]; developmentAreas: string[] };
  goal?: { version: number; lockedAt: string; values: Record<string, number> };
  discipline?: { score?: number; streak: number; onTime: number; late: number; missed: number };
  progress?: { verified: number; pending: number; goalPremium: number; goalPercent: number; targetSet: boolean; percent: number };
  recentReports: { date: string; values: Record<string, number>; status: string }[];
  lessonsCompleted: number; openQueries: number; notices: { id: string; kind: string; reason: string; status: string; issuedAt: string }[];
  leave: { from: string; to: string; status: string }[]; lastSignIn?: string;
  performance?: { score: number; band: Band; parts: { key: string; percent: number; band: Band }[]; focus?: string };
};

const PART_ICON: Record<string, string> = { discipline: "chart", tasks: "check", meetings: "handshake", attendance: "calendar", goal: "plan" };
const PART_LABEL: Record<string, string> = { discipline: "Discipline", tasks: "Daily tasks", meetings: "Meetings", attendance: "Attendance", goal: "Goal pace" };

/** Everything about one agent in one place, opened from any list with a single click. */
export function Agent360Drawer({ agentId, onClose }: { agentId: string; onClose: () => void }) {
  const me = useAdminMe();
  const { data, error, reload } = useAdminLoad<A360>(`/v1/admin/agents/${agentId}/360`);
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => e.key === "Escape" && onClose();
    window.addEventListener("keydown", onKey);
    return () => window.removeEventListener("keydown", onKey);
  }, [onClose]);
  return (
    <div className="drawer-backdrop" onClick={onClose}>
      <aside className="drawer stack" onClick={(e) => e.stopPropagation()} aria-label="Agent 360">
        <div className="row"><h2 style={{ margin: 0 }}>{data?.name ?? "Agent"}</h2><span className="spacer" /><button className="secondary small" onClick={onClose}>Close</button></div>
        <ErrorBox error={error} />
        {data && (
          <>
            <div className="row" style={{ gap: 8 }}><span className={`badge ${data.status}`}>{data.status}</span>{data.programmeDay && <span className="badge">Day {data.programmeDay}</span>}{data.mobile && <a href={`tel:${data.mobile}`}>{data.mobile}</a>}<span className="muted">{[data.city, data.cohort].filter(Boolean).join(", ")}</span></div>
            <AgentTools agentId={agentId} first={[["overview", "Overview", <Overview key="o" data={data} />], ["reports", "Reports", <Reports key="r" data={data} />],
              ...(data.notices.length > 0 || can(me, "notices.manage") ? [["notices", "Notices", <Notices key="n" data={data} manage={can(me, "notices.manage")} reload={reload} />] as [string, string, React.ReactNode]] : [])]} />
          </>
        )}
      </aside>
    </div>
  );
}

function Overview({ data }: { data: A360 }) {
  const p = data.performance;
  return (
    <div className="stack">
      {p && (
        <section className={`who-score nudge ${p.band}`}>
          <Target score={p.score} label="Score" parts={p.parts.map((x) => ({ ...x, label: PART_LABEL[x.key] ?? words(x.key), icon: PART_ICON[x.key] ?? "chart" }))} />
          <div className="stack" style={{ gap: 6, flex: 1 }}>
            <strong>{BAND_LABEL[p.band]}</strong>
            {p.parts.map((x) => <div key={x.key} className="partrow"><span>{PART_LABEL[x.key] ?? words(x.key)}</span><i className={x.band}><b style={{ width: `${Math.min(100, x.percent)}%` }} /></i><em>{x.percent}%</em></div>)}
          </div>
        </section>
      )}
      <div className="figures">
        <div><b>{inr(data.progress?.verified ?? 0)}</b><span>{data.progress?.goalPremium ? `verified, ${data.progress.goalPercent}% of goal` : "verified, no goal locked"}</span></div>
        {!!data.progress?.pending && <div><b>{inr(data.progress.pending)}</b><span>waiting to be checked</span></div>}
        <div><b>{data.discipline?.streak ?? 0}</b><span>day streak, {data.discipline?.missed ?? 0} missed</span></div>
        <div><b>{data.lessonsCompleted}</b><span>lessons done</span></div>
        <div><b>{data.openQueries}</b><span>open questions</span></div>
      </div>
      {data.goal && (
        <details className="fold"><summary>Yearly goals</summary>
          <div className="figures" style={{ marginTop: 8 }}>{Object.entries(data.goal.values).map(([k, v]) => <div key={k}><b>{k.includes("fyp") || k.includes("premium") ? inr(v) : v.toLocaleString("en-IN")}</b><span>{words(k)}</span></div>)}</div>
          <p className="muted">Version {data.goal.version}, locked {day(data.goal.lockedAt)}</p>
        </details>
      )}
      {data.skills && (
        <details className="fold"><summary>Skills: work on {data.skills.developmentAreas.join(", ").toLowerCase() || "nothing special"}</summary>
          <div className="stack" style={{ gap: 6, marginTop: 8 }}>{[...data.skills.scores].sort((a, b) => a.score - b.score).map((s) => <div key={s.dimension} className="partrow" title={s.evidence}><span>{s.dimension}</span><i className={s.score >= 80 ? "green" : s.score >= 50 ? "amber" : "red"}><b style={{ width: `${s.score}%` }} /></i><em>{s.score}</em></div>)}</div>
        </details>
      )}
      <p className="muted" style={{ margin: 0 }}>Last sign-in {data.lastSignIn ? when(data.lastSignIn) : "never"}{data.email ? `, ${data.email}` : ""}{data.agencyCode ? `, agency ${data.agencyCode}` : ""}</p>
    </div>
  );
}

function Reports({ data }: { data: A360 }) {
  return (
    <div className="stack">
      {data.recentReports.length === 0 ? <p className="muted">No reports yet.</p> : (
        <table className="boxed compact"><thead><tr><th>Date</th><th>Calls</th><th>Meetings</th><th>Presented</th><th>Policies</th><th>Sent</th></tr></thead>
          <tbody>{data.recentReports.map((r) => <tr key={r.date}><td>{day(r.date)}</td><td>{r.values.calls ?? 0}</td><td>{r.values.meetings ?? 0}</td><td>{r.values.presentations ?? 0}</td><td>{r.values.policies ?? 0}</td><td>{r.status === "OnTime" ? "On time" : r.status}</td></tr>)}</tbody>
        </table>
      )}
      {data.leave.length > 0 && <div className="muted">Leave: {data.leave.map((l) => `${day(l.from)} to ${day(l.to)} (${l.status.toLowerCase()})`).join(", ")}</div>}
    </div>
  );
}

function Notices({ data, manage, reload }: { data: A360; manage: boolean; reload: () => void }) {
  const [text, setText] = useState("");
  const [err, setErr] = useState<unknown>(null);
  return (
    <div className="stack" style={{ gap: 8 }}>
      {data.notices.length === 0 && <Clear>No notices so far.</Clear>}
      {data.notices.map((n) => <div key={n.id} className="qrow"><div className="meta"><span>{n.kind}</span><span>{day(n.issuedAt)}</span><span className="badge">{n.status}</span></div>{n.reason}</div>)}
      {manage && (
        <>
          <textarea rows={2} placeholder="Reason for a reminder notice (10 letters or more)" aria-label="Reason for a reminder notice" value={text} onChange={(e) => setText(e.target.value)} />
          <div><button className="small" disabled={text.trim().length < 10} onClick={async () => {
            try { await api("/v1/admin/notices", { method: "POST", json: { agentId: data.agentId, kind: "Reminder", reason: text } }); setText(""); setErr(null); reload(); } catch (e) { setErr(e); }
          }}>Issue notice</button></div>
          <ErrorBox error={err} />
        </>
      )}
    </div>
  );
}
