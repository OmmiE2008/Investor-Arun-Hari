"use client";

import { useCallback, useEffect, useRef, useState } from "react";
import { Icon } from "@/components/icons";
import { ErrorBox } from "@/components/ui";
import { api } from "@/lib/api";

export const inr = (n: number) => "₹" + Math.round(n ?? 0).toLocaleString("en-IN");
export const day = (d?: string) => (d ? new Date(d.length === 10 ? d + "T00:00:00" : d).toLocaleDateString("en-IN", { day: "numeric", month: "short", year: "numeric" }) : "");
export const when = (d?: string) => (d ? new Date(d).toLocaleString("en-IN", { day: "numeric", month: "short", hour: "numeric", minute: "2-digit" }) : "");

export function useAdminLoad<T>(path: string | null) {
  const [data, setData] = useState<T | null>(null);
  const [error, setError] = useState<unknown>(null);
  const reload = useCallback(async () => {
    if (!path) return;
    try { setData(await api<T>(path)); setError(null); } catch (e) { setError(e); }
  }, [path]);
  useEffect(() => { reload(); }, [reload]);
  return { data, error, reload, setData };
}

/** Approve in one click; reject opens an inline reason box (no pop-ups, no page change). */
export function Decide({ onApprove, onReject, approveLabel = "Approve", rejectLabel = "Reject", needReasonToApprove = false }:
  { onApprove: (note: string | null) => Promise<unknown>; onReject: (note: string) => Promise<unknown>; approveLabel?: string; rejectLabel?: string; needReasonToApprove?: boolean }) {
  const [mode, setMode] = useState<"idle" | "reject" | "approve">("idle");
  const [note, setNote] = useState("");
  const [error, setError] = useState<unknown>(null);
  const [busy, setBusy] = useState(false);
  const run = async (fn: () => Promise<unknown>) => { setBusy(true); setError(null); try { await fn(); setMode("idle"); setNote(""); } catch (e) { setError(e); } finally { setBusy(false); } };
  if (mode !== "idle")
    return (
      <div className="stack" style={{ gap: 6, minWidth: 220 }}>
        <input autoFocus placeholder={mode === "reject" ? "Reason (the agent sees this)" : "Note"} value={note} onChange={(e) => setNote(e.target.value)}
          onKeyDown={(e) => e.key === "Enter" && note.trim() && run(() => (mode === "reject" ? onReject(note) : onApprove(note)))} />
        <div className="row">
          <button className="small" disabled={busy || !note.trim()} onClick={() => run(() => (mode === "reject" ? onReject(note) : onApprove(note)))}>Confirm {mode === "reject" ? rejectLabel.toLowerCase() : approveLabel.toLowerCase()}</button>
          <button className="secondary small" onClick={() => setMode("idle")}>Cancel</button>
        </div>
        <ErrorBox error={error} />
      </div>
    );
  return (
    <div className="stack" style={{ gap: 4 }}>
      <div className="row">
        <button className="small" disabled={busy} onClick={() => (needReasonToApprove ? setMode("approve") : run(() => onApprove(null)))}>{approveLabel}</button>
        <button className="secondary small" disabled={busy} onClick={() => setMode("reject")}>{rejectLabel}</button>
      </div>
      <ErrorBox error={error} />
    </div>
  );
}

export function Tabs({ tabs, value, onChange }: { tabs: [string, string, number?][]; value: string; onChange: (v: string) => void }) {
  return (
    <div className="tabs" role="tablist">
      {tabs.map(([k, label, n]) => (
        <button key={k} role="tab" aria-selected={value === k} className={value === k ? "on" : ""} onClick={() => onChange(k)}>
          {label}{n ? <span className="count-pill">{n}</span> : null}
        </button>
      ))}
    </div>
  );
}

export type CohortOpt = { id: string; name: string };
export function CohortPicker({ value, onChange, allLabel = "All cohorts" }: { value: string; onChange: (v: string) => void; allLabel?: string }) {
  const { data } = useAdminLoad<CohortOpt[]>("/v1/admin/cohorts");
  return (
    <select value={value} onChange={(e) => onChange(e.target.value)} aria-label="Cohort" style={{ maxWidth: 260 }}>
      <option value="">{allLabel}</option>
      {(data ?? []).map((c) => <option key={c.id} value={c.id}>{c.name}</option>)}
    </select>
  );
}

export type Band = "green" | "amber" | "red";
export const BAND_LABEL: Record<Band, string> = { green: "On track", amber: "Average", red: "Needs attention" };
/** Coloured performance pill used in every admin list, so a coordinator sees who needs help at a glance. */
export function PerfBadge({ score, band }: { score?: number | null; band?: Band | null }) {
  if (score == null || !band) return <span className="muted">–</span>;
  return <span className={`perf-badge ${band}`} title={BAND_LABEL[band]}>{score}</span>;
}

/** Codes such as verified_premium or auth.lockout_minutes, in words. */
export const words = (code: string) => { const w = code.split(".").pop()!.replace(/_/g, " "); return (w.charAt(0).toUpperCase() + w.slice(1)).replace(/\b(ai|mdrt|fyp|mfa)\b/gi, (x) => x.toUpperCase()).replace("Whatsapp", "WhatsApp"); };

/** A dialog in the page. Escape, the backdrop and Close all shut it. */
export function Modal({ title, onClose, children, wide }: { title: string; onClose: () => void; children: React.ReactNode; wide?: boolean }) {
  const ref = useRef<HTMLDialogElement>(null);
  useEffect(() => { const d = ref.current; if (d && !d.open) d.showModal(); }, []);
  return (
    <dialog ref={ref} className={wide ? "wide" : ""} aria-label={title} onCancel={(e) => { e.preventDefault(); onClose(); }} onClick={(e) => e.target === ref.current && onClose()}>
      <div className="stack">
        <div className="row"><strong className="dialog-title">{title}</strong><span className="spacer" /><button type="button" className="icon-btn" aria-label="Close" onClick={onClose}><Icon name="close" size={20} /></button></div>
        {children}
      </div>
    </dialog>
  );
}

type Question = { title: string; hint?: string; confirm: string; placeholder?: string; start?: string; quick?: string[]; noText?: boolean };
/** Asks for a reason or a message in the page instead of a browser pop-up. Common answers are one tap. Resolves to null when cancelled. */
export function useAsk(): [(q: Question) => Promise<string | null>, React.ReactNode] {
  const [q, setQ] = useState<(Question & { done: (v: string | null) => void }) | null>(null);
  const [text, setText] = useState("");
  const ask = useCallback((x: Question) => new Promise<string | null>((done) => { setText(x.start ?? ""); setQ({ ...x, done }); }), []);
  const finish = (v: string | null) => { q?.done(v); setQ(null); };
  const node = q && (
    <Modal title={q.title} onClose={() => finish(null)}>
      {q.hint && <p className="muted" style={{ margin: 0 }}>{q.hint}</p>}
      {q.quick && <div className="row">{q.quick.map((r) => <button key={r} type="button" className={`chip-btn ${text === r ? "on" : ""}`} onClick={() => setText(r)}>{r}</button>)}</div>}
      {!q.noText && <textarea autoFocus rows={2} value={text} placeholder={q.placeholder ?? "Reason"} aria-label={q.placeholder ?? "Reason"} onChange={(e) => setText(e.target.value)} />}
      <div className="row"><button type="button" disabled={!q.noText && !text.trim()} onClick={() => finish(q.noText ? "yes" : text.trim())}>{q.confirm}</button><button type="button" className="secondary" onClick={() => finish(null)}>Cancel</button></div>
    </Modal>
  );
  return [ask, node];
}

export function Toggle({ on, label, onChange, disabled }: { on: boolean; label: string; onChange: () => void; disabled?: boolean }) {
  return <button type="button" role="switch" aria-checked={on} aria-label={label} disabled={disabled} className="toggle" onClick={onChange}><i /></button>;
}

/** Says that a list is clear, so an empty page reads as good news and not as a fault. */
export function Clear({ children }: { children: React.ReactNode }) {
  return <div className="clear"><span className="ic green"><Icon name="check" size={22} /></span>{children}</div>;
}

export function Pager({ page, pages, onPage }: { page: number; pages: number; onPage: (p: number) => void }) {
  if (pages <= 1) return null;
  return (
    <div className="row pager">
      <button type="button" className="secondary small" disabled={page === 1} onClick={() => onPage(page - 1)}>Previous</button>
      <span className="muted">Page {page} of {pages}</span>
      <button type="button" className="secondary small" disabled={page >= pages} onClick={() => onPage(page + 1)}>Next</button>
    </div>
  );
}
