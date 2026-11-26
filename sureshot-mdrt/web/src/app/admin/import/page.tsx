"use client";

import { useState } from "react";
import { ErrorBox } from "@/components/ui";
import { api } from "@/lib/api";
import { Credential, CredentialsPanel } from "@/components/admin/credentials";

type Report = { dryRun: boolean; totalRows: number; validRows: number; createdCount: number; errors: { row: number; field: string; message: string }[]; credentials: Credential[] };

export default function ImportPage() {
  const [file, setFile] = useState<File | null>(null);
  const [report, setReport] = useState<Report | null>(null);
  const [error, setError] = useState<unknown>(null);
  const [busy, setBusy] = useState(false);
  const [creds, setCreds] = useState<Credential[]>([]);

  async function run(dryRun: boolean) {
    if (!file) return;
    setBusy(true);
    setError(null);
    try {
      const body = new FormData();
      body.append("file", file);
      const r = await api<Report>(`/v1/admin/users/import?dryRun=${dryRun}`, { method: "POST", body });
      setReport(r);
      if (!dryRun) setCreds(r.credentials);
    } catch (e) {
      setError(e);
    } finally {
      setBusy(false);
    }
  }

  return (
    <>
      <h1>Bulk import agents</h1>
      <p className="muted">Upload the CSV or Excel template. Check it first: nothing is created until you confirm. Rows with errors are skipped and listed so you can fix and upload them again; existing agents are never duplicated.</p>
      <p><a href="/api/proxy/v1/admin/users/import/template" onClick={async (e) => {
        e.preventDefault();
        const csv = await api<string>("/v1/admin/users/import/template");
        const a = document.createElement("a");
        a.href = URL.createObjectURL(new Blob([csv], { type: "text/csv" }));
        a.download = "sureshot-agent-import-template.csv";
        a.click();
      }}>Download the template</a> · Columns: full_name, mobile, email, login_id, cohort_code, city, agency_code, language. At most 2,000 rows.</p>
      <div className="toolbar">
        <label>File<input type="file" accept=".csv,.xlsx" onChange={(e) => { setFile(e.target.files?.[0] ?? null); setReport(null); }} /></label>
        <button className="secondary" disabled={!file || busy} onClick={() => run(true)}>Check file</button>
        <button disabled={!file || busy || !report?.dryRun || report.validRows === 0} onClick={() => run(false)}>
          Create {report?.dryRun ? report.validRows : ""} agents
        </button>
      </div>
      <ErrorBox error={error} />
      <CredentialsPanel creds={creds} onClose={() => setCreds([])} />
      {report && (
        <div className="stack">
          <div className={`alert ${report.errors.length ? "info" : "ok"}`}>
            {report.dryRun
              ? `${report.totalRows} rows checked: ${report.validRows} ready to create, ${report.totalRows - report.validRows} with errors.`
              : `${report.createdCount} agents created. ${report.totalRows - report.validRows} rows skipped.`}
          </div>
          {report.errors.length > 0 && (
            <table>
              <thead><tr><th>Row</th><th>Column</th><th>Problem</th></tr></thead>
              <tbody>{report.errors.map((e, i) => <tr key={i}><td>{e.row}</td><td>{e.field}</td><td>{e.message}</td></tr>)}</tbody>
            </table>
          )}
        </div>
      )}
    </>
  );
}
