"use client";

import { useState } from "react";
import { ErrorBox } from "@/components/ui";
import { api } from "@/lib/api";
import { CohortPicker, Decide, Tabs, useAdminLoad, when } from "@/components/admin/kit";

type Group = { id: string; cohortId?: string; name: string; description: string; kind: string; ruleLocale?: string; ruleMinYears?: number; ruleMaxYears?: number; ruleRegion?: string;
  hasRoom: boolean; pinnedMessage?: string; isActive: boolean; members: number };
type Msg = { id: string; groupName: string; author: string; body: string; createdAt: string };
const KINDS = ["Language", "Experience", "Geography", "Performance", "DevelopmentNeed", "Achievement", "Custom"];

/** Groups: language, experience, region and custom groups, filled by rules; group-room messages wait here for moderation. */
export default function GroupsPage() {
  const [tab, setTab] = useState("groups");
  const [cohort, setCohort] = useState("");
  const groups = useAdminLoad<Group[]>(`/v1/admin/groups${cohort ? `?cohortId=${cohort}` : ""}`);
  const queue = useAdminLoad<Msg[]>("/v1/admin/groups/messages");
  const [f, setF] = useState({ name: "", description: "", kind: "Language", ruleLocale: "", ruleMinYears: "", ruleMaxYears: "", ruleRegion: "", hasRoom: true });
  const [err, setErr] = useState<unknown>(null);
  const [open, setOpen] = useState<string | null>(null);
  return (
    <>
      <div className="row"><h1 style={{ margin: 0 }}>Groups</h1><span className="spacer" /><CohortPicker value={cohort} onChange={setCohort} /></div>
      <Tabs tabs={[["groups", "Groups"], ["queue", "Room messages to review", queue.data?.length], ["new", "New group"]]} value={tab} onChange={setTab} />
      <ErrorBox error={err || groups.error || queue.error} />
      {tab === "groups" && (
        <table><thead><tr><th>Group</th><th>Type</th><th>Rule</th><th>Members</th><th>Room</th><th>Active</th></tr></thead>
          <tbody>{(groups.data ?? []).map((g) => (
            <tr key={g.id} className="click" onClick={() => setOpen(open === g.id ? null : g.id)}><td><strong>{g.name}</strong><div className="muted">{g.description}</div></td><td>{g.kind}</td>
              <td className="muted">{[g.ruleLocale && `language ${g.ruleLocale}`, (g.ruleMinYears ?? g.ruleMaxYears) != null && `${g.ruleMinYears ?? 0}–${g.ruleMaxYears ?? "∞"} years`, g.ruleRegion].filter(Boolean).join(", ") || "manual"}</td>
              <td>{g.members}</td><td>{g.hasRoom ? "yes" : "no"}</td><td>{g.isActive ? "yes" : "no"}</td></tr>
          ))}</tbody></table>
      )}
      {tab === "groups" && open && <Members groupId={open} name={groups.data?.find((g) => g.id === open)?.name ?? ""} onChanged={groups.reload} />}
      {tab === "queue" && (
        <div style={{ maxWidth: 820 }}>
          {(queue.data ?? []).map((m) => (
            <div key={m.id} className="qrow stack" style={{ gap: 6 }}>
              <div className="meta"><strong>{m.author}</strong><span>{m.groupName}</span><span>{when(m.createdAt)}</span></div>
              <div>{m.body}</div>
              <Decide onApprove={(note) => api(`/v1/admin/groups/messages/${m.id}/moderate`, { method: "POST", json: { approve: true, note } }).then(queue.reload)}
                onReject={(note) => api(`/v1/admin/groups/messages/${m.id}/moderate`, { method: "POST", json: { approve: false, note } }).then(queue.reload)} />
            </div>
          ))}
          {queue.data?.length === 0 && <p className="muted">Nothing to review.</p>}
        </div>
      )}
      {tab === "new" && (
        <div className="card stack" style={{ maxWidth: 620 }}>
          <p className="muted" style={{ margin: 0 }}>Members are added automatically every night from the rule (language, years as an agent, region). Leave the rule empty to add people by hand.</p>
          <input placeholder="Name" value={f.name} onChange={(e) => setF({ ...f, name: e.target.value })} />
          <input placeholder="Description" value={f.description} onChange={(e) => setF({ ...f, description: e.target.value })} />
          <div className="row" style={{ flexWrap: "wrap" }}>
            <select value={f.kind} onChange={(e) => setF({ ...f, kind: e.target.value })}>{KINDS.map((k) => <option key={k}>{k}</option>)}</select>
            <input placeholder="Language code (e.g. ta)" value={f.ruleLocale} onChange={(e) => setF({ ...f, ruleLocale: e.target.value })} style={{ width: 170 }} />
            <input type="number" placeholder="Min years" value={f.ruleMinYears} onChange={(e) => setF({ ...f, ruleMinYears: e.target.value })} style={{ width: 110 }} />
            <input type="number" placeholder="Max years" value={f.ruleMaxYears} onChange={(e) => setF({ ...f, ruleMaxYears: e.target.value })} style={{ width: 110 }} />
            <input placeholder="Region (state or city)" value={f.ruleRegion} onChange={(e) => setF({ ...f, ruleRegion: e.target.value })} />
          </div>
          <label className="row"><input type="checkbox" checked={f.hasRoom} onChange={(e) => setF({ ...f, hasRoom: e.target.checked })} />Moderated group room</label>
          <button disabled={!f.name} onClick={async () => {
            setErr(null);
            try {
              await api("/v1/admin/groups", { method: "POST", json: { cohortId: cohort || null, name: f.name, description: f.description, kind: f.kind, ruleLocale: f.ruleLocale || null,
                ruleMinYears: f.ruleMinYears ? Number(f.ruleMinYears) : null, ruleMaxYears: f.ruleMaxYears ? Number(f.ruleMaxYears) : null, ruleRegion: f.ruleRegion || null, hasRoom: f.hasRoom, isActive: true } });
              setTab("groups"); groups.reload();
            } catch (e) { setErr(e); }
          }}>Create group</button>
        </div>
      )}
    </>
  );
}

type Member = { userId: string; name: string; locale: string; yearsAsAgent?: number; city?: string; state?: string; isModerator: boolean };

/** Members of one group: add by search, remove, and make someone a room moderator. Rule-based groups also refresh nightly. */
function Members({ groupId, name, onChanged }: { groupId: string; name: string; onChanged: () => void }) {
  const { data, error, reload } = useAdminLoad<Member[]>(`/v1/admin/groups/${groupId}/members`);
  const [search, setSearch] = useState("");
  const hits = useAdminLoad<{ items: { id: string; fullName: string; mobile?: string }[] }>(search.length >= 2 ? `/v1/admin/agents?search=${encodeURIComponent(search)}&pageSize=8` : null);
  const [err, setErr] = useState<unknown>(null);
  const run = async (fn: () => Promise<unknown>) => { setErr(null); try { await fn(); reload(); onChanged(); } catch (e) { setErr(e); } };
  return (
    <div className="card stack" style={{ marginTop: 12, maxWidth: 820 }}>
      <strong>{name}: members</strong>
      <ErrorBox error={error || err} />
      <div className="row"><input placeholder="Add an agent by name or mobile" value={search} onChange={(e) => setSearch(e.target.value)} style={{ maxWidth: 320 }} /></div>
      <div className="row" style={{ flexWrap: "wrap" }}>{(hits.data?.items ?? []).filter((h) => !data?.some((m) => m.userId === h.id)).map((h) => (
        <button key={h.id} className="secondary small" onClick={() => run(() => api(`/v1/admin/groups/${groupId}/members`, { method: "POST", json: { userIds: [h.id], isModerator: false } }))}>+ {h.fullName}</button>
      ))}</div>
      <table><thead><tr><th>Name</th><th>Language</th><th>Years</th><th>Place</th><th>Moderator</th><th /></tr></thead>
        <tbody>{(data ?? []).map((m) => (
          <tr key={m.userId}><td>{m.name}</td><td>{m.locale}</td><td>{m.yearsAsAgent ?? "–"}</td><td>{[m.city, m.state].filter(Boolean).join(", ")}</td>
            <td><input type="checkbox" checked={m.isModerator} aria-label="Moderator" onChange={(e) => run(() => api(`/v1/admin/groups/${groupId}/members`, { method: "POST", json: { userIds: [m.userId], isModerator: e.target.checked } }))} /></td>
            <td><button className="secondary small" onClick={() => run(() => api(`/v1/admin/groups/${groupId}/members/${m.userId}`, { method: "DELETE" }))}>Remove</button></td></tr>
        ))}</tbody></table>
      {data?.length === 0 && <p className="muted">No members yet.</p>}
    </div>
  );
}
