"use client";

import { useState } from "react";
import { ErrorBox } from "@/components/ui";
import { api } from "@/lib/api";
import { useAdminLoad } from "@/components/admin/kit";

type Setting = { key: string; value: string; description: string };

/** Settings: every rule in one table, edited in the row. Each change is written to the audit log with its reason. */
export default function SettingsPage() {
  const { data, error, reload } = useAdminLoad<Setting[]>("/v1/admin/settings");
  const [find, setFind] = useState("");
  const groups = new Map<string, Setting[]>();
  for (const s of (data ?? []).filter((x) => !find || (x.key + x.description).toLowerCase().includes(find.toLowerCase()))) {
    const g = s.key.split(".")[0];
    groups.set(g, [...(groups.get(g) ?? []), s]);
  }
  return (
    <>
      <h1>Settings</h1>
      <input placeholder="Find a setting" value={find} onChange={(e) => setFind(e.target.value)} style={{ maxWidth: 300, marginBottom: 10 }} />
      <ErrorBox error={error} />
      {[...groups].map(([g, items]) => (
        <section key={g} style={{ marginBottom: 16 }}>
          <div className="eyebrow" style={{ textTransform: "capitalize" }}>{g}</div>
          <table><tbody>{items.map((s) => <SettingRow key={s.key} s={s} onSaved={reload} />)}</tbody></table>
        </section>
      ))}
    </>
  );
}

function SettingRow({ s, onSaved }: { s: Setting; onSaved: () => void }) {
  const [value, setValue] = useState(s.value);
  const [reason, setReason] = useState("");
  const [err, setErr] = useState<unknown>(null);
  const [ok, setOk] = useState(false);
  const dirty = value !== s.value;
  const save = async () => {
    setErr(null);
    try { await api(`/v1/admin/settings/${encodeURIComponent(s.key)}`, { method: "PUT", json: { value, reason: reason || null } }); setReason(""); setOk(true); setTimeout(() => setOk(false), 2000); onSaved(); }
    catch (e) { setErr(e); }
  };
  const bool = s.value === "true" || s.value === "false";
  return (
    <tr>
      <td style={{ width: "45%" }}><code style={{ fontSize: "0.8rem" }}>{s.key}</code><div className="muted" style={{ fontSize: "0.82rem" }}>{s.description}</div></td>
      <td>
        <div className="inline-form">
          {bool ? <select value={value} onChange={(e) => setValue(e.target.value)} aria-label={s.key}><option value="true">On</option><option value="false">Off</option></select>
            : <input value={value} onChange={(e) => setValue(e.target.value)} aria-label={s.key} style={{ width: 140 }} onKeyDown={(e) => e.key === "Enter" && dirty && save()} />}
          {dirty && <input placeholder="Reason (for the audit log)" value={reason} onChange={(e) => setReason(e.target.value)} style={{ flex: 1, minWidth: 160 }} />}
          {dirty && <button className="small" onClick={save}>Save</button>}
          {dirty && <button className="secondary small" onClick={() => setValue(s.value)}>Undo</button>}
          {ok && <span style={{ color: "var(--ok)" }}>Saved</span>}
        </div>
        <ErrorBox error={err} />
      </td>
    </tr>
  );
}
