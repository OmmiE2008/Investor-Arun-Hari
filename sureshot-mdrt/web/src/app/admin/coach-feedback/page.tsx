"use client";

import { useState } from "react";
import { ErrorBox } from "@/components/ui";
import { api } from "@/lib/api";
import { Decide, Tabs, useAdminLoad, when } from "@/components/admin/kit";

type Item = { id: string; agent: string; question: string; answer: string; sources: string[]; helpful: boolean; wrong: boolean; comment?: string; status: string; createdAt: string; reviewNote?: string };
type Quality = { answers: number; helpful: number; notHelpful: number; wrong: number; open: number; helpfulPercent?: number };

/** AI coach quality: answers agents marked unhelpful or wrong. Fix the approved material in Library or Academy, then close the item. */
export default function CoachFeedbackPage() {
  const [tab, setTab] = useState("Open");
  const { data, error, reload } = useAdminLoad<{ items: Item[]; quality: Quality }>(`/v1/admin/coach/feedback?status=${tab}`);
  const q = data?.quality;
  return (
    <>
      <h1>Coach answers</h1>
      <p className="muted" style={{ marginTop: 0 }}>The coach answers only from approved Library and Academy material. When agents mark an answer unhelpful or wrong, fix the source material, then mark the item fixed.</p>
      {q && (
        <div className="row" style={{ gap: 12, flexWrap: "wrap" }}>
          <div className="card"><div className="muted">Rated answers</div><strong>{q.answers}</strong></div>
          <div className="card"><div className="muted">Helpful</div><strong>{q.helpfulPercent ?? "–"}%</strong></div>
          <div className="card"><div className="muted">Marked wrong</div><strong>{q.wrong}</strong></div>
          <div className="card"><div className="muted">Waiting</div><strong>{q.open}</strong></div>
        </div>
      )}
      <Tabs tabs={[["Open", "Waiting", q?.open], ["Fixed", "Fixed"], ["Dismissed", "Dismissed"]]} value={tab} onChange={setTab} />
      <ErrorBox error={error} />
      <table>
        <thead><tr><th>When</th><th>Agent</th><th>Question</th><th>Answer given</th><th>Verdict</th><th>{tab === "Open" ? "Action" : "Note"}</th></tr></thead>
        <tbody>{(data?.items ?? []).map((f) => (
          <tr key={f.id}>
            <td>{when(f.createdAt)}</td><td>{f.agent}</td><td>{f.question}</td>
            <td className="muted" style={{ maxWidth: 380 }}>{f.answer.length > 300 ? f.answer.slice(0, 300) + "…" : f.answer}{f.sources.length > 0 && <div>Sources: {f.sources.join(" · ")}</div>}</td>
            <td>{f.wrong ? <span className="badge Rejected">Wrong</span> : <span className="badge">Not helpful</span>}{f.comment && <div className="muted">{f.comment}</div>}</td>
            <td>{tab === "Open" ? (
              <Decide approveLabel="Fixed" rejectLabel="Dismiss"
                onApprove={(note) => api(`/v1/admin/coach/feedback/${f.id}/review`, { method: "POST", json: { status: "Fixed", note } }).then(reload)}
                onReject={(note) => api(`/v1/admin/coach/feedback/${f.id}/review`, { method: "POST", json: { status: "Dismissed", note } }).then(reload)} />
            ) : <span className="muted">{f.reviewNote}</span>}</td>
          </tr>
        ))}</tbody>
      </table>
      {data?.items.length === 0 && <p className="muted">Nothing here.</p>}
    </>
  );
}
