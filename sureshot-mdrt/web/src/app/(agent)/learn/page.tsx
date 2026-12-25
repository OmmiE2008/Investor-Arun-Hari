"use client";

import Link from "next/link";
import { useSearchParams } from "next/navigation";
import { Suspense, useState } from "react";
import { Icon, IconSeg } from "@/components/icons";
import { ErrorBox } from "@/components/ui";
import { fmtDate, Skeleton, useAgent, useLoad } from "@/components/agent/shell";
import { api } from "@/lib/api";
import { useI18n } from "@/lib/i18n";

type Course = { id: string; title: string; description: string; lessons: number; completed: number; recommended: boolean };
type Content = { id: string; title: string; kind: string; url?: string; body: string; tags: string[]; category: string; version: number; locale: string; owner?: string;
  sourceReference?: string; fileId?: string; expiresAt?: string; updatedAt: string };
const CONTENT_CATS = ["whatsapp_status", "poster", "reel", "short_video", "pdf", "product_explainer", "sales_script", "objection_script", "case_study", "training_document", "motivational"];
type CoachAnswer = { found: boolean; answer: string; sources: { kind: string; id: string; title: string }[]; suggestions: string[] };

export default function LearnPage() { return <Suspense><Learn /></Suspense>; }

/** One section at a time behind icon tabs, so nothing needs a long scroll. */
function Learn() {
  const { t } = useI18n();
  const { on } = useAgent();
  const params = useSearchParams();
  const tabs = [
    on("academy") && { key: "courses", icon: "book", label: t("learn.courses") },
    on("ai_coach") && { key: "coach", icon: "sparkle", label: t("learn.coach") },
    on("content_library") && { key: "library", icon: "library", label: t("learn.library") },
  ].filter(Boolean) as { key: string; icon: string; label: string }[];
  const [tab, setTab] = useState(params.get("tab") ?? "");
  if (tabs.length === 0) return <div className="empty">{t("common.off_module")}</div>;
  const active = tabs.some((x) => x.key === tab) ? tab : tabs[0].key;
  return (
    <div className="stack" style={{ gap: 10 }}>
      <IconSeg items={tabs} value={active} onChange={setTab} />
      {active === "coach" && <Coach />}
      {active === "courses" && <Courses />}
      {active === "library" && <Library />}
    </div>
  );
}

function Coach() {
  const { t } = useI18n();
  const { on, toast } = useAgent();
  const [q, setQ] = useState("");
  const [a, setA] = useState<CoachAnswer | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);
  const [rated, setRated] = useState(false);
  async function rate(helpful: boolean, wrong = false) {
    if (!a) return;
    setRated(true);
    await api("/v1/coach/feedback", { method: "POST", json: { question: q, answer: a.answer, sources: a.sources.map((s) => s.title), helpful, wrong } }).catch(() => undefined);
  }
  async function run(question: string) {
    setRated(false);
    if (!question.trim()) return;
    setBusy(true);
    try { setA(await api<CoachAnswer>("/v1/coach/ask", { method: "POST", json: { question } })); setError(null); } catch (err) { setError(err); } finally { setBusy(false); }
  }
  const ask = (e: React.FormEvent) => { e.preventDefault(); run(q); };
  const quick = [t("coach.q1"), t("coach.q2"), t("coach.q3")];
  return (
    <section className="card stack">
      <form onSubmit={ask} className="askbar">
        <input value={q} onChange={(e) => setQ(e.target.value)} aria-label={t("learn.coach")} placeholder={t("learn.coach_hint")} enterKeyHint="send" />
        <button disabled={busy || !q.trim()} aria-label={t("learn.coach")}><Icon name="send" size={20} /></button>
      </form>
      {!a && (
        <div className="stack" style={{ gap: 6 }}>
          <div className="muted" style={{ fontSize: "0.78rem" }}>{t("coach.quick")}</div>
          {quick.map((x) => <button key={x} type="button" className="secondary" disabled={busy} style={{ justifyContent: "flex-start", textAlign: "left", fontWeight: 500 }} onClick={() => { setQ(x); run(x); }}>{x}</button>)}
        </div>
      )}
      <ErrorBox error={error} />
      {a && (
        <div className="stack" style={{ gap: 8 }}>
          <div className="bubble" style={{ maxWidth: "100%" }}>{a.answer}</div>
          {a.sources.length > 0 && <div className="muted" style={{ fontSize: "0.85rem" }}>{t("learn.coach_sources")} {a.sources.map((s) => s.title).join(" · ")}</div>}
          {a.found && (rated ? <div className="muted" style={{ fontSize: "0.85rem" }}>{t("coach.thanks")}</div> : (
            <div className="row" style={{ gap: 6 }}>
              <button type="button" className="secondary small" onClick={() => rate(true)}>👍 {t("coach.helpful")}</button>
              <button type="button" className="secondary small" onClick={() => rate(false)}>👎 {t("coach.not_helpful")}</button>
              <button type="button" className="secondary small" onClick={() => rate(false, true)}>⚠ {t("coach.wrong")}</button>
            </div>
          ))}
          {!a.found && on("mentorship") && (
            <button className="secondary" onClick={async () => {
              await api("/v1/mentor/queries", { method: "POST", json: { category: "other", subject: q.slice(0, 80), body: q } });
              toast(t("common.saved"));
              setA(null); setQ("");
            }}>{t("learn.ask_mentor")}</button>
          )}
        </div>
      )}
    </section>
  );
}

function Courses() {
  const { t } = useI18n();
  const { data } = useLoad<Course[]>("/v1/academy/courses");
  if (!data) return <Skeleton h={70} n={2} />;
  return (
    <>
      <div className="list">
        {data.map((c) => (
          <Link key={c.id} href={`/learn/course/${c.id}`} className="list-row">
            <div className="ring" style={{ ["--p" as string]: c.lessons ? Math.round((100 * c.completed) / c.lessons) : 0 }}><span>{c.completed}/{c.lessons}</span></div>
            <div className="grow">
              <div style={{ fontWeight: 700 }}>{c.title}</div>
              <div className="sub">{c.recommended && <span className="chip amber" style={{ marginRight: 6 }}>{t("learn.recommended")}</span>}{t("learn.lessons", { done: c.completed, total: c.lessons })}</div>
            </div>
            <span aria-hidden>›</span>
          </Link>
        ))}
      </div>
    </>
  );
}

function Library() {
  const { t, locale } = useI18n();
  const { toast } = useAgent();
  const [search, setSearch] = useState("");
  const [cat, setCat] = useState("");
  const [mine, setMine] = useState(false);
  const q = new URLSearchParams({ search });
  if (cat) q.set("category", cat);
  if (mine) q.set("locale", locale);
  const { data, reload } = useLoad<Content[]>(`/v1/library?${q}`);
  const [open, setOpen] = useState<string | null>(null);
  const [error, setError] = useState<unknown>(null);
  async function use(c: Content, kind: "download" | "share") {
    setError(null);
    try {
      const r = await api<{ file?: { url: string } }>(`/v1/library/${c.id}/use`, { method: "POST", json: { kind } });
      const fileUrl = r.file?.url ? (r.file.url.startsWith("/v1/") ? `/api/proxy${r.file.url}` : r.file.url) : null;
      if (kind === "download") { if (fileUrl) window.open(fileUrl, "_blank", "noopener,noreferrer"); else if (c.url) window.open(c.url, "_blank", "noopener,noreferrer"); }
      else {
        const text = `${c.title}${c.url ? `\n${c.url}` : ""}`;
        if (navigator.share) await navigator.share({ title: c.title, text, url: c.url ?? fileUrl ?? undefined }).catch(() => undefined);
        else { await navigator.clipboard?.writeText(text).catch(() => undefined); toast(t("lib.copied")); }
      }
    } catch (e) { setError(e); }
  }
  return (
    <>
      <input type="search" value={search} onChange={(e) => setSearch(e.target.value)} onKeyDown={(e) => e.key === "Enter" && reload()} placeholder={t("learn.search")} />
      <div className="row" style={{ gap: 6, flexWrap: "wrap" }}>
        <select aria-label={t("lib.category")} value={cat} onChange={(e) => setCat(e.target.value)} style={{ flex: 1 }}><option value="">{t("lib.all")}</option>{CONTENT_CATS.map((c) => <option key={c} value={c}>{t(`ccat.${c}`)}</option>)}</select>
        <label className="row" style={{ gap: 4, fontSize: "0.85rem" }}><input type="checkbox" checked={mine} onChange={(e) => setMine(e.target.checked)} />{t("comm.my_language_only")}</label>
      </div>
      <ErrorBox error={error} />
      {data && data.length === 0 && <div className="empty">{t("lib.none")}</div>}
      <div className="list">
        {(data ?? []).map((c) => (
          <div key={c.id} style={{ flexDirection: "column", alignItems: "stretch" }}>
            <button className="secondary" style={{ border: "none", justifyContent: "space-between", padding: 0, background: "none" }} onClick={() => setOpen(open === c.id ? null : c.id)}>
              <span style={{ textAlign: "left" }}>{c.title}<br /><span className="sub">{t(`ccat.${c.category}`)} · v{c.version} · {c.locale.toUpperCase()}{c.expiresAt ? ` · ${t("lib.expires", { date: fmtDate(c.expiresAt, locale) })}` : ""}</span></span>
              <span aria-hidden>{open === c.id ? "−" : "+"}</span>
            </button>
            {open === c.id && (
              <div className="stack" style={{ gap: 8, marginTop: 8 }}>
                {c.body && <div className="lesson-body">{c.body}</div>}
                {(c.owner || c.sourceReference) && <div className="muted" style={{ fontSize: "0.78rem" }}>{c.owner ? t("lib.owner", { name: c.owner }) : ""}{c.sourceReference ? ` · ${t("lib.source", { ref: c.sourceReference })}` : ""} · {t("lib.updated", { date: fmtDate(c.updatedAt, locale) })}</div>}
                <div className="row">
                  {(c.fileId || c.url) && <button className="secondary" onClick={() => use(c, "download")}>⬇ {c.fileId ? t("lib.download") : t("learn.open")}</button>}
                  <button className="secondary" onClick={() => use(c, "share")}>↗ {t("lib.share")}</button>
                </div>
              </div>
            )}
          </div>
        ))}
      </div>
    </>
  );
}
