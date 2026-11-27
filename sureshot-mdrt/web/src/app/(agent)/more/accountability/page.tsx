"use client";

import Link from "next/link";
import { useState } from "react";
import { ErrorBox } from "@/components/ui";
import { fmtDate, inr, Sheet, Skeleton, useAgent, useLoad } from "@/components/agent/shell";
import { Attach, FileLinks } from "@/components/agent/attach";
import { api, UploadedFile } from "@/lib/api";
import { useI18n } from "@/lib/i18n";

type Policy = { id: string; code: string; version: number; name: string; trigger: string; evidenceRequired: string; consequence: string; actions: string[]; amount?: number; amountFormula?: string;
  maxLiability?: number; noticePeriodDays: number; responseWindowDays: number; appealWindowDays: number; appealProcess: string; finalAuthority: string; effectiveFrom?: string; accepted?: boolean };
type Case = { id: string; number: string; policy: Policy; status: string; summary: string; raisedAt: string; noticeText?: string; noticeIssuedAt?: string; responseDueAt?: string; agentResponse?: string;
  appealText?: string; appealDueAt?: string; proposedAction?: string; proposedAmount?: number; finalAction?: string; finalAmount?: number; decisionReason?: string; decidedAt?: string;
  nextSteps: string[]; evidence: { id: string; party: string; description: string; fileId?: string; at: string }[]; history: { at: string; actor: string; from?: string; to: string; note?: string }[] };
type Ledger = { id: string; type: string; amount: number; currency: string; reference: string; note?: string; effectiveFrom: string; postedAt: string };

/** A38 Accountability: published policies to read and accept, cases with notice, policy reference, due date and evidence, the agent's response or appeal, and the penalty ledger. */
export default function AccountabilityPage() {
  const { t, locale } = useI18n();
  const { on, toast } = useAgent();
  const policies = useLoad<Policy[]>(on("accountability") ? "/v1/accountability/policies" : null);
  const cases = useLoad<Case[]>(on("accountability") ? "/v1/accountability/cases" : null);
  const ledger = useLoad<Ledger[]>(on("accountability") ? "/v1/accountability/ledger" : null);
  const [open, setOpen] = useState<string | null>(null);
  const [reading, setReading] = useState<Policy | null>(null);
  if (!on("accountability")) return <div className="empty">{t("common.off_module")}</div>;
  if (!cases.data || !policies.data) return <Skeleton h={70} n={3} />;
  return (
    <div className="stack">
      <div className="row"><h2 style={{ margin: 0 }}>{t("acc.title")}</h2><span className="spacer" /><Link className="button secondary small" href="/more/notices">{t("more.notices")}</Link></div>
      <div className="muted" style={{ fontSize: "0.85rem" }}>{t("acc.intro")}</div>
      <strong>{t("acc.cases")}</strong>
      {cases.data.length === 0 ? <div className="empty">{t("acc.no_cases")}</div> : (
        <div className="list">
          {cases.data.map((c) => (
            <button key={c.id} className="secondary" style={{ border: "none", borderRadius: 0, justifyContent: "flex-start", textAlign: "left" }} onClick={() => setOpen(c.id)}>
              <div className="grow"><div style={{ fontWeight: 700 }}>{c.number} · {c.policy.name}</div><div className="sub">{fmtDate(c.raisedAt, locale)}{c.responseDueAt ? ` · ${t("acc.respond_by", { date: fmtDate(c.responseDueAt, locale) })}` : ""}</div></div>
              <span className={`chip ${["Upheld"].includes(c.status) ? "red" : ["Overturned", "Closed"].includes(c.status) ? "green" : "amber"}`}>{t(`cstatus.${c.status}`)}</span>
            </button>
          ))}
        </div>
      )}
      <strong>{t("acc.policies")}</strong>
      {policies.data.length === 0 ? <div className="empty">{t("acc.no_policies")}</div> : (
        <div className="list">
          {policies.data.map((p) => (
            <button key={p.id} className="secondary" style={{ border: "none", borderRadius: 0, justifyContent: "flex-start", textAlign: "left" }} onClick={() => setReading(p)}>
              <div className="grow"><div style={{ fontWeight: 600 }}>{p.name} · v{p.version}</div><div className="sub">{t(`conseq.${p.consequence}`)}</div></div>
              <span className={`chip ${p.accepted ? "green" : "amber"}`}>{p.accepted ? t("acc.accepted") : t("acc.to_accept")}</span>
            </button>
          ))}
        </div>
      )}
      <strong>{t("acc.ledger")}</strong>
      {(ledger.data ?? []).length === 0 ? <div className="empty">{t("acc.no_ledger")}</div> : (
        <div className="list">
          {(ledger.data ?? []).map((l) => <div key={l.id}><div className="grow"><div style={{ fontWeight: 600 }}>{t(`ltype.${l.type}`)} · {inr(l.amount)}</div><div className="sub">{l.reference} · {t("acc.effective", { date: fmtDate(l.effectiveFrom, locale, { day: "numeric", month: "short", year: "numeric" }) })}{l.note ? ` · ${l.note}` : ""}</div></div></div>)}
        </div>
      )}
      <div className="muted" style={{ fontSize: "0.78rem" }}>{t("acc.safeguards")}</div>
      {reading && <PolicySheet p={reading} onClose={() => setReading(null)} onAccepted={() => { setReading(null); toast(t("common.saved")); policies.reload(); }} />}
      {open && <CaseSheet id={open} onClose={() => setOpen(null)} onChanged={() => cases.reload()} />}
    </div>
  );
}

function PolicySheet({ p, onClose, onAccepted }: { p: Policy; onClose: () => void; onAccepted: () => void }) {
  const { t } = useI18n();
  const [error, setError] = useState<unknown>(null);
  const rows: [string, string | undefined][] = [
    ["acc.trigger", p.trigger], ["acc.evidence_needed", p.evidenceRequired], ["acc.consequence", t(`conseq.${p.consequence}`) + (p.actions.length ? ` (${p.actions.join(", ")})` : "")],
    ["acc.amount", p.amount != null ? inr(p.amount) : p.amountFormula], ["acc.max", p.maxLiability != null ? inr(p.maxLiability) : undefined],
    ["acc.notice_period", t("acc.days", { n: p.noticePeriodDays })], ["acc.response_window", t("acc.days", { n: p.responseWindowDays })],
    ["acc.appeal_window", t("acc.days", { n: p.appealWindowDays })], ["acc.appeal_process", p.appealProcess], ["acc.final_authority", p.finalAuthority],
  ];
  return (
    <Sheet title={`${p.name} · v${p.version}`} onClose={onClose}>
      <dl className="stack" style={{ gap: 6, margin: 0 }}>
        {rows.filter(([, v]) => v).map(([k, v]) => <div key={k}><dt className="muted" style={{ fontSize: "0.78rem" }}>{t(k)}</dt><dd style={{ margin: 0 }}>{v}</dd></div>)}
      </dl>
      <ErrorBox error={error} />
      {!p.accepted && <button onClick={async () => {
        try { await api("/v1/consents", { method: "POST", json: [{ documentKey: `policy.${p.code}`, version: p.version, accepted: true }] }); onAccepted(); } catch (e) { setError(e); }
      }}>{t("acc.accept")}</button>}
    </Sheet>
  );
}

function CaseSheet({ id, onClose, onChanged }: { id: string; onClose: () => void; onChanged: () => void }) {
  const { t, locale } = useI18n();
  const { data, reload } = useLoad<Case>(`/v1/accountability/cases/${id}`);
  const [text, setText] = useState("");
  const [evidence, setEvidence] = useState("");
  const [files, setFiles] = useState<UploadedFile[]>([]);
  const [error, setError] = useState<unknown>(null);
  if (!data) return <Sheet title="…" onClose={onClose}><Skeleton h={120} /></Sheet>;
  const canRespond = data.nextSteps.includes("ResponseReceived");
  const canAppeal = data.nextSteps.includes("AppealPending");
  const post = async (path: string, json: unknown) => { setError(null); try { await api(`/v1/accountability/cases/${id}/${path}`, { method: "POST", json }); setText(""); setEvidence(""); setFiles([]); reload(); onChanged(); } catch (e) { setError(e); } };
  return (
    <Sheet title={`${data.number} · ${data.policy.name}`} onClose={onClose}>
      <div className="row" style={{ flexWrap: "wrap", gap: 6 }}><span className="chip">{t(`cstatus.${data.status}`)}</span><span className="muted" style={{ fontSize: "0.8rem" }}>{t("acc.policy_ref", { code: data.policy.code, v: data.policy.version })}</span></div>
      <div>{data.summary}</div>
      {data.noticeText && <div className="alert"><strong>{t("acc.notice")}</strong> ({fmtDate(data.noticeIssuedAt!, locale)}): {data.noticeText}</div>}
      {data.responseDueAt && <div className="muted">{t("acc.respond_by", { date: fmtDate(data.responseDueAt, locale, { day: "numeric", month: "short", year: "numeric" }) })}</div>}
      {data.proposedAction && <div>{t("acc.proposed")}: {data.proposedAction}{data.proposedAmount ? ` · ${inr(data.proposedAmount)}` : ""}</div>}
      {data.finalAction && <div><strong>{t("acc.decision")}</strong>: {data.finalAction}{data.finalAmount ? ` · ${inr(data.finalAmount)}` : ""}{data.decisionReason ? ` · ${data.decisionReason}` : ""}</div>}
      {data.agentResponse && <div className="bubble me"><div className="muted" style={{ fontSize: "0.75rem" }}>{t("acc.your_response")}</div>{data.agentResponse}</div>}
      {data.appealText && <div className="bubble me"><div className="muted" style={{ fontSize: "0.75rem" }}>{t("acc.your_appeal")}</div>{data.appealText}</div>}
      <strong>{t("acc.evidence")}</strong>
      {data.evidence.length === 0 ? <div className="muted">–</div> : data.evidence.map((e) => <div key={e.id} className="muted" style={{ fontSize: "0.85rem" }}>{fmtDate(e.at, locale)} · {e.party}: {e.description} <FileLinks ids={[e.fileId]} /></div>)}
      {(canRespond || canAppeal) && (
        <>
          <textarea rows={3} value={text} onChange={(e) => setText(e.target.value)} placeholder={t("acc.write")} />
          <div className="row">
            {canRespond && <button disabled={text.trim().length < 5} onClick={() => post("respond", { text })}>{t("acc.respond")}</button>}
            {canAppeal && <button className="secondary" disabled={text.trim().length < 5} onClick={() => post("appeal", { text })}>{t("acc.appeal")}</button>}
          </div>
        </>
      )}
      {!["Closed", "Upheld", "Overturned"].includes(data.status) && (
        <section className="stack" style={{ gap: 6 }}>
          <input value={evidence} onChange={(e) => setEvidence(e.target.value)} placeholder={t("acc.add_evidence")} />
          <Attach purpose="evidence" max={1} files={files} onChange={setFiles} />
          <button className="secondary small" style={{ alignSelf: "flex-start" }} disabled={evidence.trim().length < 3} onClick={() => post("evidence", { description: evidence, fileId: files[0]?.id ?? null })}>{t("acc.send_evidence")}</button>
        </section>
      )}
      <ErrorBox error={error} />
      <details><summary className="muted">{t("acc.history")}</summary>
        {data.history.map((h, i) => <div key={i} className="muted" style={{ fontSize: "0.8rem" }}>{fmtDate(h.at, locale, { day: "numeric", month: "short", hour: "numeric", minute: "2-digit" })} · {h.actor}: {h.from ? `${t(`cstatus.${h.from}`)} → ` : ""}{t(`cstatus.${h.to}`)}{h.note ? ` · ${h.note}` : ""}</div>)}
      </details>
    </Sheet>
  );
}
