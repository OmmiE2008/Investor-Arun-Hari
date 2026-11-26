"use client";

import { useCallback, useEffect, useState } from "react";
import { ErrorBox } from "@/components/ui";
import { api } from "@/lib/api";

type Language = { code: string; englishName: string; nativeName: string; isEnabled: boolean };
type Tr = { id: string; key: string; locale: string; version: number; text: string; status: string };

export default function LanguagesPage() {
  const [langs, setLangs] = useState<Language[]>([]);
  const [locale, setLocale] = useState("hi");
  const [rows, setRows] = useState<Tr[]>([]);
  const [english, setEnglish] = useState<Record<string, string>>({});
  const [drafts, setDrafts] = useState<Record<string, string>>({});
  const [error, setError] = useState<unknown>(null);

  const loadLangs = useCallback(() => api<Language[]>("/v1/admin/languages").then(setLangs).catch(setError), []);
  const loadRows = useCallback(async () => {
    const [en, loc] = await Promise.all([api<Tr[]>("/v1/admin/translations?locale=en"), api<Tr[]>(`/v1/admin/translations?locale=${locale}`)]);
    setEnglish(Object.fromEntries(en.filter((r) => r.status === "Approved").map((r) => [r.key, r.text])));
    setRows(loc);
    setDrafts({});
  }, [locale]);
  useEffect(() => { loadLangs(); }, [loadLangs]);
  useEffect(() => { loadRows().catch(setError); }, [loadRows]);

  async function toggle(l: Language) {
    try {
      await api(`/v1/admin/languages/${l.code}`, { method: "PUT", json: { enabled: !l.isEnabled } });
      await loadLangs();
    } catch (e) {
      setError(e);
    }
  }

  async function save(key: string, approve: boolean) {
    try {
      await api("/v1/admin/translations", { method: "POST", json: { key, locale, text: drafts[key], approve } });
      await loadRows();
    } catch (e) {
      setError(e);
    }
  }

  const keys = Array.from(new Set([...Object.keys(english), ...rows.map((r) => r.key)])).sort();
  const current = (key: string) => rows.filter((r) => r.key === key).sort((a, b) => b.version - a.version)[0];

  return (
    <>
      <h1>Languages</h1>
      <p className="muted">Switch a language on once its translations have been reviewed. Agents see English for any string not yet approved in their language.</p>
      <ErrorBox error={error} />
      <div className="row">
        {langs.map((l) => (
          <button key={l.code} className={`small ${l.isEnabled ? "" : "secondary"}`} onClick={() => toggle(l)} title={l.isEnabled ? "On: click to switch off" : "Off: click to switch on"}>
            {l.nativeName} {l.isEnabled ? "✓" : ""}
          </button>
        ))}
      </div>
      <h2>Translations</h2>
      <div className="toolbar">
        <label>Language<select value={locale} onChange={(e) => setLocale(e.target.value)}>{langs.filter((l) => l.code !== "en").map((l) => <option key={l.code} value={l.code}>{l.englishName}</option>)}</select></label>
      </div>
      <table>
        <thead><tr><th>Key</th><th>English</th><th>Translation</th><th>Status</th><th></th></tr></thead>
        <tbody>{keys.map((k) => {
          const r = current(k);
          const value = drafts[k] ?? r?.text ?? "";
          return (
            <tr key={k}>
              <td><code>{k}</code></td><td>{english[k]}</td>
              <td><input lang={locale} value={value} onChange={(e) => setDrafts({ ...drafts, [k]: e.target.value })} style={{ width: "100%" }} /></td>
              <td>{r ? <span className={`badge ${r.status}`}>{r.status} v{r.version}</span> : <span className="badge Draft">Missing</span>}</td>
              <td className="row">{drafts[k] !== undefined && <>
                <button className="secondary small" onClick={() => save(k, false)}>Save draft</button>
                <button className="small" onClick={() => save(k, true)}>Approve</button>
              </>}</td>
            </tr>
          );
        })}</tbody>
      </table>
    </>
  );
}
