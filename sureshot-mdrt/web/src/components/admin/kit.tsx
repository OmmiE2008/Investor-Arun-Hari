"use client";

import { useCallback, useEffect, useState } from "react";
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
          {label}{n ? <span className="badge Pending" style={{ marginLeft: 6 }}>{n}</span> : null}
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
