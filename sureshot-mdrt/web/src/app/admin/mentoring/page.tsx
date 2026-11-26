"use client";

import { useState } from "react";
import { ErrorBox } from "@/components/ui";
import { api } from "@/lib/api";
import { Agent360Drawer } from "@/components/admin/agent360";
import { Tabs, useAdminLoad, when } from "@/components/admin/kit";

type Msg = { id: string; authorName: string; fromAgent: boolean; body: string; at: string };
type Query = { id: string; agentId: string; agentName: string; category: string; subject: string; status: "Open" | "Answered" | "Closed"; assignedName?: string; createdAt: string; updatedAt: string; messages: Msg[] };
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
  // After a reply the question may leave the current filter, so keep showing its latest version.
  const refreshOpen = async (id: string) => { setFresh(await api<Query>(`/v1/admin/mentor/queries/${id}`)); inbox.reload(); };

  return (
    <>
      <h1>Mentoring</h1>
      <Tabs tabs={[["inbox", "Questions", status === "Open" ? inbox.data?.length : undefined], ["slots", "My call slots"]]} value={tab} onChange={setTab} />
      {tab === "inbox" && (
        <div className="split" style={{ gridTemplateColumns: "340px 1fr" }}>
          <div>
            <select value={status} onChange={(e) => { setStatus(e.target.value); setSel(null); }} style={{ marginBottom: 8 }} aria-label="Status">
              <option value="Open">Waiting for a reply</option><option value="Answered">Answered</option><option value="Closed">Closed</option><option value="">All</option>
            </select>
            <ErrorBox error={inbox.error} />
            {(inbox.data ?? []).map((q) => (
              <button key={q.id} className={`qrow ${sel === q.id ? "on" : ""}`} style={{ display: "block", width: "100%", textAlign: "left", color: "inherit", borderColor: sel === q.id ? "var(--brand)" : undefined }} onClick={() => setSel(q.id)}>
                <strong>{q.subject}</strong>
                <div className="meta"><span>{q.agentName}</span><span>{q.category}</span><span>{when(q.updatedAt)}</span></div>
              </button>
            ))}
            {inbox.data?.length === 0 && <p className="muted">Nothing here.</p>}
          </div>
          {open ? <Thread q={open} onAgent={() => setAgent(open.agentId)} onDone={() => refreshOpen(open.id)} /> : <p className="muted">Pick a question to read and reply.</p>}
        </div>
      )}
      {tab === "slots" && <Slots data={slots.data ?? []} error={slots.error} reload={slots.reload} />}
      {agent && <Agent360Drawer agentId={agent} onClose={() => setAgent(null)} />}
    </>
  );
}

function Thread({ q, onAgent, onDone }: { q: Query; onAgent: () => void; onDone: () => void }) {
  const [body, setBody] = useState("");
  const [err, setErr] = useState<unknown>(null);
  const [busy, setBusy] = useState(false);
  const send = async (close: boolean) => {
    setBusy(true); setErr(null);
    try { await api(`/v1/admin/mentor/queries/${q.id}/reply`, { method: "POST", json: { body: body.trim() || "Closing this question.", close } }); setBody(""); onDone(); }
    catch (e) { setErr(e); } finally { setBusy(false); }
  };
  return (
    <div className="card">
      <div className="row"><strong style={{ fontSize: "1.1rem" }}>{q.subject}</strong><span className="spacer" /><span className={`badge ${q.status === "Open" ? "Pending" : "Active"}`}>{q.status}</span></div>
      <div className="muted" style={{ fontSize: "0.85rem" }}><button className="secondary small" style={{ border: "none", padding: 0, background: "none", fontWeight: 700 }} onClick={onAgent}>{q.agentName}</button> · {q.category} · asked {when(q.createdAt)}</div>
      <div className="thread">
        {q.messages.map((m) => <div key={m.id} className={`msg ${m.fromAgent ? "" : "staff"}`}><small>{m.authorName} · {when(m.at)}</small><span style={{ whiteSpace: "pre-wrap" }}>{m.body}</span></div>)}
      </div>
      {q.status !== "Closed" && (
        <div className="stack" style={{ gap: 6 }}>
          <textarea rows={3} value={body} onChange={(e) => setBody(e.target.value)} placeholder="Write a reply. The agent gets a notification." />
          <ErrorBox error={err} />
          <div className="row"><button disabled={busy || !body.trim()} onClick={() => send(false)}>Send reply</button><button className="secondary" disabled={busy} onClick={() => send(true)}>{body.trim() ? "Send and close" : "Close"}</button></div>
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
