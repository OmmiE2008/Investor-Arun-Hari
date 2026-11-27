"use client";

import Link from "next/link";
import { useState } from "react";
import { fmtDate, Skeleton, useAgent, useLoad } from "@/components/agent/shell";
import { api } from "@/lib/api";
import { useI18n } from "@/lib/i18n";

type List = { unread: number; items: { id: string; kind: string; title: string; body: string; link?: string; createdAt: string; read: boolean }[] };

export default function NotificationsPage() {
  const { t, locale } = useI18n();
  const { refreshUnread } = useAgent();
  const { data, reload } = useLoad<List>("/v1/notifications");
  const [kind, setKind] = useState("");
  const [hideRead, setHideRead] = useState(false);
  if (!data) return <Skeleton h={60} n={3} />;
  const kinds = [...new Set(data.items.map((n) => n.kind))];
  const items = data.items.filter((n) => (!kind || n.kind === kind) && (!hideRead || !n.read));
  const readAll = async () => { await api("/v1/notifications/read", { method: "POST" }); reload(); refreshUnread(); };
  return (
    <div className="stack">
      <div className="row" style={{ flexWrap: "wrap", gap: 6 }}>
        <select aria-label={t("notif.category")} value={kind} onChange={(e) => setKind(e.target.value)} style={{ flex: 1 }}>
          <option value="">{t("notif.all")}</option>{kinds.map((k) => <option key={k} value={k}>{t(`nkind.${k}`)}</option>)}
        </select>
        <label className="row" style={{ gap: 4, fontSize: "0.85rem" }}><input type="checkbox" checked={hideRead} onChange={(e) => setHideRead(e.target.checked)} />{t("notif.unread_only")}</label>
        <Link className="button secondary small" href="/more/settings">⚙ {t("notif.preferences")}</Link>
      </div>
      {data.unread > 0 && <button className="secondary" onClick={readAll}>{t("notif.mark_all")}</button>}
      {items.length === 0 && <div className="empty">{t("notif.none")}</div>}
      <div className="list">
        {items.map((n) => (
          <Link key={n.id} href={n.link ?? "#"} className="list-row" style={n.read ? undefined : { background: "#fdf6f7" }}
            onClick={() => api(`/v1/notifications/read?id=${n.id}`, { method: "POST" }).then(refreshUnread).catch(() => undefined)}>
            {!n.read && <span aria-hidden style={{ width: 8, height: 8, borderRadius: 99, background: "var(--brand)" }} />}
            <div className="grow"><div style={{ fontWeight: 600 }}>{n.title}</div><div className="sub">{t(`nkind.${n.kind}`)} · {n.body}</div></div>
            <span className="sub">{fmtDate(n.createdAt, locale)}</span>
          </Link>
        ))}
      </div>
    </div>
  );
}
