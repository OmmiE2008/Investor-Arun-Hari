"use client";

import { useCallback, useEffect, useState } from "react";
import { ErrorBox } from "@/components/ui";
import { api } from "@/lib/api";
import { Toggle, useAsk, words } from "@/components/admin/kit";

/** The stored notes carry build references such as "(sprint 4)", which mean nothing to an admin. */
const plain = (s: string) => s.replace(/,? ?\(?(sprint \d+|D-\d+)\)/g, (m) => (m.includes("(") ? "" : ")"));

type Flag = { key: string; description: string; isEnabled: boolean; updatedAt: string };

export default function SwitchesPage() {
  const [flags, setFlags] = useState<Flag[]>([]);
  const [error, setError] = useState<unknown>(null);
  const [ask, dialog] = useAsk();
  const load = useCallback(() => api<Flag[]>("/v1/admin/feature-flags").then(setFlags).catch(setError), []);
  useEffect(() => { load(); }, [load]);

  async function toggle(f: Flag) {
    const reason = await ask({ title: `Turn ${words(f.key).toLowerCase()} ${f.isEnabled ? "off" : "on"}?`, confirm: f.isEnabled ? "Turn off" : "Turn on",
      hint: f.isEnabled ? "Agents stop seeing it straight away. Nothing is deleted." : "Agents see it straight away.", quick: f.isEnabled ? ["Not ready yet", "Found a problem"] : ["Tested and ready", "Problem fixed"] });
    if (!reason) return;
    try {
      await api(`/v1/admin/feature-flags/${f.key}`, { method: "PUT", json: { enabled: !f.isEnabled, reason } });
      setError(null);
      await load();
    } catch (e) {
      setError(e);
    }
  }

  return (
    <>
      <h1>Module switches</h1>
      <p className="muted">{flags.filter((f) => f.isEnabled).length} of {flags.length} modules are on. Agents only see a module while it is on.</p>
      <ErrorBox error={error} />
      <div className="people">{flags.map((f) => (
        <div key={f.key} className="person" title={plain(f.description)}>
          <div className="grow" style={{ flex: 1, minWidth: 0 }}><strong>{words(f.key)}</strong><div className="muted oneline">{plain(f.description)}</div></div>
          <Toggle on={f.isEnabled} label={words(f.key)} onChange={() => toggle(f)} />
        </div>
      ))}</div>
      {dialog}
    </>
  );
}
