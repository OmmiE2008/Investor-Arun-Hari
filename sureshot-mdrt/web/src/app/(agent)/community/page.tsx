"use client";

import Link from "next/link";
import { useState } from "react";
import { Skeleton, useAgent, useLoad } from "@/components/agent/shell";
import { Group, KINDS, NewPost, Post, PostCard } from "@/components/agent/community";
import { useI18n } from "@/lib/i18n";

/** A28 Community feed with filters, and A29 Create post (moderated, with a privacy reminder before anything is shared). */
export default function CommunityPage() {
  const { t, locale } = useI18n();
  const { on } = useAgent();
  const [kind, setKind] = useState("");
  const [group, setGroup] = useState("");
  const [lang, setLang] = useState("");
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
      <div className="row"><h2 style={{ margin: 0 }}>{t("mentor.community")}</h2><span className="spacer" />{on("groups") && <Link href="/more/groups" className="button secondary small">{t("groups.title")}</Link>}</div>
      <button style={{ minHeight: 50 }} onClick={() => setWriting(true)}>+ {t("comm.new_post")}</button>
      <div className="grid-2">
        <select aria-label={t("comm.filter_kind")} value={kind} onChange={(e) => setKind(e.target.value)}>
          <option value="">{t("comm.all_kinds")}</option>
          {KINDS.map((k) => <option key={k} value={k}>{t(`kind.${k}`)}</option>)}
        </select>
        <select aria-label={t("comm.filter_group")} value={group} onChange={(e) => setGroup(e.target.value)}>
          <option value="">{t("comm.all_groups")}</option>
          {(groups.data ?? []).map((g) => <option key={g.id} value={g.id}>{g.name}</option>)}
        </select>
      </div>
      <label className="row" style={{ gap: 6, fontSize: "0.85rem" }}><input type="checkbox" checked={lang === locale} onChange={(e) => setLang(e.target.checked ? locale : "")} />{t("comm.my_language_only")}</label>
      {!data ? <Skeleton h={90} n={3} /> : data.length === 0 ? <div className="empty">{t("comm.empty")}</div> : data.map((p) => <PostCard key={p.id} p={p} />)}
      {writing && <NewPost groups={groups.data ?? []} onClose={() => setWriting(false)} onDone={() => { setWriting(false); reload(); }} />}
    </div>
  );
}

