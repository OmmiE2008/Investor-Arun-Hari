"use client";

import { useEffect, useState } from "react";
import { Icon } from "@/components/icons";
import { ApiError } from "@/lib/api";
import { cue } from "@/lib/feedback";
import { useI18n } from "@/lib/i18n";

export function Brand() {
  return (
    <div className="brand">
      SURESHOT <span>MDRT</span>
    </div>
  );
}

/** Words for a failed call. A lost connection is explained in the person's own language, because the server could not do it. */
export function errorText(error: unknown, t: (k: string) => string): string {
  if (!(error instanceof ApiError)) return t("common.error_generic");
  if (error.status === 0) return t("err.network");
  if (error.code === "api.unavailable" || error.status >= 500) return t("err.server");
  return error.message;
}

export function ErrorBox({ error }: { error: unknown }) {
  const { t } = useI18n();
  useEffect(() => { if (error && !window.location.pathname.startsWith("/admin")) cue("error"); }, [error]);
  if (!error) return null;
  return <div className="alert error" role="alert">{errorText(error, t)}</div>;
}

/** Shown in place of a screen that could not load: what happened, and one button that tries again. */
export function TryAgain({ error, onRetry }: { error: unknown; onRetry: () => unknown }) {
  const { t } = useI18n();
  const [busy, setBusy] = useState(false);
  return (
    <div className="try-again" role="alert">
      <Icon name="notice" size={30} />
      <strong>{t("err.not_loaded")}</strong>
      <span>{errorText(error, t)}</span>
      <button type="button" disabled={busy} onClick={async () => { setBusy(true); try { await onRetry(); } finally { setBusy(false); } }}>{busy ? t("common.loading") : t("err.retry")}</button>
    </div>
  );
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
