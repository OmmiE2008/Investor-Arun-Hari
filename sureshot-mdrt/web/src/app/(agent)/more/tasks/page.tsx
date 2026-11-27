"use client";

import Link from "next/link";
import { useEffect, useState } from "react";
import { ErrorBox } from "@/components/ui";
import { fmtDate, Skeleton, useAgent, useLoad } from "@/components/agent/shell";
import { Attach, FileLinks } from "@/components/agent/attach";
import { api, UploadedFile } from "@/lib/api";
import { useI18n } from "@/lib/i18n";

type Task = {
  id: string; code: string; title: string; help?: string; section: "Morning" | "Afternoon" | "Evening"; type: "Checkbox" | "Numeric" | "Duration" | "Notes" | "Evidence";
  frequency: "Daily" | "Weekly" | "Monthly"; activityCode?: string; target?: number; unit?: string; weight: number; priority: "Low" | "Normal" | "High"; dueTime?: string;
  evidenceRequired: boolean; done: boolean; value?: number; notes?: string; evidenceNote?: string; evidenceFileId?: string; completedAt?: string; completion?: number; applicable: boolean;
};
type Day = { date: string; editable: boolean; reported: boolean; score?: number; earned: number; possible: number; tasks: Task[] };
type Input = { taskId: string; done?: boolean; value?: number | null; notes?: string; evidenceNote?: string; evidenceFileId?: string };

const ist = (offsetDays = 0) => new Date(Date.now() + 5.5 * 3600e3 - offsetDays * 864e5).toISOString().slice(0, 10);

/** A17 Daily tasks: the admin-configured routine for the day, with tick, number, minutes, notes and evidence; saved as a draft and counted in discipline. */
export default function TasksPage() {
  const { t, locale } = useI18n();
  const { on, toast } = useAgent();
  const [date, setDate] = useState(ist());
  const { data, reload, error } = useLoad<Day>(on("daily_execution") ? `/v1/daily/tasks?date=${date}` : null);
  const [edits, setEdits] = useState<Record<string, Input>>({});
  const [files, setFiles] = useState<Record<string, UploadedFile[]>>({});
  const [openNotes, setOpenNotes] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);
  const [err, setErr] = useState<unknown>(null);
  useEffect(() => { setEdits({}); setFiles({}); }, [date]);
  if (!on("daily_execution")) return <div className="empty">{t("common.off_module")}</div>;
  const edit = (task: Task, patch: Partial<Input>) => setEdits((e) => ({ ...e, [task.id]: { ...(e[task.id] ?? { taskId: task.id }), ...patch } }));
  const val = (task: Task) => ({ ...task, ...(edits[task.id] ?? {}) }) as Task & Input;
  async function save() {
    setSaving(true); setErr(null);
    try {
      await api("/v1/daily/tasks", { method: "PUT", json: { date, tasks: Object.values(edits) } });
      setEdits({}); setFiles({}); toast(t("common.saved")); reload();
    } catch (e) { setErr(e); } finally { setSaving(false); }
  }
  const dirty = Object.keys(edits).length > 0;
  return (
    <div className="stack">
      <div className="row"><h2 style={{ margin: 0 }}>{t("tasks.title")}</h2><span className="spacer" /><Link className="button secondary small" href="/more/discipline">{t("disc.title")}</Link></div>
      <div className="row" style={{ gap: 6, flexWrap: "wrap" }}>
        {[0, 1, 2, 3, 4, 5, 6].map((d) => <button key={d} className={`small ${date === ist(d) ? "" : "secondary"}`} onClick={() => setDate(ist(d))}>{d === 0 ? t("tasks.today") : fmtDate(ist(d), locale, { weekday: "short", day: "numeric" })}</button>)}
      </div>
      <ErrorBox error={error} />
      {!data ? <Skeleton h={60} n={5} /> : (
        <>
          <section className="card row" style={{ gap: 12 }}>
            <div className="grow"><div className="muted" style={{ fontSize: "0.8rem" }}>{t("tasks.score")}</div>
              <strong style={{ fontSize: "1.6rem" }}>{data.score == null ? t("disc.na") : `${data.score}%`}</strong>
              <div className="muted" style={{ fontSize: "0.78rem" }}>{t("disc.units", { earned: data.earned, possible: data.possible })}</div></div>
            <span className={`chip ${data.editable ? "green" : ""}`}>{data.editable ? t("tasks.open") : t("tasks.closed")}</span>
          </section>
          {!data.editable && <div className="alert">{t("tasks.closed_help")} <Link href="/more/history">{t("hist.request_correction")}</Link></div>}
          {data.tasks.length === 0 && <div className="empty">{t("tasks.none")}</div>}
          {(["Morning", "Afternoon", "Evening"] as const).map((sec) => {
            const list = data.tasks.filter((x) => x.section === sec);
            if (list.length === 0) return null;
            return (
              <section key={sec} className="stack" style={{ gap: 6 }}>
                <div className="eyebrow">{t(`tasks.${sec}`)}</div>
                <div className="list">
                  {list.map((task) => {
                    const v = val(task);
                    const disabled = !data.editable || !task.applicable;
                    return (
                      <div key={task.id} className="stack" style={{ gap: 6, alignItems: "stretch" }}>
                        <div className="row" style={{ gap: 10 }}>
                          {task.type === "Checkbox" || task.type === "Notes" || task.type === "Evidence"
                            ? <input type="checkbox" aria-label={task.title} style={{ width: 22, height: 22 }} disabled={disabled} checked={!!v.done} onChange={(e) => edit(task, { done: e.target.checked })} />
                            : null}
                          <div className="grow">
                            <div style={{ fontWeight: 600 }}>{task.title}</div>
                            <div className="sub">
                              {task.dueTime && <>{t("tasks.due", { time: task.dueTime.slice(0, 5) })} · </>}
                              {t("tasks.weight", { w: task.weight })}
                              {task.priority === "High" && <> · <span className="chip red">{t("prio.High")}</span></>}
                              {task.frequency !== "Daily" && <> · {t(`freq.${task.frequency}`)}</>}
                              {!task.applicable && <> · {t("tasks.not_applicable")}</>}
                              {task.completion != null && task.applicable && <> · {Math.round(task.completion * 100)}%</>}
                            </div>
                            {task.help && <div className="muted" style={{ fontSize: "0.78rem" }}>{task.help}</div>}
                          </div>
                          {(task.type === "Numeric" || task.type === "Duration") && (
                            <label className="row" style={{ gap: 4 }}>
                              <input type="number" inputMode="numeric" min={0} style={{ width: 84 }} disabled={disabled} aria-label={task.title}
                                value={v.value ?? ""} onChange={(e) => edit(task, { value: e.target.value === "" ? null : Number(e.target.value) })} />
                              <span className="muted" style={{ fontSize: "0.78rem" }}>{task.type === "Duration" ? t("tasks.min") : task.unit ?? ""}{task.target ? ` / ${task.target}` : ""}</span>
                            </label>
                          )}
                        </div>
                        {task.completedAt && <div className="muted" style={{ fontSize: "0.72rem" }}>✓ {fmtDate(task.completedAt, locale, { hour: "numeric", minute: "2-digit" })}</div>}
                        {!task.activityCode && (
                          openNotes === task.id || task.type === "Notes" || task.type === "Evidence" || task.evidenceRequired ? (
                            <div className="stack" style={{ gap: 6 }}>
                              <textarea rows={2} disabled={disabled} placeholder={t("tasks.notes")} value={v.notes ?? ""} onChange={(e) => edit(task, { notes: e.target.value })} />
                              {(task.type === "Evidence" || task.evidenceRequired) && (
                                <>
                                  <input disabled={disabled} placeholder={t("tasks.evidence_note")} value={v.evidenceNote ?? ""} onChange={(e) => edit(task, { evidenceNote: e.target.value })} />
                                  <FileLinks ids={[task.evidenceFileId]} />
                                  {!disabled && <Attach purpose="evidence" max={1} files={files[task.id] ?? []} onChange={(f) => { setFiles({ ...files, [task.id]: f }); edit(task, { evidenceFileId: f[0]?.id }); }} />}
                                </>
                              )}
                            </div>
                          ) : (!disabled && <button className="secondary small" style={{ alignSelf: "flex-start" }} onClick={() => setOpenNotes(task.id)}>+ {t("tasks.add_note")}</button>)
                        )}
                      </div>
                    );
                  })}
                </div>
              </section>
            );
          })}
          <ErrorBox error={err} />
          {data.editable && data.tasks.length > 0 && <button style={{ minHeight: 50 }} disabled={!dirty || saving} onClick={save}>{saving ? t("files.uploading") : t("tasks.save")}</button>}
          <div className="muted" style={{ fontSize: "0.78rem" }}>{t("disc.formula")}</div>
        </>
      )}
    </div>
  );
}
