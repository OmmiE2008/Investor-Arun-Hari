"use client";

import Link from "next/link";
import { useEffect, useState } from "react";
import { ErrorBox } from "@/components/ui";
import { api } from "@/lib/api";
import { can, useAdminMe } from "@/components/admin/context";
import { Agent360Drawer } from "@/components/admin/agent360";
import { CohortPicker, inr, useAdminLoad } from "@/components/admin/kit";
import { Icon, Tiles } from "@/components/icons";
import { allowed, NAV } from "@/components/admin/nav";

type Summary = { agents: number; activeToday: number; reportedToday: number; reportingRate: number; assessmentsDone: number; goalsLocked: number;
  verifiedPremium: number; verifiedPolicies: number; pendingVerification: number; openQueries: number; pendingPosts: number; pendingLeave: number; avgDiscipline: number;
  activityLast7Days: Record<string, number>; bands?: Record<"green" | "amber" | "red", number> };
type Row = { agentId: string; agentName: string; cohort?: string; score?: number; streak: number; missed: number; lastReport?: string; reportedToday: boolean };

/** Start of the admin day: what needs a decision, and who needs a nudge, each one click away. */
export default function AdminDashboard() {
  const me = useAdminMe();
  const [cohortId, setCohortId] = useState("");
  const q = cohortId ? `?cohortId=${cohortId}` : "";
  const summary = useAdminLoad<Summary>(can(me, "reports.view") ? `/v1/admin/reports/summary${q}` : null);
  const compliance = useAdminLoad<Row[]>(can(me, "daily.view") ? `/v1/admin/daily/compliance${q}` : null);
  const [extra, setExtra] = useState<{ access?: number; resets?: number }>({});
  const [open, setOpen] = useState<string | null>(null);

  useEffect(() => {
    (async () => {
      const out: typeof extra = {};
      if (can(me, "users.approve")) out.access = (await api<unknown[]>("/v1/admin/access-requests?status=Pending").catch(() => [])).length;
      if (can(me, "goals.view")) out.resets = (await api<unknown[]>("/v1/admin/goals/reset-requests?status=Pending").catch(() => [])).length;
      setExtra(out);
    })();
  }, [me]);

  const s = summary.data;
  const queue: { label: string; n?: number; href: string; icon: string; tone: string }[] = [
    { label: "Access requests", icon: "userplus", tone: "amber", n: extra.access, href: "/admin/access-requests" },
    { label: "Policies to verify", icon: "policy", tone: "green", n: s?.pendingVerification, href: "/admin/approvals?tab=business" },
    { label: "Leave requests", icon: "leave", tone: "amber", n: s?.pendingLeave, href: "/admin/approvals?tab=leave" },
    { label: "Posts to moderate", icon: "users", tone: "purple", n: s?.pendingPosts, href: "/admin/approvals?tab=posts" },
    { label: "Goal reset requests", icon: "plan", tone: "red", n: extra.resets, href: "/admin/approvals?tab=resets" },
    { label: "Unanswered questions", icon: "chat", tone: "teal", n: s?.openQueries, href: "/admin/mentoring" },
  ].filter((x) => x.n !== undefined);
  const laggards = (compliance.data ?? []).filter((r) => !r.reportedToday).slice(0, 12);

  return (
    <>
      <div className="row"><h1>Today</h1><span className="spacer" /><CohortPicker value={cohortId} onChange={setCohortId} /></div>
      <ErrorBox error={summary.error} />
      <div className="queue">
        {queue.map((x) => (
          <Link key={x.label} href={x.href}><span className={`ic ${x.tone}`}><Icon name={x.icon} size={22} /></span><div><div className={`n ${x.n ? "hot" : ""}`}>{x.n}</div><div className="muted">{x.label}</div></div></Link>
        ))}
      </div>
      {s?.bands && (
        <div className="bands">
          <Link href="/admin/reports" className="green"><b>{s.bands.green}</b><div><strong>On track</strong><div className="muted">agents in green</div></div></Link>
          <Link href="/admin/reports" className="amber"><b>{s.bands.amber}</b><div><strong>Average</strong><div className="muted">agents in orange</div></div></Link>
          <Link href="/admin/reports" className="red"><b>{s.bands.red}</b><div><strong>Needs attention</strong><div className="muted">agents in red</div></div></Link>
        </div>
      )}
      {s && (
        <div className="kpis">
          <div className="card kpi"><div className="muted">Reported today</div><div className="value">{s.reportedToday}/{s.agents}</div><div className="muted">{s.reportingRate}%</div></div>
          <div className="card kpi"><div className="muted">Average discipline</div><div className="value">{s.avgDiscipline}</div></div>
          <div className="card kpi"><div className="muted">Verified premium</div><div className="value">{inr(s.verifiedPremium)}</div><div className="muted">{s.verifiedPolicies} policies</div></div>
          <div className="card kpi"><div className="muted">Assessments / goals</div><div className="value">{s.assessmentsDone} / {s.goalsLocked}</div><div className="muted">of {s.agents} agents</div></div>
        </div>
      )}
      {can(me, "daily.view") && (
        <>
          <h2>Not reported yet today</h2>
          {laggards.length === 0 ? <p className="muted">Everyone has reported. 🎉</p> : (
            <table>
              <thead><tr><th>Agent</th><th>Cohort</th><th>Discipline</th><th>Streak</th><th>Missed days</th></tr></thead>
              <tbody>{laggards.map((r) => (
                <tr key={r.agentId} className="click" onClick={() => setOpen(r.agentId)}><td><strong>{r.agentName}</strong></td><td>{r.cohort}</td><td>{r.score ?? "–"}</td><td>{r.streak}</td><td>{r.missed}</td></tr>
              ))}</tbody>
            </table>
          )}
        </>
      )}
      <div className="eyebrow" style={{ marginTop: 24 }}>Go to</div>
      <Tiles cols={8} items={NAV.flatMap((sec) => sec.items).filter((i) => allowed(me, i.permission)).map((i) => ({ href: i.href, icon: i.icon, label: i.label, tone: i.tone }))} />
      {can(me, "notify.send") && <Broadcast cohortId={cohortId} />}
      {open && <Agent360Drawer agentId={open} onClose={() => setOpen(null)} />}
    </>
  );
}

function Broadcast({ cohortId }: { cohortId: string }) {
  const [f, setF] = useState({ title: "", body: "" });
  const [msg, setMsg] = useState<string | null>(null);
  const [error, setError] = useState<unknown>(null);
  return (
    <section className="card stack" style={{ marginTop: 20 }}>
      <strong>Send an announcement {cohortId ? "to this cohort" : "to all agents in your scope"}</strong>
      <div className="grid-2"><input placeholder="Title" value={f.title} onChange={(e) => setF({ ...f, title: e.target.value })} /><input placeholder="Message" value={f.body} onChange={(e) => setF({ ...f, body: e.target.value })} /></div>
      <ErrorBox error={error} />
      {msg && <div className="alert ok">{msg}</div>}
      <div><button disabled={!f.title || !f.body} onClick={async () => {
        try { const r = await api<{ recipients: number }>("/v1/admin/notifications/broadcast", { method: "POST", json: { ...f, cohortId: cohortId || null } }); setMsg(`Sent to ${r.recipients} agents.`); setF({ title: "", body: "" }); setError(null); }
        catch (e) { setError(e); }
      }}>Send</button></div>
    </section>
  );
}
