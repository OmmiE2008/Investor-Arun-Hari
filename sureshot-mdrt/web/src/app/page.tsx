"use client";

import { useEffect, useState } from "react";
import { useRouter } from "next/navigation";
import { Brand, Loading } from "@/components/ui";
import { refreshSession } from "@/lib/api";
import { useI18n } from "@/lib/i18n";

type Language = { code: string; englishName: string; nativeName: string };

/** A02: every user picks a language first, before signing in. */
export default function LanguagePage() {
  const router = useRouter();
  const { t, setLocale, locale } = useI18n();
  const [languages, setLanguages] = useState<Language[] | null>(null);

  useEffect(() => {
    // Someone who is already signed in goes straight in and does not pick a language again.
    refreshSession().then((r) => { if (r === "ok") router.replace("/home"); });
    fetch("/api/proxy/v1/languages")
      .then((r) => (r.ok ? r.json() : Promise.reject(r.status)))
      .then((d) => setLanguages(Array.isArray(d) && d.length ? d : [{ code: "en", englishName: "English", nativeName: "English" }]))
      .catch(() => setLanguages([{ code: "en", englishName: "English", nativeName: "English" }]));
  }, [router]);

  return (
    <main className="agent-shell">
      <Brand />
      <h1>{t("lang.title")}</h1>
      <p className="muted">{t("lang.subtitle")}</p>
      {!languages ? <Loading /> : (
        <div className="lang-grid" role="list">
          {languages.map((l) => (
            <button
              key={l.code}
              role="listitem"
              className={l.code === locale ? "" : "secondary"}
              lang={l.code}
              onClick={() => {
                setLocale(l.code);
                router.push("/login");
              }}
            >
              <span className="native">{l.nativeName}</span>
              <span className="english">{l.englishName}</span>
            </button>
          ))}
        </div>
      )}
    </main>
  );
}
