"use client";

/** Shows newly issued temporary passwords once, with a CSV download. They are never shown again. */
export type Credential = { userId: string; fullName: string; identifier: string; temporaryPassword: string; expiresAt: string };

export function CredentialsPanel({ creds, onClose }: { creds: Credential[]; onClose: () => void }) {
  if (creds.length === 0) return null;
  const csv = "full_name,identifier,temporary_password,expires_at\n" +
    creds.map((c) => [c.fullName, c.identifier, c.temporaryPassword, c.expiresAt].map((v) => `"${String(v).replaceAll('"', '""')}"`).join(",")).join("\n");
  const href = URL.createObjectURL(new Blob([csv], { type: "text/csv" }));
  return (
    <div className="alert ok stack" style={{ margin: "12px 0" }}>
      <strong>Temporary passwords: share them now. They will not be shown again.</strong>
      <table>
        <thead><tr><th>Name</th><th>Sign-in</th><th>Temporary password</th><th>Expires</th></tr></thead>
        <tbody>
          {creds.slice(0, 20).map((c) => (
            <tr key={c.userId}><td>{c.fullName}</td><td>{c.identifier}</td><td><code>{c.temporaryPassword}</code></td><td>{new Date(c.expiresAt).toLocaleDateString("en-IN")}</td></tr>
          ))}
        </tbody>
      </table>
      {creds.length > 20 && <span>…and {creds.length - 20} more in the download.</span>}
      <div className="row">
        <a className="button" href={href} download="sureshot-credentials.csv">Download all as CSV</a>
        <button className="secondary" onClick={onClose}>I have shared them</button>
      </div>
    </div>
  );
}
