"use client";

import { useParams, useRouter } from "next/navigation";
import { useState } from "react";
import { ErrorBox } from "@/components/ui";
import { fmtDate, Skeleton, useAgent, useLoad } from "@/components/agent/shell";
import { api } from "@/lib/api";
import { useI18n } from "@/lib/i18n";

type Room = { group: { id: string; name: string; description: string; kind: string; pinnedMessage?: string }; members: number;
  messages: { id: string; author: string; body: string; status: "Pending" | "Approved" | "Rejected"; createdAt: string; mine: boolean }[] };

/** A33 Group room: description, members, approved messages, pinned message. New messages wait for a moderator. */
export default function GroupRoomPage() {
  const { id } = useParams<{ id: string }>();
  const { t, locale } = useI18n();
  const { toast } = useAgent();
  const router = useRouter();
  const { data, error, reload } = useLoad<Room>(`/v1/groups/${id}/room`);
  const [body, setBody] = useState("");
  const [err, setErr] = useState<unknown>(null);
  if (error) return <ErrorBox error={error} />;
  if (!data) return <Skeleton h={80} n={3} />;
  return (
    <div className="stack">
      <button className="secondary small" style={{ alignSelf: "flex-start" }} onClick={() => router.push("/more/groups")}>← {t("groups.title")}</button>
      <section className="card stack" style={{ gap: 4 }}>
        <strong style={{ fontSize: "1.1rem" }}>{data.group.name}</strong>
        <div className="muted" style={{ fontSize: "0.85rem" }}>{t(`gkind.${data.group.kind}`)} · {t("groups.members", { n: data.members })}</div>
        {data.group.description && <div>{data.group.description}</div>}
      </section>
      {data.group.pinnedMessage && <div className="alert">📌 {data.group.pinnedMessage}</div>}
      {data.messages.length === 0 && <div className="empty">{t("groups.no_messages")}</div>}
      <div className="stack" style={{ gap: 8 }}>
        {data.messages.map((m) => (
          <div key={m.id} className={`bubble ${m.mine ? "me" : ""}`}>
            <div className="muted" style={{ fontSize: "0.75rem" }}>{m.author} · {fmtDate(m.createdAt, locale, { day: "numeric", month: "short", hour: "numeric", minute: "2-digit" })}
              {m.status === "Pending" && <> · <span className="chip amber">{t("comm.pending")}</span></>}{m.status === "Rejected" && <> · <span className="chip red">{t("status.Rejected")}</span></>}</div>
            {m.body}
          </div>
        ))}
      </div>
      <textarea rows={2} value={body} onChange={(e) => setBody(e.target.value)} placeholder={t("groups.write")} />
      <div className="muted" style={{ fontSize: "0.75rem" }}>{t("files.privacy")} {t("comm.review_note")}</div>
      <ErrorBox error={err} />
      <button disabled={body.trim().length < 2} onClick={async () => {
        try { await api(`/v1/groups/${id}/room`, { method: "POST", json: { body } }); setBody(""); toast(t("comm.pending")); reload(); } catch (e) { setErr(e); }
      }}>{t("mentor.send")}</button>
    </div>
  );
}
