"use client";

import { FormEvent, useCallback, useEffect, useState } from "react";
import { ErrorBox, fieldErrors } from "@/components/ui";
import { api } from "@/lib/api";
import { Icon } from "@/components/icons";
import { Modal, Pager, useAsk, when } from "@/components/admin/kit";
import { can, useAdminMe } from "@/components/admin/context";
import { Credential, CredentialsPanel } from "@/components/admin/credentials";
import { Agent360Drawer } from "@/components/admin/agent360";

type Agent = { id: string; fullName: string; mobile?: string; email?: string; loginId?: string; status: string; locale: string; cohortName?: string; lastLoginAt?: string; locked: boolean };
type Cohort = { id: string; name: string; code: string };

export default function AgentsPage() {
  const me = useAdminMe();
  const [items, setItems] = useState<Agent[]>([]);
  const [total, setTotal] = useState(0);
  const [search, setSearch] = useState("");
  const [status, setStatus] = useState("");
  const [cohortId, setCohortId] = useState("");
  const [page, setPage] = useState(1);
  const [cohorts, setCohorts] = useState<Cohort[]>([]);
  const [error, setError] = useState<unknown>(null);
  const [creds, setCreds] = useState<Credential[]>([]);
  const [showCreate, setShowCreate] = useState(false);
  const [open, setOpen] = useState<string | null>(null);
  const [menu, setMenu] = useState<string | null>(null);
  const [ask, dialog] = useAsk();
  const manage = can(me, "users.manage");

  const load = useCallback(async () => {
    const q = new URLSearchParams({ page: String(page), pageSize: "50" });
    if (search) q.set("search", search);
    if (status) q.set("status", status);
    if (cohortId) q.set("cohortId", cohortId);
    try {
      const r = await api<{ items: Agent[]; total: number }>(`/v1/admin/agents?${q}`);
      setItems(r.items);
      setTotal(r.total);
    } catch (e) {
      setError(e);
    }
  }, [page, search, status, cohortId]);

  // Results follow the typing after a short pause, so there is no search button to press.
  useEffect(() => { const wait = setTimeout(load, 250); return () => clearTimeout(wait); }, [load]);
  useEffect(() => {
    if (!menu) return;
    const shut = () => setMenu(null);
    window.addEventListener("click", shut);
    return () => window.removeEventListener("click", shut);
  }, [menu]);
  useEffect(() => { if (can(me, "cohorts.view")) api<Cohort[]>("/v1/admin/cohorts").then(setCohorts).catch(() => undefined); }, [me]);

  async function act(agent: Agent, action: "suspend" | "activate" | "deactivate" | "reset" | "unlock") {
    const a = { reset: ["Give", "a new password", "New password", ["Forgot password", "New phone"]], unlock: ["Unlock", "", "Unlock", ["Too many wrong passwords"]], suspend: ["Suspend", "", "Suspend", ["Fee not paid", "Asked for a break"]],
      activate: ["Reactivate", "", "Reactivate", ["Fee paid", "Back from a break"]], deactivate: ["Deactivate", "", "Deactivate", ["Left the programme", "Duplicate account"]] }[action] as [string, string, string, string[]];
    const reason = await ask({ title: `${a[0]} ${agent.fullName} ${a[1]}`.trim(), confirm: a[2], quick: a[3],
      hint: action === "suspend" || action === "deactivate" ? "They are signed out and cannot sign in." : undefined });
    if (!reason) return;
    setError(null);
    try {
      if (action === "reset") setCreds([await api<Credential>(`/v1/admin/users/${agent.id}/reset-password`, { method: "POST", json: { reason } })]);
      else if (action === "unlock") await api(`/v1/admin/users/${agent.id}/unlock`, { method: "POST", json: { reason } });
      else await api(`/v1/admin/users/${agent.id}/status`, { method: "PATCH", json: { status: { suspend: "Suspended", activate: "Active", deactivate: "Deactivated" }[action], reason } });
      await load();
    } catch (e) {
      setError(e);
    }
  }

  return (
    <>
      <div className="row"><h1>Agents</h1><span className="spacer" />{can(me, "users.create") && <button onClick={() => setShowCreate(true)}>Add agent</button>}</div>
      <ErrorBox error={error} />
      <CredentialsPanel creds={creds} onClose={() => setCreds([])} />
      {showCreate && <Modal wide title="New agent" onClose={() => setShowCreate(false)}><CreateAgent cohorts={cohorts} onCreated={(c) => { setCreds([c]); setShowCreate(false); load(); }} /></Modal>}
      {dialog}
      <div className="toolbar">
        <input type="search" value={search} onChange={(e) => { setSearch(e.target.value); setPage(1); }} placeholder="Name, mobile, email or ID" aria-label="Find an agent" />
        <select value={status} aria-label="Status" onChange={(e) => { setStatus(e.target.value); setPage(1); }}>
          <option value="">Any status</option>{["Invited", "Active", "Suspended", "Deactivated"].map((s) => <option key={s}>{s}</option>)}
        </select>
        {cohorts.length > 1 && <select value={cohortId} aria-label="Cohort" onChange={(e) => { setCohortId(e.target.value); setPage(1); }}>
          <option value="">All cohorts</option>{cohorts.map((c) => <option key={c.id} value={c.id}>{c.name}</option>)}
        </select>}
      </div>
      <p className="muted" style={{ margin: "0 0 8px" }}>{total} {total === 1 ? "agent" : "agents"}</p>
      {open && <Agent360Drawer agentId={open} onClose={() => setOpen(null)} />}
      <table>
        <thead><tr><th>Name</th><th>Sign-in</th><th>Cohort</th><th>Status</th><th>Last sign-in</th>{manage && <th />}</tr></thead>
        <tbody>
          {items.map((a) => (
            <tr key={a.id} className="click" onClick={() => setOpen(a.id)}>
              <td><strong>{a.fullName}</strong></td>
              <td>{a.mobile ?? a.email ?? a.loginId}</td>
              <td>{a.cohortName}</td>
              <td><span className={`badge ${a.status}`}>{a.status}</span>{a.locked && <> <span className="badge Suspended">Locked</span></>}</td>
              
              <td className="m-hide">{a.lastLoginAt ? when(a.lastLoginAt) : "Never"}</td>
              {manage && (
                <td className="corner" onClick={(e) => e.stopPropagation()} style={{ width: 60 }}>
                  {a.status !== "Deactivated" && <div className="rowmenu">
                    <button className="secondary small" aria-label={`Actions for ${a.fullName}`} aria-expanded={menu === a.id} onClick={(e) => { e.stopPropagation(); setMenu(menu === a.id ? null : a.id); }}><Icon name="dots" size={18} /></button>
                    {menu === a.id && <div>
                      <button onClick={() => act(a, "reset")}>New password</button>
                      {a.locked && <button onClick={() => act(a, "unlock")}>Unlock</button>}
                      {(a.status === "Active" || a.status === "Invited") && <button onClick={() => act(a, "suspend")}>Suspend</button>}
                      {a.status === "Suspended" && <button onClick={() => act(a, "activate")}>Reactivate</button>}
                      <button onClick={() => act(a, "deactivate")}>Deactivate</button>
                    </div>}
                  </div>}
                </td>
              )}
            </tr>
          ))}
        </tbody>
      </table>
      <Pager page={page} pages={Math.ceil(total / 50)} onPage={setPage} />
    </>
  );
}

function CreateAgent({ cohorts, onCreated }: { cohorts: Cohort[]; onCreated: (c: Credential) => void }) {
  const [form, setForm] = useState({ fullName: "", mobile: "", email: "", loginId: "", cohortId: cohorts[0]?.id ?? "", city: "", agencyCode: "", locale: "en" });
  const [error, setError] = useState<unknown>(null);
  const errs = fieldErrors(error);
  const set = (k: keyof typeof form) => (e: React.ChangeEvent<HTMLInputElement | HTMLSelectElement>) => setForm({ ...form, [k]: e.target.value });

  async function submit(e: FormEvent) {
    e.preventDefault();
    setError(null);
    try {
      onCreated(await api<Credential>("/v1/admin/agents", { method: "POST", json: { ...form, email: form.email || null, loginId: form.loginId || null, mobile: form.mobile || null } }));
    } catch (err) {
      setError(err);
    }
  }

  return (
    <form className="stack" onSubmit={submit}>
      <ErrorBox error={error} />
      <div className="grid-2">
        <label>Full name<input required value={form.fullName} onChange={set("fullName")} />{errs.fullName && <span className="field-error">{errs.fullName}</span>}</label>
        <label>Mobile<input value={form.mobile} onChange={set("mobile")} />{errs.mobile && <span className="field-error">{errs.mobile}</span>}</label>
        <label>Email<input value={form.email} onChange={set("email")} />{errs.email && <span className="field-error">{errs.email}</span>}</label>
        <label>Login ID<input value={form.loginId} onChange={set("loginId")} />{errs.loginId && <span className="field-error">{errs.loginId}</span>}</label>
        <label>Cohort<select required value={form.cohortId} onChange={set("cohortId")}>{cohorts.map((c) => <option key={c.id} value={c.id}>{c.name}</option>)}</select></label>
        <label>City<input value={form.city} onChange={set("city")} /></label>
        <label>LIC agency code<input value={form.agencyCode} onChange={set("agencyCode")} /></label>
      </div>
      {errs.identifier && <span className="field-error">{errs.identifier}</span>}
      <div><button>Create account and password</button></div>
    </form>
  );
}
