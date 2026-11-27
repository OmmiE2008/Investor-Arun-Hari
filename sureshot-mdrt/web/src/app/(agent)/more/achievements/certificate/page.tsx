"use client";

import { useSearchParams } from "next/navigation";
import { Suspense } from "react";
import { Skeleton, useAgent, useLoad } from "@/components/agent/shell";
import { useI18n } from "@/lib/i18n";

type Mine = { id: string; name: string; description: string; earnedAt?: string; evidence?: string };
type Course = { id: string; title: string; lessons: number; completed: number };

/** A printable certificate for an earned achievement or a completed course. "Download" uses the browser's Save as PDF, which keeps Indian scripts. */
function Certificate() {
  const { t, locale } = useI18n();
  const { me } = useAgent();
  const q = useSearchParams();
  const a = q.get("a"), c = q.get("c");
  const mine = useLoad<Mine[]>(a ? "/v1/achievements" : null);
  const courses = useLoad<Course[]>(c ? "/v1/academy/courses" : null);
  const ach = mine.data?.find((x) => x.id === a && x.earnedAt);
  const course = courses.data?.find((x) => x.id === c && x.lessons > 0 && x.completed >= x.lessons);
  if ((a && !mine.data) || (c && !courses.data)) return <Skeleton h={300} />;
  if (!ach && !course) return <div className="empty">{t("ach.no_certificate")}</div>;
  const title = ach ? ach.name : course!.title;
  const date = ach?.earnedAt ?? new Date().toISOString();
  return (
    <div className="stack">
      <style>{`@media print { .topbar, .tabbar, .no-print { display: none !important; } .app { padding: 0 !important; } }`}</style>
      <button className="no-print" onClick={() => window.print()}>⬇ {t("ach.download_pdf")}</button>
      <section className="card stack" style={{ textAlign: "center", border: "3px double #c8102e", padding: 28, gap: 10 }}>
        <div className="brand" style={{ fontSize: "1.3rem" }}>SURESHOT <span>MDRT</span></div>
        <div className="eyebrow">{ach ? t("ach.cert_achievement") : t("ach.cert_course")}</div>
        <div style={{ fontSize: "0.95rem" }}>{t("ach.cert_presented")}</div>
        <strong style={{ fontSize: "1.6rem" }}>{me.fullName}</strong>
        <div style={{ fontSize: "0.95rem" }}>{ach ? t("ach.cert_for") : t("ach.cert_completed")}</div>
        <strong style={{ fontSize: "1.25rem" }}>{title}</strong>
        {ach?.description && <div className="muted">{ach.description}</div>}
        <div className="muted" style={{ fontSize: "0.85rem" }}>{me.cohort?.name} · {new Date(date).toLocaleDateString(locale === "en" ? "en-IN" : `${locale}-IN`, { day: "numeric", month: "long", year: "numeric" })}</div>
        <div className="muted" style={{ fontSize: "0.7rem" }}>{t("ach.cert_ref")}: {(ach?.id ?? course!.id).slice(0, 8).toUpperCase()}</div>
      </section>
    </div>
  );
}

export default function CertificatePage() {
  return <Suspense fallback={<Skeleton h={300} />}><Certificate /></Suspense>;
}
