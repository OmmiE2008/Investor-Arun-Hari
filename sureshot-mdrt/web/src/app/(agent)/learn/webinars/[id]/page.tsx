"use client";

import Link from "next/link";
import { useParams } from "next/navigation";
import { useState } from "react";
import { ErrorBox } from "@/components/ui";
import { fmtDate, Skeleton, useLoad } from "@/components/agent/shell";
import { FileLinks } from "@/components/agent/attach";
import { api } from "@/lib/api";
import { useI18n } from "@/lib/i18n";

type Webinar = { id: string; title: string; description: string; kind: string; category?: string; trainer: string; locale: string; startsAt: string; endsAt: string; timeZone: string; provider: string;
  status: string; mandatory: boolean; capacity?: number; registered: number; registrationRequired: boolean; isRegistered: boolean; attended: boolean; joinUrl?: string; canJoin: boolean;
  recordingUrl?: string; recordingFileId?: string; resources?: string; quizLessonId?: string; myRating?: number };

/** A22 Webinar details and A23 Recordings: session, trainer, local and session time zone, join link, attendance rule, reminders, recording, resources and quiz. */
export default function WebinarDetail() {
  const { id } = useParams<{ id: string }>();
  const { t, locale } = useI18n();
  const { data, error, reload } = useLoad<Webinar>(`/v1/webinars/${id}`);
  const [err, setErr] = useState<unknown>(null);
  if (error) return <ErrorBox error={error} />;
  if (!data) return <Skeleton h={120} n={2} />;
  const w = data;
  const local = (d: string) => fmtDate(d, locale, { weekday: "long", day: "numeric", month: "long", hour: "numeric", minute: "2-digit" });
  const sessionTz = new Date(w.startsAt).toLocaleString("en-IN", { timeZone: w.timeZone || "Asia/Kolkata", hour: "numeric", minute: "2-digit", timeZoneName: "short" });
  const act = async (path: string, json?: unknown) => { try { setErr(null); const r = await api<{ joinUrl?: string }>(`/v1/webinars/${w.id}/${path}`, { method: "POST", json }); reload(); return r; } catch (e) { setErr(e); } };
  return (
    <div className="stack">
      <Link className="button secondary small" style={{ alignSelf: "flex-start" }} href="/more/webinars">← {t("more.webinars")}</Link>
      <section className="card stack" style={{ gap: 6 }}>
        <div className="row" style={{ flexWrap: "wrap", gap: 6 }}><strong style={{ fontSize: "1.15rem" }}>{w.title}</strong><span className="spacer" />{w.mandatory && <span className="chip red">{t("webinar.mandatory")}</span>}<span className="chip">{t(`wstatus.${w.status}`)}</span></div>
        <div>{local(w.startsAt)} – {new Date(w.endsAt).toLocaleTimeString(locale === "en" ? "en-IN" : `${locale}-IN`, { hour: "numeric", minute: "2-digit" })}</div>
        <div className="muted" style={{ fontSize: "0.8rem" }}>{t("wd.session_time", { time: sessionTz, tz: w.timeZone })}</div>
        <div className="muted">{t("wd.trainer", { name: w.trainer })} · {w.provider}{w.category ? ` · ${w.category}` : ""}</div>
        {w.description && <div style={{ whiteSpace: "pre-wrap" }}>{w.description}</div>}
        {w.capacity && <div className="muted" style={{ fontSize: "0.8rem" }}>{t("wd.seats", { taken: w.registered, total: w.capacity })}</div>}
      </section>
      <section className="card stack" style={{ gap: 6 }}>
        <strong>{t("wd.attendance_rule")}</strong>
        <div className="muted" style={{ fontSize: "0.85rem" }}>{t(w.registrationRequired ? "wd.rule_register" : "wd.rule_open")}</div>
        <div className="muted" style={{ fontSize: "0.85rem" }}>{t("wd.reminders")}</div>
        {w.attended && <span className="chip green" style={{ alignSelf: "flex-start" }}>✓ {t("webinar.attended")}</span>}
      </section>
      <ErrorBox error={err} />
      {w.status === "Scheduled" || w.status === "Live" ? (
        <div className="row">
          {w.registrationRequired && !w.isRegistered && <button onClick={() => act("register")}>{t("webinar.register")}</button>}
          {w.registrationRequired && w.isRegistered && <button className="secondary" onClick={() => act("unregister")}>{t("webinar.unregister")}</button>}
          {w.canJoin && <button onClick={async () => { const r = await act("join"); const url = r?.joinUrl ?? w.joinUrl; if (url) window.open(url, "_blank", "noopener,noreferrer"); }}>{t("webinar.join")}</button>}
        </div>
      ) : null}
      {(w.recordingUrl || w.recordingFileId) && (
        <section className="card stack" style={{ gap: 6 }}>
          <strong>{t("webinar.recording")}</strong>
          {w.recordingUrl && <a className="button secondary" href={w.recordingUrl} target="_blank" rel="noopener noreferrer">▶ {t("wd.watch")}</a>}
          <FileLinks ids={[w.recordingFileId]} />
          <div className="muted" style={{ fontSize: "0.78rem" }}>{t("wd.recording_access")}</div>
        </section>
      )}
      {w.resources && <section className="card stack" style={{ gap: 4 }}><strong>{t("wd.resources")}</strong><div style={{ whiteSpace: "pre-wrap" }}>{w.resources}</div></section>}
      {w.quizLessonId && <Link className="button secondary" href={`/learn/lesson/${w.quizLessonId}`}>{t("wd.quiz")}</Link>}
      {w.status === "Completed" && w.attended && !w.myRating && (
        <div className="row" style={{ gap: 4, flexWrap: "wrap" }}><span className="muted">{t("webinar.rate")}</span>
          {[1, 2, 3, 4, 5].map((n) => <button key={n} className="secondary small" onClick={() => act("feedback", { rating: n })}>{n}★</button>)}</div>
      )}
    </div>
  );
}
