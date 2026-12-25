"use client";

import { useCallback, useEffect, useState } from "react";
import { ErrorBox } from "@/components/ui";
import { api } from "@/lib/api";
import { Pager, when, words } from "@/components/admin/kit";

type Entry = { id: string; at: string; actorName?: string; action: string; entityType: string; entityId?: string; reason?: string; beforeJson?: string; afterJson?: string };

export default function AuditPage() {
  const [items, setItems] = useState<Entry[]>([]);
  const [total, setTotal] = useState(0);
  const [action, setAction] = useState("");
  const [page, setPage] = useState(1);
  const [error, setError] = useState<unknown>(null);

  const load = useCallback(() => {
    const q = new URLSearchParams({ page: String(page), pageSize: "15" });
    if (action) q.set("action", action);
    return api<{ items: Entry[]; total: number }>(`/v1/admin/audit?${q}`).then((r) => { setItems(r.items); setTotal(r.total); }).catch(setError);
  }, [page, action]);
  useEffect(() => { const wait = setTimeout(load, 250); return () => clearTimeout(wait); }, [load]);

  return (
    <>
      <h1>Audit log</h1>
      <p className="muted">Every sensitive change, who made it and why. Entries cannot be edited or deleted.</p>
      <ErrorBox error={error} />
      <div className="toolbar" role="group" aria-label="Kind of change">
        {[["", "Everything"], ["user.", "People"], ["auth.", "Sign-ins"], ["cohort.", "Cohorts"], ["setting", "Settings"], ["feature", "Module switches"]].map(([v, l]) => (
          <button key={v} className={`chip-btn ${action === v ? "on" : ""}`} aria-pressed={action === v} onClick={() => { setAction(v); setPage(1); }}>{l}</button>
        ))}
      </div>
      <table className="boxed wide-first">
        <thead><tr><th>Change</th><th>When</th><th>Who</th><th>Reason</th><th>Details</th></tr></thead>
        <tbody>{items.map((a) => (
          <tr key={a.id}>
            <td title={a.action}><strong>{a.action.replace("agent360", "agent page").replace(".poke", ".reminder").split(".").map(words).join(": ")}</strong></td><td>{when(a.at)}</td><td>{a.actorName ?? "System"}</td><td>{a.reason}</td>
            <td><details className="fold"><summary>Show</summary><div className="muted" style={{ fontSize: "0.84rem", overflowWrap: "anywhere" }}><div>{a.entityType} {a.entityId?.slice(0, 8)}</div>{a.beforeJson && <div>Before: {a.beforeJson}</div>}{a.afterJson && <div>After: {a.afterJson}</div>}</div></details></td>
          </tr>
        ))}</tbody>
      </table>
      <Pager page={page} pages={Math.ceil(total / 15)} onPage={setPage} />
    </>
  );
}
