"use client";

import { FormEvent, useEffect, useState } from "react";
import { useRouter } from "next/navigation";
import { Brand, ErrorBox, fieldErrors, Loading, TryAgain } from "@/components/ui";
import { api } from "@/lib/api";
import { useI18n } from "@/lib/i18n";
import { useSession } from "@/lib/useSession";

export default function ProfilePage() {
  const router = useRouter();
  const { t } = useI18n();
  const { me, loading, error: down, retry } = useSession({ step: "profile" });
  const [form, setForm] = useState({ fullName: "", city: "", state: "", agencyCode: "", branch: "", division: "", dateOfBirth: "", yearsAsAgent: "" });
  const [error, setError] = useState<unknown>(null);
  const errs = fieldErrors(error);

  useEffect(() => {
    if (!me) return;
    const p = me.profile;
    setForm({
      fullName: me.fullName, city: p?.city ?? "", state: p?.state ?? "", agencyCode: p?.agencyCode ?? "", branch: p?.branch ?? "",
      division: p?.division ?? "", dateOfBirth: p?.dateOfBirth ?? "", yearsAsAgent: p?.yearsAsAgent?.toString() ?? "",
    });
  }, [me]);

  const set = (k: keyof typeof form) => (e: React.ChangeEvent<HTMLInputElement>) => setForm({ ...form, [k]: e.target.value });

  async function submit(e: FormEvent) {
    e.preventDefault();
    setError(null);
    try {
      await api("/v1/me/profile", {
        method: "PATCH",
        json: { ...form, dateOfBirth: form.dateOfBirth || null, yearsAsAgent: form.yearsAsAgent ? Number(form.yearsAsAgent) : null },
      });
      router.replace("/home");
    } catch (err) {
      setError(err);
    }
  }

  if (down) return <main className="agent-shell"><Brand /><TryAgain error={down} onRetry={retry} /></main>;
  if (loading) return <main className="agent-shell"><Loading /></main>;
  const field = (k: keyof typeof form, label: string, props: React.InputHTMLAttributes<HTMLInputElement> = {}) => (
    <label>{label}<input value={form[k]} onChange={set(k)} {...props} />{errs[k] && <span className="field-error">{errs[k]}</span>}</label>
  );
  return (
    <main className="agent-shell">
      <Brand />
      <h1>{t("profile.title")}</h1>
      <p className="muted">{t("profile.subtitle")}</p>
      <form className="stack" onSubmit={submit}>
        <ErrorBox error={error} />
        {field("fullName", t("profile.full_name"), { required: true, autoComplete: "name" })}
        {field("city", t("profile.city"), { required: true })}
        {field("state", `${t("profile.state")} (${t("common.optional")})`)}
        {field("agencyCode", t("profile.agency_code"), { required: true })}
        {field("branch", `${t("profile.branch")} (${t("common.optional")})`)}
        {field("division", `${t("profile.division")} (${t("common.optional")})`)}
        {field("dateOfBirth", `${t("profile.dob")} (${t("common.optional")})`, { type: "date" })}
        {field("yearsAsAgent", `${t("profile.years")} (${t("common.optional")})`, { type: "number", min: 0, max: 70, inputMode: "numeric" })}
        <button>{t("profile.submit")}</button>
      </form>
    </main>
  );
}
