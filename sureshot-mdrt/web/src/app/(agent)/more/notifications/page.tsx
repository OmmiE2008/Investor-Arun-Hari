"use client";

import Link from "next/link";
import { fmtDate, Skeleton, useAgent, useLoad } from "@/components/agent/shell";
import { api } from "@/lib/api";
import { useI18n } from "@/lib/i18n";

type List = { unread: number; items: { id: string; title: string; body: string; link?: string; createdAt: string; read: boolean }[] };

export default function NotificationsPage() {
  const { t, locale } = useI18n();
  const { refreshUnread } = useAgent();
  const { data, reload } = useLoad<List>("/v1/notifications");
  if (!data) return <Skeleton h={60} n={3} />;
  const readAll = async () => { await api("/v1/notifications/read", { method: "POST" }); reload(); refreshUnread(); };
  return (
    <div className="stack">
      {data.unread > 0 && <button className="secondary" onClick={readAll}>{t("notif.mark_all")}</button>}
      {data.items.length === 0 && <div className="empty">{t("notif.none")}</div>}
      <div className="list">
        {data.items.map((n) => (
          <Link key={n.id} href={n.link ?? "#"} className="list-row" style={n.read ? undefined : { background: "#fdf6f7" }}
            onClick={() => api(`/v1/notifications/read?id=${n.id}`, { method: "POST" }).then(refreshUnread).catch(() => undefined)}>
            {!n.read && <span aria-hidden style={{ width: 8, height: 8, borderRadius: 99, background: "var(--brand)" }} />}
            <div className="grow"><div style={{ fontWeight: 600 }}>{n.title}</div><div className="sub">{n.body}</div></div>
            <span className="sub">{fmtDate(n.createdAt, locale)}</span>
          </Link>
        ))}
      </div>
    </div>
  );
}
