"use client";

import { useCallback, useEffect, useState } from "react";
import { ErrorBox } from "@/components/ui";
import { api } from "@/lib/api";

type Entry = { id: string; at: string; actorName?: string; action: string; entityType: string; entityId?: string; reason?: string; beforeJson?: string; afterJson?: string };

export default function AuditPage() {
  const [items, setItems] = useState<Entry[]>([]);
  const [total, setTotal] = useState(0);
  const [action, setAction] = useState("");
  const [page, setPage] = useState(1);
  const [error, setError] = useState<unknown>(null);

  const load = useCallback(() => {
    const q = new URLSearchParams({ page: String(page), pageSize: "50" });
    if (action) q.set("action", action);
    return api<{ items: Entry[]; total: number }>(`/v1/admin/audit?${q}`).then((r) => { setItems(r.items); setTotal(r.total); }).catch(setError);
  }, [page, action]);
  useEffect(() => { load(); }, [load]);

  return (
    <>
      <h1>Audit log</h1>
      <p className="muted">Every sensitive change, who made it and why. Entries cannot be edited or deleted.</p>
      <ErrorBox error={error} />
      <form className="toolbar" onSubmit={(e) => { e.preventDefault(); setPage(1); load(); }}>
        <label>Action starts with<input value={action} onChange={(e) => setAction(e.target.value)} placeholder="user., auth., cohort." /></label>
        <button className="secondary">Filter</button>
      </form>
      <table>
        <thead><tr><th>When</th><th>Who</th><th>Action</th><th>Record</th><th>Reason</th><th>Change</th></tr></thead>
        <tbody>{items.map((a) => (
          <tr key={a.id}>
            <td>{new Date(a.at).toLocaleString("en-IN")}</td><td>{a.actorName ?? "System"}</td><td><code>{a.action}</code></td>
            <td>{a.entityType} <span className="muted">{a.entityId?.slice(0, 8)}</span></td><td>{a.reason}</td>
            <td className="muted" style={{ fontSize: "0.8rem" }}>{a.beforeJson && <div>Before: {a.beforeJson}</div>}{a.afterJson && <div>After: {a.afterJson}</div>}</td>
          </tr>
        ))}</tbody>
      </table>
      <div className="row" style={{ marginTop: 12 }}>
        <button className="secondary small" disabled={page === 1} onClick={() => setPage(page - 1)}>Previous</button>
        <span className="muted">Page {page} of {Math.max(1, Math.ceil(total / 50))}</span>
        <button className="secondary small" disabled={page * 50 >= total} onClick={() => setPage(page + 1)}>Next</button>
      </div>
    </>
  );
}
