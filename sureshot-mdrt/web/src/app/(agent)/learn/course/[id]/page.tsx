"use client";

import Link from "next/link";
import { useParams } from "next/navigation";
import { Skeleton, useLoad } from "@/components/agent/shell";
import { useI18n } from "@/lib/i18n";

type Detail = { course: { title: string; description: string; lessons: number; completed: number }; lessons: { id: string; order: number; title: string; kind: string; minutes: number; completed: boolean; score?: number }[] };

export default function CoursePage() {
  const { t } = useI18n();
  const { id } = useParams<{ id: string }>();
  const { data } = useLoad<Detail>(`/v1/academy/courses/${id}`);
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
    </div>
  );
}
