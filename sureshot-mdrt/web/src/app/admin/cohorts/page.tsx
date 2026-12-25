"use client";

import { FormEvent, useCallback, useEffect, useState } from "react";
import { ErrorBox, fieldErrors } from "@/components/ui";
import { api } from "@/lib/api";
import { useAsk } from "@/components/admin/kit";
import { can, useAdminMe } from "@/components/admin/context";

type Cohort = { id: string; code: string; name: string; timeZone: string; day1Date?: string; day1Time: string; programmeLengthDays: number; endDate?: string;
  dailyReportCutoff: string; reportGraceMinutes: number; inviteCode?: string; agentCount: number };

const blank = { code: "", name: "", timeZone: "Asia/Kolkata", day1Date: "", day1Time: "09:00", programmeLengthDays: "365", dailyReportCutoff: "23:59", reportGraceMinutes: "120", reason: "" };

export default function CohortsPage() {
  const me = useAdminMe();
  const manage = can(me, "cohorts.manage");
  const [items, setItems] = useState<Cohort[]>([]);
  const [editing, setEditing] = useState<string | "new" | null>(null);
  const [form, setForm] = useState(blank);
  const [error, setError] = useState<unknown>(null);
  const [ask, dialog] = useAsk();
  const errs = fieldErrors(error);
  const load = useCallback(() => api<Cohort[]>("/v1/admin/cohorts").then(setItems).catch(setError), []);
  useEffect(() => { load(); }, [load]);

  const set = (k: keyof typeof form) => (e: React.ChangeEvent<HTMLInputElement>) => setForm({ ...form, [k]: e.target.value });
  const edit = (c: Cohort) => {
    setEditing(c.id);
    setForm({ code: c.code, name: c.name, timeZone: c.timeZone, day1Date: c.day1Date ?? "", day1Time: c.day1Time.slice(0, 5), programmeLengthDays: String(c.programmeLengthDays),
      dailyReportCutoff: c.dailyReportCutoff.slice(0, 5), reportGraceMinutes: String(c.reportGraceMinutes), reason: "" });
  };

  async function save(e: FormEvent) {
    e.preventDefault();
    setError(null);
    const json = { ...form, day1Date: form.day1Date || null, day1Time: form.day1Time + ":00", dailyReportCutoff: form.dailyReportCutoff + ":00",
      programmeLengthDays: Number(form.programmeLengthDays), reportGraceMinutes: Number(form.reportGraceMinutes), reason: form.reason || null };
    try {
      if (editing === "new") await api("/v1/admin/cohorts", { method: "POST", json });
      else await api(`/v1/admin/cohorts/${editing}`, { method: "PUT", json });
      setEditing(null);
      await load();
    } catch (err) {
      setError(err);
    }
  }

  async function rotate(c: Cohort) {
    if (!(await ask({ title: `New invite code for ${c.name}?`, confirm: "Make new code", hint: "The old code stops working.", noText: true }))) return;
    await api(`/v1/admin/cohorts/${c.id}/invite-code`, { method: "POST" }).catch(setError);
    await load();
  }

  return (
    <>
      <div className="row">{dialog}<h1>Cohorts</h1><span className="spacer" />{manage && <button onClick={() => { setEditing("new"); setForm(blank); }}>New cohort</button>}</div>
      <p className="muted">Each cohort has its own day 1. The end date follows from it.</p>
      <ErrorBox error={error} />
      {editing && (
        <form className="card stack" onSubmit={save} style={{ marginBottom: 16 }}>
          <strong>{editing === "new" ? "New cohort" : "Edit cohort"}</strong>
          <div className="grid-2">
            <label>Code<input required value={form.code} onChange={set("code")} />{errs.code && <span className="field-error">{errs.code}</span>}</label>
            <label>Name<input required value={form.name} onChange={set("name")} />{errs.name && <span className="field-error">{errs.name}</span>}</label>
            <label>Day 1 date<input type="date" value={form.day1Date} onChange={set("day1Date")} /></label>
            <label>Day 1 time<input type="time" value={form.day1Time} onChange={set("day1Time")} /></label>
            <label>Time zone<input value={form.timeZone} onChange={set("timeZone")} />{errs.timeZone && <span className="field-error">{errs.timeZone}</span>}</label>
            <label>Programme length (days)<input type="number" min={1} value={form.programmeLengthDays} onChange={set("programmeLengthDays")} /></label>
            <label>Daily report cut-off<input type="time" value={form.dailyReportCutoff} onChange={set("dailyReportCutoff")} /></label>
            <label>Report grace (minutes)<input type="number" min={0} value={form.reportGraceMinutes} onChange={set("reportGraceMinutes")} /></label>
          </div>
          {editing !== "new" && <label>Reason for change<input value={form.reason} onChange={set("reason")} placeholder="Required when changing a scheduled day 1" /></label>}
          <div className="row"><button>Save</button><button type="button" className="secondary" onClick={() => setEditing(null)}>Cancel</button></div>
        </form>
      )}
      <table>
        <thead><tr><th>Code</th><th>Name</th><th>Day 1</th><th>Ends</th><th>Agents</th><th>Invite code</th>{manage && <th></th>}</tr></thead>
        <tbody>
          {items.map((c) => (
            <tr key={c.id}>
              <td>{c.code}</td><td>{c.name}</td>
              <td>{c.day1Date ? `${c.day1Date} ${c.day1Time.slice(0, 5)}` : <span className="badge Draft">Not set</span>}</td>
              <td>{c.endDate ?? ""}</td><td>{c.agentCount}</td><td><code>{c.inviteCode}</code></td>
              {manage && <td className="row"><button className="secondary small" onClick={() => edit(c)}>Edit</button><button className="secondary small" onClick={() => rotate(c)}>New invite code</button></td>}
            </tr>
          ))}
        </tbody>
      </table>
    </>
  );
}
