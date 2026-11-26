"use client";

import Link from "next/link";
import { useEffect, useMemo, useRef, useState } from "react";
import { ErrorBox } from "@/components/ui";
import { fmtDate, Skeleton, useAgent } from "@/components/agent/shell";
import { Profile, ProfileView } from "@/components/agent/profile";
import { api } from "@/lib/api";
import { useI18n } from "@/lib/i18n";

type QType = "ShortText" | "LongText" | "SingleChoice" | "MultipleChoice" | "YesNo" | "Numeric" | "Rating" | "Frequency" | "Knowledge" | "Scenario";
type Question = { code: string; section: number; type: QType; text: string; whyWeAsk?: string; required: boolean; sensitive: boolean;
  condition?: { questionCode: string; op: "Equals" | "NotEquals"; value: string }; min?: number; max?: number; options: { value: string; label: string }[] };
type Section = { number: number; title: string; allOptional: boolean; restricted: boolean };
type Mine = { assigned: boolean; dueDate?: string; attemptId?: string; status?: "InProgress" | "Submitted"; resumeAt?: string;
  sections: Section[]; questions: Question[]; answers: Record<string, unknown>; profile?: Profile };

type Answer = string | number | string[] | null;
const AUTO_ADVANCE: QType[] = ["SingleChoice", "YesNo", "Frequency", "Knowledge", "Scenario", "Rating"];

function visible(q: Question, answers: Record<string, unknown>) {
  if (!q.condition) return true;
  const a = answers[q.condition.questionCode];
  if (a === undefined || a === null || Array.isArray(a)) return false;
  const same = String(a).toLowerCase() === q.condition.value.toLowerCase();
  return q.condition.op === "Equals" ? same : !same;
}
const isAnswered = (v: unknown) => v !== undefined && v !== null && v !== "" && !(Array.isArray(v) && v.length === 0);

/** One question per screen, big tap targets, answers save instantly, single-tap questions move on by themselves. */
export default function AssessmentPage() {
  const { t, locale } = useI18n();
  const [mine, setMine] = useState<Mine | null>(null);
  const [error, setError] = useState<unknown>(null);
  const [answers, setAnswers] = useState<Record<string, unknown>>({});
  const [index, setIndex] = useState<number | null>(null);
  const [reviewing, setReviewing] = useState(false);

  async function load() {
    try {
      const m = await api<Mine>(`/v1/assessment?locale=${locale}`);
      setMine(m);
      setAnswers(m.answers ?? {});
    } catch (e) { setError(e); }
  }
  useEffect(() => { load(); }, [locale]); // eslint-disable-line react-hooks/exhaustive-deps

  const flow = useMemo(() => (mine?.questions ?? []).filter((q) => visible(q, answers)), [mine, answers]);
  const answeredCount = flow.filter((q) => q.code in answers).length; // skipped optional questions count as done
  const missing = flow.filter((q) => q.required && !isAnswered(answers[q.code]));

  // Resume at the first unanswered question after the last one touched.
  useEffect(() => {
    if (!mine?.attemptId || mine.status !== "InProgress" || index !== null) return;
    const from = Math.max(0, flow.findIndex((q) => q.code === mine.resumeAt));
    const next = flow.findIndex((q, i) => i >= from && !(q.code in answers));
    setIndex(next >= 0 ? next : Math.max(0, from));
  }, [mine]); // eslint-disable-line react-hooks/exhaustive-deps

  if (!mine) return <><ErrorBox error={error} /><Skeleton h={200} /></>;
  if (!mine.assigned) return <Frame><div className="card">{t("as.not_assigned")}</div></Frame>;
  if (mine.status === "Submitted" && mine.profile) return <Frame><ProfileView profile={mine.profile} /></Frame>;

  if (!mine.attemptId) {
    return (
      <Frame>
        <div className="stack">
          <h1>{t("as.title")}</h1>
          <p>{t("as.intro")}</p>
          {mine.dueDate && <span className="chip amber">{t("as.due", { date: fmtDate(mine.dueDate, locale, { day: "numeric", month: "long" }) })}</span>}
          <p className="muted">{mine.questions.length} · ~25 min</p>
          <button style={{ minHeight: 52 }} onClick={async () => {
            try { await api("/v1/assessment/start", { method: "POST" }); setIndex(0); await load(); } catch (e) { setError(e); }
          }}>{t("as.start")}</button>
          <ErrorBox error={error} />
        </div>
      </Frame>
    );
  }

  if (reviewing || index === null || index >= flow.length) {
    return (
      <Frame percent={100} onBack={() => { setReviewing(false); setIndex(flow.length - 1); }}>
        <Review missing={missing.length} answered={answeredCount} total={flow.length} attemptId={mine.attemptId}
          onFix={() => { setReviewing(false); setIndex(flow.indexOf(missing[0])); }}
          onSubmitted={(p) => setMine({ ...mine, status: "Submitted", profile: p })} />
      </Frame>
    );
  }

  const q = flow[index];
  const section = mine.sections.find((s) => s.number === q.section);
  return (
    <Frame percent={Math.round((100 * answeredCount) / Math.max(1, flow.length))} onBack={index > 0 ? () => setIndex(index - 1) : undefined}
      caption={t("as.progress", { answered: answeredCount, total: flow.length })}>
      <QuestionScreen key={q.code} q={q} section={section} attemptId={mine.attemptId!} value={answers[q.code] as Answer}
        onSaved={(v, advance) => {
          const next = { ...answers, [q.code]: v };
          setAnswers(next);
          if (advance) {
            const nextFlow = mine.questions.filter((x) => visible(x, next));
            const pos = nextFlow.findIndex((x) => x.code === q.code);
            if (pos + 1 >= nextFlow.length) setReviewing(true);
            else setIndex(pos + 1);
          }
        }} />
    </Frame>
  );
}

function Frame({ children, percent, onBack, caption }: { children: React.ReactNode; percent?: number; onBack?: () => void; caption?: string }) {
  const { t } = useI18n();
  return (
    <div style={{ paddingTop: 12 }}>
      <div className="row" style={{ marginBottom: 10 }}>
        {onBack ? <button className="secondary small" onClick={onBack} aria-label={t("common.back")}>←</button> : <span style={{ width: 36 }} />}
        <div className="grow" style={{ flex: 1 }}>
          {percent !== undefined && <div className="bar"><div style={{ width: `${percent}%` }} /></div>}
          {caption && <div className="muted" style={{ fontSize: "0.78rem", marginTop: 4 }}>{caption}</div>}
        </div>
        <Link href="/home" className="button secondary small">{percent !== undefined ? t("as.save_exit") : t("tab.home")}</Link>
      </div>
      {children}
    </div>
  );
}

function QuestionScreen({ q, section, attemptId, value, onSaved }: { q: Question; section?: Section; attemptId: string; value: Answer; onSaved: (v: Answer, advance: boolean) => void }) {
  const { t } = useI18n();
  const [draft, setDraft] = useState<Answer>(value ?? (q.type === "MultipleChoice" ? [] : null));
  const [error, setError] = useState<unknown>(null);
  const [busy, setBusy] = useState(false);
  const [why, setWhy] = useState(false);
  const inputRef = useRef<HTMLInputElement & HTMLTextAreaElement>(null);
  useEffect(() => { inputRef.current?.focus(); }, []);

  async function save(v: Answer, advance = true) {
    setBusy(true);
    setError(null);
    try {
      await api(`/v1/assessment/attempts/${attemptId}/answers/${encodeURIComponent(q.code)}`, { method: "PUT", json: { value: v } });
      onSaved(v, advance);
    } catch (e) {
      setError(e);
    } finally {
      setBusy(false);
    }
  }
  const pick = (v: string | number) => {
    setDraft(v);
    setTimeout(() => save(v), 180);
  };

  let input: React.ReactNode;
  switch (q.type) {
    case "Rating": {
      const lo = q.min ?? 1, hi = q.max ?? 5;
      input = (
        <div className="scale">
          {Array.from({ length: hi - lo + 1 }, (_, i) => lo + i).map((n) => (
            <button key={n} className={`option ${draft === n ? "on" : ""}`} disabled={busy} onClick={() => pick(n)}>{n}</button>
          ))}
        </div>
      );
      break;
    }
    case "MultipleChoice":
      input = (
        <div className="options">
          <div className="muted">{t("as.pick_many")}</div>
          {q.options.map((o) => {
            const sel = (draft as string[]).includes(o.value);
            return <button key={o.value} className={`option ${sel ? "on" : ""}`} aria-pressed={sel}
              onClick={() => setDraft(sel ? (draft as string[]).filter((x) => x !== o.value) : [...(draft as string[]), o.value])}>{sel ? "✓ " : ""}{o.label}</button>;
          })}
        </div>
      );
      break;
    case "Numeric":
      input = <input ref={inputRef} className="big-input" inputMode="decimal" value={draft === null ? "" : String(draft)} placeholder={q.min !== undefined && q.max !== undefined ? `${q.min}–${q.max}` : "0"}
        onChange={(e) => setDraft(e.target.value === "" ? null : Number(e.target.value.replace(/[^0-9.]/g, "")))}
        onKeyDown={(e) => e.key === "Enter" && draft !== null && save(draft)} />;
      break;
    case "ShortText":
      input = <input ref={inputRef} className="big-input" style={{ fontSize: "1.1rem", fontWeight: 500 }} value={(draft as string) ?? ""} placeholder={t("as.type_here")}
        onChange={(e) => setDraft(e.target.value)} onKeyDown={(e) => e.key === "Enter" && save((draft as string)?.trim() || null)} />;
      break;
    case "LongText":
      input = <textarea ref={inputRef} rows={5} value={(draft as string) ?? ""} placeholder={t("as.type_here")} onChange={(e) => setDraft(e.target.value)} />;
      break;
    default:
      input = (
        <div className="options">
          {q.options.map((o) => (
            <button key={o.value} className={`option ${draft === o.value ? "on" : ""}`} disabled={busy} onClick={() => pick(o.value)}>{o.label}</button>
          ))}
        </div>
      );
  }

  const manualNext = !AUTO_ADVANCE.includes(q.type);
  return (
    <div className="q-shell">
      <div className="eyebrow" style={{ marginTop: 6 }}>{section?.title}</div>
      {section?.restricted && <div className="chip amber" style={{ alignSelf: "flex-start" }}>🔒 {t("as.private")}</div>}
      <div className="q-text">{q.text}{!q.required && <span className="chip" style={{ marginLeft: 8, verticalAlign: "middle" }}>{t("as.optional")}</span>}</div>
      {input}
      {q.whyWeAsk && (
        <button className="secondary small" style={{ alignSelf: "flex-start", marginTop: 12 }} onClick={() => setWhy(!why)}>ⓘ {t("as.why")}</button>
      )}
      {why && <p className="muted" style={{ marginTop: 6 }}>{q.whyWeAsk}</p>}
      <ErrorBox error={error} />
      <div className="q-foot">
        {!q.required && <button className="secondary" disabled={busy} onClick={() => save(null)}>{q.sensitive ? t("as.prefer_not") : t("as.skip")}</button>}
        {manualNext && (
          <button disabled={busy || (q.required && !isAnswered(draft))}
            onClick={() => save(typeof draft === "string" ? draft.trim() || null : draft)}>{t("as.next")}</button>
        )}
      </div>
    </div>
  );
}

function Review({ missing, answered, total, attemptId, onFix, onSubmitted }: { missing: number; answered: number; total: number; attemptId: string; onFix: () => void; onSubmitted: (p: Profile) => void }) {
  const { t } = useI18n();
  const { refreshUnread } = useAgent();
  const [error, setError] = useState<unknown>(null);
  const [busy, setBusy] = useState(false);
  return (
    <div className="stack">
      <h1>{t("as.review")}</h1>
      <p>{t("as.progress", { answered, total })}</p>
      {missing > 0 ? (
        <>
          <div className="alert error">{t("as.missing", { n: missing })}</div>
          <button style={{ minHeight: 50 }} onClick={onFix}>{t("as.go_to_missing")}</button>
        </>
      ) : (
        <>
          <p className="muted">{t("as.submit_note")}</p>
          <ErrorBox error={error} />
          <button style={{ minHeight: 52 }} disabled={busy} onClick={async () => {
            setBusy(true);
            try { onSubmitted(await api<Profile>(`/v1/assessment/attempts/${attemptId}/submit`, { method: "POST" })); refreshUnread(); }
            catch (e) { setError(e); } finally { setBusy(false); }
          }}>{t("as.submit")}</button>
        </>
      )}
    </div>
  );
}

