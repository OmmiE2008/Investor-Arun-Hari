"use client";

import { FormEvent, useEffect, useState } from "react";
import { ErrorBox, fieldErrors } from "@/components/ui";
import { api } from "@/lib/api";
import { Credential, CredentialsPanel } from "@/components/admin/credentials";
import { Modal, Tabs, useAdminLoad, when } from "@/components/admin/kit";

type UserRole = { id: string; roleCode: string; roleName: string; scope: string; cohortId?: string };
type Staff = { id: string; name: string; email?: string; mobile?: string; status: string; mfaEnabled: boolean; lastLoginAt?: string; roles: UserRole[]; assignedAgents: number };
type AgentHit = { id: string; fullName: string; mobile?: string };

type Role = { id: string; code: string; name: string; description: string; requiresMfa: boolean; permissions: string[] };
type Cohort = { id: string; name: string };

export default function StaffPage() {
  const [roles, setRoles] = useState<Role[]>([]);
  const [cohorts, setCohorts] = useState<Cohort[]>([]);
  const [form, setForm] = useState({ fullName: "", email: "", mobile: "", loginId: "", roleCode: "admin", scope: "All", cohortId: "" });
  const [error, setError] = useState<unknown>(null);
  const [creds, setCreds] = useState<Credential[]>([]);
  const [tab, setTab] = useState("staff");
  const [adding, setAdding] = useState(false);
  const errs = fieldErrors(error);

  useEffect(() => {
    api<Role[]>("/v1/admin/roles").then(setRoles).catch(setError);
    api<Cohort[]>("/v1/admin/cohorts").then(setCohorts).catch(() => undefined);
  }, []);

  const set = (k: keyof typeof form) => (e: React.ChangeEvent<HTMLInputElement | HTMLSelectElement>) => setForm({ ...form, [k]: e.target.value });

  async function submit(e: FormEvent) {
    e.preventDefault();
    setError(null);
    try {
      const c = await api<Credential>("/v1/admin/staff", { method: "POST", json: {
        ...form, email: form.email || null, mobile: form.mobile || null, loginId: form.loginId || null, cohortId: form.scope === "Cohort" ? form.cohortId : null,
      } });
      setCreds([c]);
      setAdding(false);
      setForm({ ...form, fullName: "", email: "", mobile: "", loginId: "" });
    } catch (err) {
      setError(err);
    }
  }

  return (
    <>
      <div className="row"><h1>Staff and roles</h1><span className="spacer" /><button onClick={() => { setError(null); setAdding(true); }}>Add staff</button></div>
      <CredentialsPanel creds={creds} onClose={() => setCreds([])} />
      {adding && <Modal wide title="New staff account" onClose={() => setAdding(false)}><form className="stack" onSubmit={submit}>
        <ErrorBox error={error} />
        <div className="grid-2">
          <label>Full name<input required value={form.fullName} onChange={set("fullName")} />{errs.fullName && <span className="field-error">{errs.fullName}</span>}</label>
          <label>Email<input value={form.email} onChange={set("email")} />{errs.email && <span className="field-error">{errs.email}</span>}</label>
          <label>Mobile<input value={form.mobile} onChange={set("mobile")} />{errs.mobile && <span className="field-error">{errs.mobile}</span>}</label>
          <label>Login ID<input value={form.loginId} onChange={set("loginId")} /></label>
          <label>Role<select value={form.roleCode} onChange={set("roleCode")}>{roles.filter((r) => r.code !== "agent").map((r) => <option key={r.code} value={r.code}>{r.name}</option>)}</select></label>
          <label>Can see<select value={form.scope} onChange={set("scope")}>
            <option value="All">All agents</option><option value="Cohort">One cohort</option><option value="Assigned">Only agents assigned to them</option>
          </select></label>
          {form.scope === "Cohort" && <label>Cohort<select required value={form.cohortId} onChange={set("cohortId")}><option value="">Choose…</option>{cohorts.map((c) => <option key={c.id} value={c.id}>{c.name}</option>)}</select></label>}
        </div>
        {errs.identifier && <span className="field-error">{errs.identifier}</span>}
        <div><button>Create account and password</button></div>
      </form></Modal>}
      <Tabs tabs={[["staff", "People"], ["roles", "Roles"]]} value={tab} onChange={setTab} />
      {tab === "staff" && <StaffList roles={roles} cohorts={cohorts} />}
      {tab === "roles" && <RoleMatrix roles={roles} reload={() => api<Role[]>("/v1/admin/roles").then(setRoles).catch(setError)} />}
    </>
  );
}

/** Existing staff: roles (add or revoke, needs your authenticator code), agents assigned to mentors and partners, and authenticator reset. */
function StaffList({ roles, cohorts }: { roles: Role[]; cohorts: Cohort[] }) {
  const { data, error, reload } = useAdminLoad<Staff[]>("/v1/admin/staff");
  const [open, setOpen] = useState<string | null>(null);
  const [mfa, setMfa] = useState("");
  const [reason, setReason] = useState("");
  const [add, setAdd] = useState({ roleCode: "mentor", scope: "Assigned", cohortId: "" });
  const [search, setSearch] = useState("");
  const hits = useAdminLoad<{ items: AgentHit[] }>(open && search.length >= 2 ? `/v1/admin/agents?search=${encodeURIComponent(search)}&pageSize=8` : null);
  const [rel, setRel] = useState("mentor");
  const [err, setErr] = useState<unknown>(null);
  const [msg, setMsg] = useState("");
  const run = async (fn: () => Promise<unknown>, ok: string) => { setErr(null); setMsg(""); try { await fn(); setMsg(ok); reload(); } catch (e) { setErr(e); } };
  return (
    <>
      <ErrorBox error={error} />
      <table className="boxed"><thead><tr><th>Name</th><th>Roles</th><th>Assigned agents</th><th>Authenticator</th><th>Last sign-in</th></tr></thead>
        <tbody>{(data ?? []).map((u) => (
          <tr key={u.id} className="click" onClick={() => { setOpen(open === u.id ? null : u.id); setMsg(""); setErr(null); }}>
            <td><strong>{u.name}</strong><div className="muted">{u.email ?? u.mobile}{u.status !== "Active" ? ` · ${u.status}` : ""}</div></td>
            <td>{u.roles.map((r) => `${r.roleName} (${r.scope === "Cohort" ? cohorts.find((c) => c.id === r.cohortId)?.name ?? "cohort" : r.scope})`).join(", ")}</td>
            <td>{u.assignedAgents || "–"}</td><td>{u.mfaEnabled ? "On" : "Not set"}</td><td>{u.lastLoginAt ? when(u.lastLoginAt) : "never"}</td>
          </tr>
        ))}</tbody></table>
      {open && (() => {
        const u = data?.find((x) => x.id === open);
        if (!u) return null;
        return (
          <Modal wide title={u.name} onClose={() => setOpen(null)}>
            <div className="grid-2">
              <label>Your authenticator code<input inputMode="numeric" placeholder="6 digits" value={mfa} onChange={(e) => setMfa(e.target.value)} /></label>
              <label>Reason (recorded)<input value={reason} onChange={(e) => setReason(e.target.value)} /></label>
            </div>
            {u.roles.map((r) => (
              <div key={r.id} className="row"><span>{r.roleName} · {r.scope}</span><span className="spacer" />
                <button className="secondary small" onClick={() => run(() => api(`/v1/admin/users/${u.id}/roles/${r.id}/revoke`, { method: "POST", json: { mfaCode: mfa || null, reason: reason || null } }), "Role revoked.")}>Revoke</button></div>
            ))}
            <div className="row" style={{ flexWrap: "wrap" }}>
              <select value={add.roleCode} onChange={(e) => setAdd({ ...add, roleCode: e.target.value })} aria-label="Role">{roles.filter((r) => r.code !== "agent").map((r) => <option key={r.code} value={r.code}>{r.name}</option>)}</select>
              <select value={add.scope} onChange={(e) => setAdd({ ...add, scope: e.target.value })} aria-label="Scope"><option value="All">All agents</option><option value="Cohort">One cohort</option><option value="Assigned">Assigned agents</option></select>
              {add.scope === "Cohort" && <select value={add.cohortId} onChange={(e) => setAdd({ ...add, cohortId: e.target.value })} aria-label="Cohort"><option value="">Choose…</option>{cohorts.map((c) => <option key={c.id} value={c.id}>{c.name}</option>)}</select>}
              <button className="small" onClick={() => run(() => api(`/v1/admin/users/${u.id}/roles`, { method: "POST", json: { roleCode: add.roleCode, scope: add.scope, cohortId: add.scope === "Cohort" ? add.cohortId : null, mfaCode: mfa || null, reason: reason || null } }), "Role added.")}>Add role</button>
            </div>
            <strong>Assign an agent</strong>
            <div className="row"><input placeholder="Search agents by name or mobile" value={search} onChange={(e) => setSearch(e.target.value)} />
              <select value={rel} onChange={(e) => setRel(e.target.value)} aria-label="Relationship"><option value="mentor">as mentor</option><option value="partner">as partner</option></select></div>
            {(hits.data?.items ?? []).map((a) => (
              <div key={a.id} className="row"><span>{a.fullName} <span className="muted">{a.mobile}</span></span><span className="spacer" />
                <button className="secondary small" onClick={() => run(() => api(`/v1/admin/staff/${u.id}/agents`, { method: "POST", json: { agentUserId: a.id, relationship: rel } }), `${a.fullName} assigned.`)}>Assign</button></div>
            ))}
            <div className="row"><button className="secondary small" disabled={reason.trim().length < 3} onClick={() => run(() => api(`/v1/admin/users/${u.id}/reset-mfa`, { method: "POST", json: { reason } }), "Authenticator reset. They set it up again at next sign-in.")}>Reset authenticator</button>
              {msg && <span className="muted">{msg}</span>}</div>
            <ErrorBox error={err} />
          </Modal>
        );
      })()}
    </>
  );
}

/** Roles and their permissions. System roles keep their code; changes need your authenticator code and are audited. */
function RoleMatrix({ roles, reload }: { roles: Role[]; reload: () => void }) {
  const { data: all } = useAdminLoad<string[]>("/v1/admin/permissions");
  const [ed, setEd] = useState<(Omit<Role, "id"> & { id?: string }) | null>(null);
  const [mfa, setMfa] = useState("");
  const [err, setErr] = useState<unknown>(null);
  const save = async () => {
    if (!ed) return;
    setErr(null);
    try {
      await api(`/v1/admin/roles${ed.id ? `/${ed.id}` : ""}`, { method: ed.id ? "PUT" : "POST", json: { code: ed.code, name: ed.name, description: ed.description, requiresMfa: ed.requiresMfa, permissions: ed.permissions, mfaCode: mfa || null } });
      setEd(null); setMfa(""); reload();
    } catch (e) { setErr(e); }
  };
  return (
    <>
      <div className="row" style={{ margin: "0 0 10px" }}><span className="muted">Roles that approve, set up or download always need an authenticator app.</span><span className="spacer" /><button className="small" onClick={() => setEd({ code: "", name: "", description: "", requiresMfa: true, permissions: [] })}>New role</button></div>
      {ed && (
        <Modal wide title={ed.id ? ed.name : "New role"} onClose={() => setEd(null)}>
          <div className="grid-2">
            <label>Code<input value={ed.code} disabled={!!ed.id} onChange={(e) => setEd({ ...ed, code: e.target.value })} placeholder="regional_lead" /></label>
            <label>Name<input value={ed.name} onChange={(e) => setEd({ ...ed, name: e.target.value })} /></label>
          </div>
          <label>Description<input value={ed.description} onChange={(e) => setEd({ ...ed, description: e.target.value })} /></label>
          <label className="row"><input type="checkbox" checked={ed.requiresMfa} onChange={(e) => setEd({ ...ed, requiresMfa: e.target.checked })} /> Always require an authenticator</label>
          <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fill, minmax(220px, 1fr))", gap: 4 }}>
            {(all ?? []).map((p) => (
              <label key={p} className="row" style={{ gap: 6, fontSize: "0.85rem" }}><input type="checkbox" checked={ed.permissions.includes(p)} onChange={(e) => setEd({ ...ed, permissions: e.target.checked ? [...ed.permissions, p] : ed.permissions.filter((x) => x !== p) })} />{p}</label>
            ))}
          </div>
          <label>Your authenticator code<input inputMode="numeric" value={mfa} onChange={(e) => setMfa(e.target.value)} style={{ maxWidth: 160 }} /></label>
          <ErrorBox error={err} />
          <div className="row"><button onClick={save} disabled={!ed.code.trim() || !ed.name.trim()}>Save role</button><button className="secondary" onClick={() => setEd(null)}>Cancel</button></div>
        </Modal>
      )}
      <table className="boxed">
        <thead><tr><th>Role</th><th>Authenticator</th><th>Permissions</th><th /></tr></thead>
        <tbody>{roles.map((r) => (
          <tr key={r.id}><td><strong>{r.name}</strong><div className="muted">{r.description}</div></td><td>{r.requiresMfa ? "Required" : "If sensitive permissions"}</td><td>{r.permissions.map((p) => p.replace(/[._]/g, " ")).join(", ") || "Own data only"}</td>
            <td>{r.code !== "super_admin" && <button className="secondary small" onClick={() => setEd({ ...r, permissions: [...r.permissions] })}>Edit</button>}</td></tr>
        ))}</tbody>
      </table>
    </>
  );
}
