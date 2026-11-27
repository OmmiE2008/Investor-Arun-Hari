"use client";

import { useEffect, useState } from "react";
import { ErrorBox } from "@/components/ui";
import { api } from "@/lib/api";
import { can, useAdminMe } from "./context";
import { Band, BAND_LABEL, day, inr, PerfBadge, useAdminLoad, when } from "./kit";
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

/** Everything about one agent on one screen, opened from any list with a single click. */
const PART_LABEL: Record<string, string> = { discipline: "Discipline", tasks: "Daily tasks", meetings: "Meetings", attendance: "Attendance", goal: "Goal pace" };

export function Agent360Drawer({ agentId, onClose }: { agentId: string; onClose: () => void }) {
  const me = useAdminMe();
  const { data, error, reload } = useAdminLoad<A360>(`/v1/admin/agents/${agentId}/360`);
  const [notice, setNotice] = useState("");
  const [noticeError, setNoticeError] = useState<unknown>(null);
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
            <div className="muted">{[data.mobile, data.email, data.cohort, data.city, data.agencyCode && `Agency ${data.agencyCode}`].filter(Boolean).join(" · ")}</div>
            <div className="row"><span className={`badge ${data.status}`}>{data.status}</span>{data.programmeDay && <span className="badge">Day {data.programmeDay}</span>}<span className="muted">Last sign-in {data.lastSignIn ? when(data.lastSignIn) : "never"}</span></div>
            {data.performance && (
              <section className={`nudge ${data.performance.band}`} style={{ flexWrap: "wrap" }}>
                <div><strong>{BAND_LABEL[data.performance.band]} · score {data.performance.score}</strong>
                  {data.performance.focus && <div>Weakest: {PART_LABEL[data.performance.focus] ?? data.performance.focus}</div>}</div>
                <span className="spacer" />
                {data.performance.parts.map((p) => <span key={p.key} className="row" style={{ gap: 4, fontSize: "0.8rem" }}>{PART_LABEL[p.key] ?? p.key} <PerfBadge score={p.percent} band={p.band} /></span>)}
              </section>
            )}
            <div className="kpis" style={{ margin: 0 }}>
              <div className="card kpi"><div className="muted">Discipline</div><div className="value">{data.discipline?.score ?? "–"}</div><div className="muted">{data.discipline ? `${data.discipline.streak} day streak · ${data.discipline.missed} missed` : ""}</div></div>
              <div className="card kpi"><div className="muted">Verified premium</div><div className="value">{inr(data.progress?.verified ?? 0)}</div><div className="muted">{data.progress?.goalPremium ? `${data.progress.goalPercent}% of goal` : "No goal locked"}{data.progress?.pending ? ` · ${inr(data.progress.pending)} pending` : ""}</div></div>
              <div className="card kpi"><div className="muted">Learning</div><div className="value">{data.lessonsCompleted}</div><div className="muted">lessons · {data.openQueries} open questions</div></div>
            </div>
            {data.skills && (
              <section className="card stack" style={{ gap: 6 }}>
                <strong>Skill profile</strong>
                <div className="muted">Strengths: {data.skills.strengths.join(", ") || "–"} · Focus: {data.skills.developmentAreas.join(", ") || "–"}</div>
                {data.skills.scores.map((s) => (
                  <div key={s.dimension} className="row" style={{ fontSize: "0.85rem" }}>
                    <span style={{ width: 170 }}>{s.dimension}</span><div className="bar" style={{ flex: 1 }}><div style={{ width: `${s.score}%` }} /></div><strong style={{ width: 30, textAlign: "right" }}>{s.score}</strong>
                  </div>
                ))}
              </section>
            )}
            {data.goal && (
              <section className="card"><strong>Goals v{data.goal.version}</strong> <span className="muted">locked {day(data.goal.lockedAt)}</span>
                <div className="muted">{Object.entries(data.goal.values).map(([k, v]) => `${k.replace(/_/g, " ")}: ${k.includes("fyp") ? inr(v) : v}`).join(" · ")}</div>
              </section>
            )}
            <section>
              <strong>Last 14 reports</strong>
              <table><thead><tr><th>Date</th><th>Calls</th><th>Meet</th><th>Pres</th><th>Pol</th><th>Status</th></tr></thead>
                <tbody>{data.recentReports.map((r) => (
                  <tr key={r.date}><td>{day(r.date)}</td><td>{r.values.calls ?? 0}</td><td>{r.values.meetings ?? 0}</td><td>{r.values.presentations ?? 0}</td><td>{r.values.policies ?? 0}</td><td>{r.status}</td></tr>
                ))}</tbody>
              </table>
            </section>
            {(data.notices.length > 0 || can(me, "notices.manage")) && (
              <section className="stack" style={{ gap: 6 }}>
                <strong>Notices</strong>
                {data.notices.map((n) => <div key={n.id} className="qrow"><div className="meta"><span>{n.kind}</span><span>{day(n.issuedAt)}</span><span className="badge">{n.status}</span></div>{n.reason}</div>)}
                {can(me, "notices.manage") && (
                  <div className="inline-form">
                    <input style={{ flex: 1 }} placeholder="Issue a reminder notice (reason)" value={notice} onChange={(e) => setNotice(e.target.value)} />
                    <button className="secondary small" disabled={notice.trim().length < 10} onClick={async () => {
                      try { await api("/v1/admin/notices", { method: "POST", json: { agentId, kind: "Reminder", reason: notice } }); setNotice(""); reload(); } catch (e) { setNoticeError(e); }
                    }}>Issue</button>
                  </div>
                )}
                <ErrorBox error={noticeError} />
              </section>
            )}
            {data.leave.length > 0 && <div className="muted">Leave: {data.leave.map((l) => `${day(l.from)}–${day(l.to)} (${l.status})`).join(", ")}</div>}
            <AgentTools agentId={agentId} />
          </>
        )}
      </aside>
    </div>
  );
}
