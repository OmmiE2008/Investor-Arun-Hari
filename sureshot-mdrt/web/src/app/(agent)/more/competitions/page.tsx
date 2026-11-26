"use client";

import { useState } from "react";
import { fmtDate, inr, Skeleton, useLoad } from "@/components/agent/shell";
import { useI18n } from "@/lib/i18n";

type Comp = { id: string; name: string; description: string; metric: string; startDate: string; endDate: string; prize?: string; state: "live" | "upcoming" | "ended" };
type Board = { top: { rank: number; name: string; city?: string; value: number; me: boolean }[]; myRow?: { rank: number; value: number } };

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
  const { t } = useI18n();
  const { data } = useLoad<Board>(`/v1/competitions/${comp.id}/leaderboard`);
  if (!data) return <Skeleton h={120} />;
  const fmt = (v: number) => (comp.metric === "VerifiedPremium" ? inr(v) : v.toLocaleString("en-IN"));
  return (
    <>
      {comp.description && <div className="muted">{comp.description}</div>}
      {data.myRow && <div className="chip amber" style={{ alignSelf: "flex-start" }}>{t("comp.your_rank", { rank: data.myRow.rank })} · {fmt(data.myRow.value)}</div>}
      <div className="list">
        {data.top.map((r, i) => (
          <div key={i} style={r.me ? { background: "#fdf1f3" } : undefined}>
            <strong style={{ width: 28 }}>{r.rank <= 3 ? ["🥇", "🥈", "🥉"][r.rank - 1] : r.rank}</strong>
            <div className="grow">{r.name}<div className="sub">{r.city}</div></div><strong>{fmt(r.value)}</strong>
          </div>
        ))}
      </div>
    </>
  );
}
