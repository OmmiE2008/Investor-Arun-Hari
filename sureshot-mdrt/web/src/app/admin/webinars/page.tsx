"use client";

import { useState } from "react";
import { ErrorBox } from "@/components/ui";
import { api } from "@/lib/api";
import { useAsk, CohortPicker, Tabs, useAdminLoad, when } from "@/components/admin/kit";

type Card = { id: string; title: string; kind: string; trainer: string; startsAt: string; endsAt: string; status: string; mandatory: boolean; capacity?: number; registered: number };
type Row = { card: Card; attended: number; averageRating?: number; joinUrl?: string };
type Registrant = { userId: string; name: string; registeredAt: string; cancelled: boolean; joinedAt?: string; minutesPresent?: number; attended: boolean; source: string; rating?: number };
const KINDS = ["Weekly", "Product", "Motivation", "QuerySession", "Workshop", "OneToOne", "Category"];

/** Webinars: schedule (with weekly repeats), see registrants, correct attendance with a reason, add the recording. */
export default function WebinarsAdminPage() {
  const list = useAdminLoad<Row[]>("/v1/admin/webinars");
  const [tab, setTab] = useState("list");
  const [open, setOpen] = useState<string | null>(null);
  const regs = useAdminLoad<Registrant[]>(open ? `/v1/admin/webinars/${open}/registrants` : null);
  const [reason, setReason] = useState("");
  const [recording, setRecording] = useState("");
  const [cohort, setCohort] = useState("");
  const [f, setF] = useState({ title: "", description: "", kind: "Weekly", trainer: "", startsAt: "", minutes: 60, joinUrl: "", capacity: "", mandatory: false, registrationRequired: true, repeatWeeks: 0 });
  const [ask, dialog] = useAsk();
  const [err, setErr] = useState<unknown>(null);
  const run = async (fn: () => Promise<unknown>) => { setErr(null); try { await fn(); list.reload(); regs.reload(); } catch (e) { setErr(e); } };

  return (
    <>
      <h1>Webinars</h1>{dialog}
      <Tabs tabs={[["list", "Sessions"], ["new", "Schedule a session"]]} value={tab} onChange={setTab} />
      <ErrorBox error={err || list.error || regs.error} />
      {tab === "list" && (
        <div className="row" style={{ alignItems: "flex-start", gap: 16 }}>
          <table style={{ flex: 1 }}>
            <thead><tr><th>Session</th><th>Starts</th><th>Trainer</th><th>Registered</th><th>Attended</th><th>Rating</th><th>Status</th></tr></thead>
            <tbody>{(list.data ?? []).map((r) => (
              <tr key={r.card.id} className="click" onClick={() => setOpen(r.card.id)}><td><strong>{r.card.title}</strong><div className="muted">{r.card.kind}{r.card.mandatory ? " · mandatory" : ""}</div></td>
                <td>{when(r.card.startsAt)}</td><td>{r.card.trainer}</td><td>{r.card.registered}{r.card.capacity ? `/${r.card.capacity}` : ""}</td><td>{r.attended}</td><td>{r.averageRating?.toFixed(1) ?? "–"}</td><td>{r.card.status}</td></tr>
            ))}</tbody>
          </table>
          {open && (
            <div className="card stack" style={{ width: 460, gap: 6 }}>
              <div className="row"><strong>Registrants</strong><span className="spacer" /><button className="secondary small" onClick={() => setOpen(null)}>Close</button></div>
              <input placeholder="Reason for any attendance correction" value={reason} onChange={(e) => setReason(e.target.value)} />
              {(regs.data ?? []).map((g) => (
                <label key={g.userId} className="row" style={{ gap: 8 }}>
                  <input type="checkbox" checked={g.attended} onChange={(e) => run(() => api(`/v1/admin/webinars/${open}/attendance`, { method: "POST", json: { marks: [{ userId: g.userId, attended: e.target.checked, minutesPresent: g.minutesPresent ?? null }], source: "Manual", reason: reason || null } }))} />
                  <span className="grow">{g.name}{g.cancelled ? " (cancelled)" : ""}</span><span className="muted">{g.source}{g.minutesPresent ? ` · ${g.minutesPresent} min` : ""}{g.rating ? ` · ${g.rating}★` : ""}</span>
                </label>
              ))}
              <div className="row"><input placeholder="Recording link" value={recording} onChange={(e) => setRecording(e.target.value)} />
                <button className="small" onClick={() => run(() => api(`/v1/admin/webinars/${open}/recording`, { method: "POST", json: { recordingUrl: recording } }))}>Save</button></div>
              <div className="row">
                <button className="small" onClick={() => run(() => api(`/v1/admin/webinars/${open}/complete`, { method: "POST" }))}>Mark completed</button>
                <button className="secondary small" onClick={async () => { const why = await ask({ title: "Cancel this session?", confirm: "Cancel session", hint: "Everyone registered gets this reason.", quick: ["Trainer is not available", "Moved to another date"] }); if (why) run(() => api(`/v1/admin/webinars/${open}/cancel`, { method: "POST", json: { reason: why } })); }}>Cancel session</button>
              </div>
            </div>
          )}
        </div>
      )}
      {tab === "new" && (
        <div className="card stack" style={{ maxWidth: 640 }}>
          <input placeholder="Title" value={f.title} onChange={(e) => setF({ ...f, title: e.target.value })} />
          <textarea rows={3} placeholder="Description" value={f.description} onChange={(e) => setF({ ...f, description: e.target.value })} />
          <div className="row" style={{ flexWrap: "wrap" }}>
            <select value={f.kind} onChange={(e) => setF({ ...f, kind: e.target.value })}>{KINDS.map((k) => <option key={k}>{k}</option>)}</select>
            <input placeholder="Trainer" value={f.trainer} onChange={(e) => setF({ ...f, trainer: e.target.value })} />
            <CohortPicker value={cohort} onChange={setCohort} allLabel="Every cohort" />
          </div>
          <div className="row" style={{ flexWrap: "wrap" }}>
            <label>Starts <input type="datetime-local" value={f.startsAt} onChange={(e) => setF({ ...f, startsAt: e.target.value })} /></label>
            <label>Minutes <input type="number" value={f.minutes} onChange={(e) => setF({ ...f, minutes: Number(e.target.value) })} style={{ width: 80 }} /></label>
            <label>Repeat weekly for <input type="number" min={0} max={52} value={f.repeatWeeks} onChange={(e) => setF({ ...f, repeatWeeks: Number(e.target.value) })} style={{ width: 70 }} /> more weeks</label>
          </div>
          <input placeholder="Join link (Zoom, Meet, Teams…)" value={f.joinUrl} onChange={(e) => setF({ ...f, joinUrl: e.target.value })} />
          <div className="row" style={{ flexWrap: "wrap" }}>
            <input type="number" placeholder="Capacity (optional)" value={f.capacity} onChange={(e) => setF({ ...f, capacity: e.target.value })} style={{ width: 170 }} />
            <label className="row"><input type="checkbox" checked={f.mandatory} onChange={(e) => setF({ ...f, mandatory: e.target.checked })} />Mandatory</label>
            <label className="row"><input type="checkbox" checked={f.registrationRequired} onChange={(e) => setF({ ...f, registrationRequired: e.target.checked })} />Registration required</label>
          </div>
          <button disabled={!f.title || !f.trainer || !f.startsAt} onClick={() => run(async () => {
            const start = new Date(f.startsAt);
            await api("/v1/admin/webinars", { method: "POST", json: {
              title: f.title, description: f.description, kind: f.kind, trainer: f.trainer, startsAt: start.toISOString(), endsAt: new Date(start.getTime() + f.minutes * 60000).toISOString(),
              joinUrl: f.joinUrl || null, cohortId: cohort || null, capacity: f.capacity ? Number(f.capacity) : null, registrationRequired: f.registrationRequired, mandatory: f.mandatory,
              repeatWeeks: f.repeatWeeks || null, provider: null, timeZone: "Asia/Kolkata" } });
            setTab("list");
          })}>Schedule</button>
        </div>
      )}
    </>
  );
}
