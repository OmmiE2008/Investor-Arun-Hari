"use client";

import { useState } from "react";
import { ErrorBox } from "@/components/ui";
import { useAdminLoad, when } from "@/components/admin/kit";

type Row = { id: string; userId: string; agentName?: string; persona: string; status: string; overall?: number; ethicsFlags: number; engine: string; startedAt: string };
type Detail = { id: string; personaName: string; turns: { speaker: string; text: string; flags?: string[] }[]; scores: Record<string, number>; overall?: number;
  strengths: string[]; improvements: string[]; ethicsFlags: string[] };

/** Mentors review their agents' role-play practice: scores, ethics flags and the full transcript. */
export default function PracticeReviewPage() {
  const list = useAdminLoad<Row[]>("/v1/admin/practice/sessions");
  const [open, setOpen] = useState<string | null>(null);
  const detail = useAdminLoad<Detail>(open ? `/v1/admin/practice/sessions/${open}` : null);
  return (
    <>
      <h1>Role-play practice</h1>
      <p className="muted" style={{ marginTop: 0 }}>Practice conversations with simulated customers. Use the transcripts in coaching; ethics flags show where an agent overpromised or pressured.</p>
      <ErrorBox error={list.error || detail.error} />
      <div className="row" style={{ alignItems: "flex-start", gap: 16 }}>
        <table style={{ flex: 1 }}>
          <thead><tr><th>Agent</th><th>Customer</th><th>Started</th><th>Score</th><th>Ethics flags</th><th>Engine</th></tr></thead>
          <tbody>{(list.data ?? []).map((r) => (
            <tr key={r.id} className="click" onClick={() => setOpen(r.id)}><td><strong>{r.agentName}</strong></td><td>{r.persona.replace("_", " ")}</td><td>{when(r.startedAt)}</td>
              <td>{r.overall != null ? `${r.overall}/100` : r.status}</td><td>{r.ethicsFlags ? <span className="badge Rejected">{r.ethicsFlags}</span> : ""}</td><td className="muted">{r.engine}</td></tr>
          ))}</tbody>
        </table>
        {open && detail.data && (
          <div className="card stack" style={{ flex: 1, maxWidth: 520, gap: 6 }}>
            <div className="row"><strong>{detail.data.personaName}</strong><span className="spacer" /><button className="secondary small" onClick={() => setOpen(null)}>Close</button></div>
            {Object.entries(detail.data.scores).map(([k, v]) => <div key={k} className="row"><span style={{ width: 170 }}>{k.replace("_", " ")}</span><strong>{v}/10</strong></div>)}
            {detail.data.ethicsFlags.map((f) => <div key={f} className="alert error">{f}</div>)}
            {detail.data.turns.map((t, i) => <div key={i} className={`bubble${t.speaker === "agent" ? " me" : ""}`}><span className="muted">{t.speaker}: </span>{t.text}</div>)}
          </div>
        )}
      </div>
      {list.data?.length === 0 && <p className="muted">No practice sessions yet.</p>}
    </>
  );
}
