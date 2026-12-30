"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { useState } from "react";
import { fmtDate, Skeleton, useAgent, useLoad } from "@/components/agent/shell";
import { api } from "@/lib/api";
import { useI18n } from "@/lib/i18n";

type List = { unread: number; items: { id: string; kind: string; title: string; body: string; link?: string; createdAt: string; read: boolean }[] };

export default function NotificationsPage() {
  const { t, locale } = useI18n();
  const { refreshUnread } = useAgent();
  const { data, reload } = useLoad<List>("/v1/notifications");
  const router = useRouter();
  const [open, setOpen] = useState<string | null>(null);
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
        <Link className="button secondary small" href="/more/settings">{t("notif.preferences")}</Link>
      </div>
      {data.unread > 0 && <button className="secondary" onClick={readAll}>{t("notif.mark_all")}</button>}
      {items.length === 0 && <div className="empty">{t("notif.none")}</div>}
      <div className="list">
        {items.map((n) => (
          <button key={n.id} type="button" className={`list-row note ${n.read ? "" : "new"}`} aria-expanded={n.link ? undefined : open === n.id} onClick={() => {
            if (!n.read) api(`/v1/notifications/read?id=${n.id}`, { method: "POST" }).then(() => { refreshUnread(); if (!n.link) reload(); }).catch(() => undefined);
            // A message with nowhere to go opens in place, so every tap does something.
            if (n.link) router.push(n.link); else setOpen(open === n.id ? null : n.id);
          }}>
            {!n.read && <span aria-hidden className="new-dot" />}
            <div className="grow"><div style={{ fontWeight: 600 }}>{n.title}</div><div className={`sub ${open === n.id ? "" : "two"}`}>{n.body}</div></div>
            <span className="sub">{fmtDate(n.createdAt, locale)}</span>
          </button>
        ))}
      </div>
    </div>
  );
}
