"use client";

import Link from "next/link";
import { usePathname, useRouter } from "next/navigation";
import { createContext, useCallback, useContext, useEffect, useRef, useState } from "react";
import { api, Me } from "@/lib/api";
import { useI18n } from "@/lib/i18n";

export type Band = "green" | "amber" | "red";
type AgentCtx = { me: Me; unread: number; refreshUnread: () => void; toast: (msg: string) => void; on: (feature: string) => boolean; band: Band | null; setBand: (b: Band | null) => void };
const Ctx = createContext<AgentCtx | null>(null);
export const useAgent = () => useContext(Ctx)!;

export { Icon } from "@/components/icons";
import { Icon } from "@/components/icons";

const TABS = [
  { href: "/home", key: "tab.home", icon: "home" },
  { href: "/plan", key: "tab.plan", icon: "plan" },
  { href: "/learn", key: "tab.learn", icon: "learn" },
  { href: "/mentor", key: "tab.mentor", icon: "mentor" },
  { href: "/more", key: "tab.more", icon: "more" },
];

type TodayHead = { programmeDay?: number; totalDays?: number; discipline?: { streak: number }; performance?: { band: Band } };

/** Every inner screen has a name and a way back, so nobody has to guess where they are. */
const TITLES: Record<string, string> = {
  "/plan": "tab.plan", "/learn": "tab.learn", "/mentor": "tab.mentor", "/more": "tab.more", "/community": "mentor.community",
  "/more/tasks": "tasks.title", "/more/discipline": "disc.title", "/more/history": "hist.title", "/more/calendar": "more.calendar", "/more/mdrt": "mdrt.title",
  "/more/groups": "groups.title", "/more/achievements": "ach.title", "/more/accountability": "acc.title", "/more/leave": "more.leave", "/more/competitions": "more.competitions",
  "/more/notifications": "more.notifications", "/more/notices": "more.notices", "/more/practice": "more.practice", "/more/voice": "more.voice", "/more/webinars": "more.webinars",
  "/more/growth": "more.growth", "/more/privacy": "more.privacy", "/more/devices": "more.devices", "/more/settings": "set.title", "/learn/webinars": "more.webinars", "/learn/course": "learn.courses",
};
const tabOf = (path: string) => (path.startsWith("/community") ? "/mentor" : TABS.find((x) => path.startsWith(x.href))?.href);
const titleOf = (path: string): string | undefined => {
  for (let p = path; p; p = p.slice(0, p.lastIndexOf("/"))) if (TITLES[p]) return TITLES[p];
};

function TopBar({ path, unread, bell, name, day, total, streak }: { path: string; unread: number; bell: boolean; name: string; day?: number; total?: number; streak?: number }) {
  const { t } = useI18n();
  const router = useRouter();
  const isTab = TABS.some((x) => x.href === path);
  const title = titleOf(path);
  return (
    <header className="topbar">
      {path === "/home" ? (
        <div className="hello"><strong>{t("home.hello", { name })}</strong>{day ? <span>{t("home.day_of", { day, total: total ?? 365 })}</span> : null}</div>
      ) : (
        <>
          {!isTab && (
            <button type="button" className="icon-btn back" aria-label={t("common.back")}
              onClick={() => (window.history.length > 1 ? router.back() : router.replace(path.slice(0, path.lastIndexOf("/")) || "/home"))}><Icon name="back" /></button>
          )}
          <h1 className="title">{title ? t(title) : "SURESHOT MDRT"}</h1>
        </>
      )}
      <span className="spacer" />
      {streak ? <Link href="/more/achievements" className="streak" aria-label={t("perf.streak_days", { n: streak })}><Icon name="fire" size={18} />{streak}</Link> : null}
      {bell && (
        <Link href="/more/notifications" className="icon-btn" aria-label={t("more.notifications")}>
          <Icon name="bell" />
          {unread > 0 && <span className="dot">{unread > 9 ? "9+" : unread}</span>}
        </Link>
      )}
    </header>
  );
}

export function AgentShell({ me, children }: { me: Me; children: React.ReactNode }) {
  const { t, setLocale, locale } = useI18n();
  const path = usePathname();
  const [unread, setUnread] = useState(0);
  const [message, setMessage] = useState<string | null>(null);
  // The whole app takes the agent's performance colour: green on track, orange average, red needs attention.
  const [band, setBand] = useState<Band | null>(null);
  const [today, setToday] = useState<TodayHead | null>(null);
  useEffect(() => { api<TodayHead>("/v1/today").then((d) => { setToday(d); setBand(d.performance?.band ?? null); }).catch(() => undefined); }, []);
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
    <Ctx.Provider value={{ me, unread, refreshUnread, toast, on, band, setBand }}>
      <div className="app" data-perf={band ?? undefined}>
        {!immersive && <TopBar path={path} unread={unread} bell={on("notifications")} name={me.fullName.split(" ")[0]} day={today?.programmeDay} total={today?.totalDays} streak={today?.discipline?.streak} />}
        {children}
      </div>
      {!immersive && (
        <div className="tabbar" data-perf={band ?? undefined}>
          <nav aria-label="Main">
            {TABS.map((tab) => (
              <Link key={tab.href} href={tab.href} className={tabOf(path) === tab.href ? "on" : ""} aria-current={tabOf(path) === tab.href ? "page" : undefined}>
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
        <div className="row"><strong style={{ fontSize: "1.1rem" }}>{title}</strong><span className="spacer" /><button className="icon-btn" aria-label={t("common.close")} onClick={onClose}><Icon name="close" /></button></div>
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
