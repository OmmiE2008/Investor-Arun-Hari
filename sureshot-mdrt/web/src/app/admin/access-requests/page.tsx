"use client";

import { useCallback, useEffect, useState } from "react";
import { ErrorBox } from "@/components/ui";
import { api } from "@/lib/api";
import { Clear, Tabs, useAsk, when } from "@/components/admin/kit";
import { Credential, CredentialsPanel } from "@/components/admin/credentials";

type Req = { id: string; fullName: string; mobile: string; email?: string; city?: string; agencyCode?: string; cohortName: string; status: string; createdAt: string; decisionNote?: string };

export default function AccessRequestsPage() {
  const [items, setItems] = useState<Req[]>([]);
  const [status, setStatus] = useState("Pending");
  const [error, setError] = useState<unknown>(null);
  const [ask, dialog] = useAsk();
  const [creds, setCreds] = useState<Credential[]>([]);

  const load = useCallback(() => api<Req[]>(`/v1/admin/access-requests${status ? `?status=${status}` : ""}`).then(setItems).catch(setError), [status]);
  useEffect(() => { load(); }, [load]);

  async function decide(r: Req, approve: boolean) {
    setError(null);
    try {
      if (approve) setCreds([await api<Credential>(`/v1/admin/access-requests/${r.id}/approve`, { method: "POST", json: { note: null } })]);
      else {
        const reason = await ask({ title: `Reject ${r.fullName}'s request?`, confirm: "Reject", hint: "They will see this reason.", quick: ["Not enrolled in the programme", "Duplicate request"] });
        if (!reason) return;
        await api(`/v1/admin/access-requests/${r.id}/reject`, { method: "POST", json: { reason } });
      }
      await load();
    } catch (e) {
      setError(e);
    }
  }

  return (
    <>
      <h1>Account requests</h1>
      <p className="muted">Agents who asked for an account from the sign-in screen with a cohort invite code.</p>
      <Tabs tabs={[["Pending", "Waiting", status === "Pending" ? items.length : undefined], ["Approved", "Approved"], ["Rejected", "Rejected"], ["", "All"]]} value={status} onChange={setStatus} />
      {dialog}
      <ErrorBox error={error} />
      <CredentialsPanel creds={creds} onClose={() => setCreds([])} />
      {items.length === 0 && <Clear>{status === "Pending" ? "No one is waiting for an account." : "No requests here."}</Clear>}
      {items.length > 0 && <table className="boxed">
        <thead><tr><th>Name</th><th>Mobile</th><th>Email</th><th>City / agency code</th><th>Cohort</th><th>Requested</th><th>Status</th><th></th></tr></thead>
        <tbody>
          {items.map((r) => (
            <tr key={r.id}>
              <td>{r.fullName}</td><td>{r.mobile}</td><td>{r.email}</td><td>{[r.city, r.agencyCode].filter(Boolean).join(", ")}</td>
              <td>{r.cohortName}</td><td>{when(r.createdAt)}</td>
              <td><span className={`badge ${r.status}`}>{r.status}</span>{r.decisionNote && <div className="muted">{r.decisionNote}</div>}</td>
              <td>{r.status === "Pending" && <div className="row" style={{ flexWrap: "nowrap" }}>
                <button className="small" onClick={() => decide(r, true)}>Approve</button>
                <button className="secondary small" onClick={() => decide(r, false)}>Reject</button>
              </div>}</td>
            </tr>
          ))}
        </tbody>
      </table>}
    </>
  );
}
