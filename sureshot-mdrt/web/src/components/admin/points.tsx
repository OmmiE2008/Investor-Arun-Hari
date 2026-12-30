"use client";

import { useState } from "react";
import { AgentPicker, Picked } from "@/components/admin/messages";
import { Modal, Toggle, useAdminLoad } from "@/components/admin/kit";
import { Icon } from "@/components/icons";
import { ErrorBox } from "@/components/ui";
import { api } from "@/lib/api";

type Standing = { agentId: string; name: string; cohort?: string; level: string; earned: number; balance: number; thisWeek: number };
type Rule = { code: string; name: string; points: number; isActive: boolean };
type Item = { id: string; name: string; description: string; icon: string; cost: number; stock?: number | null; isActive: boolean; sortOrder: number };
const cap = (s: string) => s.charAt(0).toUpperCase() + s.slice(1);

/** Who has how many points, and a quick way to give a bonus. */
export function PointsTab() {
  const { data, error, reload } = useAdminLoad<Standing[]>("/v1/admin/points/standings");
  const [picked, setPicked] = useState<Picked[]>([]);
  const [points, setPoints] = useState(25);
  const [reason, setReason] = useState("");
  const [id, setId] = useState(() => crypto.randomUUID());
  const [busy, setBusy] = useState(false);
  const [err, setErr] = useState<unknown>(null);
  const [done, setDone] = useState<string | null>(null);
  const [find, setFind] = useState("");
  const [all, setAll] = useState(false);
  const rows = (data ?? []).filter((r) => r.name.toLowerCase().includes(find.trim().toLowerCase()));
  const give = async () => {
    setBusy(true); setErr(null); setDone(null);
    try {
      const r = await api<{ agents: number }>("/v1/admin/points/give", { method: "POST", json: { agentIds: picked.map((p) => p.id), points, reason, requestId: id } });
      setDone(`${points} points given to ${r.agents} ${r.agents === 1 ? "agent" : "agents"}.`); setPicked([]); setReason(""); setId(crypto.randomUUID()); reload();
    } catch (e) { setErr(e); } finally { setBusy(false); }
  };
  return <>
    <section className="card stack" style={{ maxWidth: 760, marginBottom: 16 }}>
      <strong>Give bonus points</strong>
      <AgentPicker value={picked} onChange={setPicked} />
      <div className="row">{[10, 25, 50, 100].map((n) => <button key={n} type="button" aria-pressed={points === n} className={`chip-btn ${points === n ? "on" : ""}`} onClick={() => setPoints(n)}>+{n}</button>)}
        {["Great effort", "Helped a teammate", "Best question today"].map((r) => <button key={r} type="button" aria-pressed={reason === r} className={`chip-btn ${reason === r ? "on" : ""}`} onClick={() => setReason(r)}>{r}</button>)}</div>
      <label>What it is for (the agent sees this)<input maxLength={200} value={reason} onChange={(e) => setReason(e.target.value)} /></label>
      <ErrorBox error={err} />{done && <div className="alert ok" role="status">{done}</div>}
      <div><button type="button" disabled={busy || picked.length === 0 || reason.trim().length < 3} onClick={give}>Give {points} points{picked.length > 1 ? ` to ${picked.length} agents` : ""}</button></div>
    </section>
    <ErrorBox error={error} />
    <input value={find} aria-label="Find in this list" placeholder="Find in this list" style={{ maxWidth: 320, marginBottom: 10 }} onChange={(e) => setFind(e.target.value)} />
    <table><thead><tr><th>Agent</th><th>Level</th><th>This week</th><th>To spend</th><th>All time</th><th /></tr></thead>
      <tbody>{(all ? rows : rows.slice(0, 20)).map((r) => <tr key={r.agentId}><td><strong>{r.name}</strong><div className="muted">{r.cohort}</div></td><td>{cap(r.level)}</td><td>{r.thisWeek}</td><td>{r.balance}</td><td>{r.earned}</td>
        <td><button type="button" className="secondary small" onClick={() => { if (!picked.some((p) => p.id === r.agentId)) setPicked([...picked, { id: r.agentId, fullName: r.name }]); window.scrollTo({ top: 0, behavior: "smooth" }); }}>Give points</button></td></tr>)}</tbody></table>
    {data && rows.length === 0 && <p className="muted">No agents here.</p>}
    {!all && rows.length > 20 && <button type="button" className="secondary" onClick={() => setAll(true)}>Show all {rows.length}</button>}
  </>;
}

const ICONS = ["trophy", "sparkle", "megaphone", "chat", "book", "users", "video", "rupee"];
/** What agents can get for points, and how they earn them. */
export function ShopTab() {
  const shop = useAdminLoad<Item[]>("/v1/admin/points/shop");
  const rules = useAdminLoad<Rule[]>("/v1/admin/points/rules");
  const [edit, setEdit] = useState<Partial<Item> | null>(null);
  const [draft, setDraft] = useState<Record<string, string>>({});
  const [busy, setBusy] = useState(false);
  const [err, setErr] = useState<unknown>(null);
  const saveItem = async (i: Partial<Item>) => {
    setBusy(true); setErr(null);
    try {
      await api(`/v1/admin/points/shop${i.id ? `/${i.id}` : ""}`, { method: i.id ? "PUT" : "POST", json: { name: i.name, description: i.description ?? "", icon: i.icon ?? "trophy", cost: i.cost, stock: i.stock ?? null, isActive: i.isActive ?? true, sortOrder: i.sortOrder ?? shop.data?.length ?? 0 } });
      setEdit(null); shop.reload();
    } catch (e) { setErr(e); } finally { setBusy(false); }
  };
  const saveRule = async (r: Rule, change: Partial<Rule>) => {
    setErr(null);
    try { await api(`/v1/admin/points/rules/${r.code}`, { method: "PUT", json: { points: r.points, isActive: r.isActive, ...change } }); setDraft((d) => { const n = { ...d }; delete n[r.code]; return n; }); rules.reload(); } catch (e) { setErr(e); }
  };
  return <>
    {!edit && <ErrorBox error={err || shop.error || rules.error} />}
    <div className="toolbar"><h2 style={{ margin: 0 }}>Rewards agents can get</h2><span className="spacer" /><button type="button" onClick={() => { setErr(null); setEdit({ icon: "trophy", isActive: true }); }}>Add a reward</button></div>
    <table><thead><tr><th>Shown</th><th>Reward</th><th>Points</th><th>Left</th><th /></tr></thead>
      <tbody>{(shop.data ?? []).map((i) => <tr key={i.id}><td><Toggle on={i.isActive} label={`${i.name} shown`} disabled={busy} onChange={() => saveItem({ ...i, isActive: !i.isActive })} /></td>
        <td><strong>{i.name}</strong><div className="muted">{i.description}</div></td><td>{i.cost}</td><td>{i.stock ?? "No limit"}</td><td><button type="button" className="secondary small" onClick={() => { setErr(null); setEdit(i); }}>Change</button></td></tr>)}</tbody></table>
    <h2>How agents earn points</h2>
    <table><thead><tr><th>On</th><th>For</th><th>Points</th></tr></thead>
      <tbody>{(rules.data ?? []).map((r) => <tr key={r.code}><td><Toggle on={r.isActive} label={`${r.name} on`} onChange={() => saveRule(r, { isActive: !r.isActive })} /></td><td>{r.name}</td>
        <td><div className="row"><input type="number" min={0} aria-label={`Points for ${r.name}`} style={{ width: 90 }} value={draft[r.code] ?? r.points} onChange={(e) => setDraft({ ...draft, [r.code]: e.target.value })} />
          {draft[r.code] !== undefined && Number(draft[r.code]) !== r.points && <button type="button" className="small" onClick={() => saveRule(r, { points: Number(draft[r.code]) })}>Save</button>}</div></td></tr>)}</tbody></table>
    <p className="muted">A change counts from now on. Points already earned stay as they are.</p>
    {edit && (
      <Modal title={edit.id ? "Change reward" : "Add a reward"} onClose={() => setEdit(null)}>
        <label>Name<input value={edit.name ?? ""} onChange={(e) => setEdit({ ...edit, name: e.target.value })} /></label>
        <label>What the agent gets<input value={edit.description ?? ""} onChange={(e) => setEdit({ ...edit, description: e.target.value })} /></label>
        <div className="grid-2"><label>Points it costs<input type="number" min={1} value={edit.cost ?? ""} onChange={(e) => setEdit({ ...edit, cost: Number(e.target.value) || undefined })} /></label>
          <label>How many you have<input type="number" min={0} placeholder="No limit" value={edit.stock ?? ""} onChange={(e) => setEdit({ ...edit, stock: e.target.value === "" ? null : Number(e.target.value) })} /></label></div>
        <div className="row" role="group" aria-label="Picture">{ICONS.map((n) => <button key={n} type="button" aria-label={n} aria-pressed={edit.icon === n} className={`chip-btn ${edit.icon === n ? "on" : ""}`} onClick={() => setEdit({ ...edit, icon: n })}><Icon name={n} size={20} /></button>)}</div>
        <ErrorBox error={err} />
        <div className="row"><button type="button" disabled={busy || !edit.name?.trim() || !edit.cost} onClick={() => saveItem(edit)}>Save</button><button type="button" className="secondary" onClick={() => setEdit(null)}>Cancel</button></div>
      </Modal>
    )}
  </>;
}

const KINDS: [string, string][] = [["Recognition", "Recognition"], ["Achievement", "Achievement"], ["Consistency", "Consistency"], ["Learning", "Learning"], ["Improvement", "Improvement"], ["Competition", "Competition"], ["BusinessMilestone", "Business milestone"]];
export function ProposeReward({ onClose, onSaved }: { onClose: () => void; onSaved: () => void }) {
  const [who, setWho] = useState<Picked[]>([]);
  const [f, setF] = useState({ kind: "Recognition", title: "", description: "", value: "", evidence: "" });
  const [busy, setBusy] = useState(false);
  const [err, setErr] = useState<unknown>(null);
  return (
    <Modal title="Propose a reward" onClose={onClose}>
      <p className="muted" style={{ margin: 0 }}>A second person approves it before it is given.</p>
      <AgentPicker value={who} onChange={(v) => setWho(v.slice(-1))} />
      <label>Reward<input value={f.title} onChange={(e) => setF({ ...f, title: e.target.value })} /></label>
      <div className="grid-2"><label>Kind<select value={f.kind} onChange={(e) => setF({ ...f, kind: e.target.value })}>{KINDS.map(([v, l]) => <option key={v} value={v}>{l}</option>)}</select></label>
        <label>Value in ₹ (optional)<input type="number" min={0} value={f.value} onChange={(e) => setF({ ...f, value: e.target.value })} /></label></div>
      <label>Why they earned it<input value={f.evidence} onChange={(e) => setF({ ...f, evidence: e.target.value })} /></label>
      <ErrorBox error={err} />
      <div className="row"><button type="button" disabled={busy || !who.length || !f.title.trim() || !f.evidence.trim()} onClick={async () => {
        setBusy(true); setErr(null);
        try { await api("/v1/admin/rewards", { method: "POST", json: { agentId: who[0].id, kind: f.kind, title: f.title, description: f.description || null, value: f.value ? Number(f.value) : null, evidence: f.evidence } }); onSaved(); onClose(); } catch (e) { setErr(e); } finally { setBusy(false); }
      }}>Send for approval</button><button type="button" className="secondary" onClick={onClose}>Cancel</button></div>
    </Modal>
  );
}

export type Badge = { id: string; code: string; name: string; description: string; kind: string; criterion: string; threshold: number; icon: string; proposeReward: boolean; isActive: boolean; sortOrder: number };
export const EARNED_WHEN: Record<string, string> = { ReportingStreak: "Days reported in a row", LessonsCompleted: "Lessons finished", VerifiedPolicies: "Verified policies", VerifiedPremium: "Verified premium (₹)", DisciplineAtLeast: "Discipline score", WebinarsAttended: "Live sessions attended", ImprovementPoints: "Improvement in points", AssessmentSubmitted: "Assessment sent in" };
export function BadgeForm({ item, onClose, onSaved, next }: { item: Badge | null; next: number; onClose: () => void; onSaved: () => void }) {
  const [f, setF] = useState({ name: item?.name ?? "", description: item?.description ?? "", kind: item?.kind ?? "Achievement", criterion: item?.criterion ?? "ReportingStreak", threshold: item?.threshold?.toString() ?? "", icon: item?.icon ?? "medal", proposeReward: item?.proposeReward ?? false, isActive: item?.isActive ?? true });
  const [busy, setBusy] = useState(false);
  const [err, setErr] = useState<unknown>(null);
  return (
    <Modal title={item ? "Change badge" : "Add a badge"} onClose={onClose}>
      <label>Name<input value={f.name} onChange={(e) => setF({ ...f, name: e.target.value })} /></label>
      <label>What the agent reads<input value={f.description} onChange={(e) => setF({ ...f, description: e.target.value })} /></label>
      <div className="grid-2"><label>Earned for<select value={f.criterion} onChange={(e) => setF({ ...f, criterion: e.target.value })}>{Object.entries(EARNED_WHEN).map(([v, l]) => <option key={v} value={v}>{l}</option>)}</select></label>
        <label>At least<input type="number" min={1} value={f.threshold} onChange={(e) => setF({ ...f, threshold: e.target.value })} /></label></div>
      <label className="row"><input type="checkbox" checked={f.proposeReward} onChange={(e) => setF({ ...f, proposeReward: e.target.checked })} />Also propose a reward when it is earned</label>
      <label className="row"><input type="checkbox" checked={f.isActive} onChange={(e) => setF({ ...f, isActive: e.target.checked })} />Agents can earn it</label>
      <ErrorBox error={err} />
      <div className="row"><button type="button" disabled={busy || !f.name.trim() || !f.description.trim() || !(Number(f.threshold) > 0)} onClick={async () => {
        setBusy(true); setErr(null);
        const code = item?.code ?? `${f.name.toLowerCase().replace(/[^a-z0-9]+/g, "_").slice(0, 40)}_${Date.now().toString(36)}`;
        try { await api(`/v1/admin/achievements${item ? `/${item.id}` : ""}`, { method: item ? "PUT" : "POST", json: { ...f, code, threshold: Number(f.threshold), sortOrder: item?.sortOrder ?? next } }); onSaved(); onClose(); } catch (e) { setErr(e); } finally { setBusy(false); }
      }}>Save</button><button type="button" className="secondary" onClick={onClose}>Cancel</button></div>
    </Modal>
  );
}
