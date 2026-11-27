"use client";

import { useState } from "react";
import { ErrorBox } from "@/components/ui";
import { fmtDate, Skeleton, useLoad } from "@/components/agent/shell";
import { api } from "@/lib/api";
import { useI18n } from "@/lib/i18n";

type Req = { id: string; kind: "Export" | "Deletion" | "Correction"; details?: string; status: string; requestedAt: string; dueAt: string; decisionNote?: string; canDownload: boolean };
const KINDS = [["Export", 0, "privacy.export"], ["Correction", 2, "privacy.correction"], ["Deletion", 1, "privacy.deletion"]] as const;

/** Data rights: ask for a copy, a correction or deletion, and download a completed export. */
export default function PrivacyPage() {
  const { t, locale } = useI18n();
  const mine = useLoad<Req[]>("/v1/me/privacy-requests");
  const [kind, setKind] = useState<number | null>(null);
  const [details, setDetails] = useState("");
  const [error, setError] = useState<unknown>(null);
  const download = async (id: string) => {
    try {
      const data = await api<unknown>(`/v1/me/privacy-requests/${id}/download`);
      const url = URL.createObjectURL(new Blob([JSON.stringify(data, null, 2)], { type: "application/json" }));
      const a = document.createElement("a"); a.href = url; a.download = "sureshot-my-data.json"; a.click(); URL.revokeObjectURL(url);
    } catch (e) { setError(e); }
  };
  if (!mine.data) return <Skeleton h={60} n={2} />;
  return (
    <div className="stack">
      <p className="muted" style={{ margin: 0 }}>{t("privacy.intro")}</p>
      <div className="row" style={{ flexWrap: "wrap" }}>
        {KINDS.map(([, n, key]) => <button key={n} className={kind === n ? "small" : "secondary small"} onClick={() => setKind(n)}>{t(key)}</button>)}
      </div>
      {kind !== null && (
        <section className="card stack" style={{ gap: 6 }}>
          {kind === 1 && <div className="alert error">{t("privacy.deletion_warning")}</div>}
          <textarea rows={3} placeholder={t("privacy.details")} value={details} onChange={(e) => setDetails(e.target.value)} />
          <button onClick={async () => {
            try { await api("/v1/me/privacy-requests", { method: "POST", json: { kind, details: details || null } }); setKind(null); setDetails(""); setError(null); mine.reload(); } catch (e) { setError(e); }
          }}>{t("privacy.send")}</button>
        </section>
      )}
      <ErrorBox error={error} />
      {mine.data.map((r) => (
        <section key={r.id} className="card stack" style={{ gap: 4 }}>
          <div className="row"><strong>{t(KINDS.find((k) => k[0] === r.kind)![2])}</strong><span className="spacer" /><span className="chip">{r.status}</span></div>
          <span className="muted" style={{ fontSize: "0.85rem" }}>{fmtDate(r.requestedAt, locale)} → {fmtDate(r.dueAt, locale)}</span>
          {r.decisionNote && <div className="bubble">{r.decisionNote}</div>}
          <div className="row">
            {r.canDownload && <button className="small" onClick={() => download(r.id)}>{t("privacy.download")}</button>}
            {r.status === "Pending" && <button className="secondary small" onClick={async () => { await api(`/v1/me/privacy-requests/${r.id}/cancel`, { method: "POST" }).catch(setError); mine.reload(); }}>{t("privacy.cancel")}</button>}
          </div>
        </section>
      ))}
    </div>
  );
}
