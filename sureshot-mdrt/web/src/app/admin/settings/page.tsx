"use client";

import { useState } from "react";
import { ErrorBox } from "@/components/ui";
import { api } from "@/lib/api";
import { Tabs, Toggle, useAdminLoad, words } from "@/components/admin/kit";

type Setting = { key: string; value: string; description: string };
const AREA: Record<string, string> = { auth: "Sign-in", daily: "Daily reports", queries: "Questions", mdrt: "MDRT", files: "Files", import: "Import", retention: "Keeping data", ai: "AI coach" };
const area = (g: string) => AREA[g] ?? words(g);

/** Settings, one area at a time, changed in place. Each change is written to the audit log with its reason. */
export default function SettingsPage() {
  const { data, error, reload } = useAdminLoad<Setting[]>("/v1/admin/settings");
  const [find, setFind] = useState("");
  const groups = [...new Set((data ?? []).map((s) => s.key.split(".")[0]))].sort((a, b) => area(a).localeCompare(area(b)));
  const [tab, setTab] = useState<string | null>(null);
  const current = tab ?? groups[0];
  const text = find.trim().toLowerCase();
  const shown = (data ?? []).filter((s) => (text ? (words(s.key) + s.key + s.description).toLowerCase().includes(text) : s.key.split(".")[0] === current));
  return (
    <>
      <h1>Settings</h1>
      <input type="search" className="find" placeholder="Find a setting" aria-label="Find a setting" value={find} onChange={(e) => setFind(e.target.value)} style={{ marginTop: 10 }} />
      <ErrorBox error={error} />
      {!text && <div className="m-hide"><Tabs tabs={groups.map((g) => [g, area(g)])} value={current ?? ""} onChange={setTab} /></div>}
      {!text && <select className="m-only" aria-label="Area" value={current ?? ""} onChange={(e) => setTab(e.target.value)}>{groups.map((g) => <option key={g} value={g}>{area(g)}</option>)}</select>}
      {shown.length > 0 && <div className="setbox" style={{ marginTop: text ? 12 : 0 }}>{shown.map((s) => <SettingRow key={s.key} s={s} onSaved={reload} />)}</div>}
      {data && shown.length === 0 && <p className="muted">No setting matches &quot;{find}&quot;.</p>}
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
  const parts = s.key.split(".");
  const name = parts.length > 2 ? `${words(parts[1])}: ${words(parts[2]).toLowerCase()}` : words(s.key);
  return (
    <div className="setrow" title={s.key} style={dirty ? { flexWrap: "wrap" } : undefined}>
      <div className="grow"><strong>{name}</strong><div className="sub">{s.description}</div></div>
      {ok && <span style={{ color: "var(--ok)", fontWeight: 600 }}>Saved</span>}
      {bool ? <Toggle on={value === "true"} label={name} onChange={() => setValue(value === "true" ? "false" : "true")} />
        : <input value={value} onChange={(e) => setValue(e.target.value)} aria-label={name} style={{ width: 130 }} onKeyDown={(e) => e.key === "Enter" && dirty && save()} />}
      {dirty && (
        <div className="inline-form" style={{ flexBasis: "100%" }}>
          <input placeholder="Why? (optional, kept in the audit log)" aria-label="Why" value={reason} onChange={(e) => setReason(e.target.value)} style={{ flex: 1, minWidth: 180 }} />
          <button className="small" onClick={save}>Save</button><button className="secondary small" onClick={() => setValue(s.value)}>Undo</button>
        </div>
      )}
      <ErrorBox error={err} />
    </div>
  );
}
