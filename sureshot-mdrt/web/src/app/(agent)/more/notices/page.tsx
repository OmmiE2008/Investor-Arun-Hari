"use client";

import { useState } from "react";
import { ErrorBox } from "@/components/ui";
import { fmtDate, Skeleton, useLoad } from "@/components/agent/shell";
import { api } from "@/lib/api";
import { useI18n } from "@/lib/i18n";

type Notice = { id: string; kind: string; reason: string; issuedAt: string; status: string; appealText?: string; decision?: string };

export default function NoticesPage() {
  const { t, locale } = useI18n();
  const { data, reload } = useLoad<Notice[]>("/v1/notices");
  const [appealing, setAppealing] = useState<string | null>(null);
  const [text, setText] = useState("");
  const [error, setError] = useState<unknown>(null);
  if (!data) return <Skeleton h={80} />;
  if (data.length === 0) return <div className="empty">{t("notice.none")}</div>;
  return (
    <div className="stack">
      {data.map((n) => (
        <section key={n.id} className="card stack" style={{ gap: 8 }}>
          <div className="row"><strong>{n.kind}</strong><span className="muted">{fmtDate(n.issuedAt, locale)}</span><span className="spacer" /><span className="chip">{n.status}</span></div>
          <div>{n.reason}</div>
          {n.appealText && <div className="bubble me">{n.appealText}</div>}
          {n.decision && <div className="bubble">{n.decision}</div>}
          {n.status === "Open" && appealing !== n.id && (
            <div className="row">
              <button className="small" onClick={async () => { await api(`/v1/notices/${n.id}/acknowledge`, { method: "POST" }); reload(); }}>{t("notice.ack")}</button>
              <button className="secondary small" onClick={() => setAppealing(n.id)}>{t("notice.appeal")}</button>
            </div>
          )}
          {appealing === n.id && (
            <>
              <textarea rows={3} placeholder={t("notice.appeal_text")} value={text} onChange={(e) => setText(e.target.value)} />
              <ErrorBox error={error} />
              <button onClick={async () => { try { await api(`/v1/notices/${n.id}/appeal`, { method: "POST", json: { text } }); setAppealing(null); setText(""); reload(); } catch (e) { setError(e); } }}>{t("mentor.send")}</button>
            </>
          )}
        </section>
      ))}
    </div>
  );
}
