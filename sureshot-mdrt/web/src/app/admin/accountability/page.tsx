"use client";

import { useState } from "react";
import { ErrorBox } from "@/components/ui";
import { api } from "@/lib/api";
import { day, inr, Tabs, useAdminLoad, when } from "@/components/admin/kit";

type Policy = { id: string; code: string; version: number; name: string; trigger: string; consequence: "NonMonetary" | "Monetary"; amount?: number; legallyReviewed: boolean; isActive: boolean; publishedAt?: string };
type Case = { id: string; number: string; agentName: string; policy: Policy; status: string; summary: string; raisedAt: string; noticeText?: string; responseDueAt?: string;
  agentResponse?: string; appealText?: string; proposedAction?: string; proposedAmount?: number; decisionReason?: string; nextSteps: string[];
  history: { at: string; actor: string; to: string; note?: string }[] };

/** Accountability: published policies and the case workflow (flag, review, notice, response, decision, appeal). Money penalties need a legally reviewed policy. */
export default function AccountabilityPage() {
  const [tab, setTab] = useState("cases");
  const cases = useAdminLoad<Case[]>("/v1/admin/accountability/cases");
  const policies = useAdminLoad<Policy[]>("/v1/admin/accountability/policies");
  const [open, setOpen] = useState<string | null>(null);
  const one = useAdminLoad<Case>(open ? `/v1/admin/accountability/cases/${open}` : null);
  const [text, setText] = useState("");
  const [amount, setAmount] = useState("");
  const [err, setErr] = useState<unknown>(null);
  const act = async (path: string, json: unknown) => { setErr(null); try { await api(`/v1/admin/accountability/cases/${open}/${path}`, { method: "POST", json }); setText(""); setAmount(""); one.reload(); cases.reload(); } catch (e) { setErr(e); } };
  const c = one.data;
  const ledger = useAdminLoad<{ id: string; agentName: string; type: string; amount: number; reference: string; note?: string; effectiveFrom: string; postedAt: string }[]>(tab === "ledger" ? "/v1/admin/accountability/ledger" : null);
  const [evidence, setEvidence] = useState("");
  const [pnote, setPnote] = useState("");
  const policyAct = async (id: string, path: string, json: unknown) => { setErr(null); try { await api(`/v1/admin/accountability/policies/${id}/${path}`, { method: "POST", json }); policies.reload(); } catch (e) { setErr(e); } };
  return (
    <>
      <h1>Accountability</h1>
      <p className="muted" style={{ marginTop: 0 }}>Every step is recorded with who did it and why. The agent sees the notice, can respond and appeal, and the person who raised a case cannot decide it.</p>
      <Tabs tabs={[["cases", "Cases"], ["policies", "Policies"], ["ledger", "Penalty ledger"]]} value={tab} onChange={setTab} />
      <ErrorBox error={err || cases.error || policies.error || one.error} />
      {tab === "cases" && (
        <div className="row" style={{ alignItems: "flex-start", gap: 16 }}>
          <table style={{ flex: 1 }}><thead><tr><th>Case</th><th>Agent</th><th>Policy</th><th>Status</th><th>Raised</th></tr></thead>
            <tbody>{(cases.data ?? []).map((x) => <tr key={x.id} className="click" onClick={() => setOpen(x.id)}><td>{x.number}</td><td><strong>{x.agentName}</strong></td><td>{x.policy.name}</td><td>{x.status}</td><td>{when(x.raisedAt)}</td></tr>)}</tbody></table>
          {c && (
            <div className="card stack" style={{ width: 480, gap: 6 }}>
              <div className="row"><strong>{c.number} · {c.agentName}</strong><span className="spacer" /><button className="secondary small" onClick={() => setOpen(null)}>Close</button></div>
              <div><span className="badge Pending">{c.status}</span> {c.policy.name} ({c.policy.consequence === "Monetary" ? "monetary" : "non-monetary"})</div>
              <div>{c.summary}</div>
              {c.noticeText && <div className="bubble"><strong>Notice:</strong> {c.noticeText}{c.responseDueAt ? ` (reply by ${day(c.responseDueAt)})` : ""}</div>}
              {c.agentResponse && <div className="bubble me"><strong>Agent:</strong> {c.agentResponse}</div>}
              {c.appealText && <div className="bubble me"><strong>Appeal:</strong> {c.appealText}</div>}
              {c.decisionReason && <div className="bubble"><strong>Decision:</strong> {c.decisionReason}</div>}
              {c.nextSteps.length > 0 && (
                <>
                  <textarea rows={3} placeholder="Note, notice text or decision reason" value={text} onChange={(e) => setText(e.target.value)} />
                  {c.policy.consequence === "Monetary" && <input type="number" placeholder="Amount (₹)" value={amount} onChange={(e) => setAmount(e.target.value)} />}
                  <div className="row" style={{ flexWrap: "wrap" }}>
                    {c.nextSteps.includes("UnderReview") && <button className="small" onClick={() => act("review", { note: text || null })}>Start review</button>}
                    {c.nextSteps.includes("NoticeIssued") && <button className="small" disabled={!text} onClick={() => act("notice", { noticeText: text, proposedAction: null, proposedAmount: amount ? Number(amount) : null })}>Issue notice</button>}
                    {c.nextSteps.includes("Upheld") && <button className="small" disabled={!text} onClick={() => act("decide", { uphold: true, reason: text, finalAction: null, finalAmount: amount ? Number(amount) : null })}>Uphold</button>}
                    {c.nextSteps.includes("Overturned") && <button className="secondary small" disabled={!text} onClick={() => act("decide", { uphold: false, reason: text })}>Overturn</button>}
                    {c.nextSteps.includes("Closed") && <button className="secondary small" onClick={() => act("close", { note: text || null })}>Close</button>}
                  </div>
                </>
              )}
              <div className="row"><input placeholder="Add evidence (description)" value={evidence} onChange={(e) => setEvidence(e.target.value)} style={{ flex: 1 }} />
                <button className="secondary small" disabled={evidence.trim().length < 5} onClick={() => { act("evidence", { description: evidence, fileId: null }); setEvidence(""); }}>Add</button></div>
              <strong>History</strong>
              {c.history.map((h, i) => <div key={i} className="muted" style={{ fontSize: "0.8rem" }}>{when(h.at)} · {h.actor} → {h.to}{h.note ? `: ${h.note}` : ""}</div>)}
            </div>
          )}
        </div>
      )}
      {tab === "policies" && (
        <>
        <input placeholder="Legal review note, or reason for activating / deactivating (recorded)" value={pnote} onChange={(e) => setPnote(e.target.value)} style={{ maxWidth: 520, marginBottom: 8 }} />
        <table><thead><tr><th>Policy</th><th>Trigger</th><th>Consequence</th><th>Legal review</th><th>Status</th><th /></tr></thead>
          <tbody>{(policies.data ?? []).map((p) => (
            <tr key={p.id}><td><strong>{p.name}</strong><div className="muted">{p.code} v{p.version}</div></td><td>{p.trigger}</td><td>{p.consequence === "Monetary" ? `Monetary${p.amount ? ` ${inr(p.amount)}` : ""}` : "Non-monetary"}</td>
              <td>{p.legallyReviewed ? "Reviewed" : <span className="badge Pending">Needed for money penalties</span>}</td><td>{p.publishedAt ? (p.isActive ? "Published" : "Inactive") : "Draft"}</td>
              <td><div className="row" style={{ flexWrap: "wrap" }}>
                {!p.publishedAt && <button className="small" onClick={async () => { setErr(null); try { await api(`/v1/admin/accountability/policies/${p.id}/publish`, { method: "POST" }); policies.reload(); } catch (e) { setErr(e); } }}>Publish</button>}
                {!p.legallyReviewed && <button className="secondary small" disabled={pnote.trim().length < 5} onClick={() => { policyAct(p.id, "legal-review", { note: pnote }); setPnote(""); }}>Record legal review</button>}
                {p.publishedAt && <button className="secondary small" disabled={pnote.trim().length < 5} onClick={() => { policyAct(p.id, "active", { active: !p.isActive, reason: pnote }); setPnote(""); }}>{p.isActive ? "Deactivate" : "Activate"}</button>}
              </div></td></tr>
          ))}</tbody></table>
        </>
      )}
      {tab === "ledger" && (
        <>
          <p className="muted" style={{ marginTop: 0 }}>Every charge, reversal and settlement from decided cases. Entries are never edited; a correction is a new reversal line.</p>
          <ErrorBox error={ledger.error} />
          <table><thead><tr><th>Agent</th><th>Type</th><th>Amount</th><th>Reference</th><th>Effective</th><th>Posted</th></tr></thead>
            <tbody>{(ledger.data ?? []).map((l) => <tr key={l.id}><td>{l.agentName}</td><td>{l.type}</td><td>{inr(l.amount)}</td><td>{l.reference}{l.note ? <div className="muted">{l.note}</div> : null}</td><td>{day(l.effectiveFrom)}</td><td>{when(l.postedAt)}</td></tr>)}</tbody></table>
          {ledger.data?.length === 0 && <p className="muted">No entries.</p>}
        </>
      )}
    </>
  );
}
