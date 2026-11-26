"use client";

import Link from "next/link";
import { useParams, useRouter } from "next/navigation";
import { useState } from "react";
import { ErrorBox } from "@/components/ui";
import { Skeleton, useLoad } from "@/components/agent/shell";
import { api } from "@/lib/api";
import { useI18n } from "@/lib/i18n";

type Lesson = { id: string; courseId: string; title: string; kind: "Article" | "Video" | "Quiz"; body: string; videoUrl?: string; minutes: number;
  quiz: { question: string; options: string[] }[]; passMark: number; completed: boolean; nextLessonId?: string };
type Result = { passed: boolean; score: number; nextLessonId?: string; correctIndexes?: number[] };

export default function LessonPage() {
  const { t } = useI18n();
  const router = useRouter();
  const { id } = useParams<{ id: string }>();
  const { data } = useLoad<Lesson>(`/v1/academy/lessons/${id}`);
  const [answers, setAnswers] = useState<number[]>([]);
  const [result, setResult] = useState<Result | null>(null);
  const [error, setError] = useState<unknown>(null);
  if (!data) return <div style={{ paddingTop: 16 }}><Skeleton h={200} /></div>;

  async function complete() {
    try { setResult(await api<Result>(`/v1/academy/lessons/${id}/complete`, { method: "POST", json: { answers: data!.kind === "Quiz" ? answers : null } })); setError(null); }
    catch (e) { setError(e); }
  }
  const next = result?.nextLessonId ?? data.nextLessonId;
  return (
    <div className="stack" style={{ paddingTop: 14 }}>
      <Link href={`/learn/course/${data.courseId}`} className="muted">← {t("common.back")}</Link>
      <h1>{data.title}</h1>
      {data.videoUrl && <a className="button secondary" href={data.videoUrl} target="_blank" rel="noopener noreferrer">▶ Video</a>}
      {data.body && <div className="lesson-body">{data.body}</div>}
      {data.kind === "Quiz" && data.quiz.map((q, i) => (
        <div key={i} className="stack" style={{ gap: 8 }}>
          <strong>{i + 1}. {q.question}</strong>
          <div className="options">
            {q.options.map((o, j) => {
              const right = result?.correctIndexes?.[i] === j;
              return <button key={j} className={`option ${answers[i] === j ? "on" : ""}`} style={right ? { borderColor: "var(--ok)" } : undefined}
                onClick={() => { const a = [...answers]; a[i] = j; setAnswers(a); setResult(null); }}>{o}</button>;
            })}
          </div>
        </div>
      ))}
      <ErrorBox error={error} />
      {result && (result.passed ? <div className="alert ok">{data.kind === "Quiz" ? t("lesson.passed", { score: result.score }) : t("common.saved")}</div>
        : <div className="alert error">{t("lesson.failed", { score: result.score, pass: data.passMark })}</div>)}
      {!result?.passed && !(data.completed && data.kind !== "Quiz") && (
        <button style={{ minHeight: 50 }} disabled={data.kind === "Quiz" && answers.filter((x) => x !== undefined).length < data.quiz.length} onClick={complete}>
          {data.kind === "Quiz" ? t("lesson.check") : t("lesson.done")}
        </button>
      )}
      {(result?.passed || data.completed) && (next
        ? <button style={{ minHeight: 50 }} onClick={() => { setResult(null); setAnswers([]); router.push(`/learn/lesson/${next}`); }}>{t("lesson.next")} →</button>
        : <Link href="/learn" className="button">{t("lesson.back")}</Link>)}
    </div>
  );
}
