"use client";

import { useState } from "react";
import { ErrorBox } from "@/components/ui";
import { api } from "@/lib/api";
import { useAdminLoad } from "@/components/admin/kit";

type Course = { id: string; title: string; description: string; dimension?: string; lessons: number; isPublished: boolean; archivedAt?: string; rating?: number; ratings?: number };
type Quiz = { question: string; options: string[]; correctIndex: number };
type Lesson = { id?: string; order: number; title: string; kind: "Article" | "Video" | "Quiz"; body: string; videoUrl?: string; minutes: number; quiz: Quiz[]; passMark: number; completions?: number };
type CourseForm = { id?: string; title: string; description: string; dimension: string; sortOrder: number; isPublished: boolean };

/** Academy: courses on the left, the chosen course's lessons on the right, edited in place. */
export default function AcademyPage() {
  const courses = useAdminLoad<Course[]>("/v1/admin/academy/courses");
  const [sel, setSel] = useState<string | null>(null);
  const [cf, setCf] = useState<CourseForm | null>(null);
  const [err, setErr] = useState<unknown>(null);
  const course = courses.data?.find((c) => c.id === sel);

  const saveCourse = async () => {
    if (!cf) return;
    setErr(null);
    try {
      const { id, ...b } = cf;
      const r = await api<{ id: string }>(`/v1/admin/academy/courses${id ? `/${id}` : ""}`, { method: id ? "PUT" : "POST", json: { ...b, dimension: b.dimension || null, titleI18n: null } });
      setCf(null); await courses.reload(); setSel(r.id);
    } catch (e) { setErr(e); }
  };

  return (
    <>
      <h1>Academy</h1>
      <div className="split" style={{ gridTemplateColumns: "300px 1fr" }}>
        <div>
          <button className="small" style={{ marginBottom: 8 }} onClick={() => setCf({ title: "", description: "", dimension: "", sortOrder: (courses.data?.length ?? 0) + 1, isPublished: false })}>New course</button>
          <ErrorBox error={courses.error} />
          {(courses.data ?? []).map((c) => (
            <button key={c.id} className="qrow" style={{ display: "block", width: "100%", textAlign: "left", color: "inherit", borderColor: sel === c.id ? "var(--brand)" : undefined }} onClick={() => { setSel(c.id); setCf(null); }}>
              <strong>{c.title}</strong>
              <div className="meta"><span>{c.lessons} lessons</span>{c.dimension && <span>{c.dimension}</span>}<span className={`badge ${c.isPublished ? "Active" : "Draft"}`}>{c.isPublished ? "Live" : "Draft"}</span></div>
            </button>
          ))}
        </div>
        <div>
          {cf && (
            <div className="card stack" style={{ marginBottom: 12 }}>
              <strong>{cf.id ? "Edit course" : "New course"}</strong>
              <label>Title<input autoFocus value={cf.title} onChange={(e) => setCf({ ...cf, title: e.target.value })} /></label>
              <label>Description<textarea rows={2} value={cf.description} onChange={(e) => setCf({ ...cf, description: e.target.value })} /></label>
              <div className="grid-2">
                <label>Recommend for weak dimension<input value={cf.dimension} onChange={(e) => setCf({ ...cf, dimension: e.target.value })} placeholder="e.g. prospecting" /></label>
                <label>Order<input type="number" value={cf.sortOrder} onChange={(e) => setCf({ ...cf, sortOrder: Number(e.target.value) })} /></label>
              </div>
              <label className="row"><input type="checkbox" checked={cf.isPublished} onChange={(e) => setCf({ ...cf, isPublished: e.target.checked })} /> Visible to agents</label>
              <ErrorBox error={err} />
              <div className="row"><button onClick={saveCourse} disabled={!cf.title.trim()}>Save course</button><button className="secondary" onClick={() => setCf(null)}>Cancel</button></div>
            </div>
          )}
          {course && !cf && (
            <>
              <div className="row" style={{ marginBottom: 8 }}>
                <h2 style={{ margin: 0 }}>{course.title}</h2>
                <button className="secondary small" onClick={() => setCf({ id: course.id, title: course.title, description: course.description, dimension: course.dimension ?? "", sortOrder: 0, isPublished: course.isPublished })}>Edit course</button>
              </div>
              <div className="row" style={{ marginBottom: 8 }}>
                {course.archivedAt ? <span className="badge Draft">Archived</span> : null}
                <span className="muted">{course.ratings ? `Rated ${course.rating?.toFixed(1)} / 5 by ${course.ratings}` : "No ratings yet"}</span>
                <span className="spacer" />
                <button className="secondary small" onClick={async () => { setErr(null); try { await api(`/v1/admin/academy/courses/${course.id}/archive`, { method: "POST", json: { archived: !course.archivedAt } }); courses.reload(); } catch (e) { setErr(e); } }}>{course.archivedAt ? "Restore" : "Archive"}</button>
              </div>
              <ErrorBox error={err} />
              <Lessons courseId={course.id} onChanged={courses.reload} />
              <Feedback courseId={course.id} />
            </>
          )}
          {!course && !cf && <p className="muted m-hide">Pick a course, or add a new one.</p>}
        </div>
      </div>
    </>
  );
}

function Lessons({ courseId, onChanged }: { courseId: string; onChanged: () => void }) {
  const { data, error, reload } = useAdminLoad<Lesson[]>(`/v1/admin/academy/courses/${courseId}/lessons`);
  const [ed, setEd] = useState<Lesson | null>(null);
  const [err, setErr] = useState<unknown>(null);
  const save = async () => {
    if (!ed) return;
    setErr(null);
    try {
      const { id, completions: _c, ...b } = ed;
      if (b.kind === "Quiz") b.quiz = b.quiz.map((q) => {
        const kept = q.options.map((o, i) => [o.trim(), i] as const).filter(([o]) => o);
        return { question: q.question, options: kept.map(([o]) => o), correctIndex: Math.max(0, kept.findIndex(([, i]) => i === q.correctIndex)) };
      });
      else b.quiz = [];
      await api(`/v1/admin/academy/courses/${courseId}/lessons${id ? `/${id}` : ""}`, { method: id ? "PUT" : "POST", json: { ...b, videoUrl: b.videoUrl || null } });
      setEd(null); reload(); onChanged();
    } catch (e) { setErr(e); }
  };
  const del = async (id: string) => { await api(`/v1/admin/academy/courses/${courseId}/lessons/${id}`, { method: "DELETE" }).catch(setErr); setEd(null); reload(); onChanged(); };
  const setQ = (i: number, q: Partial<Quiz>) => ed && setEd({ ...ed, quiz: ed.quiz.map((x, j) => (j === i ? { ...x, ...q } : x)) });

  return (
    <>
      <ErrorBox error={error} />
      {(data ?? []).map((l) => ed?.id === l.id ? null : (
        <div key={l.id} className="qrow row" style={{ cursor: "pointer" }} onClick={() => setEd({ ...l })}>
          <strong>{l.order}. {l.title}</strong><span className="muted">{l.kind} · {l.minutes} min · {l.completions ?? 0} done</span>
        </div>
      ))}
      {!ed && <button className="small" onClick={() => setEd({ order: (data?.length ?? 0) + 1, title: "", kind: "Article", body: "", minutes: 5, quiz: [], passMark: 60 })}>Add lesson</button>}
      {ed && (
        <div className="card stack">
          <div className="grid-2">
            <label>Title<input autoFocus value={ed.title} onChange={(e) => setEd({ ...ed, title: e.target.value })} /></label>
            <label>Type<select value={ed.kind} onChange={(e) => setEd({ ...ed, kind: e.target.value as Lesson["kind"] })}><option>Article</option><option>Video</option><option>Quiz</option></select></label>
            <label>Order<input type="number" value={ed.order} onChange={(e) => setEd({ ...ed, order: Number(e.target.value) })} /></label>
            <label>Minutes<input type="number" value={ed.minutes} onChange={(e) => setEd({ ...ed, minutes: Number(e.target.value) })} /></label>
          </div>
          {ed.kind === "Video" && <label>Video link<input value={ed.videoUrl ?? ""} onChange={(e) => setEd({ ...ed, videoUrl: e.target.value })} placeholder="https://" /></label>}
          <label>{ed.kind === "Quiz" ? "Intro" : "Text"}<textarea rows={ed.kind === "Article" ? 8 : 3} value={ed.body} onChange={(e) => setEd({ ...ed, body: e.target.value })} /></label>
          {ed.kind === "Quiz" && (
            <>
              <label style={{ maxWidth: 160 }}>Pass mark (%)<input type="number" value={ed.passMark} onChange={(e) => setEd({ ...ed, passMark: Number(e.target.value) })} /></label>
              {ed.quiz.map((q, i) => (
                <div key={i} className="qrow stack" style={{ gap: 6 }}>
                  <div className="row"><input value={q.question} onChange={(e) => setQ(i, { question: e.target.value })} placeholder={`Question ${i + 1}`} style={{ flex: 1 }} />
                    <button className="secondary small" onClick={() => setEd({ ...ed, quiz: ed.quiz.filter((_, j) => j !== i) })}>Remove</button></div>
                  {q.options.map((o, k) => (
                    <label key={k} className="row" style={{ fontWeight: 400 }}>
                      <input type="radio" name={`c${i}`} checked={q.correctIndex === k} onChange={() => setQ(i, { correctIndex: k })} title="Correct answer" />
                      <input value={o} onChange={(e) => setQ(i, { options: q.options.map((x, j) => (j === k ? e.target.value : x)) })} placeholder={`Option ${k + 1}`} style={{ flex: 1 }} />
                    </label>
                  ))}
                </div>
              ))}
              <button className="secondary small" onClick={() => setEd({ ...ed, quiz: [...ed.quiz, { question: "", options: ["", "", "", ""], correctIndex: 0 }] })}>Add quiz question</button>
              <span className="muted" style={{ fontSize: "0.8rem" }}>Tick the circle next to the correct option. Empty options are ignored.</span>
            </>
          )}
          <ErrorBox error={err} />
          <div className="row"><button onClick={save} disabled={!ed.title.trim()}>Save lesson</button>
            <button className="secondary" onClick={() => setEd(null)}>Cancel</button>
            {ed.id && <><span className="spacer" /><button className="secondary danger" onClick={() => del(ed.id!)}>Delete</button></>}</div>
        </div>
      )}
    </>
  );
}

function Feedback({ courseId }: { courseId: string }) {
  const { data, error } = useAdminLoad<{ id: string; rating: number; comment?: string; at: string; lessonId?: string }[]>(`/v1/admin/academy/courses/${courseId}/feedback`);
  return (
    <section className="stack" style={{ gap: 4, marginTop: 14 }}>
      <strong>Agent feedback</strong>
      <ErrorBox error={error} />
      {(data ?? []).map((f) => <div key={f.id} className="qrow"><div className="meta"><span>{"★".repeat(f.rating)}{"☆".repeat(Math.max(0, 5 - f.rating))}</span><span>{new Date(f.at).toLocaleDateString("en-IN")}</span></div>{f.comment || <span className="muted">No comment</span>}</div>)}
      {data?.length === 0 && <p className="muted">No feedback yet.</p>}
    </section>
  );
}
