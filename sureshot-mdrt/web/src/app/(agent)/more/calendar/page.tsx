"use client";

import { useMemo, useState } from "react";
import { EventList, EventItem } from "@/components/agent/events";
import { Skeleton, useLoad } from "@/components/agent/shell";
import { useI18n } from "@/lib/i18n";

type Day = { date: string; programmeDay?: number; state: string; events: EventItem[] };

/** Month view: every day coloured by its report state, events listed below. */
export default function CalendarPage() {
  const { t, locale } = useI18n();
  const [month, setMonth] = useState(() => { const d = new Date(); return new Date(d.getFullYear(), d.getMonth(), 1); });
  const from = month.toISOString().slice(0, 8) + "01";
  const last = new Date(month.getFullYear(), month.getMonth() + 1, 0);
  const to = `${last.getFullYear()}-${String(last.getMonth() + 1).padStart(2, "0")}-${String(last.getDate()).padStart(2, "0")}`;
  const fromIso = `${month.getFullYear()}-${String(month.getMonth() + 1).padStart(2, "0")}-01`;
  const { data } = useLoad<Day[]>(`/v1/daily/calendar?from=${fromIso}&to=${to}`);
  const lead = (month.getDay() + 6) % 7; // Monday first
  const events = useMemo(() => (data ?? []).flatMap((d) => d.events), [data]);
  void from;
  const weekdays = Array.from({ length: 7 }, (_, i) => new Date(2024, 0, 1 + i).toLocaleDateString(locale === "en" ? "en-IN" : `${locale}-IN`, { weekday: "narrow" }));
  return (
    <div className="stack">
      <div className="row">
        <button className="secondary small" onClick={() => setMonth(new Date(month.getFullYear(), month.getMonth() - 1, 1))}>‹</button>
        <strong className="grow" style={{ flex: 1, textAlign: "center" }}>{month.toLocaleDateString(locale === "en" ? "en-IN" : `${locale}-IN`, { month: "long", year: "numeric" })}</strong>
        <button className="secondary small" onClick={() => setMonth(new Date(month.getFullYear(), month.getMonth() + 1, 1))}>›</button>
      </div>
      {!data ? <Skeleton h={260} /> : (
        <div className="cal">
          {weekdays.map((w, i) => <div key={i} className="hd">{w}</div>)}
          {Array.from({ length: lead }, (_, i) => <div key={`x${i}`} />)}
          {data.map((d) => <div key={d.date} className={`d ${d.state}`} title={d.state}>{Number(d.date.slice(8))}</div>)}
        </div>
      )}
      <div className="legend">
        <span className="chip green">{t("cal.reported")}</span><span className="chip amber">{t("cal.late")}</span><span className="chip red">{t("cal.missed")}</span>
        <span className="chip" style={{ background: "#e8eefc", color: "#2f4fb0" }}>{t("cal.leave")} / {t("cal.holiday")}</span>
      </div>
      <EventList events={events} />
    </div>
  );
}
