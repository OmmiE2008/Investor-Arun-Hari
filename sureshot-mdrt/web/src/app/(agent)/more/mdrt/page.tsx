"use client";

import Link from "next/link";
import { inr, Skeleton, useAgent, useLoad } from "@/components/agent/shell";
import { useI18n } from "@/lib/i18n";

type Progress = { target: number; targetSet: boolean; verified: number; pending: number; verifiedPolicies: number; percent: number; goalPremium: number; goalPercent: number;
  criterionVerified: boolean; criterionYear?: number; criterionSource?: string; gap: number; runRatePerMonth: number; projectedYearEnd: number };
type Criterion = { id: string; year: number; basis: string; threshold: number; currency: string; source: string; notes?: string; verified: boolean; verifiedAt?: string };

/** A20 MDRT progress: qualification year and the approved criteria version, reported vs verified business, gap, run rate and a clearly labelled forecast. */
export default function MdrtPage() {
  const { t } = useI18n();
  const { on } = useAgent();
  const today = useLoad<{ progress?: Progress }>("/v1/today");
  const criteria = useLoad<Criterion[]>("/v1/mdrt/criteria");
  if (!today.data) return <Skeleton h={90} n={3} />;
  const p = today.data.progress;
  const current = (criteria.data ?? []).find((c) => c.year === p?.criterionYear) ?? (criteria.data ?? [])[0];
  return (
    <div className="stack">
      <h2 style={{ margin: 0 }}>{t("mdrt.title")}</h2>
      {!p ? <div className="empty">{t("mdrt.none")}</div> : (
        <>
          <section className="card stack" style={{ gap: 6 }}>
            <div className="muted" style={{ fontSize: "0.8rem" }}>{p.targetSet ? t("mdrt.criterion", { year: p.criterionYear ?? "" }) : t("mdrt.no_criterion")}</div>
            <strong style={{ fontSize: "1.8rem" }}>{p.percent}%</strong>
            <div className="progress" aria-label={t("mdrt.title")}><span style={{ width: `${Math.min(100, p.percent)}%` }} /></div>
            <div>{t("mdrt.verified_of", { verified: inr(p.verified), target: inr(p.target) })}</div>
            {p.targetSet && <div className="muted">{t("mdrt.gap", { gap: inr(p.gap) })}</div>}
            <span className={`chip ${p.criterionVerified ? "green" : "amber"}`} style={{ alignSelf: "flex-start" }}>{p.criterionVerified ? t("mdrt.criterion_verified") : t("mdrt.criterion_unverified")}</span>
          </section>
          <div className="grid-2">
            <section className="card"><div className="muted" style={{ fontSize: "0.8rem" }}>{t("mdrt.verified")}</div><strong>{inr(p.verified)}</strong><div className="sub">{t("mdrt.policies", { n: p.verifiedPolicies })}</div></section>
            <section className="card"><div className="muted" style={{ fontSize: "0.8rem" }}>{t("mdrt.pending")}</div><strong>{inr(p.pending)}</strong><div className="sub">{t("mdrt.pending_help")}</div></section>
            <section className="card"><div className="muted" style={{ fontSize: "0.8rem" }}>{t("mdrt.run_rate")}</div><strong>{inr(p.runRatePerMonth)}</strong></section>
            <section className="card"><div className="muted" style={{ fontSize: "0.8rem" }}>{t("mdrt.goal")}</div><strong>{p.goalPremium ? `${p.goalPercent}%` : "–"}</strong><div className="sub">{p.goalPremium ? inr(p.goalPremium) : t("mdrt.goal_none")}</div></section>
          </div>
          <section className="card stack" style={{ gap: 4 }}>
            <strong>{t("mdrt.forecast")}: {inr(p.projectedYearEnd)}</strong>
            <div className="muted" style={{ fontSize: "0.8rem" }}>{t("mdrt.forecast_assumption")}</div>
          </section>
        </>
      )}
      {current && (
        <section className="card stack" style={{ gap: 4 }}>
          <strong>{t("mdrt.rule", { year: current.year })}</strong>
          <div>{t(`basis.${current.basis}`)}: {current.currency === "INR" ? inr(current.threshold) : `${current.threshold} ${current.currency}`}</div>
          <div className="muted" style={{ fontSize: "0.8rem" }}>{t("mdrt.source")}: {current.source}{current.notes ? ` · ${current.notes}` : ""}</div>
        </section>
      )}
      <div className="alert" style={{ fontSize: "0.85rem" }}>{t("mdrt.disclaimer")}</div>
      {on("business_verification") && <Link className="button secondary" href="/plan?tab=business">{t("plan.business")}</Link>}
    </div>
  );
}
