"use client";

import { useSearchParams } from "next/navigation";
import { Suspense, useState } from "react";
import { ErrorBox } from "@/components/ui";
import { api } from "@/lib/api";
import { can, useAdminMe } from "@/components/admin/context";
import { Agent360Drawer } from "@/components/admin/agent360";
import { Clear, day, Decide, inr, Tabs, useAdminLoad, when } from "@/components/admin/kit";

type Leave = { id: string; agentId: string; agentName: string; from: string; to: string; days: number; reason: string };
type Biz = { id: string; agentId: string; agentName: string; date: string; policyNumber: string; customerInitials: string; planName: string; firstYearPremium: number; sumAssured?: number };
type Post = { id: string; authorId: string; authorName: string; city?: string; kind: string; body: string; createdAt: string };
type Reset = { id: string; agentId: string; agentName: string; reason: string; current: Record<string, number>; proposed: Record<string, number>; requestedAt: string; requestedByAgent: boolean };

export default function ApprovalsPage() { return <Suspense><Approvals /></Suspense>; }

/** One inbox for every decision. Approve is one click; reject asks for a reason inline. */
function Approvals() {
  const me = useAdminMe();
  const params = useSearchParams();
  const leave = useAdminLoad<Leave[]>(can(me, "daily.view") ? "/v1/admin/daily/leave?status=Pending" : null);
  const biz = useAdminLoad<Biz[]>(can(me, "business.verify") ? "/v1/admin/business?status=Pending" : null);
  const posts = useAdminLoad<Post[]>(can(me, "community.moderate") ? "/v1/admin/community/posts?status=Pending" : null);
  const resets = useAdminLoad<Reset[]>(can(me, "goals.view") ? "/v1/admin/goals/reset-requests?status=Pending" : null);
  const tabs: [string, string, number?][] = [
    can(me, "business.verify") && ["business", "Policies", biz.data?.length],
    can(me, "leave.approve") && ["leave", "Leave", leave.data?.length],
    can(me, "community.moderate") && ["posts", "Posts", posts.data?.length],
    can(me, "goals.reset.approve") && ["resets", "Goal changes", resets.data?.length],
  ].filter(Boolean) as [string, string, number?][];
  const [picked, setTab] = useState<string | null>(params.get("tab"));
  // Without a choice, open the first list that has something waiting.
  const tab = picked ?? tabs.find((t) => t[2])?.[0] ?? tabs[0]?.[0] ?? "business";
  const [open, setOpen] = useState<string | null>(null);
  const who = (id: string, name: string) => <button className="linklike" onClick={() => setOpen(id)}>{name}</button>;

  return (
    <>
      <h1>Approvals</h1>
      <Tabs tabs={tabs} value={tab} onChange={setTab} />
      {tab === "business" && (
        <>
          <ErrorBox error={biz.error} />
          <table className="boxed">
            <thead><tr><th>Agent</th><th>Policy</th><th>Customer</th><th>Plan</th><th>FY premium</th><th>Date</th><th /></tr></thead>
            <tbody>{(biz.data ?? []).map((b) => (
              <tr key={b.id}><td>{who(b.agentId, b.agentName)}</td><td><code>{b.policyNumber}</code></td><td>{b.customerInitials}</td><td>{b.planName}</td><td>{inr(b.firstYearPremium)}</td><td>{day(b.date)}</td>
                <td><Decide approveLabel="Verify" rejectLabel="Reject"
                  onApprove={() => api(`/v1/admin/business/${b.id}/verify`, { method: "POST", json: { verify: true } }).then(biz.reload)}
                  onReject={(note) => api(`/v1/admin/business/${b.id}/verify`, { method: "POST", json: { verify: false, note } }).then(biz.reload)} /></td></tr>
            ))}</tbody>
          </table>
          {biz.data?.length === 0 && <Clear>No policies waiting.</Clear>}
        </>
      )}
      {tab === "leave" && (
        <>
          <table className="boxed">
            <thead><tr><th>Agent</th><th>Dates</th><th>Days</th><th>Reason</th><th /></tr></thead>
            <tbody>{(leave.data ?? []).map((l) => (
              <tr key={l.id}><td>{who(l.agentId, l.agentName)}</td><td>{day(l.from)} – {day(l.to)}</td><td>{l.days}</td><td>{l.reason}</td>
                <td><Decide onApprove={() => api(`/v1/admin/daily/leave/${l.id}/approve`, { method: "POST", json: { note: null } }).then(leave.reload)}
                  onReject={(note) => api(`/v1/admin/daily/leave/${l.id}/reject`, { method: "POST", json: { note } }).then(leave.reload)} /></td></tr>
            ))}</tbody>
          </table>
          {leave.data?.length === 0 && <Clear>No leave requests waiting.</Clear>}
        </>
      )}
      {tab === "posts" && (
        <div style={{ maxWidth: 760 }}>
          {(posts.data ?? []).map((p) => (
            <div key={p.id} className="qrow">
              <div className="meta"><span>{who(p.authorId, p.authorName)}</span><span>{p.city}</span><span>{p.kind}</span><span>{when(p.createdAt)}</span></div>
              <p style={{ whiteSpace: "pre-wrap", margin: "6px 0" }}>{p.body}</p>
              <Decide onApprove={() => api(`/v1/admin/community/posts/${p.id}/moderate`, { method: "POST", json: { approve: true } }).then(posts.reload)}
                onReject={(note) => api(`/v1/admin/community/posts/${p.id}/moderate`, { method: "POST", json: { approve: false, note } }).then(posts.reload)} />
            </div>
          ))}
          {posts.data?.length === 0 && <Clear>No posts waiting.</Clear>}
        </div>
      )}
      {tab === "resets" && (
        <div style={{ maxWidth: 860 }}>
          {(resets.data ?? []).map((r) => (
            <div key={r.id} className="qrow">
              <div className="meta"><span>{who(r.agentId, r.agentName)}</span><span>{when(r.requestedAt)}</span><span>{r.requestedByAgent ? "requested by agent" : "raised by staff"}</span></div>
              <p style={{ margin: "6px 0" }}>{r.reason}</p>
              <table style={{ marginBottom: 8 }}><thead><tr><th>Goal</th><th>Now</th><th>Proposed</th></tr></thead>
                <tbody>{Object.keys({ ...r.current, ...r.proposed }).map((k) => (
                  <tr key={k}><td>{k.replace(/_/g, " ")}</td><td>{r.current[k]?.toLocaleString("en-IN")}</td><td style={{ fontWeight: r.current[k] !== r.proposed[k] ? 800 : 400 }}>{r.proposed[k]?.toLocaleString("en-IN")}</td></tr>
                ))}</tbody></table>
              <Decide onApprove={() => api(`/v1/admin/goals/reset-requests/${r.id}/approve`, { method: "POST", json: { note: null } }).then(resets.reload)}
                onReject={(note) => api(`/v1/admin/goals/reset-requests/${r.id}/reject`, { method: "POST", json: { note } }).then(resets.reload)} />
            </div>
          ))}
          {resets.data?.length === 0 && <Clear>No goal changes waiting.</Clear>}
        </div>
      )}
      {open && <Agent360Drawer agentId={open} onClose={() => setOpen(null)} />}
    </>
  );
}
