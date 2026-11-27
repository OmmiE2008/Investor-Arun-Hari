"use client";

import { useParams, useRouter } from "next/navigation";
import { useState } from "react";
import { ErrorBox } from "@/components/ui";
import { fmtDate, Sheet, Skeleton, useAgent, useLoad } from "@/components/agent/shell";
import { FileLinks } from "@/components/agent/attach";
import { api } from "@/lib/api";
import { useI18n } from "@/lib/i18n";
import { NewPost, Post, PostCard, REACTIONS } from "@/components/agent/community";

type Comment = { id: string; authorName: string; body: string; createdAt: string; mine: boolean; hidden: boolean };

/** A30 Post detail: content, reactions, comments, reporting and the author's own edit/delete. */
export default function PostPage() {
  const { id } = useParams<{ id: string }>();
  const { t, locale } = useI18n();
  const { toast } = useAgent();
  const router = useRouter();
  const post = useLoad<Post>(`/v1/community/posts/${id}`);
  const comments = useLoad<Comment[]>(`/v1/community/posts/${id}/comments`);
  const [text, setText] = useState("");
  const [reporting, setReporting] = useState<{ comment?: string } | null>(null);
  const [reason, setReason] = useState("");
  const [editing, setEditing] = useState(false);
  const [error, setError] = useState<unknown>(null);
  if (post.error) return <div className="stack"><button className="secondary small" onClick={() => router.push("/community")}>← {t("common.back")}</button><ErrorBox error={post.error} /></div>;
  if (!post.data) return <Skeleton h={120} n={2} />;
  const p = post.data;
  return (
    <div className="stack">
      <button className="secondary small" style={{ alignSelf: "flex-start" }} onClick={() => router.push("/community")}>← {t("mentor.community")}</button>
      <PostCard p={p} full />
      {p.fileId && <FileLinks ids={[p.fileId]} />}
      {p.status === "Approved" && (
        <div className="row" style={{ flexWrap: "wrap", gap: 6 }}>
          {REACTIONS.map(([k, e]) => (
            <button key={k} className={`small ${p.myReaction === k ? "" : "secondary"}`} aria-pressed={p.myReaction === k} onClick={async () => {
              await api(`/v1/community/posts/${p.id}/react`, { method: "POST", json: { reaction: p.myReaction === k ? "" : k } }).catch(setError); post.reload();
            }}>{e} {t(`react.${k}`)} {p.reactions?.[k] ? p.reactions[k] : ""}</button>
          ))}
          <span className="spacer" />
          {!p.mine && <button className="secondary small" onClick={() => setReporting({})}>⚑ {t("comm.report")}</button>}
        </div>
      )}
      {p.mine && (
        <div className="row">
          {p.status !== "Approved" && <button className="secondary small" onClick={() => setEditing(true)}>{t("comm.edit")}</button>}
          <button className="secondary small" onClick={async () => { await api(`/v1/community/posts/${p.id}`, { method: "DELETE" }); toast(t("common.saved")); router.push("/community"); }}>{t("comm.delete")}</button>
        </div>
      )}
      <ErrorBox error={error} />
      {p.status === "Approved" && (
        <section className="stack">
          <strong>{t("comm.comments")} ({comments.data?.length ?? 0})</strong>
          {(comments.data ?? []).map((c) => (
            <div key={c.id} className="bubble">
              <div className="row muted" style={{ fontSize: "0.75rem" }}>{c.authorName} · {fmtDate(c.createdAt, locale)}<span className="spacer" />
                {c.mine ? <button className="secondary small" style={{ minHeight: 0 }} onClick={async () => { await api(`/v1/community/comments/${c.id}`, { method: "DELETE" }); comments.reload(); }}>{t("comm.delete")}</button>
                  : <button className="secondary small" style={{ minHeight: 0 }} onClick={() => setReporting({ comment: c.id })}>⚑</button>}
              </div>
              {c.hidden ? <em className="muted">{t("comm.comment_hidden")}</em> : c.body}
            </div>
          ))}
          <textarea rows={2} value={text} onChange={(e) => setText(e.target.value)} placeholder={t("comm.write_comment")} />
          <div className="muted" style={{ fontSize: "0.75rem" }}>{t("files.privacy")}</div>
          <button disabled={text.trim().length < 1} onClick={async () => {
            try { await api(`/v1/community/posts/${p.id}/comments`, { method: "POST", json: { body: text } }); setText(""); comments.reload(); post.reload(); } catch (e) { setError(e); }
          }}>{t("comm.comment")}</button>
        </section>
      )}
      {reporting && (
        <Sheet title={t("comm.report")} onClose={() => setReporting(null)}>
          <div className="muted" style={{ fontSize: "0.85rem" }}>{t("comm.report_help")}</div>
          {["misleading", "privacy", "inappropriate", "other"].map((r) => (
            <label key={r} className="row" style={{ gap: 8 }}><input type="radio" name="reason" checked={reason === r} onChange={() => setReason(r)} />{t(`report.${r}`)}</label>
          ))}
          <button disabled={!reason} onClick={async () => {
            try {
              await api(reporting.comment ? `/v1/community/comments/${reporting.comment}/report` : `/v1/community/posts/${p.id}/report`, { method: "POST", json: { reason: t(`report.${reason}`) } });
              toast(t("comm.reported")); setReporting(null); setReason("");
            } catch (e) { setError(e); setReporting(null); }
          }}>{t("comm.send_report")}</button>
        </Sheet>
      )}
      {editing && <NewPost groups={[]} edit={p} onClose={() => setEditing(false)} onDone={() => { setEditing(false); post.reload(); }} />}
    </div>
  );
}
