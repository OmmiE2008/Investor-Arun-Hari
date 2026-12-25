"use client";

import { useState } from "react";
import { ErrorBox } from "@/components/ui";
import { api } from "@/lib/api";
import { can, useAdminMe } from "./context";
import { day, Tabs, useAdminLoad, when } from "./kit";

type TimelineEntry = { at: string; kind: string; title: string; detail?: string; link?: string };
type GoalVersion = { id: string; version: number; lockedAt: string; values: Record<string, number>; resetRequestId?: string };
type PlanItem = { id: string; area: string; goal: string; actions: string[]; courseIds: string[]; dueDate?: string; status: "NotStarted" | "InProgress" | "Done"; mentorNote?: string };
type Plan = { id: string; items: PlanItem[]; version: number; updatedAt: string; updatedByName?: string };
type LearningProfile = { learningPreferences: string[]; feedbackStyle?: string; workStyle?: string; structure?: string; bestTime?: string; productInterests: string[];
  learningHoursPerWeek?: number; wantsMdrtMentor: boolean; wantsSameLanguageMentor: boolean; recommendedMentorCategory: string; mentorCategoryReason: string };
type Practice = { sessions: number; completed: number; averageOverall?: number; bestOverall?: number; skills: { skill: string; latest?: number; average?: number; best?: number }[]; byPersona: Record<string, number> };
type UserRole = { id: string; roleCode: string; roleName: string; scope: string; cohortId?: string };

const nice = (s: string) => s.replace(/_/g, " ");

/**
 * Everything a coordinator can do for one agent beyond the summary: timeline, goal history and admin-raised reset,
 * development plan, learning profile, practice progress, a personal nudge, emergency leave and access (roles, authenticator reset).
 */
export function AgentTools({ agentId, first }: { agentId: string; first: [string, string, React.ReactNode][] }) {
  const me = useAdminMe();
  const tabs: [string, string][] = first.map(([k, l]) => [k, l]);
  if (can(me, "notify.send")) tabs.push(["nudge", "Send message"]);
  tabs.push(["timeline", "Timeline"]);
  if (can(me, "goals.view")) tabs.push(["goals", "Goal history"]);
  if (can(me, "reports.view") || can(me, "mentorship.respond")) tabs.push(["plan", "Plan"], ["profile", "Learning profile"]);
  if (can(me, "mentorship.respond")) tabs.push(["practice", "Practice"]);
  if (can(me, "leave.approve")) tabs.push(["leave", "Emergency leave"]);
  if (can(me, "roles.manage") || can(me, "users.manage")) tabs.push(["access", "Access"]);
  const [tab, setTab] = useState(first[0][0]);
  return (
    <section className="stack" style={{ gap: 8 }}>
      <Tabs tabs={tabs} value={tab} onChange={setTab} />
      {first.find(([k]) => k === tab)?.[2]}
      {tab === "timeline" && <Timeline agentId={agentId} />}
      {tab === "goals" && <Goals agentId={agentId} />}
      {tab === "plan" && <PlanEditor agentId={agentId} />}
      {tab === "profile" && <Profile agentId={agentId} />}
      {tab === "practice" && <PracticeView agentId={agentId} />}
      {tab === "nudge" && <Nudge agentId={agentId} />}
      {tab === "leave" && <EmergencyLeave agentId={agentId} />}
      {tab === "access" && <Access agentId={agentId} />}
    </section>
  );
}

function Timeline({ agentId }: { agentId: string }) {
  const { data, error } = useAdminLoad<TimelineEntry[]>(`/v1/admin/intelligence/agents/${agentId}/timeline`);
  return (
    <div className="stack" style={{ gap: 4 }}>
      <ErrorBox error={error} />
      {(data ?? []).slice(0, 60).map((e, i) => (
        <div key={i} className="row" style={{ fontSize: "0.85rem", alignItems: "flex-start" }}>
          <span className="muted" style={{ width: 120, flexShrink: 0 }}>{when(e.at)}</span>
          <span className="badge" style={{ flexShrink: 0 }}>{nice(e.kind)}</span>
          <span><strong>{e.title}</strong>{e.detail ? <span className="muted"> · {e.detail}</span> : null}</span>
        </div>
      ))}
      {data?.length === 0 && <p className="muted">Nothing yet.</p>}
    </div>
  );
}

function Goals({ agentId }: { agentId: string }) {
  const me = useAdminMe();
  const { data, error, reload } = useAdminLoad<GoalVersion[]>(`/v1/admin/goals/agents/${agentId}/history`);
  const [reason, setReason] = useState("");
  const [proposed, setProposed] = useState<Record<string, string>>({});
  const [err, setErr] = useState<unknown>(null);
  const [done, setDone] = useState(false);
  const latest = data?.[0];
  const raise = async () => {
    setErr(null);
    try {
      const values = Object.fromEntries(Object.entries(proposed).filter(([, v]) => v !== "").map(([k, v]) => [k, Number(v)]));
      await api(`/v1/admin/goals/agents/${agentId}/reset-requests`, { method: "POST", json: { reason, proposed: values } });
      setDone(true); setReason(""); setProposed({}); reload();
    } catch (e) { setErr(e); }
  };
  return (
    <div className="stack" style={{ gap: 8 }}>
      <ErrorBox error={error || err} />
      {(data ?? []).map((v) => (
        <div key={v.id} className="card" style={{ padding: 10 }}>
          <strong>Version {v.version}</strong> <span className="muted">locked {day(v.lockedAt)}{v.resetRequestId ? " · after a reset" : ""}</span>
          <div className="muted" style={{ fontSize: "0.85rem" }}>{Object.entries(v.values).map(([k, x]) => `${nice(k)}: ${x.toLocaleString("en-IN")}`).join(" · ")}</div>
        </div>
      ))}
      {data?.length === 0 && <p className="muted">No goals locked yet.</p>}
      {latest && can(me, "goals.view") && (
        <div className="card stack" style={{ gap: 6 }}>
          <strong>Raise a goal reset</strong>
          <p className="muted" style={{ margin: 0 }}>For a real change of circumstance. A different approver decides it, and the agent sees it. Locked versions are never changed.</p>
          <div className="grid-2">{Object.keys(latest.values).map((k) => (
            <label key={k}>{nice(k)}<input type="number" placeholder={String(latest.values[k])} value={proposed[k] ?? ""} onChange={(e) => setProposed({ ...proposed, [k]: e.target.value })} /></label>
          ))}</div>
          <textarea rows={2} placeholder="Reason (at least 10 characters)" value={reason} onChange={(e) => setReason(e.target.value)} />
          <div className="row"><button className="small" disabled={reason.trim().length < 10} onClick={raise}>Send for approval</button>{done && <span className="muted">Sent to Approvals.</span>}</div>
        </div>
      )}
    </div>
  );
}

function PlanEditor({ agentId }: { agentId: string }) {
  const { data, error, setData, reload } = useAdminLoad<Plan>(`/v1/admin/intelligence/agents/${agentId}/plan`);
  const [err, setErr] = useState<unknown>(null);
  const [saved, setSaved] = useState(false);
  if (!data) return <ErrorBox error={error} />;
  const set = (i: number, p: Partial<PlanItem>) => { setSaved(false); setData({ ...data, items: data.items.map((x, j) => (j === i ? { ...x, ...p } : x)) }); };
  const save = async () => { setErr(null); try { await api(`/v1/admin/intelligence/agents/${agentId}/plan`, { method: "PUT", json: { items: data.items } }); setSaved(true); reload(); } catch (e) { setErr(e); } };
  return (
    <div className="stack" style={{ gap: 8 }}>
      <div className="muted">Version {data.version} · updated {when(data.updatedAt)}{data.updatedByName ? ` by ${data.updatedByName}` : ""}. Built from the assessment; edit goals, dates and notes for the agent.</div>
      {data.items.map((it, i) => (
        <div key={it.id} className="card stack" style={{ gap: 6, padding: 10 }}>
          <div className="row"><strong>{nice(it.area)}</strong><span className="spacer" />
            <select value={it.status} onChange={(e) => set(i, { status: e.target.value as PlanItem["status"] })} aria-label="Status" style={{ maxWidth: 150 }}>
              <option value="NotStarted">Not started</option><option value="InProgress">In progress</option><option value="Done">Done</option>
            </select></div>
          <input value={it.goal} onChange={(e) => set(i, { goal: e.target.value })} aria-label="Goal" />
          <div className="muted" style={{ fontSize: "0.85rem" }}>{it.actions.join(" · ")}</div>
          <div className="grid-2">
            <label>Due<input type="date" value={it.dueDate ?? ""} onChange={(e) => set(i, { dueDate: e.target.value || undefined })} /></label>
            <label>Mentor note<input value={it.mentorNote ?? ""} onChange={(e) => set(i, { mentorNote: e.target.value })} /></label>
          </div>
        </div>
      ))}
      <ErrorBox error={err} />
      <div className="row"><button className="small" onClick={save}>Save plan</button>{saved && <span className="muted">Saved. The agent sees the new version.</span>}</div>
    </div>
  );
}

function Profile({ agentId }: { agentId: string }) {
  const { data, error } = useAdminLoad<LearningProfile | "">(`/v1/admin/intelligence/agents/${agentId}/learning-profile`);
  if (error) return <ErrorBox error={error} />;
  if (!data) return <p className="muted">No assessment answers yet.</p>;
  const rows: [string, string | undefined][] = [
    ["Learns best by", data.learningPreferences.map(nice).join(", ")], ["Feedback style", data.feedbackStyle], ["Work style", data.workStyle],
    ["Structure", data.structure], ["Best time", data.bestTime], ["Product interests", data.productInterests.map(nice).join(", ")],
    ["Hours a week for learning", data.learningHoursPerWeek?.toString()], ["Wants an MDRT mentor", data.wantsMdrtMentor ? "Yes" : "No"],
    ["Wants a same-language mentor", data.wantsSameLanguageMentor ? "Yes" : "No"],
  ];
  return (
    <div className="stack" style={{ gap: 6 }}>
      <table><tbody>{rows.map(([k, v]) => <tr key={k}><td className="muted" style={{ width: 210 }}>{k}</td><td>{v || "–"}</td></tr>)}</tbody></table>
      <div className="nudge green"><div><strong>Suggested mentor: {nice(data.recommendedMentorCategory)}</strong><div>{data.mentorCategoryReason}</div></div></div>
    </div>
  );
}

function PracticeView({ agentId }: { agentId: string }) {
  const { data, error } = useAdminLoad<Practice>(`/v1/admin/practice/agents/${agentId}/progress`);
  if (!data) return <ErrorBox error={error} />;
  return (
    <div className="stack" style={{ gap: 6 }}>
      <div className="muted">{data.completed} of {data.sessions} sessions completed · average {data.averageOverall ?? "–"} · best {data.bestOverall ?? "–"}</div>
      <table><thead><tr><th>Skill</th><th>Latest</th><th>Average</th><th>Best</th></tr></thead>
        <tbody>{data.skills.map((s) => <tr key={s.skill}><td>{nice(s.skill)}</td><td>{s.latest ?? "–"}</td><td>{s.average ?? "–"}</td><td>{s.best ?? "–"}</td></tr>)}</tbody></table>
      <div className="muted">By customer type: {Object.entries(data.byPersona).map(([k, v]) => `${nice(k)} ${v}`).join(" · ") || "–"}</div>
    </div>
  );
}

function Nudge({ agentId }: { agentId: string }) {
  const [message, setMessage] = useState("");
  const [err, setErr] = useState<unknown>(null);
  const [sent, setSent] = useState(false);
  return (
    <div className="stack" style={{ gap: 6 }}>
      <p className="muted" style={{ margin: 0 }}>A short personal message, sent in the app and by push. Respects the agent&apos;s quiet hours and daily limit.</p>
      <textarea rows={3} maxLength={300} placeholder="e.g. Great streak this week. One more presentation today?" value={message} onChange={(e) => { setMessage(e.target.value); setSent(false); }} />
      <ErrorBox error={err} />
      <div className="row"><button className="small" disabled={message.trim().length < 5} onClick={async () => {
        setErr(null); try { await api(`/v1/admin/engagement/agents/${agentId}/poke`, { method: "POST", json: { message } }); setMessage(""); setSent(true); } catch (e) { setErr(e); }
      }}>Send message</button>{sent && <span className="muted">Sent.</span>}</div>
    </div>
  );
}

function EmergencyLeave({ agentId }: { agentId: string }) {
  const [f, setF] = useState({ from: "", to: "", reason: "" });
  const [err, setErr] = useState<unknown>(null);
  const [done, setDone] = useState(false);
  return (
    <div className="stack" style={{ gap: 6 }}>
      <p className="muted" style={{ margin: 0 }}>For a hospital stay, a bereavement or similar, when the agent cannot apply. Approved at once and recorded with your name.</p>
      <div className="grid-2">
        <label>From<input type="date" value={f.from} onChange={(e) => setF({ ...f, from: e.target.value })} /></label>
        <label>To<input type="date" value={f.to} onChange={(e) => setF({ ...f, to: e.target.value })} /></label>
      </div>
      <input placeholder="Reason" value={f.reason} onChange={(e) => setF({ ...f, reason: e.target.value })} />
      <ErrorBox error={err} />
      <div className="row"><button className="small" disabled={!f.from || !f.to || f.reason.trim().length < 3} onClick={async () => {
        setErr(null); try { await api("/v1/admin/daily/leave/emergency", { method: "POST", json: { agentId, ...f } }); setDone(true); setF({ from: "", to: "", reason: "" }); } catch (e) { setErr(e); }
      }}>Record leave</button>{done && <span className="muted">Recorded.</span>}</div>
    </div>
  );
}

function Access({ agentId }: { agentId: string }) {
  const me = useAdminMe();
  const roles = useAdminLoad<UserRole[]>(can(me, "roles.manage") ? `/v1/admin/users/${agentId}/roles` : null);
  const [mfa, setMfa] = useState("");
  const [reason, setReason] = useState("");
  const [err, setErr] = useState<unknown>(null);
  const [msg, setMsg] = useState("");
  return (
    <div className="stack" style={{ gap: 8 }}>
      {roles.data && (
        <table><thead><tr><th>Role</th><th>Scope</th><th /></tr></thead>
          <tbody>{roles.data.map((r) => <tr key={r.id}><td>{r.roleName}</td><td>{r.scope}</td><td>{r.roleCode !== "agent" && (
            <button className="secondary small" onClick={async () => { setErr(null); try { await api(`/v1/admin/users/${agentId}/roles/${r.id}/revoke`, { method: "POST", json: { mfaCode: mfa || null, reason: reason || null } }); roles.reload(); } catch (e) { setErr(e); } }}>Revoke</button>
          )}</td></tr>)}</tbody></table>
      )}
      {can(me, "users.manage") && (
        <div className="card stack" style={{ gap: 6 }}>
          <strong>Reset authenticator</strong>
          <p className="muted" style={{ margin: 0 }}>Use when the person lost their phone. They set up a new authenticator at next sign-in. Needs your own authenticator code.</p>
          <div className="grid-2">
            <input placeholder="Your 6-digit code" inputMode="numeric" value={mfa} onChange={(e) => setMfa(e.target.value)} />
            <input placeholder="Reason" value={reason} onChange={(e) => setReason(e.target.value)} />
          </div>
          <div className="row"><button className="secondary small" disabled={reason.trim().length < 3} onClick={async () => {
            setErr(null); setMsg(""); try { await api(`/v1/admin/users/${agentId}/reset-mfa`, { method: "POST", json: { mfaCode: mfa || null, reason } }); setMsg("Authenticator reset."); } catch (e) { setErr(e); }
          }}>Reset authenticator</button>{msg && <span className="muted">{msg}</span>}</div>
        </div>
      )}
      <ErrorBox error={err || roles.error} />
    </div>
  );
}
