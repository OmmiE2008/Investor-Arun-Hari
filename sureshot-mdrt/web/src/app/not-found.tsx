"use client";

import Link from "next/link";
import { Brand } from "@/components/ui";
import { useI18n } from "@/lib/i18n";

export default function NotFound() {
  const { t } = useI18n();
  return (
    <main className="agent-shell stack">
      <Brand />
      <h1>{t("err.no_page")}</h1>
      <p className="muted" style={{ margin: 0 }}>{t("err.no_page_help")}</p>
      <Link className="button" href="/home">{t("err.go_home")}</Link>
    </main>
  );
}
