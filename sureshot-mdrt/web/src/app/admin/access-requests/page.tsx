"use client";

import { useCallback, useEffect, useState } from "react";
import { ErrorBox } from "@/components/ui";
import { api } from "@/lib/api";
import { Credential, CredentialsPanel } from "@/components/admin/credentials";

type Req = { id: string; fullName: string; mobile: string; email?: string; city?: string; agencyCode?: string; cohortName: string; status: string; createdAt: string; decisionNote?: string };

export default function AccessRequestsPage() {
  const [items, setItems] = useState<Req[]>([]);
  const [status, setStatus] = useState("Pending");
  const [error, setError] = useState<unknown>(null);
  const [creds, setCreds] = useState<Credential[]>([]);

  const load = useCallback(() => api<Req[]>(`/v1/admin/access-requests${status ? `?status=${status}` : ""}`).then(setItems).catch(setError), [status]);
  useEffect(() => { load(); }, [load]);

  async function decide(r: Req, approve: boolean) {
    setError(null);
    try {
      if (approve) setCreds([await api<Credential>(`/v1/admin/access-requests/${r.id}/approve`, { method: "POST", json: { note: null } })]);
      else {
        const reason = window.prompt(`Why is ${r.fullName}'s request rejected? They will see this reason.`);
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
      <h1>Access requests</h1>
      <p className="muted">Agents who asked for an account from the sign-in screen with a cohort invite code.</p>
      <div className="toolbar">
        <label>Status<select value={status} onChange={(e) => setStatus(e.target.value)}>
          <option value="">All</option><option>Pending</option><option>Approved</option><option>Rejected</option>
        </select></label>
      </div>
      <ErrorBox error={error} />
      <CredentialsPanel creds={creds} onClose={() => setCreds([])} />
      <table>
        <thead><tr><th>Name</th><th>Mobile</th><th>Email</th><th>City / agency code</th><th>Cohort</th><th>Requested</th><th>Status</th><th></th></tr></thead>
        <tbody>
          {items.map((r) => (
            <tr key={r.id}>
              <td>{r.fullName}</td><td>{r.mobile}</td><td>{r.email}</td><td>{[r.city, r.agencyCode].filter(Boolean).join(" · ")}</td>
              <td>{r.cohortName}</td><td>{new Date(r.createdAt).toLocaleString("en-IN")}</td>
              <td><span className={`badge ${r.status}`}>{r.status}</span>{r.decisionNote && <div className="muted">{r.decisionNote}</div>}</td>
              <td className="row">{r.status === "Pending" && <>
                <button className="small" onClick={() => decide(r, true)}>Approve</button>
                <button className="secondary small" onClick={() => decide(r, false)}>Reject</button>
              </>}</td>
            </tr>
          ))}
          {items.length === 0 && <tr><td colSpan={8} className="muted">No requests.</td></tr>}
        </tbody>
      </table>
    </>
  );
}
