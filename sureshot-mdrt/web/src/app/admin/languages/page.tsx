"use client";

import { useCallback, useEffect, useState } from "react";
import { ErrorBox } from "@/components/ui";
import { api } from "@/lib/api";
import { Clear, Pager, Toggle } from "@/components/admin/kit";

type Language = { code: string; englishName: string; nativeName: string; isEnabled: boolean };
type Tr = { id: string; key: string; locale: string; version: number; text: string; status: string };

const PER_PAGE = 12;

export default function LanguagesPage() {
  const [langs, setLangs] = useState<Language[]>([]);
  const [locale, setLocale] = useState("hi");
  const [rows, setRows] = useState<Tr[]>([]);
  const [english, setEnglish] = useState<Record<string, string>>({});
  const [drafts, setDrafts] = useState<Record<string, string>>({});
  const [find, setFind] = useState("");
  const [todo, setTodo] = useState(true);
  const [page, setPage] = useState(1);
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
  const latest: Record<string, Tr> = {};
  for (const r of rows) if (!latest[r.key] || r.version > latest[r.key].version) latest[r.key] = r;
  const current = (key: string): Tr | undefined => latest[key];
  const done = keys.filter((k) => current(k)?.status === "Approved").length;
  const text = find.trim().toLowerCase();
  const shown = keys.filter((k) => (!todo || current(k)?.status !== "Approved") && (!text || `${k} ${english[k] ?? ""} ${current(k)?.text ?? ""}`.toLowerCase().includes(text)));
  const pages = Math.ceil(shown.length / PER_PAGE);
  const at = Math.min(page, Math.max(1, pages));

  return (
    <>
      <h1>Languages</h1>
      <p className="muted">Turn a language on once its wording is checked. Until then agents see English.</p>
      <ErrorBox error={error} />
      <div className="langs">
        {langs.map((l) => (
          <div key={l.code} className={locale === l.code ? "on" : ""}>
            <button className="linklike" disabled={l.code === "en"} onClick={() => { setLocale(l.code); setPage(1); }}>{l.nativeName}<span>{l.englishName}</span></button>
            <Toggle on={l.isEnabled} label={l.englishName} onChange={() => toggle(l)} />
          </div>
        ))}
      </div>
      <h2>{langs.find((l) => l.code === locale)?.englishName ?? "Translations"}: {done} of {keys.length} checked</h2>
      <div className="bar"><div style={{ width: `${keys.length ? (100 * done) / keys.length : 0}%` }} /></div>
      <div className="toolbar">
        <button className={`chip-btn ${todo ? "on" : ""}`} aria-pressed={todo} onClick={() => { setTodo(true); setPage(1); }}>To do ({keys.length - done})</button>
        <button className={`chip-btn ${todo ? "" : "on"}`} aria-pressed={!todo} onClick={() => { setTodo(false); setPage(1); }}>All</button>
        <input type="search" placeholder="Find words" aria-label="Find words" value={find} onChange={(e) => { setFind(e.target.value); setPage(1); }} />
      </div>
      {keys.length > 0 && shown.length === 0 && <Clear>{text ? "Nothing matches that search." : "Every line is checked."}</Clear>}
      {shown.length > 0 && <>
      <table className="boxed">
        <thead><tr><th>English</th><th>Translation</th><th>Status</th><th></th></tr></thead>
        <tbody>{shown.slice((at - 1) * PER_PAGE, at * PER_PAGE).map((k) => {
          const r = current(k);
          const value = drafts[k] ?? r?.text ?? "";
          return (
            <tr key={k}>
              <td title={k}>{english[k]}</td>
              <td><input lang={locale} aria-label={`Translation of ${english[k] ?? k}`} value={value} onChange={(e) => setDrafts({ ...drafts, [k]: e.target.value })} style={{ width: "100%" }} /></td>
              <td>{r ? <span className={`badge ${r.status}`}>{r.status}</span> : <span className="badge Draft">Missing</span>}</td>
              <td className="row">{drafts[k] !== undefined && <>
                <button className="secondary small" onClick={() => save(k, false)}>Save draft</button>
                <button className="small" onClick={() => save(k, true)}>Approve</button>
              </>}</td>
            </tr>
          );
        })}</tbody>
      </table>
      <Pager page={at} pages={pages} onPage={setPage} /></>}
    </>
  );
}
