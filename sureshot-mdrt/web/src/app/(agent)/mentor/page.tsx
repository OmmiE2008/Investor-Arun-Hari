"use client";

import { useState } from "react";
import { ErrorBox } from "@/components/ui";
import { fmtDate, Sheet, Skeleton, useAgent, useLoad } from "@/components/agent/shell";
import { api } from "@/lib/api";
import { useI18n } from "@/lib/i18n";
import { IconSeg } from "@/components/icons";

const ICONS: Record<string, string> = {"questions": "chat", "community": "users", "calls": "video", "goals": "plan", "business": "briefcase", "profile": "compass", "coach": "sparkle", "courses": "book", "library": "library"};

type Query = { id: string; subject: string; category: string; status: "Open" | "Assigned" | "InProgress" | "Answered" | "Resolved" | "Closed"; ticket?: string; rating?: number; updatedAt: string; messages: { id: string; authorName: string; fromAgent: boolean; body: string; at: string }[] };
const QCATS = ["product_knowledge", "sales_objection", "prospecting", "customer_handling", "case_study", "underwriting", "policy_servicing", "claims", "motivation", "business_planning", "other"];
type Post = { id: string; authorName: string; city?: string; kind: "Win" | "Tip" | "Question" | "SuccessStory" | "CustomerExperience" | "SalesLearning" | "ObjectionHandling" | "Motivation" | "Milestone" | "CaseStudy"; body: string; status: "Pending" | "Approved" | "Rejected"; createdAt: string; cheers: number; cheeredByMe: boolean; mine: boolean; moderationNote?: string };
type Slot = { id: string; mentorName: string; startsAt: string; minutes: number; booked: boolean; mine: boolean; joinUrl?: string };

export default function MentorPage() {
  const { t } = useI18n();
  const { on } = useAgent();
  const tabs = [on("mentorship") && ["questions", t("mentor.questions")], on("community") && ["community", t("mentor.community")], on("mentorship") && ["calls", t("mentor.calls")]]
    .filter(Boolean) as [string, string][];
  const [tab, setTab] = useState<string | null>(null);
  if (tabs.length === 0) return <div className="empty">{t("common.off_module")}</div>;
  const active = tab && tabs.some(([k]) => k === tab) ? tab : tabs[0][0];
  return (
    <>
      <IconSeg items={tabs.map(([k, l]) => ({ key: k, label: l, icon: ICONS[k] }))} value={active} onChange={setTab} />
      {active === "questions" && <Questions />}
      {active === "community" && <Community />}
      {active === "calls" && <Calls />}
    </>
  );
}

function Questions() {
  const { t, locale } = useI18n();
  const { data, reload } = useLoad<Query[]>("/v1/mentor/queries");
  const [asking, setAsking] = useState(false);
  const [open, setOpen] = useState<string | null>(null);
  if (!data) return <Skeleton h={70} n={2} />;
  const current = data.find((q) => q.id === open);
  return (
    <div className="stack">
      <button style={{ minHeight: 50 }} onClick={() => setAsking(true)}>+ {t("mentor.ask")}</button>
      {data.length === 0 && <div className="empty">{t("mentor.none")}</div>}
      <div className="list">
        {data.map((q) => (
          <button key={q.id} className="secondary" style={{ border: "none", borderRadius: 0, justifyContent: "flex-start", textAlign: "left" }} onClick={() => setOpen(q.id)}>
            <div className="grow"><div style={{ fontWeight: 700 }}>{q.subject}</div><div className="sub">{fmtDate(q.updatedAt, locale)} · {q.messages.length}</div></div>
            <span className={`chip ${q.status === "Answered" || q.status === "Resolved" ? "green" : q.status === "Closed" ? "" : "amber"}`}>{t(`qs.${q.status}`)}</span>
          </button>
        ))}
      </div>
      {asking && <AskSheet onClose={() => setAsking(false)} onSent={() => { setAsking(false); reload(); }} />}
      {current && <ThreadSheet q={current} onClose={() => setOpen(null)} onChanged={reload} />}
    </div>
  );
}

function AskSheet({ onClose, onSent }: { onClose: () => void; onSent: () => void }) {
  const { t } = useI18n();
  const [f, setF] = useState({ category: "product_knowledge", subject: "", body: "" });
  const [error, setError] = useState<unknown>(null);
  return (
    <Sheet title={t("mentor.ask")} onClose={onClose}>
      <div className="row">{QCATS.map((c) => <button key={c} className={`small ${f.category === c ? "" : "secondary"}`} onClick={() => setF({ ...f, category: c })}>{t(`qcat.${c}`)}</button>)}</div>
      <label>{t("mentor.subject")}<input value={f.subject} onChange={(e) => setF({ ...f, subject: e.target.value })} /></label>
      <label>{t("mentor.question")}<textarea rows={4} value={f.body} onChange={(e) => setF({ ...f, body: e.target.value })} /></label>
      <ErrorBox error={error} />
      <button onClick={async () => { try { await api("/v1/mentor/queries", { method: "POST", json: f }); onSent(); } catch (e) { setError(e); } }}>{t("mentor.send")}</button>
    </Sheet>
  );
}

function ThreadSheet({ q, onClose, onChanged }: { q: Query; onClose: () => void; onChanged: () => void }) {
  const { t } = useI18n();
  const [body, setBody] = useState("");
  return (
    <Sheet title={q.subject} onClose={onClose}>
      <div className="stack" style={{ gap: 8 }}>
        {q.messages.map((m) => <div key={m.id} className={`bubble ${m.fromAgent ? "me" : ""}`}><div className="muted" style={{ fontSize: "0.75rem" }}>{m.authorName}</div>{m.body}</div>)}
      </div>
      <textarea rows={3} value={body} onChange={(e) => setBody(e.target.value)} placeholder={t("mentor.reply")} />
      <button disabled={!body.trim()} onClick={async () => { await api(`/v1/mentor/queries/${q.id}/reply`, { method: "POST", json: { body } }); setBody(""); onChanged(); }}>{t("mentor.send")}</button>
      {(q.status === "Resolved" || q.status === "Answered") && !q.rating && (
        <div className="row" style={{ gap: 4, flexWrap: "wrap" }}>
          <span className="muted" style={{ fontSize: "0.85rem" }}>{t("mentor.resolved_confirm")}</span>
          {[1, 2, 3, 4, 5].map((n) => <button key={n} className="secondary small" onClick={async () => { await api(`/v1/mentor/queries/${q.id}/feedback`, { method: "POST", json: { rating: n } }).catch(() => undefined); onChanged(); }}>{n}★</button>)}
        </div>
      )}
    </Sheet>
  );
}

function Community() {
  const { t, locale } = useI18n();
  const { toast } = useAgent();
  const { data, reload, setData } = useLoad<Post[]>("/v1/community/posts");
  const [kind, setKind] = useState<Post["kind"]>("SuccessStory");
  const [body, setBody] = useState("");
  const [error, setError] = useState<unknown>(null);
  async function post() {
    try { await api("/v1/community/posts", { method: "POST", json: { kind, body } }); setBody(""); setError(null); toast(t("comm.pending")); reload(); } catch (e) { setError(e); }
  }
  async function cheer(p: Post) {
    const r = await api<{ cheers: number }>(`/v1/community/posts/${p.id}/cheer`, { method: "POST" });
    setData((data ?? []).map((x) => (x.id === p.id ? { ...x, cheers: r.cheers, cheeredByMe: !x.cheeredByMe } : x)));
  }
  return (
    <div className="stack">
      <section className="card stack" style={{ gap: 8 }}>
        <div className="row">{(["SuccessStory", "SalesLearning", "ObjectionHandling", "CustomerExperience", "CaseStudy", "Milestone", "Motivation", "Question"] as const).map((k) => <button key={k} className={`small ${kind === k ? "" : "secondary"}`} onClick={() => setKind(k)}>{t(`kind.${k}`)}</button>)}</div>
        <textarea rows={3} value={body} onChange={(e) => setBody(e.target.value)} placeholder={t("comm.share")} />
        <div className="muted" style={{ fontSize: "0.78rem" }}>{t("comm.review_note")}</div>
        <ErrorBox error={error} />
        <button disabled={body.trim().length < 3} onClick={post}>{t("comm.post")}</button>
      </section>
      {data && data.length === 0 && <div className="empty">{t("comm.empty")}</div>}
      {(data ?? []).map((p) => (
        <article key={p.id} className="card stack" style={{ gap: 6 }}>
          <div className="row"><strong>{p.authorName}</strong><span className="muted" style={{ fontSize: "0.8rem" }}>{p.city} · {fmtDate(p.createdAt, locale)}</span><span className="spacer" /><span className="chip">{t(`kind.${p.kind}`)}</span></div>
          <div style={{ whiteSpace: "pre-wrap" }}>{p.body}</div>
          {p.status === "Pending" && <span className="chip amber" style={{ alignSelf: "flex-start" }}>{t("comm.pending")}</span>}
          {p.status === "Rejected" && <span className="chip red" style={{ alignSelf: "flex-start" }}>{t("comm.rejected", { note: p.moderationNote ?? "" })}</span>}
          {p.status === "Approved" && <button className={`small ${p.cheeredByMe ? "" : "secondary"}`} style={{ alignSelf: "flex-start" }} onClick={() => cheer(p)}>👏 {p.cheers}</button>}
        </article>
      ))}
    </div>
  );
}

function Calls() {
  const { t, locale } = useI18n();
  const { toast } = useAgent();
  const { data, reload } = useLoad<Slot[]>("/v1/mentor/slots");
  const [error, setError] = useState<unknown>(null);
  if (!data) return <Skeleton h={60} n={3} />;
  if (data.length === 0) return <div className="empty">{t("mentor.no_slots")}</div>;
  const fmt = (d: string) => new Date(d).toLocaleString(locale === "en" ? "en-IN" : `${locale}-IN`, { weekday: "short", day: "numeric", month: "short", hour: "numeric", minute: "2-digit" });
  return (
    <div className="stack">
      <ErrorBox error={error} />
      <div className="list">
        {data.map((s) => (
          <div key={s.id}>
            <div className="grow"><div style={{ fontWeight: 600 }}>{fmt(s.startsAt)}</div><div className="sub">{s.mentorName} · {s.minutes} min</div></div>
            {s.mine ? (
              <div className="row">
                {s.joinUrl && <a className="button small" href={s.joinUrl} target="_blank" rel="noopener noreferrer">{t("event.join")}</a>}
                <button className="secondary small" onClick={async () => { await api(`/v1/mentor/slots/${s.id}/cancel`, { method: "POST" }); reload(); }}>{t("mentor.cancel")}</button>
              </div>
            ) : (
              <button className="small" onClick={async () => {
                try { await api(`/v1/mentor/slots/${s.id}/book`, { method: "POST", json: { topic: null } }); toast(t("mentor.booked")); reload(); } catch (e) { setError(e); }
              }}>{t("mentor.book")}</button>
            )}
          </div>
        ))}
      </div>
    </div>
  );
}
