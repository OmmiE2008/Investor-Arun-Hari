"use client";

import { Fragment, useState } from "react";
import { ErrorBox } from "@/components/ui";
import { api } from "@/lib/api";
import { Tabs, useAdminLoad, when, words } from "@/components/admin/kit";

type Template = { id: string; code: string; name: string; category: string; variants: Record<string, { title: string; body: string }>; whatsAppTemplate?: string; isApproved: boolean };
type Campaign = { id: string; name: string; templateName: string; status: string; recurrence: string; sendAt: string; channels: string[]; condition: string; lastRunAt?: string; lastRunRecipients: number };
type Preview = { recipients: number; samples: { locale: string; recipients: number; title: string; body: string; fallback: boolean }[]; channelsReady: string[]; channelsNotConfigured: string[] };
type Stats = { byChannel: Record<string, Record<string, number>>; recent: { id: string; name: string; channel: string; title: string; status: string; attempts: number; lastError?: string; createdAt?: string }[] };

/** Motivation and reminders: approve message templates, run campaigns, watch delivery across push, WhatsApp and email. */
export default function EngagementPage() {
  const [tab, setTab] = useState("campaigns");
  const templates = useAdminLoad<Template[]>("/v1/admin/engagement/templates");
  const campaigns = useAdminLoad<Campaign[]>("/v1/admin/engagement/campaigns");
  const stats = useAdminLoad<Stats>(tab === "delivery" ? "/v1/admin/engagement/deliveries" : null);
  const [preview, setPreview] = useState<[string, Preview] | null>(null);
  const [err, setErr] = useState<unknown>(null);
  const run = async (fn: () => Promise<unknown>) => { setErr(null); try { await fn(); templates.reload(); campaigns.reload(); stats.reload(); } catch (e) { setErr(e); } };
  const pending = (templates.data ?? []).filter((t) => !t.isApproved).length;

  return (
    <>
      <h1>Messages</h1>
      <p className="muted" style={{ marginTop: 0 }}>Messages respect each agent&apos;s quiet hours, muted categories and WhatsApp opt-in. Only approved templates can be sent.</p>
      <Tabs tabs={[["campaigns", "Campaigns"], ["templates", "Templates", pending], ["delivery", "Delivery"]]} value={tab} onChange={setTab} />
      <ErrorBox error={err || templates.error || campaigns.error || stats.error} />
      {tab === "campaigns" && (
        <table>
          <thead><tr><th>Campaign</th><th>Template</th><th>When</th><th>Audience</th><th>Channels</th><th>Last run</th><th>Status</th><th /></tr></thead>
          <tbody>{(campaigns.data ?? []).map((c) => (
            <Fragment key={c.id}>
              <tr><td><strong>{c.name}</strong></td><td className="m-hide">{c.templateName}</td><td>{c.recurrence} at {c.sendAt.slice(0, 5)}</td><td>{c.condition.replace(/([a-z])([A-Z])/g, "$1 $2")}</td><td className="m-hide">{c.channels.map(words).join(", ")}</td>
                <td className={c.lastRunAt ? "" : "m-hide"}>{c.lastRunAt ? `${when(c.lastRunAt)} · ${c.lastRunRecipients}` : "–"}</td><td>{c.status}</td>
                <td className="row" style={{ gap: 4 }}>
                  {c.status !== "Scheduled" ? <button className="small" onClick={() => run(() => api(`/v1/admin/engagement/campaigns/${c.id}/status`, { method: "POST", json: { status: "Scheduled" } }))}>Start</button>
                    : <button className="secondary small" onClick={() => run(() => api(`/v1/admin/engagement/campaigns/${c.id}/status`, { method: "POST", json: { status: "Paused" } }))}>Pause</button>}
                  <button className="secondary small" onClick={() => run(async () => setPreview([c.id, await api<Preview>(`/v1/admin/engagement/campaigns/${c.id}/preview`)]))}>Preview</button>
                </td></tr>
              {preview?.[0] === c.id && (
                <tr><td colSpan={8}>
                  <div className="stack" style={{ gap: 6 }}>
                    <div><strong>{preview[1].recipients}</strong> recipients now. Ready: {preview[1].channelsReady.join(", ") || "none"}. {preview[1].channelsNotConfigured.length > 0 && <span className="muted">Not configured: {preview[1].channelsNotConfigured.join(", ")}</span>}</div>
                    {preview[1].samples.map((s) => <div key={s.locale} className="bubble"><span className="muted">{s.locale} · {s.recipients}{s.fallback ? " · English fallback" : ""}</span><br /><strong>{s.title}</strong> {s.body}</div>)}
                    <div className="row"><button className="small" onClick={() => run(async () => { await api(`/v1/admin/engagement/campaigns/${c.id}/send-now`, { method: "POST" }); setPreview(null); })}>Send now</button>
                      <button className="secondary small" onClick={() => setPreview(null)}>Close</button></div>
                  </div>
                </td></tr>
              )}
            </Fragment>
          ))}</tbody>
        </table>
      )}
      {tab === "templates" && (
        <div className="stack" style={{ maxWidth: 820 }}>
          {(templates.data ?? []).map((t) => (
            <div key={t.id} className="qrow stack" style={{ gap: 4 }}>
              <div className="meta"><strong>{t.name}</strong><span>{t.category}</span><span>{Object.keys(t.variants).join(", ")}</span>{t.whatsAppTemplate && <span>WhatsApp: {t.whatsAppTemplate}</span>}</div>
              {Object.entries(t.variants).slice(0, 2).map(([l, v]) => <div key={l} className="bubble"><span className="muted">{l}: </span><strong>{v.title}</strong> {v.body}</div>)}
              {t.isApproved ? <span className="badge Approved">Approved</span>
                : <button className="small" style={{ alignSelf: "flex-start" }} onClick={() => run(() => api(`/v1/admin/engagement/templates/${t.id}/approve`, { method: "POST" }))}>Approve</button>}
            </div>
          ))}
        </div>
      )}
      {tab === "delivery" && stats.data && (
        <>
          <div className="kpis">
            {Object.entries(stats.data.byChannel).map(([ch, s]) => <div key={ch} className="card kpi"><div className="value">{(s.Sent ?? 0) + (s.Delivered ?? 0)}</div><div className="muted">{ch}: sent · {s.Failed ?? 0} failed · {s.Held ?? 0} held</div></div>)}
          </div>
          <button className="secondary small" onClick={() => run(() => api("/v1/admin/engagement/deliveries/retry", { method: "POST" }))}>Retry failed</button>
          <table><thead><tr><th>To</th><th>Channel</th><th>Message</th><th>Status</th><th>Attempts</th><th>Error</th></tr></thead>
            <tbody>{stats.data.recent.map((d) => <tr key={d.id}><td>{d.name}</td><td>{d.channel}</td><td>{d.title}</td><td>{d.status}</td><td>{d.attempts}</td><td className="muted">{d.lastError}</td></tr>)}</tbody></table>
        </>
      )}
    </>
  );
}
