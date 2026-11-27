"use client";

import { useState } from "react";
import { ErrorBox } from "@/components/ui";
import { fmtDate, Sheet, useAgent, useLoad } from "@/components/agent/shell";
import { api } from "@/lib/api";
import { useI18n } from "@/lib/i18n";

type Leave = { id: string; from: string; to: string; days: number; reason: string; status: "Pending" | "Approved" | "Rejected" | "Cancelled"; decisionNote?: string };

export default function LeavePage() {
  const { t, locale } = useI18n();
  const { toast } = useAgent();
  const { data, reload } = useLoad<Leave[]>("/v1/leave");
  const balance = useLoad<{ allowancePerYear: number; allowancePerMonth: number; used: number; pending: number; remaining: number }>("/v1/leave/balance");
  const [open, setOpen] = useState(false);
  const today = new Date(Date.now() + 5.5 * 3600e3).toISOString().slice(0, 10);
  const [f, setF] = useState({ from: today, to: today, reason: "" });
  const [error, setError] = useState<unknown>(null);
  return (
    <div className="stack">
      {balance.data && (
        <section className="card row" style={{ gap: 12, flexWrap: "wrap" }}>
          <div className="grow"><div className="muted" style={{ fontSize: "0.8rem" }}>{t("leave.remaining")}</div><strong style={{ fontSize: "1.6rem" }}>{balance.data.remaining}</strong></div>
          <div className="sub">{t("leave.balance_line", { year: balance.data.allowancePerYear, month: balance.data.allowancePerMonth, used: balance.data.used, pending: balance.data.pending })}</div>
        </section>
      )}
      <button style={{ minHeight: 50 }} onClick={() => setOpen(true)}>+ {t("leave.request")}</button>
      <div className="muted" style={{ fontSize: "0.78rem" }}>{t("leave.rule")}</div>
      {data && data.length === 0 && <div className="empty">{t("leave.none")}</div>}
      <div className="list">
        {(data ?? []).map((l) => (
          <div key={l.id}>
            <div className="grow"><div style={{ fontWeight: 600 }}>{fmtDate(l.from, locale)} – {fmtDate(l.to, locale)} ({l.days})</div><div className="sub">{l.reason}{l.decisionNote ? ` · ${l.decisionNote}` : ""}</div></div>
            <span className={`chip ${l.status === "Approved" ? "green" : l.status === "Pending" ? "amber" : "red"}`}>{t(`status.${l.status}`)}</span>
            {l.status === "Pending" && <button className="secondary small" onClick={async () => { await api(`/v1/leave/${l.id}/cancel`, { method: "POST" }); reload(); }}>{t("leave.cancel")}</button>}
          </div>
        ))}
      </div>
      {open && (
        <Sheet title={t("leave.request")} onClose={() => setOpen(false)}>
          <div className="grid-2">
            <label>{t("leave.from")}<input type="date" min={today} value={f.from} onChange={(e) => setF({ ...f, from: e.target.value, to: e.target.value > f.to ? e.target.value : f.to })} /></label>
            <label>{t("leave.to")}<input type="date" min={f.from} value={f.to} onChange={(e) => setF({ ...f, to: e.target.value })} /></label>
          </div>
          <label>{t("leave.reason")}<input value={f.reason} onChange={(e) => setF({ ...f, reason: e.target.value })} /></label>
          <ErrorBox error={error} />
          <button onClick={async () => { try { await api("/v1/leave", { method: "POST", json: f }); setOpen(false); toast(t("common.saved")); reload(); balance.reload(); } catch (e) { setError(e); } }}>{t("mentor.send")}</button>
        </Sheet>
      )}
    </div>
  );
}
