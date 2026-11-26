"use client";

import Link from "next/link";
import { useI18n } from "@/lib/i18n";

export type Profile = { scores: { dimension: string; score: number; scoredAnswers: number; evidence: string }[]; strengths: string[]; developmentAreas: string[]; recommendations: string[] };

export function ProfileView({ profile }: { profile: Profile }) {
  const { t } = useI18n();
  return (
    <div className="stack">
      <h1>{t("skill.title")}</h1>
      <div className="grid-2">
        <div className="card"><div className="eyebrow" style={{ marginTop: 0 }}>{t("profile.strengths")}</div>{profile.strengths.map((s) => <div key={s} style={{ fontWeight: 700 }}>✓ {s}</div>)}</div>
        <div className="card"><div className="eyebrow" style={{ marginTop: 0 }}>{t("profile.develop")}</div>{profile.developmentAreas.map((s) => <div key={s} style={{ fontWeight: 700 }}>→ {s}</div>)}</div>
      </div>
      <div className="stack" style={{ gap: 10 }}>
        {profile.scores.map((s) => (
          <div key={s.dimension}>
            <div className="row" style={{ fontSize: "0.9rem" }}><strong>{s.dimension}</strong><span className="muted">{s.evidence === "test-based" ? t("profile.test") : t("profile.self")}</span><span className="spacer" /><strong>{s.score}</strong></div>
            <div className="bar"><div style={{ width: `${s.score}%` }} /></div>
          </div>
        ))}
      </div>
      {profile.recommendations.length > 0 && (
        <div className="card stack"><strong>{t("profile.recs")}</strong>{profile.recommendations.map((r) => <div key={r}>• {r}</div>)}</div>
      )}
      <Link href="/home" className="button">{t("common.done")}</Link>
    </div>
  );
}
