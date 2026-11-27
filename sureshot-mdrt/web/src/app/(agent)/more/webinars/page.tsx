"use client";

import { useState } from "react";
import { ErrorBox } from "@/components/ui";
import { fmtDate, Skeleton, useLoad } from "@/components/agent/shell";
import { Tabs } from "@/components/admin/kit";
import { api } from "@/lib/api";
import { useI18n } from "@/lib/i18n";

type Webinar = { id: string; title: string; description: string; trainer: string; startsAt: string; endsAt: string; status: string; mandatory: boolean;
  registrationRequired: boolean; isRegistered: boolean; attended: boolean; canJoin: boolean; joinUrl?: string; recordingUrl?: string; myRating?: number };

/** Webinars: register, join inside the window, watch recordings and rate sessions. */
export default function WebinarsPage() {
  const { t, locale } = useI18n();
  const [tab, setTab] = useState("upcoming");
  const upcoming = useLoad<Webinar[]>("/v1/webinars");
  const past = useLoad<Webinar[]>("/v1/webinars/history");
  const [error, setError] = useState<unknown>(null);
  const act = async (fn: () => Promise<unknown>) => { try { setError(null); await fn(); upcoming.reload(); past.reload(); } catch (e) { setError(e); } };
  const list = tab === "upcoming" ? upcoming.data : past.data;
  return (
    <div className="stack">
      <Tabs tabs={[["upcoming", t("webinar.upcoming")], ["past", t("webinar.past")]]} value={tab} onChange={setTab} />
      <ErrorBox error={error} />
      {!list ? <Skeleton h={90} n={3} /> : list.length === 0 ? <div className="empty">{t("webinar.none")}</div> : list.map((w) => (
        <section key={w.id} className="card stack" style={{ gap: 6 }}>
          <div className="row"><a href={`/learn/webinars/${w.id}`} style={{ color: "inherit" }}><strong>{w.title}</strong></a><span className="spacer" />{w.mandatory && <span className="chip">{t("webinar.mandatory")}</span>}</div>
          <div className="muted" style={{ fontSize: "0.85rem" }}>{fmtDate(w.startsAt, locale, { weekday: "short", day: "numeric", month: "short", hour: "numeric", minute: "2-digit" })} · {w.trainer}</div>
          {w.description && <div style={{ fontSize: "0.9rem" }}>{w.description}</div>}
          <div className="row">
            {tab === "upcoming" && w.registrationRequired && !w.isRegistered && <button className="small" onClick={() => act(() => api(`/v1/webinars/${w.id}/register`, { method: "POST" }))}>{t("webinar.register")}</button>}
            {tab === "upcoming" && w.isRegistered && <span className="chip">{t("webinar.registered")}</span>}
            {tab === "upcoming" && w.canJoin && <button className="small" onClick={() => act(async () => { const r = await api<Webinar>(`/v1/webinars/${w.id}/join`, { method: "POST" }); if (r.joinUrl) window.open(r.joinUrl, "_blank", "noopener"); })}>{t("webinar.join")}</button>}
            {tab === "upcoming" && w.isRegistered && !w.canJoin && <button className="secondary small" onClick={() => act(() => api(`/v1/webinars/${w.id}/unregister`, { method: "POST" }))}>{t("webinar.unregister")}</button>}
            {tab === "past" && w.attended && <span className="chip">{t("webinar.attended")}</span>}
            {tab === "past" && w.recordingUrl && <a className="button small secondary" href={w.recordingUrl} target="_blank" rel="noopener">{t("webinar.recording")}</a>}
          </div>
          {tab === "past" && w.attended && !w.myRating && (
            <div className="row" style={{ gap: 4 }}>
              <span className="muted" style={{ fontSize: "0.85rem" }}>{t("webinar.rate")}</span>
              {[1, 2, 3, 4, 5].map((n) => <button key={n} className="secondary small" onClick={() => act(() => api(`/v1/webinars/${w.id}/feedback`, { method: "POST", json: { rating: n } }))}>{n}★</button>)}
            </div>
          )}
        </section>
      ))}
    </div>
  );
}
