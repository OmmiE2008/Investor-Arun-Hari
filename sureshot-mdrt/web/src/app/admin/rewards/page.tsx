"use client";

import { useState } from "react";
import { ErrorBox } from "@/components/ui";
import { api } from "@/lib/api";
import { Decide, inr, Tabs, useAdminLoad, when } from "@/components/admin/kit";

type Reward = { id: string; agentName: string; kind: string; title: string; description?: string; value?: number; evidence?: string; status: string; proposedAt: string; decisionNote?: string };
type Achievement = { id: string; code: string; name: string; description: string; kind: string; criterion: string; threshold: number; isActive?: boolean };

/** Rewards and achievements: proposed rewards are approved by a second person, then fulfilled with a note. Badges are awarded automatically each night. */
export default function RewardsPage() {
  const [tab, setTab] = useState("Proposed");
  const rewards = useAdminLoad<Reward[]>(tab === "badges" || tab === "ledger" ? null : `/v1/admin/rewards?status=${tab}`);
  const badges = useAdminLoad<Achievement[]>(tab === "badges" ? "/v1/admin/achievements" : null);
  const ledger = useAdminLoad<{ id: string; agentName: string; type: string; amount: number; reference: string; effectiveFrom: string; postedAt: string }[]>(tab === "ledger" ? "/v1/admin/rewards/ledger" : null);
  const [note, setNote] = useState("");
  const [err, setErr] = useState<unknown>(null);
  return (
    <>
      <h1>Rewards</h1>
      <Tabs tabs={[["Proposed", "To approve"], ["Approved", "To fulfil"], ["Fulfilled", "Fulfilled"], ["badges", "Achievement badges"], ["ledger", "Reward ledger"]]} value={tab} onChange={setTab} />
      <ErrorBox error={err || rewards.error || badges.error} />
      {tab === "ledger" && (
        <table><thead><tr><th>Agent</th><th>Type</th><th>Amount</th><th>Reference</th><th>Effective</th><th>Posted</th></tr></thead>
          <tbody>{(ledger.data ?? []).map((l) => <tr key={l.id}><td>{l.agentName}</td><td>{l.type}</td><td>{inr(l.amount)}</td><td>{l.reference}</td><td>{l.effectiveFrom}</td><td>{when(l.postedAt)}</td></tr>)}</tbody></table>
      )}
      {tab !== "badges" && tab !== "ledger" && (
        <table><thead><tr><th>Agent</th><th>Reward</th><th>Kind</th><th>Value</th><th>Evidence</th><th>Proposed</th><th /></tr></thead>
          <tbody>{(rewards.data ?? []).map((r) => (
            <tr key={r.id}><td><strong>{r.agentName}</strong></td><td>{r.title}<div className="muted">{r.description}</div></td><td>{r.kind}</td><td>{r.value != null ? inr(r.value) : "–"}</td>
              <td className="muted">{r.evidence}</td><td>{when(r.proposedAt)}</td>
              <td>{tab === "Proposed" ? (
                <Decide onApprove={(n) => api(`/v1/admin/rewards/${r.id}/decide`, { method: "POST", json: { approve: true, note: n } }).then(rewards.reload)}
                  onReject={(n) => api(`/v1/admin/rewards/${r.id}/decide`, { method: "POST", json: { approve: false, note: n } }).then(rewards.reload)} />
              ) : tab === "Approved" ? (
                <div className="row"><input placeholder="How it was given" value={note} onChange={(e) => setNote(e.target.value)} />
                  <button className="small" disabled={!note} onClick={async () => { setErr(null); try { await api(`/v1/admin/rewards/${r.id}/fulfil`, { method: "POST", json: { note } }); setNote(""); rewards.reload(); } catch (e) { setErr(e); } }}>Fulfilled</button></div>
              ) : <span className="muted">{r.decisionNote}</span>}</td></tr>
          ))}</tbody></table>
      )}
      {tab === "badges" && (
        <>
          <button className="secondary small" onClick={async () => { setErr(null); try { await api("/v1/admin/achievements/evaluate", { method: "POST" }); badges.reload(); } catch (e) { setErr(e); } }}>Award badges now</button>
          <table><thead><tr><th>Badge</th><th>Kind</th><th>Earned when</th></tr></thead>
            <tbody>{(badges.data ?? []).map((b) => <tr key={b.id}><td><strong>{b.name}</strong><div className="muted">{b.description}</div></td><td>{b.kind}</td><td>{b.criterion} ≥ {b.threshold}</td></tr>)}</tbody></table>
        </>
      )}
    </>
  );
}
