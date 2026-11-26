"use client";

import { ApiError } from "@/lib/api";
import { useI18n } from "@/lib/i18n";

export function Brand() {
  return (
    <div className="brand">
      SURESHOT <span>MDRT</span>
    </div>
  );
}

export function ErrorBox({ error }: { error: unknown }) {
  const { t } = useI18n();
  if (!error) return null;
  const message = error instanceof ApiError ? error.message : t("common.error_generic");
  return <div className="alert error" role="alert">{message}</div>;
}

/** Field-level messages from a 400 response's details, keyed by field name. */
export function fieldErrors(error: unknown): Record<string, string> {
  if (error instanceof ApiError && error.details && typeof error.details === "object" && !Array.isArray(error.details))
    return error.details as Record<string, string>;
  return {};
}

export function Loading() {
  const { t } = useI18n();
  return <p className="muted">{t("common.loading")}</p>;
}
