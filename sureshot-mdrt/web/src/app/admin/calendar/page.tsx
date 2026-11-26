"use client";

import { useMemo, useState } from "react";
import { ErrorBox } from "@/components/ui";
import { api } from "@/lib/api";
import { can, useAdminMe } from "@/components/admin/context";
import { CohortPicker, day, useAdminLoad } from "@/components/admin/kit";

type Ev = { id: string; cohortId?: string; date: string; startTime?: string; durationMinutes?: number; kind: string; title: string; description?: string; joinUrl?: string; mandatory: boolean };
type Form = Omit<Ev, "id"> & { id?: string };
const KINDS = ["Webinar", "Task", "Deadline", "Event", "Holiday"];
const iso = (d: Date) => d.toISOString().slice(0, 10);

/** Calendar: a month grid. Click a day to add; click an item to edit. Holidays pause reporting for that day. */
export default function CalendarPage() {
  const me = useAdminMe();
  const [cohort, setCohort] = useState("");
  const [month, setMonth] = useState(() => { const d = new Date(); return new Date(d.getFullYear(), d.getMonth(), 1); });
  const from = iso(new Date(Date.UTC(month.getFullYear(), month.getMonth(), 1)));
  const to = iso(new Date(Date.UTC(month.getFullYear(), month.getMonth() + 1, 0)));
  const { data, error, reload } = useAdminLoad<Ev[]>(`/v1/admin/daily/events?from=${from}&to=${to}${cohort ? `&cohortId=${cohort}` : ""}`);
  const [form, setForm] = useState<Form | null>(null);
  const [err, setErr] = useState<unknown>(null);
  const editable = can(me, "calendar.manage");

  const cells = useMemo(() => {
    const first = new Date(month.getFullYear(), month.getMonth(), 1);
    const lead = (first.getDay() + 6) % 7;
    const days = new Date(month.getFullYear(), month.getMonth() + 1, 0).getDate();
    return [...Array(lead).fill(null), ...Array.from({ length: days }, (_, i) => iso(new Date(Date.UTC(month.getFullYear(), month.getMonth(), i + 1))))];
  }, [month]);

  const save = async () => {
    if (!form) return;
    setErr(null);
    try {
      const { id, ...b } = form;
      const json = { ...b, cohortId: b.cohortId || null, startTime: b.startTime ? (b.startTime.length === 5 ? b.startTime + ":00" : b.startTime) : null,
        durationMinutes: b.durationMinutes || null, joinUrl: b.joinUrl || null, titleI18n: null };
      await api(`/v1/admin/daily/events${id ? `/${id}` : ""}`, { method: id ? "PUT" : "POST", json });
      setForm(null); reload();
    } catch (e) { setErr(e); }
  };
  const del = async () => { if (form?.id) { await api(`/v1/admin/daily/events/${form.id}`, { method: "DELETE" }).catch(setErr); setForm(null); reload(); } };
  const f = (k: keyof Form) => (e: React.ChangeEvent<HTMLInputElement | HTMLSelectElement>) =>
    setForm((s) => s && { ...s, [k]: e.target.type === "checkbox" ? (e.target as HTMLInputElement).checked : e.target.type === "number" ? Number(e.target.value) : e.target.value });

  return (
    <>
      <h1>Calendar</h1>
      <div className="row" style={{ marginBottom: 10 }}>
        <button className="secondary small" onClick={() => setMonth(new Date(month.getFullYear(), month.getMonth() - 1, 1))}>←</button>
        <strong style={{ minWidth: 140, textAlign: "center" }}>{month.toLocaleDateString("en-IN", { month: "long", year: "numeric" })}</strong>
        <button className="secondary small" onClick={() => setMonth(new Date(month.getFullYear(), month.getMonth() + 1, 1))}>→</button>
        <CohortPicker value={cohort} onChange={setCohort} />
        {editable && <span className="muted">Click a day to add an item.</span>}
      </div>
      <ErrorBox error={error} />
      <div className="split" style={{ gridTemplateColumns: form ? "1fr 340px" : "1fr" }}>
        <div className="admin-cal">
          {["Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun"].map((d) => <div key={d} className="dow">{d}</div>)}
          {cells.map((d, i) => d ? (
            <div key={d} className="cell" onClick={() => editable && setForm({ date: d, kind: "Webinar", title: "", mandatory: false, cohortId: cohort || undefined })}>
              <div className="n">{Number(d.slice(8))}</div>
              {(data ?? []).filter((e) => e.date === d).map((e) => (
                <button key={e.id} className={`ev ${e.kind}`} onClick={(x) => { x.stopPropagation(); if (editable) setForm({ ...e, startTime: e.startTime?.slice(0, 5) }); }}>
                  {e.startTime ? e.startTime.slice(0, 5) + " " : ""}{e.title}
                </button>
              ))}
            </div>
          ) : <div key={"x" + i} />)}
        </div>
        {form && (
          <div className="card stack" style={{ position: "sticky", top: 12 }}>
            <strong>{form.id ? "Edit item" : `New item, ${day(form.date)}`}</strong>
            <label>Title<input autoFocus value={form.title} onChange={f("title")} /></label>
            <div className="grid-2">
              <label>Type<select value={form.kind} onChange={f("kind")}>{KINDS.map((k) => <option key={k}>{k}</option>)}</select></label>
              <label>Date<input type="date" value={form.date} onChange={f("date")} /></label>
              {form.kind !== "Holiday" && <label>Start<input type="time" value={form.startTime ?? ""} onChange={f("startTime")} /></label>}
              {form.kind !== "Holiday" && <label>Minutes<input type="number" value={form.durationMinutes ?? ""} onChange={f("durationMinutes")} /></label>}
            </div>
            {form.kind === "Webinar" && <label>Join link<input value={form.joinUrl ?? ""} onChange={f("joinUrl")} placeholder="https://" /></label>}
            <label>Notes<input value={form.description ?? ""} onChange={f("description")} /></label>
            <label>Cohort<CohortPicker value={form.cohortId ?? ""} onChange={(v) => setForm((s) => s && { ...s, cohortId: v || undefined })} allLabel="Every cohort" /></label>
            {form.kind !== "Holiday" && <label className="row"><input type="checkbox" checked={form.mandatory} onChange={f("mandatory")} /> Attendance required</label>}
            {form.kind === "Holiday" && <p className="muted" style={{ margin: 0 }}>Nobody needs to report on a holiday, and it does not count against streaks.</p>}
            <ErrorBox error={err} />
            <div className="row"><button onClick={save} disabled={!form.title.trim()}>Save</button><button className="secondary" onClick={() => setForm(null)}>Cancel</button>
              {form.id && <><span className="spacer" /><button className="secondary danger" onClick={del}>Delete</button></>}</div>
          </div>
        )}
      </div>
    </>
  );
}
