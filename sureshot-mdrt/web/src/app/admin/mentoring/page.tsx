"use client";

import { useEffect, useState } from "react";
import { ErrorBox } from "@/components/ui";
import { api, openFile } from "@/lib/api";
import { Agent360Drawer } from "@/components/admin/agent360";
import { Icon } from "@/components/icons";
import { Clear, Tabs, useAdminLoad, when, words } from "@/components/admin/kit";

type Msg = { id: string; authorName: string; fromAgent: boolean; body: string; at: string; internal?: boolean; fileIds?: string[] };
type Mentor = { userId: string; name: string; expertise: string[]; languages: string[]; maxOpenQueries: number; available: boolean; openQueries: number };
type Status = "Open" | "Assigned" | "InProgress" | "Answered" | "Resolved" | "Closed";
type Query = { id: string; ticket: string; agentId: string; agentName: string; category: string; subject: string; status: Status; priority: "Low" | "Normal" | "High" | "Urgent";
  assignedName?: string; assignmentReason?: string; createdAt: string; updatedAt: string; firstResponseDueAt?: string; resolutionDueAt?: string; overdue: boolean; escalationLevel: number; messages: Msg[] };
const STATUS_LABEL: Record<Status, string> = { Open: "Submitted", Assigned: "Assigned", InProgress: "In progress", Answered: "Awaiting agent", Resolved: "Resolved", Closed: "Closed" };
type Slot = { id: string; startsAt: string; minutes: number; booked: boolean; topic?: string; joinUrl?: string; mentorName: string };

/** Mentoring: inbox on the left, thread and reply box on the right. No page changes. */
export default function MentoringPage() {
  const [tab, setTab] = useState("inbox");
  const [status, setStatus] = useState("Open");
  const inbox = useAdminLoad<Query[]>(`/v1/admin/mentor/queries${status ? `?status=${status}` : ""}`);
  const slots = useAdminLoad<Slot[]>("/v1/admin/mentor/slots");
  const [sel, setSel] = useState<string | null>(null);
  const [agent, setAgent] = useState<string | null>(null);
  const [fresh, setFresh] = useState<Query | null>(null);
  const open = (fresh?.id === sel ? fresh : null) ?? (inbox.data ?? []).find((q) => q.id === sel) ?? null;
  // With room for both, the first question opens by itself. On a phone the list comes first.
  useEffect(() => { if (!sel && inbox.data?.length && window.matchMedia("(min-width: 901px)").matches) setSel(inbox.data[0].id); }, [sel, inbox.data]);
  // After a reply the question may leave the current filter, so keep showing its latest version.
  const refreshOpen = async (id: string) => { setFresh(await api<Query>(`/v1/admin/mentor/queries/${id}`)); inbox.reload(); };

  return (
    <>
      <h1>Questions</h1>
      <Tabs tabs={[["inbox", "Inbox", status === "Open" ? inbox.data?.length : undefined], ["slots", "My call slots"], ["mentors", "Mentors"]]} value={tab} onChange={setTab} />
      {tab === "inbox" && (
        <div className={`split inbox ${open ? "reading" : ""}`}>
          <div className="inbox-list">
            <select value={status} onChange={(e) => { setStatus(e.target.value); setSel(null); }} style={{ marginBottom: 8 }} aria-label="Status">
              <option value="Open">Waiting for us</option><option value="Answered">Awaiting agent</option><option value="Resolved">Resolved</option><option value="Closed">Closed</option><option value="">All</option>
            </select>
            <ErrorBox error={inbox.error} />
            {(inbox.data ?? []).map((q) => (
              <button key={q.id} className={`qrow ${sel === q.id ? "on" : ""}`} style={{ display: "block", width: "100%", textAlign: "left", color: "inherit", borderColor: sel === q.id ? "var(--brand)" : undefined }} onClick={() => setSel(q.id)}>
                <strong>{q.subject}</strong>
                <div className="meta"><span>{q.agentName}</span><span>{words(q.category)}</span>{(q.priority === "High" || q.priority === "Urgent") && <span className="badge Pending">{q.priority}</span>}{q.overdue && <span className="badge Rejected">Overdue</span>}</div>
              </button>
            ))}
            {inbox.data?.length === 0 && <Clear>{status === "Open" ? "No questions are waiting." : "No questions here."}</Clear>}
          </div>
          {open && <div className="inbox-open"><button className="secondary small inbox-back" onClick={() => setSel(null)}><Icon name="back" size={16} />All questions</button><Thread key={open.id} q={open} onAgent={() => setAgent(open.agentId)} onDone={() => refreshOpen(open.id)} /></div>}
        </div>
      )}
      {tab === "mentors" && <Mentors />}
      {tab === "slots" && <Slots data={slots.data ?? []} error={slots.error} reload={slots.reload} />}
      {agent && <Agent360Drawer agentId={agent} onClose={() => setAgent(null)} />}
    </>
  );
}

function Thread({ q, onAgent, onDone }: { q: Query; onAgent: () => void; onDone: () => void }) {
  const [body, setBody] = useState("");
  const [err, setErr] = useState<unknown>(null);
  const [busy, setBusy] = useState(false);
  const [internal, setInternal] = useState(false);
  const mentors = useAdminLoad<Mentor[]>("/v1/admin/mentor/mentors");
  const [assignTo, setAssignTo] = useState("");
  const [assignWhy, setAssignWhy] = useState("");
  const send = async (close: boolean) => {
    setBusy(true); setErr(null);
    try { await api(`/v1/admin/mentor/queries/${q.id}/reply`, { method: "POST", json: { body: body.trim() || "Resolving this question.", resolve: close, internal: internal && !close } }); setBody(""); onDone(); }
    catch (e) { setErr(e); } finally { setBusy(false); }
  };
  return (
    <div className="card">
      <div className="row"><strong style={{ fontSize: "1.1rem" }}>{q.subject}</strong><span className="spacer" /><span className={`badge ${q.overdue ? "Rejected" : q.status === "Answered" || q.status === "Resolved" || q.status === "Closed" ? "Active" : "Pending"}`}>{STATUS_LABEL[q.status] ?? q.status}</span></div>
      <div className="muted" style={{ fontSize: "0.85rem" }}><button className="linklike" onClick={onAgent}>{q.agentName}</button> · {q.ticket} · {words(q.category)} · asked {when(q.createdAt)}{q.assignedName ? ` · with ${q.assignedName}` : ""}{q.escalationLevel ? ` · escalated (level ${q.escalationLevel})` : ""}</div>
      <details className="fold"><summary>Priority and mentor</summary>
      <div className="row" style={{ gap: 6, margin: "6px 0" }}>
        <span className="muted" style={{ fontSize: "0.85rem" }}>Priority</span>
        <select value={q.priority} onChange={async (e) => { try { await api(`/v1/admin/mentor/queries/${q.id}/priority`, { method: "POST", json: { priority: e.target.value } }); onDone(); } catch (x) { setErr(x); } }}>
          {["Low", "Normal", "High", "Urgent"].map((p) => <option key={p}>{p}</option>)}
        </select>
        {q.firstResponseDueAt && <span className="muted" style={{ fontSize: "0.85rem" }}>first reply due {when(q.firstResponseDueAt)}</span>}
      </div>
      {q.assignmentReason && <div className="muted" style={{ fontSize: "0.8rem" }}>Routed: {q.assignmentReason}</div>}
      {mentors.data && q.status !== "Closed" && q.status !== "Resolved" && (
        <div className="row" style={{ gap: 6, margin: "6px 0" }}>
          <select value={assignTo} onChange={(e) => setAssignTo(e.target.value)} aria-label="Reassign to">
            <option value="">Reassign to…</option>
            {mentors.data.map((m) => <option key={m.userId} value={m.userId} disabled={!m.available}>{m.name} ({m.openQueries}/{m.maxOpenQueries}{m.languages.length ? ` · ${m.languages.join(", ")}` : ""})</option>)}
          </select>
          <input placeholder="Why (optional)" value={assignWhy} onChange={(e) => setAssignWhy(e.target.value)} />
          <button className="secondary small" disabled={!assignTo} onClick={async () => { try { await api(`/v1/admin/mentor/queries/${q.id}/assign`, { method: "POST", json: { mentorId: assignTo, reason: assignWhy || null } }); setAssignTo(""); setAssignWhy(""); onDone(); } catch (x) { setErr(x); } }}>Assign</button>
        </div>
      )}
      </details>
      <div className="thread">
        {q.messages.map((m) => <div key={m.id} className={`msg ${m.fromAgent ? "" : "staff"}`} style={m.internal ? { opacity: 0.75, borderStyle: "dashed" } : undefined}><small>{m.authorName} · {when(m.at)}{m.internal ? " · internal note" : ""}</small><span style={{ whiteSpace: "pre-wrap" }}>{m.body}</span>
          {(m.fileIds ?? []).map((f, i) => <button key={f} className="secondary small" style={{ marginTop: 4 }} onClick={() => openFile(f).catch(setErr)}>Attachment {i + 1}</button>)}</div>)}
      </div>
      {q.status !== "Closed" && q.status !== "Resolved" && (
        <div className="stack" style={{ gap: 6 }}>
          <textarea rows={3} value={body} onChange={(e) => setBody(e.target.value)} placeholder="Write a reply. The agent gets a notification." />
          <ErrorBox error={err} />
          <label className="row" style={{ gap: 6 }}><input type="checkbox" checked={internal} onChange={(e) => setInternal(e.target.checked)} />Internal note (staff only, the agent never sees it)</label>
          <div className="row"><button disabled={busy || !body.trim()} onClick={() => send(false)}>{internal ? "Add note" : "Send reply"}</button><button className="secondary" disabled={busy || internal} onClick={() => send(true)}>{body.trim() ? "Send and resolve" : "Resolve"}</button></div>
        </div>
      )}
    </div>
  );
}

function Slots({ data, error, reload }: { data: Slot[]; error: unknown; reload: () => void }) {
  const [date, setDate] = useState(() => new Date(Date.now() + 86400000).toISOString().slice(0, 10));
  const [times, setTimes] = useState("10:00, 10:30, 11:00");
  const [minutes, setMinutes] = useState(25);
  const [link, setLink] = useState("");
  const [err, setErr] = useState<unknown>(null);
  const add = async () => {
    setErr(null);
    const starts = times.split(/[ ,]+/).filter(Boolean).map((t) => new Date(`${date}T${t.padStart(5, "0")}:00+05:30`).toISOString());
    try { await api("/v1/admin/mentor/slots", { method: "POST", json: { starts, minutes, joinUrl: link || null } }); reload(); } catch (e) { setErr(e); }
  };
  return (
    <>
      <div className="card stack" style={{ maxWidth: 760, marginBottom: 12 }}>
        <strong>Open call slots</strong>
        <div className="inline-form">
          <input type="date" value={date} onChange={(e) => setDate(e.target.value)} aria-label="Date" />
          <input value={times} onChange={(e) => setTimes(e.target.value)} aria-label="Start times (IST)" style={{ width: 200 }} />
          <input type="number" value={minutes} onChange={(e) => setMinutes(Number(e.target.value))} aria-label="Minutes" style={{ width: 70 }} /> min
          <input value={link} onChange={(e) => setLink(e.target.value)} placeholder="Meeting link (optional)" style={{ flex: 1, minWidth: 180 }} />
          <button className="small" onClick={add}>Add slots</button>
        </div>
        <span className="muted" style={{ fontSize: "0.8rem" }}>Times are India time. Separate several times with commas.</span>
        <ErrorBox error={err} />
      </div>
      <ErrorBox error={error} />
      <table>
        <thead><tr><th>When</th><th>Length</th><th>Booked</th><th>Topic</th></tr></thead>
        <tbody>{data.map((s) => <tr key={s.id}><td>{when(s.startsAt)}</td><td>{s.minutes} min</td><td>{s.booked ? <span className="badge Active">Booked</span> : <span className="muted">Open</span>}</td><td>{s.topic}</td></tr>)}</tbody>
      </table>
      {data.length === 0 && <p className="muted">No slots yet.</p>}
    </>
  );
}

/** Mentor profiles: expertise and languages drive automatic routing; the open-question limit spreads the load. */
function Mentors() {
  const { data, error, reload } = useAdminLoad<Mentor[]>("/v1/admin/mentor/mentors");
  const [ed, setEd] = useState<(Mentor & { exp: string; langs: string }) | null>(null);
  const [err, setErr] = useState<unknown>(null);
  const save = async () => {
    if (!ed) return;
    setErr(null);
    try {
      await api(`/v1/admin/mentor/mentors/${ed.userId}`, { method: "PUT", json: { expertise: ed.exp.split(",").map((x) => x.trim()).filter(Boolean), languages: ed.langs.split(",").map((x) => x.trim()).filter(Boolean), maxOpenQueries: ed.maxOpenQueries, available: ed.available } });
      setEd(null); reload();
    } catch (e) { setErr(e); }
  };
  return (
    <>
      <p className="muted" style={{ marginTop: 0 }}>New questions go to an available mentor whose expertise matches the category and who speaks the agent&apos;s language, with the fewest open questions.</p>
      <ErrorBox error={error || err} />
      {ed && (
        <div className="card stack" style={{ maxWidth: 620, marginBottom: 10 }}>
          <strong>{ed.name}</strong>
          <label>Expertise (question categories, comma separated)<input value={ed.exp} onChange={(e) => setEd({ ...ed, exp: e.target.value })} placeholder="sales, product, objections, mdrt" /></label>
          <label>Languages (codes)<input value={ed.langs} onChange={(e) => setEd({ ...ed, langs: e.target.value })} placeholder="en, hi, mr" /></label>
          <label>Most open questions at once<input type="number" min={1} max={200} value={ed.maxOpenQueries} onChange={(e) => setEd({ ...ed, maxOpenQueries: Number(e.target.value) })} /></label>
          <label className="row"><input type="checkbox" checked={ed.available} onChange={(e) => setEd({ ...ed, available: e.target.checked })} /> Taking new questions</label>
          <div className="row"><button onClick={save}>Save</button><button className="secondary" onClick={() => setEd(null)}>Cancel</button></div>
        </div>
      )}
      <table><thead><tr><th>Mentor</th><th>Expertise</th><th>Languages</th><th>Open</th><th>Available</th><th /></tr></thead>
        <tbody>{(data ?? []).map((m) => (
          <tr key={m.userId}><td><strong>{m.name}</strong></td><td>{m.expertise.join(", ") || "–"}</td><td>{m.languages.join(", ") || "–"}</td><td>{m.openQueries} / {m.maxOpenQueries}</td><td>{m.available ? "Yes" : "No"}</td>
            <td><button className="secondary small" onClick={() => setEd({ ...m, exp: m.expertise.join(", "), langs: m.languages.join(", ") })}>Edit</button></td></tr>
        ))}</tbody></table>
      {data?.length === 0 && <p className="muted">No staff hold the mentor permission yet.</p>}
    </>
  );
}
