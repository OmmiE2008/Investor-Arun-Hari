"use client";

import { useState } from "react";
import { ErrorBox } from "@/components/ui";
import { api, openFile, uploadFile } from "@/lib/api";
import { day, useAdminLoad } from "@/components/admin/kit";

type Status = "Draft" | "PendingApproval" | "Approved" | "Withdrawn" | "Expired";
type Item = { id?: string; title: string; kind: "Document" | "Video" | "Link" | "Script"; url?: string; body: string; tags: string[]; locale: string; isPublished: boolean; coachApproved: boolean; updatedAt?: string;
  category?: string; version?: number; status?: Status; owner?: string; sourceReference?: string; fileId?: string | null; publishAt?: string | null; expiresAt?: string | null;
  uploadedByName?: string; approvedByName?: string; approvedAt?: string; downloads?: number; shares?: number; withdrawnReason?: string };
const CATS: [string, string][] = [["whatsapp_status", "WhatsApp status"], ["poster", "Poster"], ["reel", "Reel"], ["short_video", "Short video"], ["pdf", "PDF"], ["product_explainer", "Product explainer"],
  ["sales_script", "Sales script"], ["objection_script", "Objection handling"], ["case_study", "Case study"], ["training_document", "Training document"], ["motivational", "Motivational"]];
const STATUS: Record<Status, string> = { Draft: "Draft", PendingApproval: "Needs second approval", Approved: "Live", Withdrawn: "Withdrawn", Expired: "Expired" };

/** Library: approved material for agents. Only items marked "Coach may use" feed the AI coach. */
export default function LibraryPage() {
  const [search, setSearch] = useState("");
  const { data, error, reload } = useAdminLoad<Item[]>(`/v1/admin/library${search ? `?search=${encodeURIComponent(search)}` : ""}`);
  const [ed, setEd] = useState<(Item & { tagText: string }) | null>(null);
  const [err, setErr] = useState<unknown>(null);

  const save = async (item: Item, close = true) => {
    setErr(null);
    try {
      const { id, updatedAt: _u, ...b } = item as Item & { tagText?: string };
      delete (b as { tagText?: string }).tagText;
      await api(`/v1/admin/library${id ? `/${id}` : ""}`, { method: id ? "PUT" : "POST", json: { ...b, url: b.url || null, owner: b.owner || null, sourceReference: b.sourceReference || null,
        publishAt: b.publishAt ? new Date(b.publishAt).toISOString() : null, expiresAt: b.expiresAt ? new Date(b.expiresAt).toISOString() : null } });
      if (close) setEd(null);
      reload();
    } catch (e) { setErr(e); }
  };
  const del = async (id: string) => { await api(`/v1/admin/library/${id}`, { method: "DELETE" }).catch(setErr); setEd(null); reload(); };
  const toggle = (i: Item, k: "isPublished" | "coachApproved") => save({ ...i, [k]: !i[k] }, false);
  const [why, setWhy] = useState("");
  const approve = async (id: string) => { setErr(null); try { await api(`/v1/admin/library/${id}/approve`, { method: "POST" }); reload(); } catch (e) { setErr(e); } };
  const withdraw = async (id: string) => { setErr(null); try { await api(`/v1/admin/library/${id}/withdraw`, { method: "POST", json: { reason: why } }); setWhy(""); setEd(null); reload(); } catch (e) { setErr(e); } };
  const [uploading, setUploading] = useState(false);

  return (
    <>
      <h1>Library</h1>
      <div className="row" style={{ marginBottom: 10 }}>
        <input placeholder="Search title, text or tag" value={search} onChange={(e) => setSearch(e.target.value)} style={{ maxWidth: 300 }} />
        <button className="small" onClick={() => setEd({ title: "", kind: "Document", body: "", tags: [], tagText: "", locale: "en", isPublished: true, coachApproved: false })}>Add item</button>
      </div>
      <p className="muted" style={{ marginTop: 0 }}>The AI coach answers only from items ticked “Coach may use” and from live lessons. If nothing fits, it offers to send the question to a mentor.</p>
      <ErrorBox error={error || err} />
      {ed && (
        <div className="card stack" style={{ maxWidth: 820, marginBottom: 12 }}>
          <div className="grid-2">
            <label>Title<input autoFocus value={ed.title} onChange={(e) => setEd({ ...ed, title: e.target.value })} /></label>
            <label>Type<select value={ed.kind} onChange={(e) => setEd({ ...ed, kind: e.target.value as Item["kind"] })}><option>Document</option><option>Video</option><option>Link</option><option>Script</option></select></label>
            <label>Link<input value={ed.url ?? ""} onChange={(e) => setEd({ ...ed, url: e.target.value })} placeholder="https:// (optional)" /></label>
            <label>Language<input value={ed.locale} onChange={(e) => setEd({ ...ed, locale: e.target.value })} /></label>
            <label>Category<select value={ed.category ?? "training_document"} onChange={(e) => setEd({ ...ed, category: e.target.value })}>{CATS.map(([k, l]) => <option key={k} value={k}>{l}</option>)}</select></label>
            <label>Owner<input value={ed.owner ?? ""} onChange={(e) => setEd({ ...ed, owner: e.target.value })} placeholder="Team or person responsible" /></label>
            <label>Source<input value={ed.sourceReference ?? ""} onChange={(e) => setEd({ ...ed, sourceReference: e.target.value })} placeholder="e.g. LIC product brochure, 2026" /></label>
            <label>File<input type="file" disabled={uploading} onChange={async (e) => { const f = e.target.files?.[0]; if (!f) return; setUploading(true); try { const up = await uploadFile(f, "content"); setEd({ ...ed, fileId: up.id }); } catch (x) { setErr(x); } finally { setUploading(false); } }} /></label>
            <label>Publish from<input type="datetime-local" value={ed.publishAt?.slice(0, 16) ?? ""} onChange={(e) => setEd({ ...ed, publishAt: e.target.value || null })} /></label>
            <label>Expires<input type="datetime-local" value={ed.expiresAt?.slice(0, 16) ?? ""} onChange={(e) => setEd({ ...ed, expiresAt: e.target.value || null })} /></label>
          </div>
          {ed.fileId && <button className="secondary small" style={{ alignSelf: "flex-start" }} onClick={() => openFile(ed.fileId!).catch(setErr)}>📎 Open attached file</button>}
          {ed.id && <div className="muted" style={{ fontSize: "0.85rem" }}>v{ed.version} · {STATUS[ed.status ?? "Draft"]}{ed.uploadedByName ? ` · uploaded by ${ed.uploadedByName}` : ""}{ed.approvedByName ? ` · approved by ${ed.approvedByName}` : ""} · {ed.downloads ?? 0} downloads · {ed.shares ?? 0} shares{ed.withdrawnReason ? ` · withdrawn: ${ed.withdrawnReason}` : ""}</div>}
          {(ed.category === "product_explainer" || ed.category === "sales_script" || ed.category === "objection_script") && <p className="muted" style={{ margin: 0 }}>Product material needs approval by someone other than the uploader before agents see it.</p>}
          <label>Text (the coach reads this)<textarea rows={6} value={ed.body} onChange={(e) => setEd({ ...ed, body: e.target.value })} /></label>
          <label>Tags<input value={ed.tagText} onChange={(e) => setEd({ ...ed, tagText: e.target.value, tags: e.target.value.split(",").map((t) => t.trim()).filter(Boolean) })} placeholder="objections, term plans" /></label>
          <div className="row">
            <label className="row"><input type="checkbox" checked={ed.isPublished} onChange={(e) => setEd({ ...ed, isPublished: e.target.checked })} /> Visible to agents</label>
            <label className="row"><input type="checkbox" checked={ed.coachApproved} onChange={(e) => setEd({ ...ed, coachApproved: e.target.checked })} /> Coach may use</label>
          </div>
          <div className="row"><button onClick={() => save(ed)} disabled={!ed.title.trim()}>Save</button><button className="secondary" onClick={() => setEd(null)}>Cancel</button>
            {ed.id && <><span className="spacer" />
              {ed.status === "PendingApproval" && <button className="small" onClick={() => approve(ed.id!)}>Approve</button>}
              {ed.status === "Approved" && <><input placeholder="Reason to withdraw" value={why} onChange={(e) => setWhy(e.target.value)} style={{ maxWidth: 200 }} /><button className="secondary small" disabled={why.trim().length < 3} onClick={() => withdraw(ed.id!)}>Withdraw</button></>}
              <button className="secondary danger" onClick={() => del(ed.id!)}>Delete</button></>}</div>
        </div>
      )}
      <table>
        <thead><tr><th>Title</th><th>Category</th><th>Status</th><th>Tags</th><th>Updated</th><th>Use</th><th>Visible</th><th>Coach</th></tr></thead>
        <tbody>{(data ?? []).map((i) => (
          <tr key={i.id}>
            <td><button className="secondary small" style={{ border: "none", background: "none", padding: 0, fontWeight: 700, textAlign: "left" }} onClick={() => setEd({ ...i, tagText: i.tags.join(", ") })}>{i.title}</button></td>
            <td>{CATS.find(([k]) => k === i.category)?.[1] ?? i.kind}</td>
            <td><span className={`badge ${i.status === "Approved" ? "Active" : i.status === "PendingApproval" ? "Pending" : "Draft"}`}>{STATUS[i.status ?? "Draft"]}</span>
              {i.status === "PendingApproval" && <button className="small" style={{ marginLeft: 6 }} onClick={() => approve(i.id!)}>Approve</button>}</td>
            <td className="muted">{i.tags.join(", ")}</td><td>{day(i.updatedAt)}{i.version ? ` · v${i.version}` : ""}</td><td className="muted">{i.downloads ?? 0}↓ {i.shares ?? 0}↗</td>
            <td><input type="checkbox" checked={i.isPublished} onChange={() => toggle(i, "isPublished")} aria-label="Visible to agents" /></td>
            <td><input type="checkbox" checked={i.coachApproved} onChange={() => toggle(i, "coachApproved")} aria-label="Coach may use" /></td>
          </tr>
        ))}</tbody>
      </table>
      {data?.length === 0 && <p className="muted">No items.</p>}
    </>
  );
}
