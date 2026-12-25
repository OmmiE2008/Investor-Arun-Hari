"use client";

import Link from "next/link";
import { useState } from "react";
import { ErrorBox } from "@/components/ui";
import { Icon } from "@/components/icons";
import { fmtDate, Sheet, Skeleton, useAgent, useLoad } from "@/components/agent/shell";
import { Attach } from "@/components/agent/attach";
import { api, UploadedFile } from "@/lib/api";
import { useI18n } from "@/lib/i18n";

export type PostKind = "Win" | "Tip" | "Question" | "SuccessStory" | "CustomerExperience" | "SalesLearning" | "ObjectionHandling" | "Motivation" | "Milestone" | "CaseStudy";
export type Post = {
  id: string; authorName: string; city?: string; kind: PostKind; body: string; status: "Pending" | "Approved" | "Rejected" | "ChangesRequested" | "Hidden";
  createdAt: string; cheers: number; cheeredByMe: boolean; mine: boolean; moderationNote?: string; myReaction?: string; reactions?: Record<string, number>;
  comments: number; isFeatured: boolean; groupId?: string; locale: string; fileId?: string;
};
export type Group = { id: string; name: string; hasRoom: boolean };
export const KINDS: PostKind[] = ["SuccessStory", "CustomerExperience", "SalesLearning", "ObjectionHandling", "Motivation", "Milestone", "CaseStudy", "Question"];
export const REACTIONS: [string, string][] = [["like", "👍"], ["celebrate", "🎉"], ["insightful", "💡"], ["support", "🤝"]];

export function PostCard({ p, full = false }: { p: Post; full?: boolean }) {
  const { t, locale } = useI18n();
  const body = (
    <article className="card stack" style={{ gap: 6 }}>
      <div className="row" style={{ flexWrap: "wrap" }}>
        <strong>{p.authorName}</strong><span className="muted" style={{ fontSize: "0.8rem" }}>{p.city ? `${p.city} · ` : ""}{fmtDate(p.createdAt, locale)}</span>
        <span className="spacer" />{p.isFeatured && <span className="chip green">★ {t("comm.featured")}</span>}<span className="chip">{t(`kind.${p.kind}`)}</span>
      </div>
      <div style={{ whiteSpace: "pre-wrap", ...(full ? {} : { display: "-webkit-box", WebkitLineClamp: 5, WebkitBoxOrient: "vertical", overflow: "hidden" }) }}>{p.body}</div>
      {p.status === "Pending" && <span className="chip amber" style={{ alignSelf: "flex-start" }}>{t("comm.pending")}</span>}
      {(p.status === "Rejected" || p.status === "ChangesRequested") && <span className="chip red" style={{ alignSelf: "flex-start" }}>{t(p.status === "Rejected" ? "comm.rejected" : "comm.changes_requested", { note: p.moderationNote ?? "" })}</span>}
      {p.status === "Hidden" && <span className="chip" style={{ alignSelf: "flex-start" }}>{t("comm.hidden")}</span>}
      {p.status === "Approved" && !full && (
        <div className="row muted" style={{ fontSize: "0.85rem", gap: 10 }}>
          {REACTIONS.filter(([k]) => (p.reactions?.[k] ?? 0) > 0).map(([k, e]) => <span key={k}>{e} {p.reactions?.[k]}</span>)}
          <span className="spacer" />💬 {p.comments}
        </div>
      )}
    </article>
  );
  return full ? body : <Link href={`/community/${p.id}`} style={{ color: "inherit", textDecoration: "none" }}>{body}</Link>;
}

export function NewPost({ groups, onClose, onDone, edit }: { groups: Group[]; onClose: () => void; onDone: () => void; edit?: Post }) {
  const { t } = useI18n();
  const { toast } = useAgent();
  const [kind, setKind] = useState<PostKind>(edit?.kind ?? "SuccessStory");
  const [body, setBody] = useState(edit?.body ?? "");
  const [groupId, setGroupId] = useState("");
  const [files, setFiles] = useState<UploadedFile[]>([]);
  const [agree, setAgree] = useState(false);
  const [preview, setPreview] = useState(false);
  const [error, setError] = useState<unknown>(null);
  const notice = useLoad<{ text: string }>("/v1/community/privacy-notice");
  async function submit() {
    try {
      if (edit) await api(`/v1/community/posts/${edit.id}`, { method: "PUT", json: { kind, body } });
      else await api("/v1/community/posts", { method: "POST", json: { kind, body, groupId: groupId || null, fileId: files[0]?.id ?? null } });
      toast(t("comm.pending")); onDone();
    } catch (e) { setError(e); }
  }
  return (
    <Sheet title={edit ? t("comm.edit_post") : t("comm.new_post")} onClose={onClose}>
      <div className="alert" role="note" style={{ fontSize: "0.85rem" }}>🔒 {notice.data?.text ?? t("files.privacy")}</div>
      <div className="row" style={{ flexWrap: "wrap" }}>{KINDS.map((k) => <button key={k} className={`small ${kind === k ? "" : "secondary"}`} onClick={() => setKind(k)}>{t(`kind.${k}`)}</button>)}</div>
      {!preview ? <textarea rows={5} value={body} onChange={(e) => setBody(e.target.value)} placeholder={t("comm.share")} />
        : <div className="card" style={{ whiteSpace: "pre-wrap" }}>{body}</div>}
      {!edit && groups.length > 0 && (
        <label>{t("comm.post_to")}<select value={groupId} onChange={(e) => setGroupId(e.target.value)}><option value="">{t("comm.whole_cohort")}</option>{groups.map((g) => <option key={g.id} value={g.id}>{g.name}</option>)}</select></label>
      )}
      {!edit && <Attach purpose="post" files={files} onChange={setFiles} max={1} accept="image/*,video/mp4" />}
      <label className="row" style={{ gap: 8, fontSize: "0.85rem", alignItems: "flex-start" }}><input type="checkbox" checked={agree} onChange={(e) => setAgree(e.target.checked)} />{t("comm.confirm_no_customer_data")}</label>
      <div className="muted" style={{ fontSize: "0.78rem" }}>{t("comm.review_note")}</div>
      <ErrorBox error={error} />
      <div className="row">
        <button className="secondary" onClick={() => setPreview(!preview)}>{preview ? t("comm.edit") : t("comm.preview")}</button>
        <button className="grow" disabled={body.trim().length < 3 || !agree} onClick={submit}>{t("comm.post")}</button>
      </div>
    </Sheet>
  );
}

/** The feed itself, with filters tucked behind one button. */
export function CommunityFeed() {
  const { t, locale } = useI18n();
  const { on } = useAgent();
  const [kind, setKind] = useState("");
  const [group, setGroup] = useState("");
  const [lang, setLang] = useState("");
  const [filtering, setFiltering] = useState(false);
  const q = new URLSearchParams();
  if (kind) q.set("kind", kind);
  if (group) q.set("groupId", group);
  if (lang) q.set("locale", lang);
  const { data, reload } = useLoad<Post[]>(`/v1/community/posts${q.size ? `?${q}` : ""}`);
  const groups = useLoad<Group[]>(on("groups") ? "/v1/groups" : null);
  const [writing, setWriting] = useState(false);
  if (!on("community")) return <div className="empty">{t("common.off_module")}</div>;
  return (
    <div className="stack">
      <div className="actionrow">
        <button onClick={() => setWriting(true)}><Icon name="plus" size={18} />{t("comm.share")}</button>
        <button className="secondary" aria-expanded={filtering} aria-label={t("comm.filter")} onClick={() => setFiltering(!filtering)}><Icon name="filter" size={20} />{q.size > 0 && <span className="dot">{q.size}</span>}</button>
      </div>
      {filtering && (
        <div className="card stack" style={{ gap: 10 }}>
          <div className="pair">
            <select aria-label={t("comm.filter_kind")} value={kind} onChange={(e) => setKind(e.target.value)}>
              <option value="">{t("comm.all_kinds")}</option>{KINDS.map((k) => <option key={k} value={k}>{t(`kind.${k}`)}</option>)}
            </select>
            <select aria-label={t("comm.filter_group")} value={group} onChange={(e) => setGroup(e.target.value)}>
              <option value="">{t("comm.all_groups")}</option>{(groups.data ?? []).map((g) => <option key={g.id} value={g.id}>{g.name}</option>)}
            </select>
          </div>
          <label className="check"><input type="checkbox" checked={lang === locale} onChange={(e) => setLang(e.target.checked ? locale : "")} />{t("comm.my_language_only")}</label>
        </div>
      )}
      {!data ? <Skeleton h={90} n={3} /> : data.length === 0 ? <div className="empty">{t("comm.empty")}</div> : data.map((p) => <PostCard key={p.id} p={p} />)}
      {writing && <NewPost groups={groups.data ?? []} onClose={() => setWriting(false)} onDone={() => { setWriting(false); reload(); }} />}
    </div>
  );
}
