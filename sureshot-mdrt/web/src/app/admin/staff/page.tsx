"use client";

import { FormEvent, useEffect, useState } from "react";
import { ErrorBox, fieldErrors } from "@/components/ui";
import { api } from "@/lib/api";
import { Credential, CredentialsPanel } from "@/components/admin/credentials";

type Role = { id: string; code: string; name: string; description: string; requiresMfa: boolean; permissions: string[] };
type Cohort = { id: string; name: string };

export default function StaffPage() {
  const [roles, setRoles] = useState<Role[]>([]);
  const [cohorts, setCohorts] = useState<Cohort[]>([]);
  const [form, setForm] = useState({ fullName: "", email: "", mobile: "", loginId: "", roleCode: "admin", scope: "All", cohortId: "" });
  const [error, setError] = useState<unknown>(null);
  const [creds, setCreds] = useState<Credential[]>([]);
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
      setForm({ ...form, fullName: "", email: "", mobile: "", loginId: "" });
    } catch (err) {
      setError(err);
    }
  }

  return (
    <>
      <h1>Staff and roles</h1>
      <p className="muted">Create admins, partner admins and mentors. Roles that can approve, configure or export require an authenticator app at every sign-in. Role changes on existing accounts need your current authenticator code.</p>
      <ErrorBox error={error} />
      <CredentialsPanel creds={creds} onClose={() => setCreds([])} />
      <form className="card stack" onSubmit={submit}>
        <strong>New staff account</strong>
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
        <div><button>Create and issue temporary password</button></div>
      </form>
      <h2>Roles</h2>
      <table>
        <thead><tr><th>Role</th><th>Authenticator</th><th>Permissions</th></tr></thead>
        <tbody>{roles.map((r) => (
          <tr key={r.id}><td><strong>{r.name}</strong><div className="muted">{r.description}</div></td><td>{r.requiresMfa ? "Required" : "If sensitive permissions"}</td><td>{r.permissions.join(", ") || "Own data only"}</td></tr>
        ))}</tbody>
      </table>
    </>
  );
}
