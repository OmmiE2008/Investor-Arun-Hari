"use client";

import { useEffect, useState } from "react";
import { ErrorBox } from "@/components/ui";
import { fmtDate, Skeleton, useLoad } from "@/components/agent/shell";
import { api } from "@/lib/api";
import { useI18n } from "@/lib/i18n";

type Item = { id: string; area: string; goal: string; actions: string[]; dueDate?: string; status: "NotStarted" | "InProgress" | "Done"; mentorNote?: string };
type Plan = { items: Item[]; version: number; updatedByName?: string };
type Motivation = { text: string; goals: string[] };
type Entry = { at: string; kind: string; title: string; detail?: string };
const STATUS: Record<Item["status"], string> = { NotStarted: "growth.not_started", InProgress: "growth.in_progress", Done: "growth.done" };
const NUM: Record<Item["status"], number> = { NotStarted: 0, InProgress: 1, Done: 2 };

/** The agent's development plan, private motivation and journey timeline. */
export default function GrowthPage() {
  const { t, locale } = useI18n();
  const plan = useLoad<Plan>("/v1/me/plan");
  const motivation = useLoad<Motivation>("/v1/me/motivation");
  const timeline = useLoad<Entry[]>("/v1/me/timeline");
  const [text, setText] = useState("");
  const [goals, setGoals] = useState("");
  const [saved, setSaved] = useState(false);
  const [error, setError] = useState<unknown>(null);
  useEffect(() => { if (motivation.data) { setText(motivation.data.text); setGoals(motivation.data.goals.join("\n")); } }, [motivation.data]);
  if (!plan.data) return <Skeleton h={90} n={3} />;
  return (
    <div className="stack">
      <strong>{t("growth.plan")}</strong>
      {plan.data.items.map((i) => (
        <section key={i.id} className="card stack" style={{ gap: 6 }}>
          <div className="row"><span className="chip">{i.area}</span><span className="spacer" />{i.dueDate && <span className="muted">{fmtDate(i.dueDate, locale)}</span>}</div>
          <strong>{i.goal}</strong>
          <ul style={{ margin: 0 }}>{i.actions.map((a) => <li key={a}>{a}</li>)}</ul>
          {i.mentorNote && <div className="bubble">{i.mentorNote}</div>}
          <select value={i.status} onChange={async (e) => {
            const s = e.target.value as Item["status"];
            try { plan.setData(await api<Plan>(`/v1/me/plan/items/${i.id}/status`, { method: "POST", json: { status: NUM[s] } })); } catch (err) { setError(err); }
          }}>
            {(Object.keys(STATUS) as Item["status"][]).map((s) => <option key={s} value={s}>{t(STATUS[s])}</option>)}
          </select>
        </section>
      ))}
      <section className="card stack" style={{ gap: 6 }}>
        <strong>{t("growth.motivation")}</strong>
        <span className="muted" style={{ fontSize: "0.85rem" }}>{t("growth.motivation_help")}</span>
        <textarea rows={3} value={text} onChange={(e) => { setText(e.target.value); setSaved(false); }} />
        <span style={{ fontSize: "0.85rem" }}>{t("growth.goals")}</span>
        <textarea rows={3} value={goals} onChange={(e) => { setGoals(e.target.value); setSaved(false); }} />
        <ErrorBox error={error} />
        <button className="small" onClick={async () => {
          try { await api("/v1/me/motivation", { method: "PUT", json: { text, goals: goals.split("\n").map((g) => g.trim()).filter(Boolean) } }); setSaved(true); } catch (e) { setError(e); }
        }}>{saved ? t("growth.saved") : t("growth.save")}</button>
      </section>
      <strong>{t("growth.timeline")}</strong>
      {(timeline.data ?? []).slice(0, 40).map((e, n) => (
        <div key={n} className="row" style={{ gap: 8, alignItems: "flex-start" }}>
          <span className="muted" style={{ width: 70, fontSize: "0.8rem" }}>{fmtDate(e.at, locale)}</span>
          <div className="grow"><div>{e.title}</div>{e.detail && <div className="muted" style={{ fontSize: "0.8rem" }}>{e.detail}</div>}</div>
        </div>
      ))}
    </div>
  );
}
