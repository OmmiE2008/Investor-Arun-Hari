"use client";

import { Suspense, useState } from "react";
import { ErrorBox } from "@/components/ui";
import { fmtDate, Sheet, Skeleton, useAgent, useLoad } from "@/components/agent/shell";
import { api, UploadedFile } from "@/lib/api";
import { useSearchParams } from "next/navigation";
import { CommunityFeed } from "@/components/agent/community";
import { Attach, FileLinks } from "@/components/agent/attach";
import { useI18n } from "@/lib/i18n";
import { IconSeg } from "@/components/icons";

const ICONS: Record<string, string> = {"questions": "chat", "community": "users", "calls": "video", "goals": "plan", "business": "briefcase", "profile": "compass", "coach": "sparkle", "courses": "book", "library": "library"};

type Query = { id: string; subject: string; category: string; status: "Open" | "Assigned" | "InProgress" | "Answered" | "Resolved" | "Closed"; ticket?: string; rating?: number; updatedAt: string;
  priority: "Low" | "Normal" | "High" | "Urgent"; assignedName?: string; escalationLevel: number; overdue: boolean; firstResponseDueAt?: string; resolvedAt?: string;
  messages: { id: string; authorName: string; fromAgent: boolean; body: string; at: string; fileIds: string[] }[] };
const QCATS = ["product_knowledge", "sales_objection", "prospecting", "customer_handling", "case_study", "underwriting", "policy_servicing", "claims", "motivation", "business_planning", "other"];
type Slot = { id: string; mentorName: string; startsAt: string; minutes: number; booked: boolean; mine: boolean; joinUrl?: string; topic?: string };

export default function MentorPage() { return <Suspense><Mentor /></Suspense>; }

function Mentor() {
  const asking = useSearchParams().get("ask") === "1";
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
      {active === "questions" && <Questions startAsking={asking} />}
      {active === "community" && <CommunityFeed />}
      {active === "calls" && <Calls />}
    </>
  );
}

function Questions({ startAsking }: { startAsking: boolean }) {
  const { t, locale } = useI18n();
  const { data, reload } = useLoad<Query[]>("/v1/mentor/queries");
  const [asking, setAsking] = useState(startAsking);
  const [open, setOpen] = useState<string | null>(null);
  const [closedTab, setClosedTab] = useState(false);
  if (!data) return <Skeleton h={70} n={2} />;
  const current = data.find((q) => q.id === open);
  const isClosed = (q: Query) => q.status === "Closed" || q.status === "Resolved";
  const shown = data.filter((q) => isClosed(q) === closedTab);
  return (
    <div className="stack">
      <button style={{ minHeight: 50 }} onClick={() => setAsking(true)}>+ {t("mentor.ask")}</button>
      <div className="seg" role="tablist">
        <button role="tab" aria-selected={!closedTab} className={!closedTab ? "on" : ""} onClick={() => setClosedTab(false)}>{t("mentor.open_tab")} ({data.filter((q) => !isClosed(q)).length})</button>
        <button role="tab" aria-selected={closedTab} className={closedTab ? "on" : ""} onClick={() => setClosedTab(true)}>{t("mentor.closed_tab")} ({data.filter(isClosed).length})</button>
      </div>
      {shown.length === 0 && <div className="empty">{t("mentor.none")}</div>}
      <div className="list">
        {shown.map((q) => (
          <button key={q.id} className="secondary" style={{ border: "none", borderRadius: 0, justifyContent: "flex-start", textAlign: "left" }} onClick={() => setOpen(q.id)}>
            <div className="grow"><div style={{ fontWeight: 700 }}>{q.subject}</div><div className="sub">{t(`qcat.${q.category}`)}, {fmtDate(q.updatedAt, locale)}{q.assignedName ? `, ${q.assignedName}` : ""}</div></div>
            {q.priority !== "Normal" && <span className={`chip ${q.priority === "Urgent" || q.priority === "High" ? "red" : ""}`}>{t(`prio.${q.priority}`)}</span>}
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
  const [body, setBody] = useState("");
  const [category, setCategory] = useState("other");
  const [urgent, setUrgent] = useState(false);
  const [files, setFiles] = useState<UploadedFile[]>([]);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);
  // The first line becomes the subject, so there is only one box to fill in.
  const first = body.trim().split("\n")[0] ?? "";
  const subject = first.length > 80 ? `${first.slice(0, 79).trimEnd()}…` : first;
  return (
    <Sheet title={t("mentor.ask")} onClose={onClose}>
      <textarea rows={4} autoFocus aria-label={t("mentor.question")} placeholder={t("mentor.question_hint")} value={body} onChange={(e) => setBody(e.target.value)} />
      <div className="pair">
        <label>{t("mentor.topic")}<select value={category} onChange={(e) => setCategory(e.target.value)}>{QCATS.map((c) => <option key={c} value={c}>{t(`qcat.${c}`)}</option>)}</select></label>
        <label>{t("mentor.reply_time")}<select value={urgent ? "u" : "n"} onChange={(e) => setUrgent(e.target.value === "u")}><option value="n">{t("mentor.reply_normal")}</option><option value="u">{t("mentor.reply_urgent")}</option></select></label>
      </div>
      <Attach purpose="query" files={files} onChange={setFiles} />
      <ErrorBox error={error} />
      <button style={{ minHeight: 50 }} disabled={busy || !body.trim()} onClick={async () => {
        setBusy(true);
        try { await api("/v1/mentor/queries", { method: "POST", json: { category, subject, body: body.trim(), priority: urgent ? "Urgent" : "Normal", fileIds: files.map((x) => x.id) } }); onSent(); }
        catch (e) { setError(e); } finally { setBusy(false); }
      }}>{t("mentor.send")}</button>
    </Sheet>
  );
}

function ThreadSheet({ q, onClose, onChanged }: { q: Query; onClose: () => void; onChanged: () => void }) {
  const { t } = useI18n();
  const { locale } = useI18n();
  const [body, setBody] = useState("");
  const [files, setFiles] = useState<UploadedFile[]>([]);
  const [confirmClose, setConfirmClose] = useState(false);
  const closed = q.status === "Closed";
  return (
    <Sheet title={q.subject} onClose={onClose}>
      <div className="muted" style={{ fontSize: "0.8rem" }}>
        {q.ticket} · {t(`qcat.${q.category}`)} · {t(`prio.${q.priority}`)} · {t(`qs.${q.status}`)}
        {q.assignedName && <> · {t("mentor.assigned_to", { name: q.assignedName })}</>}
        {q.escalationLevel > 0 && <> · <span className="chip red">{t("mentor.escalated")}</span></>}
        {q.firstResponseDueAt && !q.messages.some((m) => !m.fromAgent) && <> · {t("mentor.reply_by", { date: fmtDate(q.firstResponseDueAt, locale, { day: "numeric", month: "short", hour: "numeric", minute: "2-digit" }) })}</>}
      </div>
      <div className="stack" style={{ gap: 8 }}>
        {q.messages.map((m) => <div key={m.id} className={`bubble ${m.fromAgent ? "me" : ""}`}><div className="muted" style={{ fontSize: "0.75rem" }}>{m.authorName} · {fmtDate(m.at, locale, { day: "numeric", month: "short", hour: "numeric", minute: "2-digit" })}</div>{m.body}<FileLinks ids={m.fileIds} /></div>)}
      </div>
      {!closed && <>
        <textarea rows={3} value={body} onChange={(e) => setBody(e.target.value)} placeholder={t("mentor.reply")} />
        <Attach purpose="query" files={files} onChange={setFiles} />
        <button disabled={!body.trim()} onClick={async () => { await api(`/v1/mentor/queries/${q.id}/reply`, { method: "POST", json: { body, fileIds: files.map((x) => x.id) } }); setBody(""); setFiles([]); onChanged(); }}>{t("mentor.send")}</button>
        {!confirmClose
          ? <button className="secondary small" style={{ alignSelf: "flex-start" }} onClick={() => setConfirmClose(true)}>{t("mentor.close_query")}</button>
          : <div className="row" style={{ gap: 6, flexWrap: "wrap" }}><span className="muted" style={{ fontSize: "0.85rem" }}>{t("mentor.close_confirm")}</span>
              <button className="small" onClick={async () => { await api(`/v1/mentor/queries/${q.id}/reply`, { method: "POST", json: { body: t("mentor.closed_by_agent"), close: true } }); setConfirmClose(false); onChanged(); }}>{t("mentor.close_yes")}</button>
              <button className="secondary small" onClick={() => setConfirmClose(false)}>{t("common.cancel")}</button></div>}
      </>}
      {(q.status === "Resolved" || q.status === "Answered") && !q.rating && (
        <div className="row" style={{ gap: 4, flexWrap: "wrap" }}>
          <span className="muted" style={{ fontSize: "0.85rem" }}>{t("mentor.resolved_confirm")}</span>
          {[1, 2, 3, 4, 5].map((n) => <button key={n} className="secondary small" onClick={async () => { await api(`/v1/mentor/queries/${q.id}/feedback`, { method: "POST", json: { rating: n } }).catch(() => undefined); onChanged(); }}>{n}★</button>)}
        </div>
      )}
    </Sheet>
  );
}

function Calls() {
  const { t, locale } = useI18n();
  const { toast } = useAgent();
  const { data, reload } = useLoad<Slot[]>("/v1/mentor/slots");
  const [error, setError] = useState<unknown>(null);
  const [booking, setBooking] = useState<Slot | null>(null);
  const [topic, setTopic] = useState("");
  if (!data) return <Skeleton h={60} n={3} />;
  if (data.length === 0) return <div className="empty">{t("mentor.no_slots")}</div>;
  const fmt = (d: string) => new Date(d).toLocaleString(locale === "en" ? "en-IN" : `${locale}-IN`, { weekday: "short", day: "numeric", month: "short", hour: "numeric", minute: "2-digit" });
  return (
    <div className="stack">
      <ErrorBox error={error} />
      <div className="list">
        {data.map((s) => (
          <div key={s.id}>
            <div className="grow"><div style={{ fontWeight: 600 }}>{fmt(s.startsAt)}</div><div className="sub">{s.mentorName} · {s.minutes} min{s.mine && s.topic ? ` · ${s.topic}` : ""}</div></div>
            {s.mine ? (
              <div className="row">
                {s.joinUrl && <a className="button small" href={s.joinUrl} target="_blank" rel="noopener noreferrer">{t("event.join")}</a>}
                <button className="secondary small" onClick={async () => { await api(`/v1/mentor/slots/${s.id}/cancel`, { method: "POST" }); reload(); }}>{t("mentor.cancel")}</button>
              </div>
            ) : (
              <button className="small" onClick={() => setBooking(s)}>{t("mentor.book")}</button>
            )}
          </div>
        ))}
      </div>
      <div className="muted" style={{ fontSize: "0.78rem" }}>{t("mentor.booking_policy")}</div>
      {booking && (
        <Sheet title={t("mentor.book")} onClose={() => setBooking(null)}>
          <div>{fmt(booking.startsAt)} · {booking.mentorName} · {booking.minutes} min · {t("mentor.video_call")}</div>
          <label>{t("mentor.reason")}<textarea rows={3} value={topic} onChange={(e) => setTopic(e.target.value)} /></label>
          <button onClick={async () => {
            try { await api(`/v1/mentor/slots/${booking.id}/book`, { method: "POST", json: { topic: topic.trim() || null } }); toast(t("mentor.booked")); setBooking(null); setTopic(""); reload(); } catch (e) { setError(e); setBooking(null); }
          }}>{t("mentor.confirm_booking")}</button>
        </Sheet>
      )}
    </div>
  );
}
