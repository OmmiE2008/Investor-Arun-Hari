"use client";

import { createContext, useCallback, useContext, useEffect, useState } from "react";
import englishFallback from "./en-fallback.json";

type Bundle = Record<string, string>;
type Ctx = { locale: string; setLocale: (l: string) => void; t: (key: string, vars?: Record<string, string | number>) => string; ready: boolean };

const I18nContext = createContext<Ctx>({ locale: "en", setLocale: () => {}, t: (k) => k, ready: false });
const STORAGE_KEY = "sureshot.locale";
const bundleKey = (l: string) => `sureshot.strings.${l}`;

export function readStoredLocale(): string | null {
  try {
    return localStorage.getItem(STORAGE_KEY);
  } catch {
    return null;
  }
}

export function I18nProvider({ children }: { children: React.ReactNode }) {
  const [locale, setLocaleState] = useState("en");
  const [bundle, setBundle] = useState<Bundle>({});
  const [ready, setReady] = useState(false);

  useEffect(() => {
    const stored = readStoredLocale();
    if (stored) setLocaleState(stored);
  }, []);

  useEffect(() => {
    let cancelled = false;
    fetch(`/api/proxy/v1/i18n/${encodeURIComponent(locale)}`)
      .then((r) => (r.ok ? r.json() : Promise.reject(new Error(String(r.status)))))
      .then((d) => {
        if (cancelled) return;
        setBundle(d.strings ?? {});
        try { localStorage.setItem(bundleKey(locale), JSON.stringify(d.strings ?? {})); } catch { /* storage full or blocked */ }
      })
      .catch(() => {
        // Without a connection the last words downloaded in this language are used, so the app does not jump to English.
        if (cancelled) return;
        try { setBundle(JSON.parse(localStorage.getItem(bundleKey(locale)) ?? "{}")); } catch { setBundle({}); }
      })
      .finally(() => { if (!cancelled) setReady(true); });
    document.documentElement.lang = locale;
    document.documentElement.dir = locale === "ur" ? "rtl" : "ltr";
    return () => {
      cancelled = true;
    };
  }, [locale]);

  const setLocale = useCallback((l: string) => {
    try {
      localStorage.setItem(STORAGE_KEY, l);
    } catch {
      /* private mode: keep it for this visit only */
    }
    setLocaleState(l);
  }, []);

  const t = useCallback(
    (key: string, vars?: Record<string, string | number>) => {
      // Built-in English keeps the screens readable if the API is briefly unreachable.
      let s = bundle[key] ?? (englishFallback as Record<string, string>)[key] ?? key;
      if (vars) for (const [k, v] of Object.entries(vars)) s = s.replaceAll(`{${k}}`, String(v));
      return s;
    },
    [bundle],
  );

  return <I18nContext.Provider value={{ locale, setLocale, t, ready }}>{children}</I18nContext.Provider>;
}

export const useI18n = () => useContext(I18nContext);
