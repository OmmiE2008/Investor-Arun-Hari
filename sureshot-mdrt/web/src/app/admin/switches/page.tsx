"use client";

import { useCallback, useEffect, useState } from "react";
import { ErrorBox } from "@/components/ui";
import { api } from "@/lib/api";

type Flag = { key: string; description: string; isEnabled: boolean; updatedAt: string };

export default function SwitchesPage() {
  const [flags, setFlags] = useState<Flag[]>([]);
  const [error, setError] = useState<unknown>(null);
  const load = useCallback(() => api<Flag[]>("/v1/admin/feature-flags").then(setFlags).catch(setError), []);
  useEffect(() => { load(); }, [load]);

  async function toggle(f: Flag) {
    const reason = window.prompt(`Reason to switch ${f.key} ${f.isEnabled ? "off" : "on"}:`);
    if (!reason) return;
    try {
      await api(`/v1/admin/feature-flags/${f.key}`, { method: "PUT", json: { enabled: !f.isEnabled, reason } });
      await load();
    } catch (e) {
      setError(e);
    }
  }

  return (
    <>
      <h1>Module switches</h1>
      <p className="muted">A module is visible to agents only while its switch is on. Switch a module on only after its acceptance tests have passed. Every change is audited.</p>
      <ErrorBox error={error} />
      <table>
        <thead><tr><th>Module</th><th>What it covers</th><th>State</th><th></th></tr></thead>
        <tbody>{flags.map((f) => (
          <tr key={f.key}>
            <td><code>{f.key}</code></td><td>{f.description}</td>
            <td><span className={`badge ${f.isEnabled ? "on" : "off"}`}>{f.isEnabled ? "On" : "Off"}</span></td>
            <td><button className="secondary small" onClick={() => toggle(f)}>Switch {f.isEnabled ? "off" : "on"}</button></td>
          </tr>
        ))}</tbody>
      </table>
    </>
  );
}
