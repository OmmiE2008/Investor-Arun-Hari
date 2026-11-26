"use client";

import Link from "next/link";
import { usePathname } from "next/navigation";
import { createContext, useCallback, useContext, useEffect, useRef, useState } from "react";
import { api, Me } from "@/lib/api";
import { useI18n } from "@/lib/i18n";

type AgentCtx = { me: Me; unread: number; refreshUnread: () => void; toast: (msg: string) => void; on: (feature: string) => boolean };
const Ctx = createContext<AgentCtx | null>(null);
export const useAgent = () => useContext(Ctx)!;

const icons: Record<string, React.ReactNode> = {
  home: <path d="M3 11l9-7 9 7v9a1 1 0 0 1-1 1h-5v-6h-6v6H4a1 1 0 0 1-1-1z" />,
  plan: <><circle cx="12" cy="12" r="8" /><circle cx="12" cy="12" r="4" /><circle cx="12" cy="12" r="0.5" /></>,
  learn: <><path d="M3 6l9-3 9 3-9 3z" /><path d="M7 8v5c0 1.5 2.2 3 5 3s5-1.5 5-3V8" /></>,
  mentor: <><path d="M4 5h16v10H9l-5 4z" /></>,
  more: <><circle cx="5" cy="12" r="1.5" /><circle cx="12" cy="12" r="1.5" /><circle cx="19" cy="12" r="1.5" /></>,
  bell: <><path d="M6 16V11a6 6 0 0 1 12 0v5l2 2H4z" /><path d="M10 20a2 2 0 0 0 4 0" /></>,
};

export function Icon({ name, size = 24 }: { name: keyof typeof icons | string; size?: number }) {
  return (
    <svg viewBox="0 0 24 24" width={size} height={size} fill="none" stroke="currentColor" strokeWidth={1.9} strokeLinecap="round" strokeLinejoin="round" aria-hidden>
      {icons[name]}
    </svg>
  );
}

const TABS = [
  { href: "/home", key: "tab.home", icon: "home" },
  { href: "/plan", key: "tab.plan", icon: "plan" },
  { href: "/learn", key: "tab.learn", icon: "learn" },
  { href: "/mentor", key: "tab.mentor", icon: "mentor" },
  { href: "/more", key: "tab.more", icon: "more" },
];

export function AgentShell({ me, children }: { me: Me; children: React.ReactNode }) {
  const { t, setLocale, locale } = useI18n();
  const path = usePathname();
  const [unread, setUnread] = useState(0);
  const [message, setMessage] = useState<string | null>(null);
  const timer = useRef<ReturnType<typeof setTimeout>>(undefined);

  const refreshUnread = useCallback(() => {
    if (!me.enabledFeatures.includes("notifications")) return;
    api<{ unread: number }>("/v1/notifications").then((r) => setUnread(r.unread)).catch(() => undefined);
  }, [me]);
  useEffect(() => { refreshUnread(); }, [refreshUnread, path]);
  useEffect(() => { if (me.locale && me.locale !== locale) setLocale(me.locale); }, [me.locale]); // eslint-disable-line react-hooks/exhaustive-deps

  const toast = useCallback((msg: string) => {
    setMessage(msg);
    clearTimeout(timer.current);
    timer.current = setTimeout(() => setMessage(null), 2600);
  }, []);
  const on = useCallback((f: string) => me.enabledFeatures.includes(f), [me]);
  const immersive = path.startsWith("/assessment") || path.startsWith("/learn/lesson");

  return (
    <Ctx.Provider value={{ me, unread, refreshUnread, toast, on }}>
      <div className="app">
        {!immersive && (
          <header className="topbar">
            <div className="brand">SURESHOT <span>MDRT</span></div>
            <span className="spacer" />
            {on("notifications") && (
              <Link href="/more/notifications" className="icon-btn" aria-label={t("more.notifications")}>
                <Icon name="bell" />
                {unread > 0 && <span className="dot">{unread > 9 ? "9+" : unread}</span>}
              </Link>
            )}
          </header>
        )}
        {children}
      </div>
      {!immersive && (
        <div className="tabbar">
          <nav aria-label="Main">
            {TABS.map((tab) => (
              <Link key={tab.href} href={tab.href} className={path.startsWith(tab.href) ? "on" : ""} aria-current={path.startsWith(tab.href) ? "page" : undefined}>
                <Icon name={tab.icon} />
                {t(tab.key)}
              </Link>
            ))}
          </nav>
        </div>
      )}
      {message && <div className="toast" role="status">{message}</div>}
    </Ctx.Provider>
  );
}

/** Bottom sheet for short forms, so the agent never leaves the screen they are on. */
export function Sheet({ title, onClose, children }: { title: string; onClose: () => void; children: React.ReactNode }) {
  const { t } = useI18n();
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => e.key === "Escape" && onClose();
    window.addEventListener("keydown", onKey);
    return () => window.removeEventListener("keydown", onKey);
  }, [onClose]);
  return (
    <div className="sheet-backdrop" onClick={onClose}>
      <div className="sheet stack" role="dialog" aria-modal aria-label={title} onClick={(e) => e.stopPropagation()}>
        <div className="row"><strong style={{ fontSize: "1.1rem" }}>{title}</strong><span className="spacer" /><button className="secondary small" onClick={onClose}>{t("common.close")}</button></div>
        {children}
      </div>
    </div>
  );
}

/** Loads JSON from the API and reloads on demand. */
export function useLoad<T>(path: string | null) {
  const [data, setData] = useState<T | null>(null);
  const [error, setError] = useState<unknown>(null);
  const [loading, setLoading] = useState(true);
  const reload = useCallback(async () => {
    if (!path) return;
    try {
      setData(await api<T>(path));
      setError(null);
    } catch (e) {
      setError(e);
    } finally {
      setLoading(false);
    }
  }, [path]);
  useEffect(() => { reload(); }, [reload]);
  return { data, error, loading, reload, setData };
}

export function Skeleton({ h = 80, n = 1 }: { h?: number; n?: number }) {
  return <div className="stack">{Array.from({ length: n }, (_, i) => <div key={i} className="skel" style={{ height: h }} />)}</div>;
}

export const inr = (n: number) => "₹" + Math.round(n).toLocaleString("en-IN");
export const shortInr = (n: number) => n >= 1e7 ? `₹${(n / 1e7).toFixed(1)}Cr` : n >= 1e5 ? `₹${(n / 1e5).toFixed(1)}L` : inr(n);
export function fmtDate(d: string, locale: string, opts: Intl.DateTimeFormatOptions = { day: "numeric", month: "short" }) {
  return new Date(d.length === 10 ? d + "T00:00:00" : d).toLocaleDateString(locale === "en" ? "en-IN" : `${locale}-IN`, opts);
}
