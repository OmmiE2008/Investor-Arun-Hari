"use client";

import Link from "next/link";
import { useEffect, useState } from "react";
import { ErrorBox } from "@/components/ui";
import { api } from "@/lib/api";
import { Dial, Tint } from "@/components/agent/graphics";
import { can, useAdminMe } from "@/components/admin/context";
import { Agent360Drawer } from "@/components/admin/agent360";
import { Clear, CohortPicker, inr, Modal, useAdminLoad, useAsk } from "@/components/admin/kit";
import { Icon } from "@/components/icons";

type Summary = { agents: number; activeToday: number; reportedToday: number; reportingRate: number; assessmentsDone: number; goalsLocked: number;
  verifiedPremium: number; verifiedPolicies: number; pendingVerification: number; openQueries: number; pendingPosts: number; pendingLeave: number; avgDiscipline: number;
  activityLast7Days: Record<string, number>; bands?: Record<"green" | "amber" | "red", number> };
type Row = { agentId: string; agentName: string; cohort?: string; score?: number; streak: number; missed: number; lastReport?: string; reportedToday: boolean };

const tint = (n: number): Tint => (n >= 80 ? "green" : n >= 50 ? "amber" : "red");
const share = (n: number, of: number) => (of > 0 ? Math.round((100 * n) / of) : 0);
const SHOWN = 6;

/** Start of the admin day: what needs a decision, how the programme is doing, and who needs a reminder. */
export default function AdminDashboard() {
  const me = useAdminMe();
  const [cohortId, setCohortId] = useState("");
  const q = cohortId ? `?cohortId=${cohortId}` : "";
  const summary = useAdminLoad<Summary>(can(me, "reports.view") ? `/v1/admin/reports/summary${q}` : null);
  const compliance = useAdminLoad<Row[]>(can(me, "daily.view") ? `/v1/admin/daily/compliance${q}` : null);
  const [extra, setExtra] = useState<{ access?: number; resets?: number } | null>(null);
  const [open, setOpen] = useState<string | null>(null);
  const [announce, setAnnounce] = useState(false);
  const [all, setAll] = useState(false);
  const [sent, setSent] = useState<Record<string, boolean>>({});
  const [error, setError] = useState<unknown>(null);
  const [ask, dialog] = useAsk();

  useEffect(() => {
    (async () => {
      const [access, resets] = await Promise.all([
        can(me, "users.approve") ? api<unknown[]>("/v1/admin/access-requests?status=Pending").catch(() => []) : [],
        can(me, "goals.view") ? api<unknown[]>("/v1/admin/goals/reset-requests?status=Pending").catch(() => []) : [],
      ]);
      setExtra({ access: access.length, resets: resets.length });
    })();
  }, [me]);

  const s = summary.data;
  const todo = [
    { label: "policies to check", one: "policy to check", icon: "policy", tone: "green", n: s?.pendingVerification, href: "/admin/approvals?tab=business" },
    { label: "questions to answer", one: "question to answer", icon: "chat", tone: "teal", n: s?.openQueries, href: "/admin/mentoring" },
    { label: "leave requests", one: "leave request", icon: "leave", tone: "amber", n: s?.pendingLeave, href: "/admin/approvals?tab=leave" },
    { label: "posts to check", one: "post to check", icon: "users", tone: "purple", n: s?.pendingPosts, href: "/admin/approvals?tab=posts" },
    { label: "goal changes to decide", one: "goal change to decide", icon: "plan", tone: "red", n: extra?.resets, href: "/admin/approvals?tab=resets" },
    { label: "people asking for an account", one: "person asking for an account", icon: "userplus", tone: "blue", n: extra?.access, href: "/admin/access-requests" },
  ].filter((x) => x.n);
  const ready = extra && (s || !can(me, "reports.view"));
  const missing = (compliance.data ?? []).filter((r) => !r.reportedToday);
  const total = s?.bands ? s.bands.green + s.bands.amber + s.bands.red : 0;

  const remind = async (r: Row) => {
    const text = await ask({ title: `Remind ${r.agentName}`, confirm: "Send reminder", placeholder: "Message", start: "Please send today's report. It takes 30 seconds.", hint: "Goes to the app, outside the agent's quiet hours." });
    if (!text) return;
    try { await api(`/v1/admin/engagement/agents/${r.agentId}/poke`, { method: "POST", json: { message: text } }); setSent((x) => ({ ...x, [r.agentId]: true })); setError(null); } catch (e) { setError(e); }
  };

  return (
    <>
      <div className="row"><h1>Today</h1><span className="spacer" /><CohortPicker value={cohortId} onChange={setCohortId} />
        {can(me, "notify.send") && <button className="secondary" onClick={() => setAnnounce(true)}><Icon name="megaphone" size={18} />Announce</button>}</div>
      <ErrorBox error={summary.error || error} />

      <h2>Waiting for you</h2>
      {ready && todo.length === 0 && <Clear>Nothing is waiting for a decision.</Clear>}
      <div className="todo">
        {todo.map((x) => <Link key={x.label} href={x.href}><span className={`ic ${x.tone}`}><Icon name={x.icon} size={22} /></span><b>{x.n}</b><span>{x.n === 1 ? x.one : x.label}</span></Link>)}
      </div>

      {s && (
        <div className="health">
          <section className="card">
            <strong>How {s.agents === 1 ? "1 agent is" : `${s.agents} agents are`} doing</strong>
            {s.bands && total > 0 && (
              <>
                <div className="bandbar">{(["green", "amber", "red"] as const).filter((b) => s.bands![b] > 0).map((b) => <Link key={b} href={`/admin/reports?band=${b}`} className={b} style={{ flexGrow: s.bands![b] }}>{s.bands![b]}</Link>)}</div>
                <div className="bandkey"><span className="green">On track</span><span className="amber">Average</span><span className="red">Needs attention</span></div>
              </>
            )}
            <div className="figures" style={{ marginTop: 16 }}><div><b>{inr(s.verifiedPremium)}</b><span>verified premium</span></div><div><b>{s.verifiedPolicies}</b><span>verified policies</span></div></div>
          </section>
          <section className="card dials">
            {([["Reported today", share(s.reportedToday, s.agents), `${s.reportedToday} of ${s.agents}`], ["Discipline", Math.round(s.avgDiscipline), "average"], ["Assessment", share(s.assessmentsDone, s.agents), `${s.assessmentsDone} done`], ["Goals set", share(s.goalsLocked, s.agents), `${s.goalsLocked} locked`]] as [string, number, string][]).map(([l, n, sub]) => (
              <div key={l}><Dial percent={n} text={l === "Discipline" ? `${n}` : `${n}%`} tint={tint(n)} size={78} /><span>{l}<small>{sub}</small></span></div>
            ))}
          </section>
        </div>
      )}

      {can(me, "daily.view") && compliance.data && (
        <>
          <h2>Not reported yet today{missing.length ? ` (${missing.length})` : ""}</h2>
          {missing.length === 0 ? <Clear>Everyone has reported.</Clear> : (
            <div className="people">{missing.slice(0, all ? undefined : SHOWN).map((r) => (
              <div key={r.agentId} className="person">
                <Dial percent={r.score ?? 0} text={r.score == null ? "–" : `${Math.round(r.score)}`} tint={tint(r.score ?? 0)} size={46} />
                <button className="linklike" onClick={() => setOpen(r.agentId)}>{r.agentName}<span>{r.missed ? `Missed ${r.missed} ${r.missed === 1 ? "day" : "days"}` : `${r.streak}-day streak`}</span></button>
                {can(me, "notify.send") && <button className="secondary small" disabled={sent[r.agentId]} onClick={() => remind(r)}>{sent[r.agentId] ? "Sent" : "Remind"}</button>}
              </div>
            ))}</div>
          )}
          {missing.length > SHOWN && <button className="secondary small" style={{ marginTop: 10 }} onClick={() => setAll(!all)}>{all ? "Show fewer" : `Show all ${missing.length}`}</button>}
        </>
      )}
      {dialog}
      {announce && <Announce cohortId={cohortId} onClose={() => setAnnounce(false)} />}
      {open && <Agent360Drawer agentId={open} onClose={() => setOpen(null)} />}
    </>
  );
}

function Announce({ cohortId, onClose }: { cohortId: string; onClose: () => void }) {
  const [f, setF] = useState({ title: "", body: "" });
  const [msg, setMsg] = useState<string | null>(null);
  const [error, setError] = useState<unknown>(null);
  return (
    <Modal title={cohortId ? "Announce to this cohort" : "Announce to all agents"} onClose={onClose}>
      {msg ? <><Clear>{msg}</Clear><button onClick={onClose}>Done</button></> : (
        <>
          <label>Title<input autoFocus value={f.title} onChange={(e) => setF({ ...f, title: e.target.value })} /></label>
          <label>Message<textarea rows={3} value={f.body} onChange={(e) => setF({ ...f, body: e.target.value })} /></label>
          <ErrorBox error={error} />
          <button disabled={!f.title.trim() || !f.body.trim()} onClick={async () => {
            try { const r = await api<{ recipients: number }>("/v1/admin/notifications/broadcast", { method: "POST", json: { ...f, cohortId: cohortId || null } }); setMsg(`Sent to ${r.recipients} ${r.recipients === 1 ? "agent" : "agents"}.`); setError(null); }
            catch (e) { setError(e); }
          }}>Send announcement</button>
        </>
      )}
    </Modal>
  );
}
