"use client";

import { useRouter } from "next/navigation";
import { Brand, Loading } from "@/components/ui";
import { logout } from "@/lib/api";
import { useI18n } from "@/lib/i18n";
import { useSession } from "@/lib/useSession";

/** A15 Home. In sprint 1 it shows the programme countdown and the next step. */
export default function HomePage() {
  const router = useRouter();
  const { t, locale } = useI18n();
  const { me, loading } = useSession({ require: "agent" });

  if (loading || !me) return <main className="agent-shell"><Loading /></main>;
  const c = me.cohort;
  const total = c?.endDate && c.day1Date ? Math.round((Date.parse(c.endDate) - Date.parse(c.day1Date)) / 86400000) + 1 : 365;
  const fmt = (d: string) => new Date(d + "T00:00:00").toLocaleDateString(locale === "en" ? "en-IN" : `${locale}-IN`, { day: "numeric", month: "long", year: "numeric" });

  return (
    <main className="agent-shell stack">
      <div className="row">
        <Brand />
        <span className="spacer" />
        <button className="secondary small" onClick={async () => { await logout(); router.replace("/login"); }}>{t("common.sign_out")}</button>
      </div>
      <h1>{t("home.welcome", { name: me.fullName.split(" ")[0] })}</h1>
      {c?.programmeDay ? (
        <section className="card stack">
          <strong>{t("home.day", { day: c.programmeDay, total })}</strong>
          <div className="progress" aria-hidden><div style={{ width: `${(100 * c.programmeDay) / total}%` }} /></div>
        </section>
      ) : (
        <section className="card">{c?.day1Date ? t("home.starts", { date: fmt(c.day1Date) }) : t("home.not_scheduled")}</section>
      )}
      <section className="card stack">
        <strong>{t("home.next_title")}</strong>
        <span>{t("home.assessment_soon")}</span>
      </section>
    </main>
  );
}
