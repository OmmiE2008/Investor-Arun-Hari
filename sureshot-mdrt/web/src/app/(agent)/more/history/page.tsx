"use client";

import { useMemo, useState } from "react";
import { ErrorBox } from "@/components/ui";
import { Icon } from "@/components/icons";
import { fmtDate, Sheet, shortInr, Skeleton, useAgent, useLoad } from "@/components/agent/shell";
import { api } from "@/lib/api";
import { useI18n } from "@/lib/i18n";

type Report = { id: string; date: string; programmeDay: number; values: Record<string, number>; note?: string; status: "OnTime" | "Late" | "Corrected" | string; submittedAt: string; editable: boolean };
type Correction = { id: string; date: string; proposed: Record<string, number>; current?: Record<string, number>; reason: string; status: "Pending" | "Approved" | "Rejected"; decisionNote?: string; requestedAt?: string };
const CODE_ICON: Record<string, string> = { calls: "phone", prospects: "userplus", meetings: "handshake", presentations: "present", followups: "chat", policies: "policy", premium: "rupee" };
const CODES = ["calls", "prospects", "meetings", "presentations", "followups", "policies", "premium"];

/** A18 Activity history and A39 My reports: past reports with late markers and filters, weekly and monthly summaries, a download, and correction requests. */
export default function HistoryPage() {
  const { t, locale } = useI18n();
  const { on, toast } = useAgent();
  const [days, setDays] = useState(30);
  const [filter, setFilter] = useState("all");
  const [view, setView] = useState<"days" | "weeks" | "months">("days");
  const reports = useLoad<Report[]>(on("daily_execution") ? `/v1/daily/reports?days=${days}` : null);
  const corrections = useLoad<Correction[]>(on("daily_execution") ? "/v1/daily/corrections" : null);
  const [correcting, setCorrecting] = useState<Report | null>(null);
  const [vals, setVals] = useState<Record<string, string>>({});
  const [reason, setReason] = useState("");
  const [err, setErr] = useState<unknown>(null);
  const list = (reports.data ?? []).filter((r) => filter === "all" || (filter === "late" ? r.status === "Late" : r.status !== "Late"));
  const groups = useMemo(() => {
    const m = new Map<string, { label: string; days: number; totals: Record<string, number> }>();
    for (const r of reports.data ?? []) {
      const d = new Date(r.date + "T00:00:00");
      let key: string, label: string;
      if (view === "months") { key = r.date.slice(0, 7); label = d.toLocaleDateString(locale === "en" ? "en-IN" : `${locale}-IN`, { month: "long", year: "numeric" }); }
      else { const mon = new Date(d); mon.setDate(d.getDate() - ((d.getDay() + 6) % 7)); key = mon.toISOString().slice(0, 10); label = t("hist.week_of", { date: fmtDate(key, locale) }); }
      const g = m.get(key) ?? { label, days: 0, totals: {} };
      g.days++;
      for (const [k, v] of Object.entries(r.values)) g.totals[k] = (g.totals[k] ?? 0) + v;
      m.set(key, g);
    }
    return [...m.entries()].sort((a, b) => b[0].localeCompare(a[0])).map(([, g]) => g);
  }, [reports.data, view, locale, t]);
  if (!on("daily_execution")) return <div className="empty">{t("common.off_module")}</div>;

  function download() {
    const rows = [["date", "programme_day", "status", ...CODES, "note"], ...(reports.data ?? []).map((r) => [r.date, String(r.programmeDay), r.status, ...CODES.map((c) => String(r.values[c] ?? "")), (r.note ?? "").replace(/[\r\n,]/g, " ")])];
    const blob = new Blob(["﻿" + rows.map((r) => r.join(",")).join("\n")], { type: "text/csv;charset=utf-8" });
    const a = document.createElement("a"); a.href = URL.createObjectURL(blob); a.download = `my-reports-${days}d.csv`; a.click(); URL.revokeObjectURL(a.href);
  }
  const summary = (v: Record<string, number>) => {
    const some = CODES.filter((c) => v[c]);
    return some.length === 0 ? t("hist.nothing") : (
      <span className="tally">{some.map((c) => <span key={c} title={t(`act.${c}`)} aria-label={`${t(`act.${c}`)} ${v[c]}`}><Icon name={CODE_ICON[c]} size={16} />{c === "premium" ? shortInr(v[c]) : v[c]}</span>)}</span>
    );
  };
  return (
    <div className="stack">
      <div className="seg" role="tablist">
        {(["days", "weeks", "months"] as const).map((v) => <button key={v} role="tab" aria-selected={view === v} className={view === v ? "on" : ""} onClick={() => setView(v)}>{t(`hist.${v}`)}</button>)}
      </div>
      <div className="filters">
        <select aria-label={t("hist.period")} value={days} onChange={(e) => setDays(Number(e.target.value))}>{[7, 30, 90, 365].map((d) => <option key={d} value={d}>{t("hist.last_days", { n: d })}</option>)}</select>
        {view === "days" && <select aria-label={t("hist.status")} value={filter} onChange={(e) => setFilter(e.target.value)}><option value="all">{t("hist.all")}</option><option value="ontime">{t("cal.reported")}</option><option value="late">{t("cal.late")}</option></select>}
        <button className="secondary" disabled={!reports.data?.length} aria-label={t("hist.download")} onClick={download}><Icon name="download" size={20} /></button>
      </div>
      {!reports.data ? <Skeleton h={60} n={4} /> : view === "days" ? (
        list.length === 0 ? <div className="empty">{t("hist.none")}</div> : (
          <div className="list">
            {list.map((r) => (
              <div key={r.id}>
                <div className="grow"><div style={{ fontWeight: 600 }}>{fmtDate(r.date, locale, { weekday: "short", day: "numeric", month: "short" })}</div><div className="sub">{summary(r.values)}</div></div>
                {r.status !== "Late" && r.status !== "Corrected" ? <span className="glyph green" role="img" aria-label={t("hist.on_time")}><Icon name="check" size={20} /></span> : <span className={`chip ${r.status === "Late" ? "amber" : ""}`}>{r.status === "Late" ? t("cal.late") : t("hist.corrected")}</span>}
                {!r.editable && <button className="secondary small" onClick={() => { setCorrecting(r); setVals(Object.fromEntries(CODES.map((c) => [c, String(r.values[c] ?? "")]))); setReason(""); }}>{t("hist.correct")}</button>}
              </div>
            ))}
          </div>
        )
      ) : (
        <div className="list">
          {groups.map((g) => <div key={g.label}><div className="grow"><div style={{ fontWeight: 600 }}>{g.label}</div><div className="sub">{t("hist.reported_days", { n: g.days })} · {summary(g.totals)}</div></div></div>)}
        </div>
      )}
      <section className="stack" style={{ gap: 6 }}>
        {(corrections.data ?? []).length > 0 && <strong>{t("hist.corrections")}</strong>}
        {(corrections.data ?? []).length > 0 && (
          <div className="list">
            {(corrections.data ?? []).map((c) => (
              <div key={c.id}><div className="grow"><div style={{ fontWeight: 600 }}>{fmtDate(c.date, locale)}</div><div className="sub">{c.reason}{c.decisionNote ? ` · ${c.decisionNote}` : ""}</div></div>
                <span className={`chip ${c.status === "Approved" ? "green" : c.status === "Pending" ? "amber" : "red"}`}>{t(`status.${c.status}`)}</span></div>
            ))}
          </div>
        )}
      </section>
      {correcting && (
        <Sheet title={t("hist.request_correction")} onClose={() => setCorrecting(null)}>
          <div className="muted" style={{ fontSize: "0.85rem" }}>{fmtDate(correcting.date, locale, { weekday: "long", day: "numeric", month: "long" })} · {t("hist.correction_help")}</div>
          <div className="pair wrap">
            {CODES.map((c) => <label key={c}>{t(`act.${c}`)}<input type="number" min={0} inputMode="numeric" value={vals[c] ?? ""} onChange={(e) => setVals({ ...vals, [c]: e.target.value })} /></label>)}
          </div>
          <label>{t("hist.reason")}<textarea rows={2} value={reason} onChange={(e) => setReason(e.target.value)} /></label>
          <ErrorBox error={err} />
          <button disabled={reason.trim().length < 5} onClick={async () => {
            try {
              const values = Object.fromEntries(Object.entries(vals).filter(([, v]) => v !== "").map(([k, v]) => [k, Number(v)]));
              await api("/v1/daily/corrections", { method: "POST", json: { date: correcting.date, values, reason } });
              setCorrecting(null); toast(t("hist.correction_sent")); corrections.reload();
            } catch (e) { setErr(e); }
          }}>{t("mentor.send")}</button>
        </Sheet>
      )}
    </div>
  );
}
