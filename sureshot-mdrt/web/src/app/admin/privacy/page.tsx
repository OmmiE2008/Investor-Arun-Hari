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
  const list = useAdminLoad<Req[]>(tab === "consent" ? null : `/v1/admin/privacy-requests?status=${tab}`);
  const pending = useAdminLoad<Req[]>("/v1/admin/privacy-requests?status=Pending");
  const reload = () => { list.reload(); pending.reload(); };
  return (
    <>
      <h1>Data requests</h1>
      <p className="muted" style={{ marginTop: 0 }}>Answer within the due date. Approving an export opens a download for the person for 7 days. Approving a deletion erases their personal details and signs them out; programme records are kept without their name. Corrections are made in Agents, then marked done here.</p>
      <Tabs tabs={[["Pending", "Waiting", pending.data?.length], ["Completed", "Completed"], ["Rejected", "Rejected"], ["consent", "Privacy notice and terms"]]} value={tab} onChange={setTab} />
      {tab === "consent" && <ConsentPublisher />}
      {tab !== "consent" && <>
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
      </>}
    </>
  );
}

/**
 * Publishes a new version of the privacy notice, programme terms or a purpose consent. Everyone is asked to accept a new required version
 * at their next sign-in, and earlier acceptances stay on record.
 */
function ConsentPublisher() {
  const [f, setF] = useState({ documentKey: "privacy_notice", kind: "PrivacyNotice", isRequired: true, enTitle: "", enBody: "", hiTitle: "", hiBody: "" });
  const [err, setErr] = useState<unknown>(null);
  const [done, setDone] = useState<number | null>(null);
  const current = useAdminLoad<{ documentKey: string; version: number; title: string; isRequired: boolean }[]>("/v1/consents/current?locale=en");
  const publish = async () => {
    setErr(null); setDone(null);
    const translations = [{ locale: "en", title: f.enTitle, body: f.enBody }, ...(f.hiTitle && f.hiBody ? [{ locale: "hi", title: f.hiTitle, body: f.hiBody }] : [])];
    try { const r = await api<{ version: number }>("/v1/admin/consent-documents", { method: "POST", json: { documentKey: f.documentKey, kind: f.kind, isRequired: f.isRequired, translations } }); setDone(r.version); current.reload(); } catch (e) { setErr(e); }
  };
  return (
    <div className="stack" style={{ maxWidth: 820 }}>
      {current.data && <div className="muted">In force: {current.data.map((d) => `${d.title} v${d.version}${d.isRequired ? "" : " (optional)"}`).join(" · ") || "none"}</div>}
      <div className="grid-2">
        <label>Document<select value={f.documentKey} onChange={(e) => setF({ ...f, documentKey: e.target.value, kind: e.target.value === "privacy_notice" ? "PrivacyNotice" : e.target.value === "programme_terms" ? "ProgrammeTerms" : "Purpose" })}>
          <option value="privacy_notice">Privacy notice</option><option value="programme_terms">Programme terms</option><option value="whatsapp_messages">WhatsApp messages (purpose)</option><option value="voice_processing">Voice notes (purpose)</option>
        </select></label>
        <label className="row" style={{ alignSelf: "end" }}><input type="checkbox" checked={f.isRequired} onChange={(e) => setF({ ...f, isRequired: e.target.checked })} /> Must accept to continue</label>
        <label>English title<input value={f.enTitle} onChange={(e) => setF({ ...f, enTitle: e.target.value })} /></label>
        <label>Hindi title<input value={f.hiTitle} onChange={(e) => setF({ ...f, hiTitle: e.target.value })} /></label>
      </div>
      <label>English text<textarea rows={8} value={f.enBody} onChange={(e) => setF({ ...f, enBody: e.target.value })} /></label>
      <label>Hindi text (optional; other languages fall back to English)<textarea rows={6} value={f.hiBody} onChange={(e) => setF({ ...f, hiBody: e.target.value })} /></label>
      <p className="muted" style={{ margin: 0 }}>Have the text reviewed by counsel before publishing. Publishing cannot be undone; publish a corrected version instead.</p>
      <ErrorBox error={err} />
      <div className="row"><button disabled={!f.enTitle.trim() || f.enBody.trim().length < 50} onClick={publish}>Publish new version</button>{done && <span className="muted">Published as version {done}.</span>}</div>
    </div>
  );
}
