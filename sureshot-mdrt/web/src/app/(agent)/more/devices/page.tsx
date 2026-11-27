"use client";

import { useState } from "react";
import { ErrorBox } from "@/components/ui";
import { fmtDate, Skeleton, useAgent, useLoad } from "@/components/agent/shell";
import { api } from "@/lib/api";
import { useI18n } from "@/lib/i18n";

type Device = { familyId: string; deviceName?: string; startedAt: string; lastUsedAt: string; current: boolean };

/** My devices: every active sign-in, with sign-out of one device or all the others. */
export default function DevicesPage() {
  const { t, locale } = useI18n();
  const { toast } = useAgent();
  const { data, reload } = useLoad<Device[]>("/v1/me/sessions");
  const [error, setError] = useState<unknown>(null);
  const signOut = async (ids: string[]) => { try { setError(null); for (const id of ids) await api(`/v1/me/sessions/${id}`, { method: "DELETE" }); toast(t("common.saved")); reload(); } catch (e) { setError(e); } };
  if (!data) return <Skeleton h={60} n={3} />;
  return (
    <div className="stack">
      <p className="muted" style={{ margin: 0 }}>{t("devices.intro")}</p>
      <ErrorBox error={error} />
      <div className="list">
        {data.map((d) => (
          <div key={d.familyId} className="list-row">
            <div className="grow">
              <div style={{ fontWeight: 600 }}>{d.deviceName ?? "–"}{d.current && <span className="chip green" style={{ marginLeft: 6 }}>{t("devices.this")}</span>}</div>
              <div className="sub">{fmtDate(d.startedAt, locale)} · {fmtDate(d.lastUsedAt, locale, { day: "numeric", month: "short", hour: "numeric", minute: "2-digit" })}</div>
            </div>
            {!d.current && <button className="secondary small" onClick={() => signOut([d.familyId])}>{t("devices.signout")}</button>}
          </div>
        ))}
      </div>
      {data.filter((d) => !d.current).length > 1 && <button className="secondary" onClick={() => signOut(data.filter((d) => !d.current).map((d) => d.familyId))}>{t("devices.signout_others")}</button>}
    </div>
  );
}
