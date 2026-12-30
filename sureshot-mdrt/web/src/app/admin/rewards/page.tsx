"use client";

import { useState } from "react";
import { ErrorBox } from "@/components/ui";
import { api } from "@/lib/api";
import { Clear, Decide, inr, Tabs, useAdminLoad, when, words } from "@/components/admin/kit";
import { Badge, BadgeForm, EARNED_WHEN, PointsTab, ProposeReward, ShopTab } from "@/components/admin/points";

type Reward = { id: string; agentName: string; kind: string; title: string; description?: string; value?: number; evidence?: string; status: string; proposedAt: string; decisionNote?: string };
const EMPTY: Record<string, string> = { Proposed: "Nothing is waiting for approval.", Approved: "Every approved reward has been given.", Fulfilled: "No rewards given yet." };

/** Rewards: a proposed reward is approved by a second person and then given with a note. Points, the reward list and badges live here too. */
export default function RewardsPage() {
  const [tab, setTab] = useState("Proposed");
  const isList = tab in EMPTY;
  const rewards = useAdminLoad<Reward[]>(isList ? `/v1/admin/rewards?status=${tab}` : null);
  const badges = useAdminLoad<Badge[]>(tab === "badges" ? "/v1/admin/achievements" : null);
  const ledger = useAdminLoad<{ id: string; agentName: string; type: string; amount: number; reference: string; effectiveFrom: string; postedAt: string }[]>(tab === "ledger" ? "/v1/admin/rewards/ledger" : null);
  const [notes, setNotes] = useState<Record<string, string>>({});
  const [err, setErr] = useState<unknown>(null);
  const [done, setDone] = useState<string | null>(null);
  const [propose, setPropose] = useState(false);
  const [badge, setBadge] = useState<{ item: Badge | null } | null>(null);
  const go = (t: string) => { setErr(null); setDone(null); setTab(t); };
  return (
    <>
      <h1>Rewards</h1>
      <Tabs tabs={[["Proposed", "To approve"], ["Approved", "To give"], ["points", "Points"], ["shop", "Reward list"], ["badges", "Badges"], ["Fulfilled", "Given"], ["ledger", "Money record"]]} value={tab} onChange={go} />
      <ErrorBox error={err || rewards.error || badges.error || ledger.error} />
      {done && <div className="alert ok" role="status" style={{ marginBottom: 10 }}>{done}</div>}
      {tab === "points" && <PointsTab />}
      {tab === "shop" && <ShopTab />}
      {tab === "ledger" && (ledger.data?.length === 0 ? <Clear>No reward money has been recorded yet.</Clear> :
        <table><thead><tr><th>Agent</th><th>Type</th><th>Amount</th><th>Reference</th><th>Effective</th><th>Posted</th></tr></thead>
          <tbody>{(ledger.data ?? []).map((l) => <tr key={l.id}><td>{l.agentName}</td><td>{l.type}</td><td>{inr(l.amount)}</td><td>{l.reference}</td><td>{l.effectiveFrom}</td><td>{when(l.postedAt)}</td></tr>)}</tbody></table>
      )}
      {isList && <>
        {tab === "Proposed" && <div className="toolbar"><button type="button" onClick={() => setPropose(true)}>Propose a reward</button></div>}
        {rewards.data?.length === 0 ? <Clear>{EMPTY[tab]}</Clear> : (
          <table><thead><tr><th>Agent</th><th>Reward</th><th>Kind</th><th>Value</th><th>Reason</th><th>Proposed</th><th /></tr></thead>
            <tbody>{(rewards.data ?? []).map((r) => (
              <tr key={r.id}><td><strong>{r.agentName}</strong></td><td>{r.title}<div className="muted">{r.description}</div></td><td className="m-hide">{r.kind.replace(/([a-z])([A-Z])/g, "$1 $2")}</td><td className={r.value != null ? "" : "m-hide"}>{r.value != null ? inr(r.value) : "–"}</td>
                <td className="muted">{r.evidence}</td><td>{when(r.proposedAt)}</td>
                <td>{tab === "Proposed" ? (
                  <Decide onApprove={(n) => api(`/v1/admin/rewards/${r.id}/decide`, { method: "POST", json: { approve: true, note: n } }).then(rewards.reload)}
                    onReject={(n) => api(`/v1/admin/rewards/${r.id}/decide`, { method: "POST", json: { approve: false, note: n } }).then(rewards.reload)} />
                ) : tab === "Approved" ? (
                  <div className="row"><input placeholder="How it was given" aria-label={`How ${r.title} was given to ${r.agentName}`} value={notes[r.id] ?? ""} onChange={(e) => setNotes({ ...notes, [r.id]: e.target.value })} />
                    <button className="small" disabled={!notes[r.id]?.trim()} onClick={async () => { setErr(null); try { await api(`/v1/admin/rewards/${r.id}/fulfil`, { method: "POST", json: { note: notes[r.id] } }); setDone(`${r.title} given to ${r.agentName}. They have been told.`); rewards.reload(); } catch (e) { setErr(e); } }}>Given</button></div>
                ) : <span className="muted">{r.decisionNote}</span>}</td></tr>
            ))}</tbody></table>
        )}
      </>}
      {tab === "badges" && (
        <>
          <div className="toolbar"><button type="button" onClick={() => setBadge({ item: null })}>Add a badge</button>
            <button type="button" className="secondary" onClick={async () => { setErr(null); setDone(null); try { const r = await api<{ awarded: number }>("/v1/admin/achievements/evaluate", { method: "POST" }); setDone(r.awarded ? `${r.awarded} new badges given.` : "Checked. Nobody has earned a new badge since the last check."); badges.reload(); } catch (e) { setErr(e); } }}>Check for new badges now</button></div>
          <p className="muted" style={{ marginTop: 0 }}>Badges are also given by themselves when an agent reports and every night.</p>
          <table><thead><tr><th>Badge</th><th>Kind</th><th>Earned when</th><th /></tr></thead>
            <tbody>{(badges.data ?? []).map((b) => <tr key={b.id}><td><strong>{b.name}</strong><div className="muted">{b.description}</div></td><td className="m-hide">{words(b.kind)}</td><td>{EARNED_WHEN[b.criterion] ?? b.criterion}: {b.threshold.toLocaleString("en-IN")} or more{b.isActive ? "" : " (off)"}</td><td><button type="button" className="secondary small" onClick={() => setBadge({ item: b })}>Change</button></td></tr>)}</tbody></table>
        </>
      )}
      {propose && <ProposeReward onClose={() => setPropose(false)} onSaved={() => { setDone("Sent for approval."); rewards.reload(); }} />}
      {badge && <BadgeForm item={badge.item} next={badges.data?.length ?? 0} onClose={() => setBadge(null)} onSaved={() => badges.reload()} />}
    </>
  );
}
