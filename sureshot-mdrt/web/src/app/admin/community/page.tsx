"use client";

import { useState } from "react";
import { ErrorBox } from "@/components/ui";
import { api, openFile } from "@/lib/api";
import { Tabs, useAdminLoad, when } from "@/components/admin/kit";

type Report = { id: string; postId?: string; commentId?: string; excerpt: string; reason: string; reporterName: string; at: string };
type Post = { id: string; authorName: string; city?: string; kind: string; body: string; status: string; createdAt: string; cheers: number; comments: number; isFeatured: boolean; reports: number; fileId?: string; locale: string };
type Comment = { id: string; authorName: string; body: string; createdAt: string; hidden: boolean };

/** Community moderation after publication: reports from agents, featuring good posts, archiving and removing comments. New posts are approved in Approvals. */
export default function CommunityAdminPage() {
  const [tab, setTab] = useState("reports");
  const reports = useAdminLoad<Report[]>("/v1/admin/community/reports");
  const posts = useAdminLoad<Post[]>(tab === "live" ? "/v1/admin/community/posts?status=Approved" : null);
  const [note, setNote] = useState("");
  const [open, setOpen] = useState<string | null>(null);
  const comments = useAdminLoad<Comment[]>(open ? `/v1/community/posts/${open}/comments` : null);
  const [err, setErr] = useState<unknown>(null);
  const run = async (fn: () => Promise<unknown>, after: () => void) => { setErr(null); try { await fn(); setNote(""); after(); } catch (e) { setErr(e); } };
  return (
    <>
      <h1>Community</h1>
      <p className="muted" style={{ marginTop: 0 }}>Removing something hides it for everyone and tells the author why. Every action is in the audit log.</p>
      <Tabs tabs={[["reports", "Reported", reports.data?.length], ["live", "Live posts"]]} value={tab} onChange={setTab} />
      <input placeholder="Note to the author (used for remove and archive)" value={note} onChange={(e) => setNote(e.target.value)} style={{ maxWidth: 520, marginBottom: 8 }} />
      <ErrorBox error={err || reports.error || posts.error} />
      {tab === "reports" && (
        <table><thead><tr><th>Reported</th><th>Reason</th><th>By</th><th>When</th><th /></tr></thead>
          <tbody>{(reports.data ?? []).map((r) => (
            <tr key={r.id}><td>{r.commentId ? "Comment: " : "Post: "}{r.excerpt}</td><td>{r.reason}</td><td>{r.reporterName}</td><td>{when(r.at)}</td>
              <td><div className="row">
                <button className="small" onClick={() => run(() => api(`/v1/admin/community/reports/${r.id}/resolve`, { method: "POST", json: { remove: true, note: note || null } }), reports.reload)}>Remove</button>
                <button className="secondary small" onClick={() => run(() => api(`/v1/admin/community/reports/${r.id}/resolve`, { method: "POST", json: { remove: false, note: note || null } }), reports.reload)}>Keep</button>
              </div></td></tr>
          ))}</tbody></table>
      )}
      {tab === "reports" && reports.data?.length === 0 && <p className="muted">No open reports.</p>}
      {tab === "live" && (
        <div className="stack">
          {(posts.data ?? []).map((p) => (
            <div key={p.id} className="card stack" style={{ gap: 6 }}>
              <div className="row"><strong>{p.authorName}</strong><span className="muted">{p.city} · {p.kind} · {p.locale} · {when(p.createdAt)}</span><span className="spacer" />
                {p.isFeatured && <span className="badge Active">Featured</span>}{p.reports > 0 && <span className="badge Rejected">{p.reports} reports</span>}</div>
              <div style={{ whiteSpace: "pre-wrap" }}>{p.body}</div>
              {p.fileId && <button className="secondary small" style={{ alignSelf: "flex-start" }} onClick={() => openFile(p.fileId!).catch(setErr)}>📎 Open attachment</button>}
              <div className="row">
                <span className="muted">{p.cheers} reactions · {p.comments} comments</span><span className="spacer" />
                <button className="secondary small" onClick={() => setOpen(open === p.id ? null : p.id)}>{open === p.id ? "Hide comments" : "Comments"}</button>
                <button className="secondary small" onClick={() => run(() => api(`/v1/admin/community/posts/${p.id}/feature`, { method: "POST", json: { featured: !p.isFeatured } }), posts.reload)}>{p.isFeatured ? "Unfeature" : "Feature"}</button>
                <button className="secondary small danger" disabled={note.trim().length < 3} onClick={() => run(() => api(`/v1/admin/community/posts/${p.id}/archive`, { method: "POST", json: { approve: false, note } }), posts.reload)}>Archive</button>
              </div>
              {open === p.id && (comments.data ?? []).map((c) => (
                <div key={c.id} className="row" style={{ fontSize: "0.85rem" }}><strong>{c.authorName}</strong><span style={{ flex: 1 }}>{c.body}</span><span className="muted">{when(c.createdAt)}</span>
                  {!c.hidden && <button className="secondary small" onClick={() => run(() => api(`/v1/admin/community/comments/${c.id}`, { method: "DELETE" }), comments.reload)}>Remove</button>}</div>
              ))}
            </div>
          ))}
          {posts.data?.length === 0 && <p className="muted">No live posts.</p>}
        </div>
      )}
    </>
  );
}
