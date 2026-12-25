"use client";

import Link from "next/link";
import { useState } from "react";
import { Icon } from "@/components/icons";
import { fmtDate, useAgent } from "@/components/agent/shell";
import { api } from "@/lib/api";
import { useI18n } from "@/lib/i18n";

export type EventItem = { id: string; date: string; startTime?: string; kind: "Task" | "Webinar" | "Deadline" | "Event" | "Holiday"; title: string; description?: string; joinUrl?: string; mandatory: boolean; attended: boolean };
export const ACTIVITIES = ["calls", "prospects", "meetings", "presentations", "policies", "premium"] as const;

const clock = (time: string | undefined, locale: string) => (time ? new Date(`2000-01-01T${time}`).toLocaleTimeString(locale === "en" ? "en-IN" : `${locale}-IN`, { hour: "numeric", minute: "2-digit" }) : "");

/** Joining an event also marks attendance, so it is one tap everywhere. */
function useJoin() {
  const { t } = useI18n();
  const { toast } = useAgent();
  const [done, setDone] = useState<Record<string, boolean>>({});
  async function join(e: EventItem) {
    const r = await api<{ joinUrl?: string }>(`/v1/daily/events/${e.id}/attend`, { method: "POST" }).catch(() => null);
    setDone((d) => ({ ...d, [e.id]: true }));
    if (r?.joinUrl) window.open(r.joinUrl, "_blank", "noopener");
    else toast(t("common.saved"));
  }
  return { done, join };
}

/** The next thing on the calendar in one line. The rest is one tap away. */
export function NextEvent({ events, today }: { events: EventItem[]; today: string }) {
  const { t, locale } = useI18n();
  const { done, join } = useJoin();
  const e = events.find((x) => !x.attended && !done[x.id]) ?? events[0];
  if (!e) return <Link href="/more/calendar" className="next-event"><span className="ic blue"><Icon name="calendar" size={20} /></span><span className="grow">{t("week.none")}</span></Link>;
  const when = e.date === today ? t("tasks.today") : fmtDate(e.date, locale, { weekday: "short", day: "numeric", month: "short" });
  return (
    <div className="next-event">
      <Link href="/more/calendar"><span className="ic blue"><Icon name={e.kind === "Webinar" ? "video" : "calendar"} size={20} /></span>
        <span className="grow"><b>{e.title}</b><span>{when}{e.startTime ? `, ${clock(e.startTime, locale)}` : ""}{e.mandatory ? `. ${t("event.mandatory")}` : ""}</span></span></Link>
      {e.kind !== "Holiday" && !(e.attended || done[e.id]) && <button className="small" onClick={() => join(e)}>{e.joinUrl ? t("event.join") : t("event.done")}</button>}
    </div>
  );
}

export function EventList({ events }: { events: EventItem[] }) {
  const { t, locale } = useI18n();
  const { done, join } = useJoin();
  if (events.length === 0) return <div className="empty">{t("week.none")}</div>;
  return (
    <div className="list">
      {events.map((e) => (
        <div key={e.id}>
          <div style={{ textAlign: "center", minWidth: 44 }}>
            <div style={{ fontWeight: 800 }}>{fmtDate(e.date, locale, { day: "numeric" })}</div>
            <div className="sub">{fmtDate(e.date, locale, { weekday: "short" })}</div>
          </div>
          <div className="grow">
            <div style={{ fontWeight: 600 }}>{e.title}</div>
            <div className="sub">
              {e.kind === "Holiday" ? t("event.holiday") : clock(e.startTime, locale)} {e.mandatory && <span className="chip red">{t("event.mandatory")}</span>}
            </div>
          </div>
          {e.kind !== "Holiday" && (e.attended || done[e.id]
            ? <span className="chip green">✓ {t("event.done")}</span>
            : <button className="small" onClick={() => join(e)}>{e.joinUrl ? t("event.join") : t("event.done")}</button>)}
        </div>
      ))}
    </div>
  );
}
