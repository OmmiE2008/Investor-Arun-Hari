"use client";

import { useState } from "react";
import { fmtDate, useAgent } from "@/components/agent/shell";
import { api } from "@/lib/api";
import { useI18n } from "@/lib/i18n";

export type EventItem = { id: string; date: string; startTime?: string; kind: "Task" | "Webinar" | "Deadline" | "Event" | "Holiday"; title: string; description?: string; joinUrl?: string; mandatory: boolean; attended: boolean };
export const ACTIVITIES = ["calls", "prospects", "meetings", "presentations", "policies", "premium"] as const;

export function EventList({ events }: { events: EventItem[] }) {
  const { t, locale } = useI18n();
  const { toast } = useAgent();
  const [done, setDone] = useState<Record<string, boolean>>({});
  if (events.length === 0) return <div className="empty">{t("week.none")}</div>;
  async function join(e: EventItem) {
    const r = await api<{ joinUrl?: string }>(`/v1/daily/events/${e.id}/attend`, { method: "POST" }).catch(() => null);
    setDone((d) => ({ ...d, [e.id]: true }));
    if (r?.joinUrl) window.open(r.joinUrl, "_blank", "noopener");
    else toast(t("common.saved"));
  }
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
              {e.kind === "Holiday" ? t("event.holiday") : e.startTime?.slice(0, 5)} {e.mandatory && <span className="chip red">{t("event.mandatory")}</span>}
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
