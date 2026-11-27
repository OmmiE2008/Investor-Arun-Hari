"use client";

import Link from "next/link";
import { useParams } from "next/navigation";
import { useState } from "react";
import { Skeleton, useAgent, useLoad } from "@/components/agent/shell";
import { api } from "@/lib/api";
import { useI18n } from "@/lib/i18n";

type Detail = { course: { title: string; description: string; lessons: number; completed: number }; lessons: { id: string; order: number; title: string; kind: string; minutes: number; completed: boolean; score?: number }[] };

export default function CoursePage() {
  const { t } = useI18n();
  const { id } = useParams<{ id: string }>();
  const { data } = useLoad<Detail>(`/v1/academy/courses/${id}`);
  const { toast } = useAgent();
  const [rating, setRating] = useState(0);
  const [comment, setComment] = useState("");
  if (!data) return <Skeleton h={70} n={3} />;
  const next = data.lessons.find((l) => !l.completed);
  return (
    <div className="stack">
      <Link href="/learn" className="muted">← {t("lesson.back")}</Link>
      <h1>{data.course.title}</h1>
      <p className="muted">{data.course.description}</p>
      <div className="bar green"><div style={{ width: `${data.course.lessons ? (100 * data.course.completed) / data.course.lessons : 0}%` }} /></div>
      {next && <Link href={`/learn/lesson/${next.id}`} className="cta"><div><div className="t">{next.title}</div><div className="s">{next.kind} · {next.minutes} min</div></div><span className="arrow">→</span></Link>}
      <div className="list">
        {data.lessons.map((l) => (
          <Link key={l.id} href={`/learn/lesson/${l.id}`} className="list-row">
            <span style={{ width: 24, textAlign: "center" }}>{l.completed ? "✅" : l.order}</span>
            <div className="grow"><div style={{ fontWeight: 600 }}>{l.title}</div><div className="sub">{l.kind} · {l.minutes} min{l.score !== undefined && l.score !== null ? ` · ${l.score}%` : ""}</div></div>
            <span aria-hidden>›</span>
          </Link>
        ))}
      </div>
      {data.course.lessons > 0 && data.course.completed >= data.course.lessons && <Link className="button secondary" href={`/more/achievements/certificate?c=${id}`}>🎓 {t("ach.certificate")}</Link>}
      {data.course.completed > 0 && (
        <section className="card stack" style={{ gap: 6 }}>
          <strong>{t("course.feedback")}</strong>
          <div className="row" style={{ gap: 4 }}>{[1, 2, 3, 4, 5].map((n) => <button key={n} className={`small ${rating >= n ? "" : "secondary"}`} aria-label={`${n}`} onClick={() => setRating(n)}>★</button>)}</div>
          <textarea rows={2} value={comment} onChange={(e) => setComment(e.target.value)} placeholder={t("course.feedback_hint")} />
          <button disabled={!rating} onClick={async () => { await api(`/v1/academy/courses/${id}/feedback`, { method: "POST", json: { rating, comment: comment || null, lessonId: null } }).catch(() => undefined); setRating(0); setComment(""); toast(t("coach.thanks")); }}>{t("course.send_feedback")}</button>
        </section>
      )}
    </div>
  );
}
