"use client";

import { FormEvent, useEffect, useState } from "react";
import { useRouter } from "next/navigation";
import { Brand, ErrorBox, Loading, TryAgain } from "@/components/ui";
import { api, getMe, routeForStep } from "@/lib/api";
import { useI18n } from "@/lib/i18n";
import { useSession } from "@/lib/useSession";

type Doc = { documentKey: string; version: number; title: string; body: string; isRequired: boolean; alreadyAccepted: boolean };

export default function ConsentPage() {
  const router = useRouter();
  const { t, locale } = useI18n();
  const { loading, error: down, retry } = useSession({ step: "consent" });
  const [docs, setDocs] = useState<Doc[] | null>(null);
  const [checked, setChecked] = useState<Record<string, boolean>>({});
  const [error, setError] = useState<unknown>(null);

  useEffect(() => {
    if (loading) return;
    api<Doc[]>(`/v1/consents/current?locale=${locale}`).then((d) => {
      setDocs(d);
      setChecked(Object.fromEntries(d.map((x) => [x.documentKey, x.alreadyAccepted])));
    }).catch(setError);
  }, [loading, locale]);

  const allRequired = docs?.every((d) => !d.isRequired || checked[d.documentKey]) ?? false;

  async function submit(e: FormEvent) {
    e.preventDefault();
    setError(null);
    try {
      const pending = docs!.filter((d) => !d.alreadyAccepted);
      await api("/v1/consents", { method: "POST", json: pending.map((d) => ({ documentKey: d.documentKey, version: d.version, accepted: !!checked[d.documentKey] })) });
      const me = await getMe();
      router.replace(routeForStep(me.nextStep, me.kind));
    } catch (err) {
      setError(err);
    }
  }

  if (down) return <main className="agent-shell"><Brand /><TryAgain error={down} onRetry={retry} /></main>;
  if (loading || !docs) return <main className="agent-shell"><Brand /><ErrorBox error={error} /><Loading /></main>;
  return (
    <main className="agent-shell">
      <Brand />
      <h1>{t("consent.title")}</h1>
      <p className="muted">{t("consent.subtitle")}</p>
      <form className="stack" onSubmit={submit}>
        <ErrorBox error={error} />
        {docs.map((d) => (
          <section key={d.documentKey} className="card stack">
            <strong>{d.title}{!d.isRequired && <span className="muted"> · {t("common.optional")}</span>}</strong>
            <div className="consent-doc" tabIndex={0}>{d.body}</div>
            <label className="check">
              <input type="checkbox" checked={!!checked[d.documentKey]} disabled={d.alreadyAccepted}
                onChange={(e) => setChecked({ ...checked, [d.documentKey]: e.target.checked })} />
              {d.isRequired ? t("consent.accept") : t("consent.agree_optional")}
            </label>
          </section>
        ))}
        <button disabled={!allRequired}>{t("consent.submit")}</button>
      </form>
    </main>
  );
}
