"use client";

import { useState } from "react";
import { ErrorBox } from "@/components/ui";
import { api } from "@/lib/api";
import { day, Decide, Tabs, useAdminLoad, when } from "@/components/admin/kit";

type Req = { id: string; userId: string; userName?: string; kind: "Export" | "Deletion" | "Correction"; details?: string; status: string; requestedAt: string; dueAt: string;
  overdue: boolean; decidedAt?: string; decisionNote?: string };

/** Data-subject requests (DPDP Act): export, correction and deletion, decided here. Deletion anonymises the account and cannot be undone. */
export default function PrivacyRequestsPage() {
  const [tab, setTab] = useState("Pending");
  const list = useAdminLoad<Req[]>(`/v1/admin/privacy-requests?status=${tab}`);
  const pending = useAdminLoad<Req[]>("/v1/admin/privacy-requests?status=Pending");
  const reload = () => { list.reload(); pending.reload(); };
  return (
    <>
      <h1>Data requests</h1>
      <p className="muted" style={{ marginTop: 0 }}>Answer within the due date. Approving an export opens a download for the person for 7 days. Approving a deletion erases their personal details and signs them out; programme records are kept without their name. Corrections are made in Agents, then marked done here.</p>
      <Tabs tabs={[["Pending", "Waiting", pending.data?.length], ["Completed", "Completed"], ["Rejected", "Rejected"]]} value={tab} onChange={setTab} />
      <ErrorBox error={list.error} />
      <table>
        <thead><tr><th>Person</th><th>Request</th><th>Details</th><th>Received</th><th>Due</th><th>{tab === "Pending" ? "Decide" : "Note"}</th></tr></thead>
        <tbody>{(list.data ?? []).map((r) => (
          <tr key={r.id}><td><strong>{r.userName}</strong></td><td>{r.kind}</td><td className="muted">{r.details}</td><td>{when(r.requestedAt)}</td>
            <td>{r.overdue ? <span className="badge Rejected">Overdue {day(r.dueAt)}</span> : day(r.dueAt)}</td>
            <td>{tab === "Pending" ? (
              <Decide approveLabel={r.kind === "Deletion" ? "Erase account" : r.kind === "Export" ? "Release export" : "Mark corrected"} rejectLabel="Reject"
                needReasonToApprove={r.kind === "Deletion"}
                onApprove={(note) => api(`/v1/admin/privacy-requests/${r.id}/decide`, { method: "POST", json: { approve: true, note } }).then(reload)}
                onReject={(note) => api(`/v1/admin/privacy-requests/${r.id}/decide`, { method: "POST", json: { approve: false, note } }).then(reload)} />
            ) : <span className="muted">{r.decisionNote}</span>}</td></tr>
        ))}</tbody>
      </table>
      {list.data?.length === 0 && <p className="muted">Nothing here.</p>}
    </>
  );
}
