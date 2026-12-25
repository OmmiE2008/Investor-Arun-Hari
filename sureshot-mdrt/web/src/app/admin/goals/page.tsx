"use client";

import { useState } from "react";
import { ErrorBox } from "@/components/ui";
import { api } from "@/lib/api";
import { can, useAdminMe } from "@/components/admin/context";
import { Agent360Drawer } from "@/components/admin/agent360";
import { CohortPicker, day, Tabs, useAdminLoad, words } from "@/components/admin/kit";

type Row = { agentId: string; agentName: string; cohortName?: string; version?: number; lockedAt?: string; values?: Record<string, number>; pendingReset: boolean };
type Metric = { id: string; cohortId?: string; code: string; name: string; nameI18n: Record<string, string>; unit: string; kind: "Outcome" | "Activity"; period: "Annual" | "Weekly" | "Daily";
  definition: string; required: boolean; min: number; max: number; sortOrder: number; isActive: boolean };

/** Goals: who has locked targets (with the numbers in one row) and the metrics agents are asked to set. */
export default function GoalsPage() {
  const me = useAdminMe();
  const [tab, setTab] = useState("register");
  const [cohort, setCohort] = useState("");
  const reg = useAdminLoad<Row[]>(`/v1/admin/goals${cohort ? `?cohortId=${cohort}` : ""}`);
  const metrics = useAdminLoad<Metric[]>("/v1/admin/goals/metrics");
  const [open, setOpen] = useState<string | null>(null);
  const codes = (metrics.data ?? []).filter((m) => m.isActive && !m.cohortId).map((m) => m.code);
  const locked = (reg.data ?? []).filter((r) => r.version).length;

  return (
    <>
      <h1>Goals</h1>
      <Tabs tabs={[["register", "Register"], ...(can(me, "goals.configure") ? [["metrics", "Metrics"] as [string, string]] : [])]} value={tab} onChange={setTab} />
      {tab === "register" && (
        <>
          <div className="row" style={{ marginBottom: 10 }}>
            <CohortPicker value={cohort} onChange={setCohort} />
            <span className="muted">{locked} of {reg.data?.length ?? 0} agents have locked goals</span>
          </div>
          <ErrorBox error={reg.error} />
          <div style={{ overflowX: "auto" }}>
            <table>
              <thead><tr><th>Agent</th><th>Cohort</th><th>Version</th><th>Locked</th>{codes.map((c) => <th key={c}>{words(c)}</th>)}<th /></tr></thead>
              <tbody>{(reg.data ?? []).map((r) => (
                <tr key={r.agentId} className="click" onClick={() => setOpen(r.agentId)}>
                  <td><strong>{r.agentName}</strong></td><td className="m-hide">{r.cohortName}</td><td>{r.version ? `v${r.version}` : <span className="badge Pending">Not set</span>}</td><td className="m-hide">{day(r.lockedAt)}</td>
                  {codes.map((c) => <td key={c}>{r.values?.[c]?.toLocaleString("en-IN") ?? "–"}</td>)}
                  <td>{r.pendingReset && <span className="badge Pending">Reset asked</span>}</td>
                </tr>
              ))}</tbody>
            </table>
          </div>
        </>
      )}
      {tab === "metrics" && <Metrics data={metrics.data ?? []} error={metrics.error} reload={metrics.reload} />}
      {open && <Agent360Drawer agentId={open} onClose={() => { setOpen(null); reg.reload(); }} />}
    </>
  );
}

const blank: Omit<Metric, "id"> = { code: "", name: "", nameI18n: {}, unit: "", kind: "Activity", period: "Weekly", definition: "", required: true, min: 0, max: 1000, sortOrder: 10, isActive: true };

function Metrics({ data, error, reload }: { data: Metric[]; error: unknown; reload: () => void }) {
  const [edit, setEdit] = useState<(Omit<Metric, "id"> & { id?: string }) | null>(null);
  const [err, setErr] = useState<unknown>(null);
  const save = async () => {
    if (!edit) return;
    setErr(null);
    try {
      const { id, ...body } = edit;
      await api(`/v1/admin/goals/metrics${id ? `/${id}` : ""}`, { method: id ? "PUT" : "POST", json: { ...body, cohortId: body.cohortId || null } });
      setEdit(null); reload();
    } catch (e) { setErr(e); }
  };
  const f = (k: keyof Metric) => (e: React.ChangeEvent<HTMLInputElement | HTMLSelectElement>) =>
    setEdit((s) => s && { ...s, [k]: e.target.type === "checkbox" ? (e.target as HTMLInputElement).checked : e.target.type === "number" ? Number(e.target.value) : e.target.value });
  return (
    <>
      <ErrorBox error={error} />
      <div className="row" style={{ marginBottom: 10 }}><button className="small" onClick={() => setEdit({ ...blank })}>Add metric</button>
        <span className="muted">Locked goal versions keep their own copy, so editing a metric never changes a goal already locked.</span></div>
      {edit && (
        <div className="card stack" style={{ marginBottom: 12, maxWidth: 760 }}>
          <div className="grid-2">
            <label>Code<input value={edit.code} onChange={f("code")} disabled={!!edit.id} placeholder="weekly_meetings" /></label>
            <label>Name<input value={edit.name} onChange={f("name")} /></label>
            <label>Unit<input value={edit.unit} onChange={f("unit")} placeholder="₹, policies, meetings" /></label>
            <label>Kind<select value={edit.kind} onChange={f("kind")}><option>Outcome</option><option>Activity</option></select></label>
            <label>Period<select value={edit.period} onChange={f("period")}><option>Annual</option><option>Weekly</option><option>Daily</option></select></label>
            <label>Order<input type="number" value={edit.sortOrder} onChange={f("sortOrder")} /></label>
            <label>Minimum<input type="number" value={edit.min} onChange={f("min")} /></label>
            <label>Maximum<input type="number" value={edit.max} onChange={f("max")} /></label>
            <label>Cohort only<CohortPicker value={edit.cohortId ?? ""} onChange={(v) => setEdit((s) => s && { ...s, cohortId: v || undefined })} allLabel="Every cohort" /></label>
          </div>
          <label>What counts<input value={edit.definition} onChange={f("definition")} /></label>
          <div className="row">
            <label className="row"><input type="checkbox" checked={edit.required} onChange={f("required")} /> Required</label>
            <label className="row"><input type="checkbox" checked={edit.isActive} onChange={f("isActive")} /> Active</label>
          </div>
          <ErrorBox error={err} />
          <div className="row"><button onClick={save}>Save</button><button className="secondary" onClick={() => setEdit(null)}>Cancel</button></div>
        </div>
      )}
      <table>
        <thead><tr><th>Code</th><th>Name</th><th>Kind</th><th>Period</th><th>Range</th><th>Scope</th><th /></tr></thead>
        <tbody>{data.map((m) => (
          <tr key={m.id} className="click" onClick={() => setEdit({ ...m })}>
            <td><code>{m.code}</code></td><td>{m.name} {!m.isActive && <span className="badge off">Off</span>}</td><td>{m.kind}</td><td>{m.period}</td>
            <td>{m.min}–{m.max} {m.unit}</td><td>{m.cohortId ? "One cohort" : "All"}</td><td>{m.required ? "Required" : "Optional"}</td>
          </tr>
        ))}</tbody>
      </table>
    </>
  );
}
