"use client";

import { useState } from "react";
import { ErrorBox } from "@/components/ui";
import { fmtDate, Skeleton, useLoad } from "@/components/agent/shell";
import { api } from "@/lib/api";
import { useI18n } from "@/lib/i18n";

type Persona = { code: string; name: string; summary: string; opening: string };
type Turn = { speaker: "agent" | "customer"; text: string; flags?: string[] };
type Session = { id: string; persona: string; personaName: string; status: "Active" | "Completed" | "Abandoned"; turns: Turn[]; scores: Record<string, number>;
  overall?: number; strengths: string[]; improvements: string[]; ethicsFlags: string[]; turnsLeft: number };
type Summary = { id: string; persona: string; status: string; overall?: number; ethicsFlags: number; startedAt: string };
const SKILLS = ["opening", "discovery", "listening", "needs_analysis", "explanation", "objection_handling", "ethics", "closing"];

/** AI sales role-play: pick a customer, talk, finish for scored feedback. */
export default function PracticePage() {
  const { t, locale } = useI18n();
  const personas = useLoad<Persona[]>(`/v1/practice/personas?locale=${locale}`);
  const history = useLoad<Summary[]>("/v1/practice/sessions");
  const [session, setSession] = useState<Session | null>(null);
  const [scenario, setScenario] = useState("");
  const [text, setText] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);
  const run = async (fn: () => Promise<Session>) => { setBusy(true); setError(null); try { setSession(await fn()); } catch (e) { setError(e); } finally { setBusy(false); } };

  if (!personas.data) return <Skeleton h={70} n={4} />;
  if (session && session.status === "Active")
    return (
      <div className="stack">
        <div className="row"><strong>{session.personaName}</strong><span className="spacer" /><span className="muted">{t("practice.turns_left", { n: String(session.turnsLeft) })}</span></div>
        <div className="stack" style={{ gap: 8 }}>
          {session.turns.map((m, i) => (
            <div key={i} className={`bubble${m.speaker === "agent" ? " me" : ""}`}>
              <div className="muted" style={{ fontSize: "0.75rem" }}>{m.speaker === "agent" ? t("practice.you") : t("practice.customer")}</div>
              {m.text}
              {m.flags?.map((f) => <div key={f} className="alert error" style={{ marginTop: 6, fontSize: "0.8rem" }}>{f}</div>)}
            </div>
          ))}
        </div>
        <ErrorBox error={error} />
        <textarea rows={3} value={text} placeholder={t("practice.say")} onChange={(e) => setText(e.target.value)} />
        <div className="row">
          <button disabled={busy || !text.trim() || session.turnsLeft === 0} onClick={() => run(async () => { const s = await api<Session>(`/v1/practice/sessions/${session.id}/say`, { method: "POST", json: { text } }); setText(""); return s; })}>{t("practice.send")}</button>
          <span className="spacer" />
          <button className="secondary" disabled={busy} onClick={() => run(async () => { const s = await api<Session>(`/v1/practice/sessions/${session.id}/finish`, { method: "POST" }); history.reload(); return s; })}>{t("practice.finish")}</button>
        </div>
      </div>
    );

  if (session && session.status === "Completed")
    return (
      <div className="stack">
        <section className="card stack" style={{ gap: 8 }}>
          <div className="row"><strong>{session.personaName}</strong><span className="spacer" /><span className="chip">{t("practice.overall")}: {session.overall}/100</span></div>
          {SKILLS.map((k) => (
            <div key={k} className="row" style={{ gap: 8 }}>
              <span style={{ width: 150, fontSize: "0.85rem" }}>{t(`skill.${k}`)}</span>
              <div className="grow" style={{ background: "var(--surface)", borderRadius: 6, height: 10 }}>
                <div style={{ width: `${(session.scores[k] ?? 0) * 10}%`, height: 10, borderRadius: 6, background: (session.scores[k] ?? 0) >= 7 ? "var(--green, #1a7f37)" : (session.scores[k] ?? 0) >= 4 ? "var(--amber, #b7791f)" : "var(--red, #c53030)" }} />
              </div>
              <span style={{ width: 28, textAlign: "right" }}>{session.scores[k]}</span>
            </div>
          ))}
        </section>
        {session.ethicsFlags.length > 0 && <section className="card stack"><strong>{t("practice.ethics")}</strong>{session.ethicsFlags.map((f) => <div key={f} className="alert error">{f}</div>)}</section>}
        {session.strengths.length > 0 && <section className="card stack"><strong>{t("practice.strengths")}</strong><ul>{session.strengths.map((s) => <li key={s}>{s}</li>)}</ul></section>}
        {session.improvements.length > 0 && <section className="card stack"><strong>{t("practice.improve")}</strong><ul>{session.improvements.map((s) => <li key={s}>{s}</li>)}</ul></section>}
        <button onClick={() => setSession(null)}>{t("practice.again")}</button>
      </div>
    );

  return (
    <div className="stack">
      <p className="muted" style={{ margin: 0 }}>{t("practice.intro")}</p>
      <input placeholder={t("practice.scenario")} value={scenario} onChange={(e) => setScenario(e.target.value)} maxLength={200} />
      <ErrorBox error={error} />
      <strong>{t("practice.pick")}</strong>
      {personas.data.map((p) => (
        <button key={p.code} className="card secondary stack" style={{ textAlign: "left", gap: 4 }} disabled={busy}
          onClick={() => run(() => api<Session>("/v1/practice/sessions", { method: "POST", json: { persona: p.code, locale, scenario: scenario || null } }))}>
          <strong>{p.name}</strong><span className="muted" style={{ fontSize: "0.85rem" }}>{p.summary}</span><em style={{ fontSize: "0.85rem" }}>“{p.opening}”</em>
        </button>
      ))}
      {(history.data?.length ?? 0) > 0 && (
        <section className="card stack" style={{ gap: 6 }}>
          <strong>{t("practice.history")}</strong>
          {history.data!.slice(0, 10).map((h) => (
            <button key={h.id} className="row secondary small" style={{ justifyContent: "space-between" }} onClick={() => run(() => api<Session>(`/v1/practice/sessions/${h.id}`))}>
              <span>{personas.data!.find((p) => p.code === h.persona)?.name ?? h.persona}</span>
              <span className="muted">{fmtDate(h.startedAt, locale)} · {h.overall != null ? `${h.overall}/100` : h.status}</span>
            </button>
          ))}
        </section>
      )}
    </div>
  );
}
