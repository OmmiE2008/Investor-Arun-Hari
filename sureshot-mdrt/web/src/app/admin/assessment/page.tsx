"use client";

import { useState } from "react";
import { ErrorBox } from "@/components/ui";
import { api } from "@/lib/api";
import { can, useAdminMe } from "@/components/admin/context";
import { useAsk, CohortPicker, day, Tabs, useAdminLoad, when } from "@/components/admin/kit";

const TYPES = ["SingleChoice", "MultipleChoice", "YesNo", "Rating", "Frequency", "Numeric", "ShortText", "LongText", "Knowledge", "Scenario"] as const;
type QType = (typeof TYPES)[number];
type Question = { id: string; code: string; sectionNumber: number; order: number; type: QType; text: string; textI18n: Record<string, string>; whyWeAsk?: string;
  required: boolean; sensitive: boolean; condition?: { questionCode: string; op: "Equals" | "NotEquals"; value: string }; correctAnswer?: string; dimension: string;
  reverseScored: boolean; min?: number; max?: number; options: { value: string; labelI18n: Record<string, string> }[] };
type Section = { id: string; number: number; title: string; allOptional: boolean; restricted: boolean; questionCount: number };
type Template = { id: string; version: number; status: "Draft" | "Published" | "Archived"; createdAt: string; publishedAt?: string; questionCount: number; attemptCount: number };
type Detail = { template: Template; sections: Section[]; questions: Question[] };

export default function AssessmentAdmin() {
  const me = useAdminMe();
  const tabs: [string, string][] = [["progress", "Progress"], ...(can(me, "assessment.configure") ? [["questions", "Questions"] as [string, string]] : []), ["analytics", "Analytics"], ["rules", "Coaching rules"]];
  const [tab, setTab] = useState("progress");
  return (
    <>
      <h1>Assessment</h1>
      <Tabs tabs={tabs} value={tab} onChange={setTab} />
      {tab === "progress" && <Progress />}
      {tab === "questions" && <QuestionBank />}
      {tab === "analytics" && <Analytics />}
      {tab === "rules" && <Rules />}
    </>
  );
}

// ---------- Progress ----------

type Assignment = { id: string; cohortId: string; cohortName: string; dueDate?: string; agents: number; started: number; submitted: number };
type Attempt = { agentId: string; agentName: string; cohortName?: string; attemptId?: string; state: string; percent: number; submittedAt?: string; reopened: boolean };

function Progress() {
  const me = useAdminMe();
  const assignments = useAdminLoad<Assignment[]>("/v1/admin/assessment/assignments");
  const [cohortId, setCohortId] = useState("");
  const [state, setState] = useState("");
  const attempts = useAdminLoad<Attempt[]>(`/v1/admin/assessment/attempts?${cohortId ? `cohortId=${cohortId}&` : ""}${state ? `state=${state}` : ""}`);
  const [assign, setAssign] = useState({ cohortId: "", dueDate: "" });
  const [error, setError] = useState<unknown>(null);
  const [open, setOpen] = useState<string | null>(null);
  return (
    <>
      <table>
        <thead><tr><th>Cohort</th><th>Due</th><th>Started</th><th>Submitted</th><th>Agents</th></tr></thead>
        <tbody>{(assignments.data ?? []).map((a) => (
          <tr key={a.id}><td>{a.cohortName}</td><td>{a.dueDate ? day(a.dueDate) : "–"}</td><td>{a.started}</td><td><strong>{a.submitted}</strong></td><td>{a.agents}</td></tr>
        ))}</tbody>
      </table>
      {can(me, "assessment.configure") && (
        <div className="inline-form" style={{ margin: "10px 0 18px" }}>
          <strong>Assign to cohort</strong>
          <CohortPicker value={assign.cohortId} onChange={(v) => setAssign({ ...assign, cohortId: v })} allLabel="Pick a cohort" />
          <label className="row" style={{ fontWeight: 500 }}>Due <input type="date" value={assign.dueDate} onChange={(e) => setAssign({ ...assign, dueDate: e.target.value })} /></label>
          <button className="small" disabled={!assign.cohortId} onClick={async () => {
            try { await api("/v1/admin/assessment/assignments", { method: "POST", json: { cohortId: assign.cohortId, dueDate: assign.dueDate || null } }); assignments.reload(); attempts.reload(); setError(null); }
            catch (e) { setError(e); }
          }}>Assign</button>
        </div>
      )}
      <ErrorBox error={error} />
      <div className="toolbar">
        <CohortPicker value={cohortId} onChange={setCohortId} />
        <select value={state} onChange={(e) => setState(e.target.value)} aria-label="State"><option value="">Everyone</option><option value="not_started">Not started</option><option value="in_progress">In progress</option><option value="submitted">Submitted</option></select>
      </div>
      <table>
        <thead><tr><th>Agent</th><th>Cohort</th><th>Progress</th><th>Submitted</th></tr></thead>
        <tbody>{(attempts.data ?? []).map((a) => (
          <tr key={a.agentId} className="click" onClick={() => setOpen(a.agentId)}>
            <td><strong>{a.agentName}</strong>{a.reopened && <span className="badge Pending" style={{ marginLeft: 6 }}>Reopened</span>}</td><td>{a.cohortName}</td>
            <td style={{ minWidth: 160 }}><div className="bar"><div style={{ width: `${a.percent}%` }} /></div><span className="muted">{a.state.replace("_", " ")}</span></td>
            <td>{a.submittedAt ? when(a.submittedAt) : ""}</td>
          </tr>
        ))}</tbody>
      </table>
      {open && <AnswersDrawer agentId={open} onClose={() => { setOpen(null); attempts.reload(); }} />}
    </>
  );
}

type AgentView = { agentName: string; attemptId?: string; state: string; version: number; submittedAt?: string;
  sections: { number: number; title: string; restricted: boolean; hidden: boolean; answers: { code: string; text: string; value: unknown; sensitive: boolean; score?: number }[] }[];
  profile?: { scores: { dimension: string; score: number }[]; strengths: string[]; developmentAreas: string[]; recommendations: string[] };
  history: { id: string; status: string; startedAt: string; submittedAt?: string; reopenReason?: string }[] };

function AnswersDrawer({ agentId, onClose }: { agentId: string; onClose: () => void }) {
  const me = useAdminMe();
  const { data, error, reload } = useAdminLoad<AgentView>(`/v1/admin/assessment/agents/${agentId}`);
  const [reason, setReason] = useState("");
  const [err, setErr] = useState<unknown>(null);
  const show = (v: unknown) => (v === null || v === undefined ? <span className="muted">skipped</span> : Array.isArray(v) ? v.join(", ") : String(v));
  return (
    <div className="drawer-backdrop" onClick={onClose}>
      <aside className="drawer stack" onClick={(e) => e.stopPropagation()}>
        <div className="row"><h2 style={{ margin: 0 }}>{data?.agentName}</h2><span className="spacer" /><button className="secondary small" onClick={onClose}>Close</button></div>
        <ErrorBox error={error} />
        {data && (
          <>
            <div className="muted">Version {data.version} · {data.state.replace("_", " ")}{data.submittedAt ? ` · submitted ${when(data.submittedAt)}` : ""}</div>
            {data.profile && <div className="card"><strong>Profile</strong><div className="muted">Strengths: {data.profile.strengths.join(", ")} · Focus: {data.profile.developmentAreas.join(", ")}</div>
              <div className="muted">{data.profile.scores.map((s) => `${s.dimension} ${s.score}`).join(" · ")}</div></div>}
            {data.state === "submitted" && can(me, "assessment.reopen") && (
              <div className="inline-form">
                <input style={{ flex: 1 }} placeholder="Reason to reopen (kept in history)" value={reason} onChange={(e) => setReason(e.target.value)} />
                <button className="secondary small" disabled={!reason.trim()} onClick={async () => {
                  try { await api(`/v1/admin/assessment/attempts/${data.attemptId}/reopen`, { method: "POST", json: { reason } }); setReason(""); reload(); } catch (e) { setErr(e); }
                }}>Reopen for edits</button>
              </div>
            )}
            <ErrorBox error={err} />
            {data.sections.map((s) => (
              <details key={s.number} open={s.number === 5}>
                <summary><strong>{s.number}. {s.title}</strong> {s.restricted && <span className="badge Suspended">Restricted</span>} <span className="muted">({s.hidden ? "hidden: only the Super Admin and assigned mentor see this" : `${s.answers.length} answers`})</span></summary>
                <table><tbody>{s.answers.map((a) => <tr key={a.code}><td style={{ width: 60 }}><code>{a.code}</code></td><td>{a.text}</td><td><strong>{show(a.value)}</strong>{a.score !== undefined && a.score !== null && <span className="muted"> ({a.score})</span>}</td></tr>)}</tbody></table>
              </details>
            ))}
            {data.history.length > 1 && <div className="muted">History: {data.history.map((h) => `${h.status} ${day(h.startedAt)}${h.reopenReason ? ` (${h.reopenReason})` : ""}`).join(" → ")}</div>}
          </>
        )}
      </aside>
    </div>
  );
}

// ---------- Question bank editor ----------

function QuestionBank() {
  const versions = useAdminLoad<Template[]>("/v1/admin/assessment/templates");
  const [ask, dialog] = useAsk();
  const [draft, setDraft] = useState<Detail | null>(null);
  const [error, setError] = useState<unknown>(null);
  const [section, setSection] = useState(1);
  const [editing, setEditing] = useState<string | null>(null);
  const [msg, setMsg] = useState<string | null>(null);

  const openDraft = async () => {
    try { const d = await api<Detail>("/v1/admin/assessment/draft", { method: "POST" }); setDraft(d); setError(null); versions.reload(); } catch (e) { setError(e); }
  };
  const refresh = async () => { if (draft) setDraft(await api<Detail>(`/v1/admin/assessment/templates/${draft.template.id}`)); };
  async function upload(file: File) {
    const form = new FormData();
    form.append("file", file);
    try {
      const r = await api<{ template: Template; questions: number }>("/v1/admin/assessment/import", { method: "POST", body: form });
      setMsg(`Imported ${r.questions} questions as draft version ${r.template.version}.`);
      setDraft(await api<Detail>(`/v1/admin/assessment/templates/${r.template.id}`));
      versions.reload(); setError(null);
    } catch (e) { setError(e); }
  }

  if (!draft) {
    return (
      <>
        <table>
          <thead><tr><th>Version</th><th>Status</th><th>Questions</th><th>Attempts</th><th>Published</th></tr></thead>
          <tbody>{(versions.data ?? []).map((t) => <tr key={t.id}><td>v{t.version}</td><td><span className={`badge ${t.status === "Published" ? "Approved" : t.status}`}>{t.status}</span></td><td>{t.questionCount}</td><td>{t.attemptCount}</td><td>{t.publishedAt ? when(t.publishedAt) : ""}</td></tr>)}</tbody>
        </table>
        <div className="row" style={{ marginTop: 12 }}>
          {(versions.data?.length ?? 0) > 0 && <button onClick={openDraft}>Edit questions</button>}
          <label className="button secondary" style={{ cursor: "pointer" }}>Import spreadsheet (.xlsx)<input type="file" accept=".xlsx,.csv" hidden onChange={(e) => e.target.files?.[0] && upload(e.target.files[0])} /></label>
        </div>
        <p className="muted">Edits go into a draft version. Agents keep the version they started on; new agents get the newest published version.</p>
        {msg && <div className="alert ok">{msg}</div>}
        <ErrorBox error={error} />
      </>
    );
  }

  const qs = draft.questions.filter((q) => q.sectionNumber === section);
  const sec = draft.sections.find((s) => s.number === section);
  const isDraft = draft.template.status === "Draft";
  return (
    <>
      <div className="row" style={{ marginBottom: 10 }}>
        {dialog}<strong>Draft v{draft.template.version}</strong><span className="muted">{draft.questions.length} questions</span><span className="spacer" />
        <button className="secondary small" onClick={() => setDraft(null)}>Back to versions</button>
        {isDraft && <button className="secondary small" onClick={async () => { if (await ask({ title: "Discard this draft?", confirm: "Discard draft", hint: "Its changes are lost. The live version stays as it is.", noText: true })) { await api(`/v1/admin/assessment/templates/${draft.template.id}`, { method: "DELETE" }); setDraft(null); versions.reload(); } }}>Discard draft</button>}
        {isDraft && <button className="small" onClick={async () => {
          try { await api(`/v1/admin/assessment/templates/${draft.template.id}/publish`, { method: "POST" }); setMsg(`Version ${draft.template.version} is live.`); setDraft(null); versions.reload(); setError(null); }
          catch (e) { setError(e); }
        }}>Publish v{draft.template.version}</button>}
      </div>
      <ErrorBox error={error} />
      <PublishIssues error={error} />
      <div className="split">
        <nav className="list" aria-label="Sections">
          {draft.sections.map((s) => (
            <button key={s.number} className="secondary" style={{ border: "none", borderRadius: 0, justifyContent: "flex-start", textAlign: "left", background: s.number === section ? "var(--surface)" : "#fff" }}
              onClick={() => { setSection(s.number); setEditing(null); }}>
              <span className="grow">{s.number}. {s.title}</span><span className="muted">{s.questionCount}</span>
            </button>
          ))}
        </nav>
        <div className="stack" style={{ gap: 8 }}>
          {sec && <div className="row"><strong>{sec.title}</strong>{sec.restricted && <span className="badge Suspended">Restricted</span>}{sec.allOptional && <span className="badge">All optional</span>}</div>}
          {qs.map((q, i) => editing === q.id
            ? <QuestionForm key={q.id} draft={draft} q={q} onDone={async () => { setEditing(null); await refresh(); }} />
            : (
              <div key={q.id} className="qrow">
                <div className="row">
                  <code>{q.code}</code><span className="grow" style={{ flex: 1 }}>{q.text}</span>
                  <button className="secondary small" disabled={i === 0} onClick={async () => { await api(`/v1/admin/assessment/templates/${draft.template.id}/questions/${q.id}/move`, { method: "POST", json: { direction: -1 } }); refresh(); }} aria-label="Move up">↑</button>
                  <button className="secondary small" disabled={i === qs.length - 1} onClick={async () => { await api(`/v1/admin/assessment/templates/${draft.template.id}/questions/${q.id}/move`, { method: "POST", json: { direction: 1 } }); refresh(); }} aria-label="Move down">↓</button>
                  <button className="secondary small" onClick={() => setEditing(q.id)}>Edit</button>
                  <button className="secondary small" onClick={async () => {
                    try { await api(`/v1/admin/assessment/templates/${draft.template.id}/questions/${q.id}`, { method: "DELETE" }); refresh(); setError(null); } catch (e) { setError(e); }
                  }} aria-label={`Delete ${q.code}`}>Delete</button>
                </div>
                <div className="meta">
                  <span>{q.type}</span>{q.required && <span>required</span>}{q.sensitive && <span>sensitive</span>}{q.dimension && <span>{q.dimension}</span>}
                  {q.condition && <span>shown if {q.condition.questionCode} {q.condition.op === "Equals" ? "=" : "≠"} {q.condition.value}</span>}
                  {q.options.length > 0 && <span>{q.options.map((o) => o.value).join(" · ")}</span>}
                  {q.textI18n.hi ? <span>हिन्दी ✓</span> : <span>no Hindi yet</span>}
                </div>
              </div>
            ))}
          {editing === "new" ? <QuestionForm draft={draft} sectionNumber={section} onDone={async () => { setEditing(null); await refresh(); }} />
            : <button className="secondary" onClick={() => setEditing("new")}>+ Add a question to this section</button>}
        </div>
      </div>
    </>
  );
}

function PublishIssues({ error }: { error: unknown }) {
  const details = (error as { details?: unknown })?.details;
  if (!Array.isArray(details)) return null;
  return <ul className="alert error">{details.slice(0, 20).map((d: { field: string; message: string }, i: number) => <li key={i}>{d.field}: {d.message}</li>)}</ul>;
}

function QuestionForm({ draft, q, sectionNumber, onDone }: { draft: Detail; q?: Question; sectionNumber?: number; onDone: () => void }) {
  const [f, setF] = useState(() => ({
    code: q?.code ?? `Q${sectionNumber}.${draft.questions.filter((x) => x.sectionNumber === sectionNumber).length + 1}`,
    sectionNumber: q?.sectionNumber ?? sectionNumber ?? 1, type: q?.type ?? ("SingleChoice" as QType), text: q?.text ?? "", hi: q?.textI18n.hi ?? "",
    whyWeAsk: q?.whyWeAsk ?? "", required: q?.required ?? true, sensitive: q?.sensitive ?? false, dimension: q?.dimension ?? "", reverseScored: q?.reverseScored ?? false,
    options: (q?.options ?? []).map((o) => o.value).join("\n"), correctAnswer: q?.correctAnswer ?? "", min: q?.min?.toString() ?? "", max: q?.max?.toString() ?? "",
    condCode: q?.condition?.questionCode ?? "", condOp: q?.condition?.op ?? "Equals", condValue: q?.condition?.value ?? "",
  }));
  const [error, setError] = useState<unknown>(null);
  const set = (k: keyof typeof f) => (e: React.ChangeEvent<HTMLInputElement | HTMLSelectElement | HTMLTextAreaElement>) =>
    setF({ ...f, [k]: e.target.type === "checkbox" ? (e.target as HTMLInputElement).checked : e.target.value });
  const choice = ["SingleChoice", "MultipleChoice", "YesNo", "Frequency", "Knowledge", "Scenario"].includes(f.type);
  const options = f.options.split("\n").map((s) => s.trim()).filter(Boolean);

  async function save() {
    const body = {
      code: f.code, sectionNumber: Number(f.sectionNumber), type: f.type, text: f.text, textI18n: f.hi ? { hi: f.hi } : {}, whyWeAsk: f.whyWeAsk || null,
      required: f.required, sensitive: f.sensitive, dimension: f.dimension, reverseScored: f.reverseScored,
      options: options.map((value) => ({ value })), correctAnswer: f.correctAnswer || null,
      min: f.min === "" ? null : Number(f.min), max: f.max === "" ? null : Number(f.max),
      condition: f.condCode ? { questionCode: f.condCode, op: f.condOp, value: f.condValue } : null,
    };
    try {
      if (q) await api(`/v1/admin/assessment/templates/${draft.template.id}/questions/${q.id}`, { method: "PUT", json: body });
      else await api(`/v1/admin/assessment/templates/${draft.template.id}/questions`, { method: "POST", json: body });
      onDone();
    } catch (e) { setError(e); }
  }

  return (
    <div className="card stack" style={{ gap: 10, borderColor: "var(--brand)" }}>
      <div className="grid-2">
        <label>Code<input value={f.code} onChange={set("code")} /></label>
        <label>Type<select value={f.type} onChange={set("type")}>{TYPES.map((t) => <option key={t}>{t}</option>)}</select></label>
        <label>Section<select value={f.sectionNumber} onChange={set("sectionNumber")}>{draft.sections.map((s) => <option key={s.number} value={s.number}>{s.number}. {s.title}</option>)}</select></label>
        <label>Profile dimension<input value={f.dimension} onChange={set("dimension")} list="dims" /></label>
      </div>
      <datalist id="dims">{[...new Set(draft.questions.map((x) => x.dimension).filter(Boolean))].map((d) => <option key={d} value={d} />)}</datalist>
      <label>Question (English)<textarea rows={2} value={f.text} onChange={set("text")} /></label>
      <label>Hindi<textarea rows={2} value={f.hi} onChange={set("hi")} /></label>
      {choice && f.type !== "YesNo" && <label>Options (one per line)<textarea rows={4} value={f.options} onChange={set("options")} /></label>}
      {(f.type === "Knowledge" || f.type === "Scenario") && <label>Correct option<select value={f.correctAnswer} onChange={set("correctAnswer")}><option value="">Pick one</option>{options.map((o) => <option key={o}>{o}</option>)}</select></label>}
      {(f.type === "Numeric" || f.type === "Rating") && <div className="grid-2"><label>Minimum<input inputMode="decimal" value={f.min} onChange={set("min")} /></label><label>Maximum<input inputMode="decimal" value={f.max} onChange={set("max")} /></label></div>}
      <label>Why we ask (shown to agent)<input value={f.whyWeAsk} onChange={set("whyWeAsk")} /></label>
      <div className="inline-form">
        <span>Show only if</span>
        <select value={f.condCode} onChange={set("condCode")}><option value="">always</option>{draft.questions.filter((x) => x.id !== q?.id).map((x) => <option key={x.code} value={x.code}>{x.code}</option>)}</select>
        {f.condCode && <><select value={f.condOp} onChange={set("condOp")}><option value="Equals">is</option><option value="NotEquals">is not</option></select><input value={f.condValue} onChange={set("condValue")} placeholder="answer" /></>}
      </div>
      <div className="row">
        <label className="check"><input type="checkbox" checked={f.required} onChange={set("required")} />Required</label>
        <label className="check"><input type="checkbox" checked={f.sensitive} onChange={set("sensitive")} />Sensitive</label>
        {(f.type === "Rating" || f.type === "Frequency") && <label className="check"><input type="checkbox" checked={f.reverseScored} onChange={set("reverseScored")} />Higher is worse</label>}
      </div>
      <ErrorBox error={error} />
      <div className="row"><button onClick={save}>Save question</button><button className="secondary" onClick={onDone}>Cancel</button></div>
    </div>
  );
}

// ---------- Analytics and rules ----------

type Analytics = { agents: number; started: number; submitted: number; dimensions: { dimension: string; average: number; agents: number }[];
  questions: { code: string; text: string; responses: number; counts?: Record<string, number> }[] };

function Analytics() {
  const [cohortId, setCohortId] = useState("");
  const { data } = useAdminLoad<Analytics>(`/v1/admin/assessment/analytics${cohortId ? `?cohortId=${cohortId}` : ""}`);
  return (
    <>
      <div className="toolbar"><CohortPicker value={cohortId} onChange={setCohortId} /></div>
      {data && (
        <>
          <div className="kpis"><div className="card kpi"><div className="muted">Agents</div><div className="value">{data.agents}</div></div><div className="card kpi"><div className="muted">Started</div><div className="value">{data.started}</div></div><div className="card kpi"><div className="muted">Submitted</div><div className="value">{data.submitted}</div></div></div>
          <h2>Average by dimension (weakest first)</h2>
          {data.dimensions.length === 0 && <p className="muted">Shown once at least 5 agents have submitted, so no one can be identified.</p>}
          {data.dimensions.map((d) => (
            <div key={d.dimension} className="row" style={{ marginBottom: 6 }}><span style={{ width: 200 }}>{d.dimension}</span><div className="bar" style={{ flex: 1, maxWidth: 420 }}><div style={{ width: `${d.average}%` }} /></div><strong>{d.average}</strong></div>
          ))}
          <h2>Answers</h2>
          {data.questions.filter((q) => q.counts).map((q) => {
            const total = Object.values(q.counts!).reduce((a, b) => a + b, 0);
            return (
              <details key={q.code}><summary><code>{q.code}</code> {q.text} <span className="muted">({q.responses})</span></summary>
                {Object.entries(q.counts!).sort((a, b) => b[1] - a[1]).map(([k, n]) => (
                  <div key={k} className="row" style={{ fontSize: "0.88rem" }}><span style={{ width: 260 }}>{k}</span><div className="bar" style={{ flex: 1, maxWidth: 300 }}><div style={{ width: `${(100 * n) / total}%` }} /></div><span>{n}</span></div>
                ))}
              </details>
            );
          })}
        </>
      )}
    </>
  );
}

type Rule = { id?: string; dimension: string; belowScore: number; recommendation: string; isActive: boolean };

function Rules() {
  const me = useAdminMe();
  const { data, setData } = useAdminLoad<Rule[]>("/v1/admin/assessment/coaching-rules");
  const [error, setError] = useState<unknown>(null);
  const [saved, setSaved] = useState(false);
  const editable = can(me, "assessment.configure");
  if (!data) return null;
  const set = (i: number, patch: Partial<Rule>) => { setSaved(false); setData(data.map((r, j) => (i === j ? { ...r, ...patch } : r))); };
  return (
    <>
      <p className="muted">When an agent scores below the threshold in a dimension, their profile shows the recommendation.</p>
      <table>
        <thead><tr><th>Dimension</th><th>Below</th><th>Recommendation</th><th>On</th><th /></tr></thead>
        <tbody>{data.map((r, i) => (
          <tr key={i}>
            <td><input value={r.dimension} disabled={!editable} onChange={(e) => set(i, { dimension: e.target.value })} /></td>
            <td><input style={{ width: 70 }} inputMode="numeric" value={r.belowScore} disabled={!editable} onChange={(e) => set(i, { belowScore: Number(e.target.value) || 0 })} /></td>
            <td style={{ width: "55%" }}><input style={{ width: "100%" }} value={r.recommendation} disabled={!editable} onChange={(e) => set(i, { recommendation: e.target.value })} /></td>
            <td><input type="checkbox" checked={r.isActive} disabled={!editable} onChange={(e) => set(i, { isActive: e.target.checked })} /></td>
            <td>{editable && <button className="secondary small" onClick={() => setData(data.filter((_, j) => j !== i))}>Remove</button>}</td>
          </tr>
        ))}</tbody>
      </table>
      <ErrorBox error={error} />
      {editable && <div className="row" style={{ marginTop: 10 }}>
        <button className="secondary" onClick={() => setData([...data, { dimension: "", belowScore: 60, recommendation: "", isActive: true }])}>+ Rule</button>
        <button onClick={async () => { try { setData(await api<Rule[]>("/v1/admin/assessment/coaching-rules", { method: "PUT", json: data })); setSaved(true); setError(null); } catch (e) { setError(e); } }}>Save rules</button>
        {saved && <span className="badge Approved">Saved</span>}
      </div>}
    </>
  );
}
