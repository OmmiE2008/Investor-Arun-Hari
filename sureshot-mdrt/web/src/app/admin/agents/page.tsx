"use client";

import { FormEvent, useCallback, useEffect, useState } from "react";
import { ErrorBox, fieldErrors } from "@/components/ui";
import { api } from "@/lib/api";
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

  useEffect(() => { load(); }, [load]);
  useEffect(() => { if (can(me, "cohorts.view")) api<Cohort[]>("/v1/admin/cohorts").then(setCohorts).catch(() => undefined); }, [me]);

  async function act(agent: Agent, action: "suspend" | "activate" | "deactivate" | "reset" | "unlock") {
    const reason = window.prompt(`Reason to ${action} ${agent.fullName}:`);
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
      <div className="row"><h1>Agents</h1><span className="spacer" />{can(me, "users.create") && <button onClick={() => setShowCreate(!showCreate)}>Add agent</button>}</div>
      <ErrorBox error={error} />
      <CredentialsPanel creds={creds} onClose={() => setCreds([])} />
      {showCreate && <CreateAgent cohorts={cohorts} onCreated={(c) => { setCreds([c]); setShowCreate(false); load(); }} />}
      <form className="toolbar" onSubmit={(e) => { e.preventDefault(); setPage(1); load(); }}>
        <label>Search<input value={search} onChange={(e) => setSearch(e.target.value)} placeholder="Name, mobile, email or ID" /></label>
        <label>Status<select value={status} onChange={(e) => { setStatus(e.target.value); setPage(1); }}>
          <option value="">All</option>{["Invited", "Active", "Suspended", "Deactivated"].map((s) => <option key={s}>{s}</option>)}
        </select></label>
        {cohorts.length > 0 && <label>Cohort<select value={cohortId} onChange={(e) => { setCohortId(e.target.value); setPage(1); }}>
          <option value="">All</option>{cohorts.map((c) => <option key={c.id} value={c.id}>{c.name}</option>)}
        </select></label>}
        <button className="secondary">Search</button>
      </form>
      <p className="muted">{total} agents · click a row for the full Agent 360 view</p>
      {open && <Agent360Drawer agentId={open} onClose={() => setOpen(null)} />}
      <table>
        <thead><tr><th>Name</th><th>Sign-in</th><th>Cohort</th><th>Status</th><th>Language</th><th>Last sign-in</th>{manage && <th>Actions</th>}</tr></thead>
        <tbody>
          {items.map((a) => (
            <tr key={a.id} className="click" onClick={() => setOpen(a.id)}>
              <td><strong>{a.fullName}</strong></td>
              <td>{a.mobile ?? a.email ?? a.loginId}</td>
              <td>{a.cohortName}</td>
              <td><span className={`badge ${a.status}`}>{a.status}</span>{a.locked && <> <span className="badge Suspended">Locked</span></>}</td>
              <td>{a.locale}</td>
              <td>{a.lastLoginAt ? new Date(a.lastLoginAt).toLocaleString("en-IN") : "Never"}</td>
              {manage && (
                <td className="row" onClick={(e) => e.stopPropagation()}>
                  {a.status !== "Deactivated" && <button className="secondary small" onClick={() => act(a, "reset")}>Reset password</button>}
                  {a.locked && <button className="secondary small" onClick={() => act(a, "unlock")}>Unlock</button>}
                  {(a.status === "Active" || a.status === "Invited") && <button className="secondary small" onClick={() => act(a, "suspend")}>Suspend</button>}
                  {a.status === "Suspended" && <button className="secondary small" onClick={() => act(a, "activate")}>Reactivate</button>}
                  {a.status !== "Deactivated" && <button className="secondary small" onClick={() => act(a, "deactivate")}>Deactivate</button>}
                </td>
              )}
            </tr>
          ))}
        </tbody>
      </table>
      <div className="row" style={{ marginTop: 12 }}>
        <button className="secondary small" disabled={page === 1} onClick={() => setPage(page - 1)}>Previous</button>
        <span className="muted">Page {page}</span>
        <button className="secondary small" disabled={page * 50 >= total} onClick={() => setPage(page + 1)}>Next</button>
      </div>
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
    <form className="card stack" onSubmit={submit} style={{ marginBottom: 16 }}>
      <strong>New agent</strong>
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
      <div><button>Create and issue temporary password</button></div>
    </form>
  );
}
