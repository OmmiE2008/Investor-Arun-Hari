"use client";

import { useState } from "react";
import { ErrorBox } from "@/components/ui";
import { api } from "@/lib/api";
import { day, useAdminLoad } from "@/components/admin/kit";

type Item = { id?: string; title: string; kind: "Document" | "Video" | "Link" | "Script"; url?: string; body: string; tags: string[]; locale: string; isPublished: boolean; coachApproved: boolean; updatedAt?: string };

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
      await api(`/v1/admin/library${id ? `/${id}` : ""}`, { method: id ? "PUT" : "POST", json: { ...b, url: b.url || null } });
      if (close) setEd(null);
      reload();
    } catch (e) { setErr(e); }
  };
  const del = async (id: string) => { await api(`/v1/admin/library/${id}`, { method: "DELETE" }).catch(setErr); setEd(null); reload(); };
  const toggle = (i: Item, k: "isPublished" | "coachApproved") => save({ ...i, [k]: !i[k] }, false);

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
          </div>
          <label>Text (the coach reads this)<textarea rows={6} value={ed.body} onChange={(e) => setEd({ ...ed, body: e.target.value })} /></label>
          <label>Tags<input value={ed.tagText} onChange={(e) => setEd({ ...ed, tagText: e.target.value, tags: e.target.value.split(",").map((t) => t.trim()).filter(Boolean) })} placeholder="objections, term plans" /></label>
          <div className="row">
            <label className="row"><input type="checkbox" checked={ed.isPublished} onChange={(e) => setEd({ ...ed, isPublished: e.target.checked })} /> Visible to agents</label>
            <label className="row"><input type="checkbox" checked={ed.coachApproved} onChange={(e) => setEd({ ...ed, coachApproved: e.target.checked })} /> Coach may use</label>
          </div>
          <div className="row"><button onClick={() => save(ed)} disabled={!ed.title.trim()}>Save</button><button className="secondary" onClick={() => setEd(null)}>Cancel</button>
            {ed.id && <><span className="spacer" /><button className="secondary danger" onClick={() => del(ed.id!)}>Delete</button></>}</div>
        </div>
      )}
      <table>
        <thead><tr><th>Title</th><th>Type</th><th>Tags</th><th>Updated</th><th>Visible</th><th>Coach</th></tr></thead>
        <tbody>{(data ?? []).map((i) => (
          <tr key={i.id}>
            <td><button className="secondary small" style={{ border: "none", background: "none", padding: 0, fontWeight: 700, textAlign: "left" }} onClick={() => setEd({ ...i, tagText: i.tags.join(", ") })}>{i.title}</button></td>
            <td>{i.kind}</td><td className="muted">{i.tags.join(", ")}</td><td>{day(i.updatedAt)}</td>
            <td><input type="checkbox" checked={i.isPublished} onChange={() => toggle(i, "isPublished")} aria-label="Visible to agents" /></td>
            <td><input type="checkbox" checked={i.coachApproved} onChange={() => toggle(i, "coachApproved")} aria-label="Coach may use" /></td>
          </tr>
        ))}</tbody>
      </table>
      {data?.length === 0 && <p className="muted">No items.</p>}
    </>
  );
}
