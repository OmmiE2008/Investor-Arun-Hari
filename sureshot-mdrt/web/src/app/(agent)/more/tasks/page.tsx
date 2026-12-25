"use client";

import Link from "next/link";
import { useEffect, useRef, useState } from "react";
import { ErrorBox } from "@/components/ui";
import { fmtDate, Skeleton, useAgent, useLoad } from "@/components/agent/shell";
import { Attach, FileLinks } from "@/components/agent/attach";
import { Dial } from "@/components/agent/graphics";
import { Icon, IconSeg } from "@/components/icons";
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

type Section = Task["section"];
const SECTIONS: [Section, string][] = [["Morning", "leave"], ["Afternoon", "briefcase"], ["Evening", "moon"]];
const nowSection = (): Section => { const h = new Date(Date.now() + 5.5 * 3600e3).getUTCHours(); return h < 12 ? "Morning" : h < 17 ? "Afternoon" : "Evening"; };
const isDone = (x: Task) => (x.completion ?? (x.done ? 1 : 0)) >= 1;

/** A17 Daily tasks: one part of the day at a time. A tick or a number saves by itself; notes and proof open inside the task. */
export default function TasksPage() {
  const { t, locale } = useI18n();
  const { on, toast } = useAgent();
  const [date, setDate] = useState(ist());
  const { data, setData, error } = useLoad<Day>(on("daily_execution") ? `/v1/daily/tasks?date=${date}` : null);
  const [section, setSection] = useState<Section>(nowSection);
  const [open, setOpen] = useState<string | null>(null);
  const [err, setErr] = useState<unknown>(null);
  // Calls, meetings and so on belong to the daily report. They wait for one deliberate save, so a stray tap never files a report.
  const [numbers, setNumbers] = useState<Record<string, number>>({});
  const [busy, setBusy] = useState(false);
  // Saves run one after another, so quick taps cannot overtake each other.
  const queue = useRef<Promise<unknown>>(Promise.resolve());
  const waiting = useRef(0);
  useEffect(() => { setOpen(null); setErr(null); }, [date, section]);
  useEffect(() => { setNumbers({}); }, [date]);
  if (!on("daily_execution")) return <div className="empty">{t("common.off_module")}</div>;

  function save(input: Input, show: (task: Task) => Task) {
    setData((d) => (d ? { ...d, tasks: d.tasks.map((x) => (x.id === input.taskId ? show(x) : x)) } : d));
    waiting.current++;
    const day = date;
    queue.current = queue.current.then(async () => {
      try {
        const fresh = await api<Day>("/v1/daily/tasks", { method: "PUT", json: { date: day, tasks: [input] } });
        setErr(null);
        if (--waiting.current === 0) setData((d) => (d?.date === day ? fresh : d));
      } catch (e) {
        waiting.current--;
        setErr(e);
        const real = await api<Day>(`/v1/daily/tasks?date=${day}`).catch(() => null);
        if (real) setData((d) => (d?.date === day ? real : d));
      }
    });
  }
  async function saveNumbers() {
    setBusy(true);
    try {
      await queue.current;
      setData(await api<Day>("/v1/daily/tasks", { method: "PUT", json: { date, tasks: Object.entries(numbers).map(([taskId, value]) => ({ taskId, value })) } }));
      setNumbers({}); setErr(null); toast(t("common.saved"));
    } catch (e) { setErr(e); } finally { setBusy(false); }
  }
  const list = (sec: Section) => (data?.tasks ?? []).filter((x) => x.section === sec);
  const shown = list(section);
  const finished = (data?.tasks ?? []).filter((x) => x.applicable && isDone(x)).length, all = (data?.tasks ?? []).filter((x) => x.applicable).length;
  const pct = data?.score ?? 0;

  return (
    <div className="stack">
      <div className="days" role="tablist" aria-label={t("tasks.day")}>
        {[6, 5, 4, 3, 2, 1, 0].map((d) => (
          <button key={d} role="tab" aria-selected={date === ist(d)} onClick={() => setDate(ist(d))}>
            <span>{fmtDate(ist(d), locale, { weekday: "short" })}</span><b>{fmtDate(ist(d), locale, { day: "numeric" })}</b>
          </button>
        ))}
      </div>
      <ErrorBox error={error} />
      {!data ? <Skeleton h={60} n={5} /> : (
        <>
          <Link href="/more/discipline" className="card taskhead">
            <Dial percent={pct} text={data.score == null ? "–" : `${data.score}`} tint={pct >= 80 ? "green" : pct >= 50 ? "amber" : "red"} size={64} />
            <span className="grow"><strong>{t("tasks.done_of", { n: finished, total: all })}</strong><span className="sub">{data.editable ? t("tasks.autosave") : t("tasks.closed_help")}</span></span>
            <Icon name="arrow" size={18} />
          </Link>
          {!data.editable && <Link href="/more/history" className="button secondary">{t("hist.request_correction")}</Link>}
          {data.tasks.length === 0 ? <div className="empty">{t("tasks.none")}</div> : (
            <IconSeg value={section} onChange={setSection} items={SECTIONS.map(([k, icon]) => ({ key: k, icon, label: `${t(`tasks.${k}`)} ${list(k).filter(isDone).length}/${list(k).length}` }))} />
          )}
          <ErrorBox error={err} />
          <div className="list">
            {shown.map((task) => <TaskRow key={`${date}${task.id}`} task={task} disabled={!data.editable || !task.applicable} open={open === task.id} onOpen={() => setOpen(open === task.id ? null : task.id)} save={save} number={numbers[task.id]} onNumber={(v) => setNumbers({ ...numbers, [task.id]: v })} onNote={() => toast(t("common.saved"))} />)}
          </div>
          {Object.keys(numbers).length > 0 && <div className="savebar"><button disabled={busy} onClick={saveNumbers}>{t("tasks.save_numbers")}</button></div>}
        </>
      )}
    </div>
  );
}

function TaskRow({ task, disabled, open, onOpen, save, onNote, number: pending, onNumber }: { number?: number; onNumber: (v: number) => void; task: Task; disabled: boolean; open: boolean; onOpen: () => void; save: (i: Input, show: (t: Task) => Task) => void; onNote: () => void }) {
  const { t, locale } = useI18n();
  const [notes, setNotes] = useState(task.notes ?? "");
  const [proof, setProof] = useState(task.evidenceNote ?? "");
  const [files, setFiles] = useState<UploadedFile[]>([]);
  const number = task.type === "Numeric" || task.type === "Duration";
  const step = task.type === "Duration" ? 5 : 1;
  const wantsProof = task.type === "Evidence" || task.evidenceRequired;
  const done = isDone(task);
  const value = pending ?? task.value ?? 0;
  const set = (next: number) => { const v = Math.max(0, next); if (task.activityCode) onNumber(v); else save({ taskId: task.id, value: v }, (x) => ({ ...x, value: v, completion: x.target ? Math.min(1, v / x.target) : v > 0 ? 1 : 0 })); };
  const tick = () => save({ taskId: task.id, done: !task.done }, (x) => ({ ...x, done: !x.done, completion: x.done ? 0 : 1 }));
  const hint = [
    task.dueTime && t("tasks.due", { time: new Date(`2000-01-01T${task.dueTime}`).toLocaleTimeString(locale === "en" ? "en-IN" : `${locale}-IN`, { hour: "numeric", minute: "2-digit" }) }),
    task.frequency !== "Daily" && t(`freq.${task.frequency}`), !task.applicable && t("tasks.not_applicable"),
  ].filter(Boolean).join(", ");
  return (
    <div className={`task ${done ? "done" : ""}`}>
      <div className="taskrow">
        {!number && <button type="button" role="checkbox" aria-checked={task.done} aria-label={task.title} className="tick" disabled={disabled} onClick={tick}>{task.done && <Icon name="tick" size={18} />}</button>}
        <button type="button" className="taskname" aria-expanded={open} onClick={onOpen}>
          <span>{task.title}{task.priority === "High" && !done && <i className="must" title={t("prio.High")} aria-label={t("prio.High")} />}</span><span className="sub">{hint}</span>
        </button>
        {number && (
          <div className="stepper2">
            <button type="button" aria-label={`-${step} ${task.title}`} disabled={disabled || !value} onClick={() => set(value - step)}><Icon name="minus" size={18} /></button>
            <span><input inputMode="numeric" aria-label={task.title} disabled={disabled} value={value} onFocus={(e) => e.target.select()} onChange={(e) => set(Number(e.target.value.replace(/[^0-9]/g, "")) || 0)} /><small>{task.target ? `/ ${task.target}` : ""}{task.type === "Duration" ? ` ${t("tasks.min")}` : ""}</small></span>
            <button type="button" aria-label={`+${step} ${task.title}`} disabled={disabled} onClick={() => set(value + step)}><Icon name="plus" size={18} /></button>
          </div>
        )}
      </div>
      {open && (
        <div className="stack taskmore">
          {task.help && <div className="muted">{task.help}</div>}
          <div className="muted">{t("tasks.weight", { w: task.weight })}{task.completedAt ? `. ✓ ${fmtDate(task.completedAt, locale, { hour: "numeric", minute: "2-digit" })}` : ""}</div>
          {!task.activityCode && <>
            <textarea rows={2} disabled={disabled} aria-label={t("tasks.notes")} placeholder={t("tasks.notes")} value={notes} onChange={(e) => setNotes(e.target.value)} />
            {wantsProof && <>
              <input disabled={disabled} aria-label={t("tasks.evidence_note")} placeholder={t("tasks.evidence_note")} value={proof} onChange={(e) => setProof(e.target.value)} />
              <FileLinks ids={[task.evidenceFileId]} />
              {!disabled && <Attach purpose="evidence" max={1} files={files} onChange={(f) => { setFiles(f); if (f[0]) save({ taskId: task.id, evidenceFileId: f[0].id }, (x) => ({ ...x, evidenceFileId: f[0].id })); }} />}
            </>}
            {!disabled && (notes !== (task.notes ?? "") || proof !== (task.evidenceNote ?? "")) && (
              <button onClick={() => { save({ taskId: task.id, notes, evidenceNote: proof }, (x) => ({ ...x, notes, evidenceNote: proof })); onNote(); }}>{t("tasks.save_note")}</button>
            )}
          </>}
        </div>
      )}
    </div>
  );
}
