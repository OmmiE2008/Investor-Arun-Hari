"use client";

import Link from "next/link";
import { useSearchParams } from "next/navigation";
import { Suspense, useEffect, useMemo, useRef, useState } from "react";
import { ErrorBox, fieldErrors } from "@/components/ui";
import { fmtDate, inr, Sheet, shortInr, Skeleton, useAgent, useLoad } from "@/components/agent/shell";
import { Profile, ProfileView } from "@/components/agent/profile";
import { api } from "@/lib/api";
import { useI18n } from "@/lib/i18n";
import { IconSeg } from "@/components/icons";

const ICONS: Record<string, string> = {"questions": "chat", "community": "users", "calls": "video", "goals": "plan", "business": "briefcase", "profile": "compass", "coach": "sparkle", "courses": "book", "library": "library"};

type Metric = { code: string; name: string; nameI18n: Record<string, string>; unit: string; kind: "Outcome" | "Activity"; period: "Annual" | "Weekly" | "Daily"; required: boolean; min: number; max: number };
type Version = { id: string; version: number; lockedAt: string; values: Record<string, number>; monthly: Record<string, number[]> };
type Goals = { metrics: Metric[]; draft: Record<string, number>; current?: Version; versions: number; pendingReset?: { reason: string; proposed: Record<string, number> };
  defaults: { averagePremium?: number; closeRate?: number; presentationRate?: number; contactRate?: number }; declaration: string };

export default function PlanPage() {
  return <Suspense><Plan /></Suspense>;
}

function Plan() {
  const { t } = useI18n();
  const { on } = useAgent();
  const params = useSearchParams();
  const [tab, setTab] = useState(params.get("tab") ?? "goals");
  const tabs = [
    on("goals") && ["goals", t("plan.goals")],
    on("business_verification") && ["business", t("plan.business")],
    on("assessment") && ["profile", t("plan.profile")],
  ].filter(Boolean) as [string, string][];
  if (tabs.length === 0) return <div className="empty">{t("common.off_module")}</div>;
  const active = tabs.some(([k]) => k === tab) ? tab : tabs[0][0];
  return (
    <>
      <IconSeg items={tabs.map(([k, l]) => ({ key: k, label: l, icon: ICONS[k] }))} value={active} onChange={setTab} />
      {active === "goals" && <GoalsTab />}
      {active === "business" && <BusinessTab />}
      {active === "profile" && <ProfileTab />}
    </>
  );
}

/** Same formula as the API planner: target ÷ average premium ÷ close rate ÷ meeting-to-presentation ÷ contact rate. */
function plan(target: number, avg: number, close: number, presentRate: number, contactRate: number) {
  const policies = Math.ceil(target / Math.max(1, avg));
  const presentations = Math.ceil(policies / Math.max(0.01, close));
  const meetings = Math.ceil(presentations / Math.max(0.01, presentRate));
  const prospects = Math.ceil(meetings / Math.max(0.01, contactRate));
  return { policies, presentations, meetings, prospects, perMonth: Math.round((policies / 12) * 10) / 10,
    perWeekPres: Math.ceil(presentations / 48), perWeekMeet: Math.ceil(meetings / 48), perDayProspects: Math.ceil(prospects / 288) };
}

function GoalsTab() {
  const { t, locale } = useI18n();
  const { toast } = useAgent();
  const { data, error, reload } = useLoad<Goals>("/v1/goals");
  const [values, setValues] = useState<Record<string, number>>({});
  const [target, setTarget] = useState(1_200_000);
  const [avg, setAvg] = useState(30_000);
  const [close, setClose] = useState(3);
  const [agree, setAgree] = useState(false);
  const [submitError, setSubmitError] = useState<unknown>(null);
  const [showReset, setShowReset] = useState(false);
  const saveTimer = useRef<ReturnType<typeof setTimeout>>(undefined);

  useEffect(() => {
    if (!data) return;
    setValues(data.draft ?? {});
    if (data.draft?.annual_fyp) setTarget(data.draft.annual_fyp);
    if (data.defaults.averagePremium) setAvg(data.defaults.averagePremium);
    if (data.defaults.closeRate) setClose(Math.round(data.defaults.closeRate * 10));
  }, [data]);

  const presentRate = data?.defaults.presentationRate ?? 0.6, contactRate = data?.defaults.contactRate ?? 0.5;
  const p = useMemo(() => plan(target, avg, close / 10, presentRate, contactRate), [target, avg, close, presentRate, contactRate]);
  if (!data) return <><ErrorBox error={error} /><Skeleton h={140} n={2} /></>;
  const name = (m: Metric) => (locale !== "en" && m.nameI18n[locale]) || m.name;

  if (data.current) return <LockedGoals data={data} name={name} onReset={() => setShowReset(true)} showReset={showReset} closeReset={() => { setShowReset(false); reload(); }} />;

  const update = (next: Record<string, number>) => {
    setValues(next);
    clearTimeout(saveTimer.current);
    saveTimer.current = setTimeout(() => api("/v1/goals/draft", { method: "PUT", json: next }).catch(() => undefined), 600);
  };
  const usePlan = () => update({ ...values, annual_fyp: target, annual_policies: p.policies, weekly_presentations: p.perWeekPres, weekly_meetings: p.perWeekMeet, daily_prospects: p.perDayProspects });
  const errs = fieldErrors(submitError);

  async function lock() {
    setSubmitError(null);
    try {
      await api("/v1/goals/submit", { method: "POST", json: { values, declarationAccepted: agree,
        plan: { annualPremium: target, averagePremium: avg, closeRate: close / 10, presentationRate: presentRate, contactRate } } });
      toast(t("common.saved"));
      reload();
    } catch (e) { setSubmitError(e); }
  }

  return (
    <div className="stack">
      <section className="card stack">
        <strong style={{ fontSize: "1.1rem" }}>{t("planner.title")}</strong>
        <label>{t("planner.target")}
          <input inputMode="numeric" className="big-input" value={target.toLocaleString("en-IN")} onChange={(e) => setTarget(Number(e.target.value.replace(/[^0-9]/g, "")) || 0)} />
        </label>
        <div className="row">{[600000, 1200000, 2500000, 5000000].map((v) => <button key={v} className={`small ${target === v ? "" : "secondary"}`} onClick={() => setTarget(v)}>{shortInr(v)}</button>)}</div>
        <div className="grid-2">
          <label>{t("planner.avg")}<input inputMode="numeric" value={avg.toLocaleString("en-IN")} onChange={(e) => setAvg(Number(e.target.value.replace(/[^0-9]/g, "")) || 0)} /></label>
          <label>{t("planner.close")} <strong>{close}</strong>
            <input type="range" min={1} max={10} value={close} onChange={(e) => setClose(Number(e.target.value))} style={{ padding: 0 }} />
          </label>
        </div>
        <div className="alert info stack" style={{ gap: 4 }}>
          <strong>{t("planner.result")}</strong>
          <div>• {t("planner.policies", { n: p.policies, m: p.perMonth })}</div>
          <div>• {t("planner.presentations", { n: p.perWeekPres })}</div>
          <div>• {t("planner.meetings", { n: p.perWeekMeet })}</div>
          <div>• {t("planner.prospects", { n: p.perDayProspects })}</div>
          <div className="muted" style={{ fontSize: "0.8rem" }}>{t("planner.projection")}</div>
        </div>
        <button className="secondary" onClick={usePlan}>{t("planner.use")} ↓</button>
      </section>

      <section className="card stack">
        {data.metrics.map((m) => (
          <label key={m.code}>
            <span>{name(m)} {m.required && <span style={{ color: "var(--brand)" }}>*</span>} <span className="muted" style={{ fontWeight: 400 }}>({m.unit})</span></span>
            <input inputMode="numeric" value={values[m.code] !== undefined ? values[m.code].toLocaleString("en-IN") : ""}
              onChange={(e) => { const n = e.target.value.replace(/[^0-9]/g, ""); const next = { ...values }; if (n === "") delete next[m.code]; else next[m.code] = Number(n); update(next); }} />
            {errs[m.code] && <span className="field-error">{errs[m.code]}</span>}
          </label>
        ))}
        <label className="check"><input type="checkbox" checked={agree} onChange={(e) => setAgree(e.target.checked)} />{t("goals.declaration")}</label>
        <ErrorBox error={submitError} />
        <button style={{ minHeight: 50 }} disabled={!agree} onClick={lock}>🔒 {t("goals.lock")}</button>
      </section>
    </div>
  );
}

function LockedGoals({ data, name, onReset, showReset, closeReset }: { data: Goals; name: (m: Metric) => string; onReset: () => void; showReset: boolean; closeReset: () => void }) {
  const { t, locale } = useI18n();
  const v = data.current!;
  const months = v.monthly.annual_fyp ?? [];
  const max = Math.max(1, ...months);
  return (
    <div className="stack">
      <div className="muted">🔒 {t("goals.locked_on", { date: fmtDate(v.lockedAt, locale, { day: "numeric", month: "long", year: "numeric" }), v: v.version })}</div>
      <div className="list">
        {data.metrics.filter((m) => v.values[m.code] !== undefined).map((m) => (
          <div key={m.code}><div className="grow">{name(m)}</div><strong>{m.unit === "₹" ? inr(v.values[m.code]) : v.values[m.code].toLocaleString("en-IN")}</strong></div>
        ))}
      </div>
      {months.length === 12 && (
        <section className="card">
          <div className="eyebrow" style={{ marginTop: 0 }}>{t("goals.monthly")}</div>
          <div style={{ display: "grid", gridTemplateColumns: "repeat(12, 1fr)", gap: 4, alignItems: "end", height: 90 }}>
            {months.map((m, i) => <div key={i} title={inr(m)} style={{ background: "var(--brand)", opacity: 0.85, height: `${(100 * m) / max}%`, borderRadius: 4 }} />)}
          </div>
        </section>
      )}
      {data.pendingReset ? <div className="alert info">{t("goals.pending")}</div> : <button className="secondary" onClick={onReset}>{t("goals.request_change")}</button>}
      {showReset && <ResetSheet data={data} name={name} onClose={closeReset} />}
      <GoalHistory data={data} name={name} />
      <div className="muted" style={{ fontSize: "0.78rem" }}>{t("goals.not_mdrt")}</div>
    </div>
  );
}

/** Every locked version, oldest first. Earlier versions never change; a reset adds a new one. */
function GoalHistory({ data, name }: { data: Goals; name: (m: Metric) => string }) {
  const { t, locale } = useI18n();
  const [open, setOpen] = useState(false);
  const { data: versions } = useLoad<{ id: string; version: number; lockedAt: string; values: Record<string, number>; viaReset: boolean }[]>(open ? "/v1/goals/history" : null);
  return (
    <details onToggle={(e) => setOpen((e.target as HTMLDetailsElement).open)}>
      <summary style={{ fontWeight: 600 }}>{t("goals.history")}</summary>
      {!versions ? <Skeleton h={50} /> : (
        <div className="stack" style={{ gap: 8, marginTop: 8 }}>
          {versions.map((v) => (
            <section key={v.id} className="card stack" style={{ gap: 4 }}>
              <div className="row"><strong>v{v.version}</strong><span className="muted" style={{ fontSize: "0.8rem" }}>{fmtDate(v.lockedAt, locale, { day: "numeric", month: "short", year: "numeric" })}</span><span className="spacer" />{v.viaReset && <span className="chip">{t("goals.via_reset")}</span>}</div>
              <div className="sub">{data.metrics.filter((m) => v.values[m.code] !== undefined).map((m) => `${name(m)}: ${m.unit === "₹" ? inr(v.values[m.code]) : v.values[m.code].toLocaleString("en-IN")}`).join(" · ")}</div>
            </section>
          ))}
        </div>
      )}
    </details>
  );
}

function ResetSheet({ data, name, onClose }: { data: Goals; name: (m: Metric) => string; onClose: () => void }) {
  const { t } = useI18n();
  const [reason, setReason] = useState("");
  const [proposed, setProposed] = useState<Record<string, number>>({ ...data.current!.values });
  const [error, setError] = useState<unknown>(null);
  return (
    <Sheet title={t("goals.request_change")} onClose={onClose}>
      {data.metrics.map((m) => (
        <label key={m.code}>{name(m)}
          <input inputMode="numeric" value={proposed[m.code]?.toLocaleString("en-IN") ?? ""} onChange={(e) => setProposed({ ...proposed, [m.code]: Number(e.target.value.replace(/[^0-9]/g, "")) || 0 })} />
        </label>
      ))}
      <label>{t("goals.reason")}<textarea rows={3} value={reason} onChange={(e) => setReason(e.target.value)} /></label>
      <ErrorBox error={error} />
      <button onClick={async () => {
        try { await api("/v1/goals/reset-requests", { method: "POST", json: { reason, proposed } }); onClose(); } catch (e) { setError(e); }
      }}>{t("goals.send_request")}</button>
    </Sheet>
  );
}

type Biz = { id: string; date: string; policyNumber: string; customerInitials: string; planName: string; firstYearPremium: number; status: "Pending" | "Verified" | "Rejected"; note?: string };
type Today = { progress?: { target: number; targetSet: boolean; verified: number; pending: number; percent: number; goalPremium: number; goalPercent: number } };

function BusinessTab() {
  const { t, locale } = useI18n();
  const { toast } = useAgent();
  const list = useLoad<Biz[]>("/v1/business");
  const today = useLoad<Today>("/v1/today");
  const [adding, setAdding] = useState(false);
  const p = today.data?.progress;
  return (
    <div className="stack">
      {p && (
        <section className="card stack">
          {p.targetSet ? (
            <>
              <div className="row"><strong>{t("stat.mdrt")}</strong><span className="spacer" /><strong>{p.percent}%</strong></div>
              <div className="bar green"><div style={{ width: `${p.percent}%` }} /></div>
              <div className="muted">{inr(p.verified)} / {inr(p.target)} {t("stat.verified")}</div>
            </>
          ) : <div className="muted">{t("stat.mdrt_unset")}</div>}
          {p.goalPremium > 0 && (
            <>
              <div className="row"><strong>{t("stat.goal")}</strong><span className="spacer" /><strong>{p.goalPercent}%</strong></div>
              <div className="bar"><div style={{ width: `${p.goalPercent}%` }} /></div>
              <div className="muted">{inr(p.verified)} / {inr(p.goalPremium)}</div>
            </>
          )}
          {p.pending > 0 && <div className="muted">{t("stat.pending", { amount: inr(p.pending) })}</div>}
        </section>
      )}
      <button style={{ minHeight: 50 }} onClick={() => setAdding(true)}>+ {t("biz.add")}</button>
      {list.data && list.data.length === 0 && <div className="empty">{t("biz.none")}</div>}
      {list.data && list.data.length > 0 && (
        <div className="list">
          {list.data.map((b) => (
            <div key={b.id}>
              <div className="grow">
                <div style={{ fontWeight: 600 }}>{b.planName || b.policyNumber} · {b.customerInitials}</div>
                <div className="sub">{b.policyNumber} · {fmtDate(b.date, locale)}{b.note ? ` · ${b.note}` : ""}</div>
              </div>
              <div style={{ textAlign: "right" }}>
                <div style={{ fontWeight: 700 }}>{inr(b.firstYearPremium)}</div>
                <span className={`chip ${b.status === "Verified" ? "green" : b.status === "Rejected" ? "red" : "amber"}`}>{t(`status.${b.status}`)}</span>
              </div>
            </div>
          ))}
        </div>
      )}
      {adding && <AddPolicy onClose={() => setAdding(false)} onSaved={() => { setAdding(false); toast(t("common.saved")); list.reload(); today.reload(); }} />}
    </div>
  );
}

function AddPolicy({ onClose, onSaved }: { onClose: () => void; onSaved: () => void }) {
  const { t } = useI18n();
  const iso = new Date(Date.now() + 5.5 * 3600 * 1000).toISOString().slice(0, 10);
  const [f, setF] = useState({ policyNumber: "", customerInitials: "", planName: "", firstYearPremium: "", date: iso });
  const [error, setError] = useState<unknown>(null);
  const set = (k: keyof typeof f) => (e: React.ChangeEvent<HTMLInputElement>) => setF({ ...f, [k]: e.target.value });
  return (
    <Sheet title={t("biz.add")} onClose={onClose}>
      <label>{t("biz.policy")}<input value={f.policyNumber} onChange={set("policyNumber")} autoCapitalize="characters" /></label>
      <label>{t("biz.initials")}<input value={f.customerInitials} onChange={set("customerInitials")} maxLength={6} /><span className="muted" style={{ fontWeight: 400 }}>{t("biz.initials_hint")}</span></label>
      <label>{t("biz.plan")}<input value={f.planName} onChange={set("planName")} /></label>
      <div className="grid-2">
        <label>{t("biz.premium")}<input inputMode="numeric" value={f.firstYearPremium} onChange={set("firstYearPremium")} /></label>
        <label>{t("biz.date")}<input type="date" value={f.date} max={iso} onChange={set("date")} /></label>
      </div>
      <ErrorBox error={error} />
      <button onClick={async () => {
        try { await api("/v1/business", { method: "POST", json: { ...f, firstYearPremium: Number(f.firstYearPremium.replace(/[^0-9.]/g, "")) } }); onSaved(); }
        catch (e) { setError(e); }
      }}>{t("common.save")}</button>
    </Sheet>
  );
}

function ProfileTab() {
  const { t } = useI18n();
  const { data, loading } = useLoad<Profile | null>("/v1/assessment/profile");
  if (loading) return <Skeleton h={120} n={2} />;
  if (!data) return <Link href="/assessment" className="cta"><div><div className="t">{t("next.assessment")}</div><div className="s">{t("next.assessment_sub")}</div></div><span className="arrow">→</span></Link>;
  return <ProfileView profile={data} />;
}
