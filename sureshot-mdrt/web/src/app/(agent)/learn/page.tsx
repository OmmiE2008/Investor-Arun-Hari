"use client";

import Link from "next/link";
import { useSearchParams } from "next/navigation";
import { Suspense, useState } from "react";
import { IconSeg } from "@/components/icons";
import { ErrorBox } from "@/components/ui";
import { Skeleton, useAgent, useLoad } from "@/components/agent/shell";
import { api } from "@/lib/api";
import { useI18n } from "@/lib/i18n";

type Course = { id: string; title: string; description: string; lessons: number; completed: number; recommended: boolean };
type Content = { id: string; title: string; kind: string; url?: string; body: string; tags: string[] };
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
      <form onSubmit={ask} className="stack" style={{ gap: 8 }}>
        <label>{t("learn.coach")}<input value={q} onChange={(e) => setQ(e.target.value)} placeholder={t("learn.coach_hint")} /></label>
        <button disabled={busy || !q.trim()}>{t("learn.coach")}</button>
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
  const { t } = useI18n();
  const [search, setSearch] = useState("");
  const { data, reload } = useLoad<Content[]>(`/v1/library?search=${encodeURIComponent(search)}`);
  const [open, setOpen] = useState<string | null>(null);
  return (
    <>
      <input type="search" value={search} onChange={(e) => setSearch(e.target.value)} onKeyDown={(e) => e.key === "Enter" && reload()} placeholder={t("learn.search")} />
      <div className="list">
        {(data ?? []).map((c) => (
          <div key={c.id} style={{ flexDirection: "column", alignItems: "stretch" }}>
            <button className="secondary" style={{ border: "none", justifyContent: "space-between", padding: 0, background: "none" }} onClick={() => setOpen(open === c.id ? null : c.id)}>
              <span style={{ textAlign: "left" }}>{c.title}<br /><span className="sub">{c.kind} {c.tags.map((g) => `#${g}`).join(" ")}</span></span>
              <span aria-hidden>{open === c.id ? "−" : "+"}</span>
            </button>
            {open === c.id && (
              <div className="stack" style={{ gap: 8, marginTop: 8 }}>
                {c.body && <div className="lesson-body">{c.body}</div>}
                {c.url && <a className="button secondary" href={c.url} target="_blank" rel="noopener noreferrer">{t("learn.open")} ↗</a>}
              </div>
            )}
          </div>
        ))}
      </div>
    </>
  );
}
