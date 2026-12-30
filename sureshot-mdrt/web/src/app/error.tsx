"use client";

import { Brand } from "@/components/ui";
import { useI18n } from "@/lib/i18n";

/** A fault inside one screen: the person can open it again or go home, and is never left with a blank page. */
export default function ScreenError({ reset }: { error: Error; reset: () => void }) {
  const { t } = useI18n();
  return (
    <main className="agent-shell stack">
      <Brand />
      <h1>{t("err.screen")}</h1>
      <p className="muted" style={{ margin: 0 }}>{t("err.screen_help")}</p>
      <button type="button" onClick={reset}>{t("err.retry")}</button>
      <a className="button secondary" href="/home">{t("err.go_home")}</a>
    </main>
  );
}
