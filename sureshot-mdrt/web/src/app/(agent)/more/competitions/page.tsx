"use client";

import { useState } from "react";
import { fmtDate, inr, Skeleton, useLoad } from "@/components/agent/shell";
import { useI18n } from "@/lib/i18n";

type Comp = { id: string; name: string; description: string; metric: string; startDate: string; endDate: string; prize?: string; state: "live" | "upcoming" | "ended";
  mode: "Individual" | "Group" | string; pointsPerUnit: number; capPerAgent?: number; tieBreak: string; rules: string; rulesVersion: number; period: string };
type Row = { rank: number; name: string; city?: string; value: number; me: boolean; disqualified?: boolean; adjustment?: string };
type Board = { top: Row[]; myRow?: Row; groups?: { rank: number; name: string; members: number; value: number; mine: boolean }[]; explanation?: string };
type Snapshot = { id: string; label: string; publishedAt: string; isFinal: boolean; rows: Row[] };

export default function CompetitionsPage() {
  const { t, locale } = useI18n();
  const { data } = useLoad<Comp[]>("/v1/competitions");
  const [open, setOpen] = useState<string | null>(null);
  if (!data) return <Skeleton h={80} n={2} />;
  if (data.length === 0) return <div className="empty">{t("comp.none")}</div>;
  const active = open ?? data[0].id;
  return (
    <div className="stack">
      {data.map((c) => (
        <section key={c.id} className="card stack" style={{ gap: 8 }}>
          <button className="secondary" style={{ border: "none", padding: 0, justifyContent: "space-between", background: "none" }} onClick={() => setOpen(c.id)}>
            <span style={{ textAlign: "left" }}><strong>{c.name}</strong><br /><span className="muted" style={{ fontWeight: 400 }}>{fmtDate(c.startDate, locale)} – {fmtDate(c.endDate, locale)}{c.prize ? ` · 🎁 ${c.prize}` : ""}</span></span>
            <span className={`chip ${c.state === "live" ? "green" : c.state === "upcoming" ? "amber" : ""}`}>{c.state === "upcoming" ? t("comp.upcoming", { date: fmtDate(c.startDate, locale) }) : t(`comp.${c.state}`)}</span>
          </button>
          {active === c.id && <BoardView comp={c} />}
        </section>
      ))}
    </div>
  );
}

function BoardView({ comp }: { comp: Comp }) {
  const { t, locale } = useI18n();
  const { data } = useLoad<Board>(`/v1/competitions/${comp.id}/leaderboard`);
  const snaps = useLoad<Snapshot[]>(`/v1/competitions/${comp.id}/snapshots`);
  const [view, setView] = useState<"live" | "groups" | string>("live");
  if (!data) return <Skeleton h={120} />;
  const fmt = (v: number) => (comp.metric === "VerifiedPremium" ? inr(v) : v.toLocaleString("en-IN"));
  return (
    <>
      {comp.description && <div className="muted">{comp.description}</div>}
      <details className="card" style={{ padding: 10 }}>
        <summary style={{ fontWeight: 600 }}>{t("comp.rules", { v: comp.rulesVersion })}</summary>
        <div className="stack" style={{ gap: 4, fontSize: "0.85rem", marginTop: 6 }}>
          <div>{t("comp.metric")}: {t(`cmetric.${comp.metric}`)} · {t("comp.points", { n: comp.pointsPerUnit })}{comp.capPerAgent ? ` · ${t("comp.cap", { n: comp.capPerAgent })}` : ""}</div>
          <div>{t("comp.mode")}: {t(`cmode.${comp.mode}`)} · {t("comp.tiebreak")}: {t(`tie.${comp.tieBreak}`)}</div>
          {comp.rules && <div style={{ whiteSpace: "pre-wrap" }}>{comp.rules}</div>}
          {data.explanation && <div className="muted">{data.explanation}</div>}
          <div className="muted">{t("comp.fair_play")}</div>
        </div>
      </details>
      {data.myRow && <div className="chip amber" style={{ alignSelf: "flex-start" }}>{t("comp.your_rank", { rank: data.myRow.rank })} · {fmt(data.myRow.value)}{data.myRow.adjustment ? ` · ${data.myRow.adjustment}` : ""}</div>}
      <div className="row" style={{ flexWrap: "wrap", gap: 6 }}>
        <button className={`small ${view === "live" ? "" : "secondary"}`} onClick={() => setView("live")}>{t("comp.live_board")}</button>
        {(data.groups ?? []).length > 0 && <button className={`small ${view === "groups" ? "" : "secondary"}`} onClick={() => setView("groups")}>{t("comp.group_board")}</button>}
        {(snaps.data ?? []).map((sn) => <button key={sn.id} className={`small ${view === sn.id ? "" : "secondary"}`} onClick={() => setView(sn.id)}>{sn.isFinal ? "🏁 " : "📌 "}{sn.label}</button>)}
      </div>
      {view === "groups" && (
        <div className="list">{(data.groups ?? []).map((g) => <div key={g.rank + g.name} style={g.mine ? { background: "#fdf1f3" } : undefined}><strong style={{ width: 28 }}>{g.rank}</strong><div className="grow">{g.name}<div className="sub">{t("groups.members", { n: g.members })}</div></div><strong>{fmt(g.value)}</strong></div>)}</div>
      )}
      {view !== "live" && view !== "groups" && (() => { const sn = (snaps.data ?? []).find((x) => x.id === view); return sn ? (
        <div className="list"><div className="muted" style={{ fontSize: "0.8rem" }}>{t("comp.snapshot_of", { date: fmtDate(sn.publishedAt, locale) })}</div>{sn.rows.slice(0, 20).map((r, i) => <div key={i} style={r.me ? { background: "#fdf1f3" } : undefined}><strong style={{ width: 28 }}>{r.rank}</strong><div className="grow">{r.name}</div><strong>{fmt(r.value)}</strong></div>)}</div>
      ) : null; })()}
      {view === "live" && <div className="list">
        {data.top.map((r, i) => (
          <div key={i} style={r.me ? { background: "#fdf1f3" } : undefined}>
            <strong style={{ width: 28 }}>{r.rank <= 3 ? ["🥇", "🥈", "🥉"][r.rank - 1] : r.rank}</strong>
            <div className="grow">{r.name}<div className="sub">{r.city}{r.disqualified ? ` · ${t("comp.disqualified")}` : ""}</div></div><strong>{fmt(r.value)}</strong>
          </div>
        ))}
      </div>}
    </>
  );
}
