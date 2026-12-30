"use client";

import { Fragment, useState } from "react";
import { ErrorBox } from "@/components/ui";
import { api } from "@/lib/api";
import { Clear, Tabs, Toggle, useAdminLoad, useAsk, when, words } from "@/components/admin/kit";
import { Campaign, CampaignForm, SendNow, Template, TemplateForm, timing, WHO } from "@/components/admin/messages";

type Preview = { recipients: number; samples: { locale: string; recipients: number; title: string; body: string; fallback: boolean }[]; channelsReady: string[]; channelsNotConfigured: string[] };
type Stats = { byChannel: Record<string, Record<string, number>>; recent: { id: string; name: string; channel: string; title: string; status: string; attempts: number; lastError?: string; createdAt?: string }[] };

/** Motivation and reminders: approve message templates, run campaigns, watch delivery across push, WhatsApp and email. */
export default function EngagementPage() {
  const [tab, setTab] = useState("send");
  const templates = useAdminLoad<Template[]>("/v1/admin/engagement/templates");
  const campaigns = useAdminLoad<Campaign[]>("/v1/admin/engagement/campaigns");
  const stats = useAdminLoad<Stats>(tab === "delivery" ? "/v1/admin/engagement/deliveries" : null);
  const [preview, setPreview] = useState<[string, Preview] | null>(null);
  const [err, setErr] = useState<unknown>(null);
  const run = async (fn: () => Promise<unknown>) => { setErr(null); try { await fn(); templates.reload(); campaigns.reload(); stats.reload(); } catch (e) { setErr(e); } };
  const [form, setForm] = useState<{ template?: Template | null; campaign?: Campaign | null } | null>(null);
  const [ask, dialog] = useAsk();
  const status = (c: Campaign, to: string) => run(() => api(`/v1/admin/engagement/campaigns/${c.id}/status`, { method: "POST", json: { status: to } }));
  // Turning a message on also approves its text, because the text is shown right beside the switch.
  const start = (c: Campaign) => run(async () => {
    if (templates.data?.find((t) => t.id === c.templateId)?.isApproved === false) await api(`/v1/admin/engagement/templates/${c.templateId}/approve`, { method: "POST" });
    await api(`/v1/admin/engagement/campaigns/${c.id}/status`, { method: "POST", json: { status: "Scheduled" } });
  });
  const closed = (c: Campaign) => ["Cancelled", "Completed"].includes(c.status);
  const pending = (templates.data ?? []).filter((t) => !t.isApproved).length;

  return (
    <>
      <h1>Messages</h1>
      <p className="muted" style={{ marginTop: 0 }}>Messages respect each agent&apos;s quiet hours, muted categories and WhatsApp opt-in. Send one yourself, or let the automatic ones do it.</p>
      <Tabs tabs={[["send", "Send now"], ["campaigns", "Automatic"], ["templates", "Message texts", pending], ["delivery", "Delivery"]]} value={tab} onChange={setTab} />
      <ErrorBox error={err || templates.error || campaigns.error || stats.error} />
      {tab === "send" && <SendNow onSent={() => stats.reload()} />}
      {tab === "campaigns" && <>
        <div className="toolbar"><button type="button" disabled={!templates.data?.length} onClick={() => setForm({ campaign: null })}>New automatic message</button></div>
        {campaigns.data?.length === 0 && <Clear>No automatic messages yet.</Clear>}
        <table>
          <thead><tr><th>On</th><th>Message</th><th>When</th><th>Who gets it</th><th>Last sent</th><th /></tr></thead>
          <tbody>{[...(campaigns.data ?? [])].sort((x, y) => Number(closed(x)) - Number(closed(y))).map((c) => (
            <Fragment key={c.id}>
              <tr><td>{closed(c) ? <span className="muted">{c.status === "Cancelled" ? "Ended" : "Done"}</span> : <Toggle on={c.status === "Scheduled"} label={`${c.name} on`} onChange={() => (c.status === "Scheduled" ? status(c, "Paused") : start(c))} />}</td>
                <td><strong>{c.name}</strong><div className="muted">{templates.data?.find((t) => t.id === c.templateId)?.variants.en?.title ?? c.templateName}</div></td><td>{timing(c)}</td>
                <td>{WHO[c.condition] ?? c.condition}{c.bands.length ? `, ${c.bands.map((x) => (x === "amber" ? "orange" : x)).join(" and ")}` : ""}</td>
                <td className={c.lastRunAt ? "" : "m-hide"}>{c.lastRunAt ? `${when(c.lastRunAt)}, to ${c.lastRunRecipients}` : "Not yet"}</td>
                <td><div className="row" style={{ gap: 4 }}>
                  <button className="secondary small" onClick={() => run(async () => setPreview([c.id, await api<Preview>(`/v1/admin/engagement/campaigns/${c.id}/preview`)]))}>Preview</button>
                  {!closed(c) && <button className="secondary small" onClick={() => setForm({ campaign: c })}>Change</button>}
                  {!closed(c) && <button className="secondary small danger" onClick={async () => { if (await ask({ title: `End "${c.name}"?`, hint: "It stops for good. To stop it for a while, use the switch.", confirm: "End it", noText: true })) status(c, "Cancelled"); }}>End</button>}
                </div></td></tr>
              {preview?.[0] === c.id && (
                <tr><td colSpan={6}>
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
      </>}
      {tab === "templates" && (
        <div className="stack" style={{ maxWidth: 820 }}>
          <div className="toolbar" style={{ margin: "4px 0" }}><button type="button" onClick={() => setForm({ template: null })}>New message text</button></div>
          {(templates.data ?? []).map((t) => (
            <div key={t.id} className="qrow stack" style={{ gap: 4 }}>
              <div className="meta"><strong>{t.name}</strong><span>{t.category}</span><span>{Object.keys(t.variants).join(", ")}</span>{t.whatsAppTemplate && <span>WhatsApp: {t.whatsAppTemplate}</span>}</div>
              {Object.entries(t.variants).slice(0, 2).map(([l, v]) => <div key={l} className="bubble"><span className="muted">{l}: </span><strong>{v.title}</strong> {v.body}</div>)}
              <div className="row">{t.isApproved ? <span className="badge Approved">Approved</span>
                : <button className="small" onClick={() => run(() => api(`/v1/admin/engagement/templates/${t.id}/approve`, { method: "POST" }))}>Approve</button>}
                <button className="secondary small" onClick={() => setForm({ template: t })}>Change</button></div>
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
      {form && "template" in form && <TemplateForm item={form.template ?? null} onClose={() => setForm(null)} onSaved={() => templates.reload()} />}
      {form && "campaign" in form && <CampaignForm item={form.campaign ?? null} templates={templates.data ?? []} onClose={() => setForm(null)} onSaved={() => campaigns.reload()} />}
      {dialog}
    </>
  );
}
