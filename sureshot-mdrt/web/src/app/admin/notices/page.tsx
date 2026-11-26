"use client";

import { useState } from "react";
import { ErrorBox } from "@/components/ui";
import { api } from "@/lib/api";
import { Agent360Drawer } from "@/components/admin/agent360";
import { Decide, Tabs, useAdminLoad, when } from "@/components/admin/kit";

type Notice = { id: string; agentId: string; agentName: string; kind: string; reason: string; issuedAt: string; status: "Open" | "Acknowledged" | "Appealed" | "Upheld" | "Withdrawn"; appealText?: string; decision?: string };

/** Notices: appeals first, decided in one place. New notices are issued from an agent's 360 view. */
export default function NoticesPage() {
  const appeals = useAdminLoad<Notice[]>("/v1/admin/notices?status=Appealed");
  const all = useAdminLoad<Notice[]>("/v1/admin/notices");
  const [tab, setTab] = useState("appeals");
  const [agent, setAgent] = useState<string | null>(null);
  const reload = () => { appeals.reload(); all.reload(); };
  const who = (n: Notice) => <button className="secondary small" style={{ border: "none", padding: 0, background: "none", fontWeight: 700 }} onClick={() => setAgent(n.agentId)}>{n.agentName}</button>;

  return (
    <>
      <h1>Notices</h1>
      <p className="muted" style={{ marginTop: 0 }}>To issue a notice, open the agent (from Agents or any name) and use “Issue notice”. The person who issued a notice cannot decide its appeal.</p>
      <Tabs tabs={[["appeals", "Appeals to decide", appeals.data?.length], ["all", "All notices"]]} value={tab} onChange={setTab} />
      {tab === "appeals" && (
        <div style={{ maxWidth: 820 }}>
          <ErrorBox error={appeals.error} />
          {(appeals.data ?? []).map((n) => (
            <div key={n.id} className="qrow stack" style={{ gap: 6 }}>
              <div className="meta"><span>{who(n)}</span><span>{n.kind}</span><span>issued {when(n.issuedAt)}</span></div>
              <div><strong>Reason:</strong> {n.reason}</div>
              <div style={{ background: "var(--surface)", padding: 8, borderRadius: 8 }}><strong>Appeal:</strong> {n.appealText}</div>
              <Decide approveLabel="Uphold notice" rejectLabel="Withdraw notice" needReasonToApprove
                onApprove={(note) => api(`/v1/admin/notices/${n.id}/decide`, { method: "POST", json: { uphold: true, decision: note } }).then(reload)}
                onReject={(note) => api(`/v1/admin/notices/${n.id}/decide`, { method: "POST", json: { uphold: false, decision: note } }).then(reload)} />
            </div>
          ))}
          {appeals.data?.length === 0 && <p className="muted">No appeals waiting.</p>}
        </div>
      )}
      {tab === "all" && (
        <>
          <ErrorBox error={all.error} />
          <table>
            <thead><tr><th>Agent</th><th>Type</th><th>Reason</th><th>Issued</th><th>Status</th><th>Decision</th></tr></thead>
            <tbody>{(all.data ?? []).map((n) => (
              <tr key={n.id}><td>{who(n)}</td><td>{n.kind}</td><td>{n.reason}</td><td>{when(n.issuedAt)}</td>
                <td><span className={`badge ${n.status === "Open" || n.status === "Appealed" ? "Pending" : n.status === "Withdrawn" ? "Approved" : "Active"}`}>{n.status}</span></td><td className="muted">{n.decision}</td></tr>
            ))}</tbody>
          </table>
        </>
      )}
      {agent && <Agent360Drawer agentId={agent} onClose={() => { setAgent(null); reload(); }} />}
    </>
  );
}
