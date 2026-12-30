"use client";

import Link from "next/link";
import { usePathname, useRouter } from "next/navigation";
import { createContext, useCallback, useContext, useEffect, useRef, useState } from "react";
import { api, ApiError, Me } from "@/lib/api";
import { errorText, TryAgain } from "@/components/ui";
import { cue, Cue, vibrate } from "@/lib/feedback";
import { useI18n } from "@/lib/i18n";
import { retryFailed, useStuck, useTrouble } from "@/lib/load";
import { flushReports, REPORT_SENT } from "@/lib/outbox";
import { renewPush } from "@/lib/push";

export type Band = "green" | "amber" | "red";
export type Points = { balance: number; earned: number; thisWeek: number; level: { code: string; from: number; nextCode?: string; nextFrom?: number; percent: number } };
type AgentCtx = { me: Me; points: Points | null; refreshPoints: () => void; unread: number; refreshUnread: () => void; toast: (msg: string, sound?: Cue | null) => void; on: (feature: string) => boolean; band: Band | null; setBand: (b: Band | null) => void };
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

type Alert = { id: string; title: string; body: string; link?: string; read: boolean };
type TodayHead = { programmeDay?: number; totalDays?: number; discipline?: { streak: number }; performance?: { band: Band } };

/** Every inner screen has a name and a way back, so nobody has to guess where they are. */
const TITLES: Record<string, string> = {
  "/plan": "tab.plan", "/learn": "tab.learn", "/mentor": "tab.mentor", "/more": "tab.more", "/community": "mentor.community",
  "/more/tasks": "tasks.title", "/more/discipline": "disc.title", "/more/history": "hist.title", "/more/calendar": "more.calendar", "/more/mdrt": "mdrt.title",
  "/more/groups": "groups.title", "/more/achievements": "ach.title", "/more/rewards": "pts.title", "/more/accountability": "acc.title", "/more/leave": "more.leave", "/more/competitions": "more.competitions",
  "/more/notifications": "more.notifications", "/more/notices": "more.notices", "/more/practice": "more.practice", "/more/voice": "more.voice", "/more/webinars": "more.webinars",
  "/more/growth": "more.growth", "/more/privacy": "more.privacy", "/more/devices": "more.devices", "/more/settings": "set.title", "/learn/webinars": "more.webinars", "/learn/course": "learn.courses",
};
const tabOf = (path: string) => (path.startsWith("/community") ? "/mentor" : TABS.find((x) => path.startsWith(x.href))?.href);
const titleOf = (path: string): string | undefined => {
  for (let p = path; p; p = p.slice(0, p.lastIndexOf("/"))) if (TITLES[p]) return TITLES[p];
};

function TopBar({ path, unread, bell, name, day, total, streak, points }: { points?: number; path: string; unread: number; bell: boolean; name: string; day?: number; total?: number; streak?: number }) {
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
      {points != null && path !== "/more/rewards" && <Link href="/more/rewards" className="streak pts" aria-label={t("pts.short", { n: points })}><Icon name="sparkle" size={18} />{points.toLocaleString("en-IN")}</Link>}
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
  const router = useRouter();
  const [unread, setUnread] = useState(0);
  const [message, setMessage] = useState<string | null>(null);
  // The whole app takes the agent's performance colour: green on track, orange average, red needs attention.
  const [band, setBand] = useState<Band | null>(null);
  const [today, setToday] = useState<TodayHead | null>(null);
  const refreshHead = useCallback(() => { api<TodayHead>("/v1/today").then((d) => { setToday(d); setBand(d.performance?.band ?? null); }).catch(() => undefined); }, []);
  useEffect(() => { refreshHead(); }, [refreshHead]);
  const known = useRef<Set<string> | null>(null);
  const [alert, setAlert] = useState<Alert | null>(null);
  const [offline, setOffline] = useState(false);
  const trouble = useTrouble();
  const timer = useRef<ReturnType<typeof setTimeout>>(undefined);

  const refreshUnread = useCallback(() => {
    if (!me.enabledFeatures.includes("notifications")) return;
    api<{ unread: number; items: Alert[] }>("/v1/notifications").then((r) => {
      setUnread(r.unread);
      // A message that arrives while the app is open is shown once, at the top, with a sound. What was already there stays quiet.
      const fresh = known.current ? r.items.find((n) => !n.read && !known.current!.has(n.id)) : undefined;
      known.current = new Set([...(known.current ?? []), ...r.items.map((n) => n.id)]);
      if (fresh && window.location.pathname !== "/more/notifications") { setAlert(fresh); cue("notify"); }
    }).catch(() => undefined);
  }, [me]);
  useEffect(() => { refreshUnread(); }, [refreshUnread, path]);
  useEffect(() => {
    const look = () => { if (!document.hidden) refreshUnread(); };
    const timer = setInterval(look, 60_000);
    document.addEventListener("visibilitychange", look);
    return () => { clearInterval(timer); document.removeEventListener("visibilitychange", look); };
  }, [refreshUnread]);
  useEffect(() => {
    if (!alert) return;
    const timer = setTimeout(() => setAlert(null), 9000);
    return () => clearTimeout(timer);
  }, [alert]);
  useEffect(() => { if (me.locale && me.locale !== locale) setLocale(me.locale); }, [me.locale]); // eslint-disable-line react-hooks/exhaustive-deps

  const toast = useCallback((msg: string, sound: Cue | null = "success") => {
    if (sound) cue(sound);
    setMessage(msg);
    clearTimeout(timer.current);
    timer.current = setTimeout(() => setMessage(null), Math.max(2600, msg.length * 60));
  }, []);

  // Reports kept on the phone go out as soon as there is a connection.
  useEffect(() => {
    const flush = async () => {
      setOffline(!navigator.onLine);
      if (!navigator.onLine) return;
      const r = await flushReports(me.id);
      if (r.refused) toast(errorText(r.refused, t), "error");
      else if (r.sent) toast(t("report.sent_later"));
    };
    const down = () => setOffline(true);
    flush();
    const timer = setInterval(flush, 60_000);
    window.addEventListener("online", flush);
    window.addEventListener("offline", down);
    return () => { clearInterval(timer); window.removeEventListener("online", flush); window.removeEventListener("offline", down); };
  }, [me.id, t, toast]);

  useEffect(() => { renewPush().catch(() => undefined); }, []);

  // A tap whose request fails always says so, even on a small button that has no message of its own.
  useEffect(() => {
    const failed = (e: PromiseRejectionEvent) => {
      if (!(e.reason instanceof ApiError)) return;
      e.preventDefault();
      toast(errorText(e.reason, t), "error");
    };
    const tap = (e: MouseEvent) => { if ((e.target as Element).closest?.("button, a, summary, [role=switch]")) vibrate("tap"); };
    window.addEventListener("unhandledrejection", failed);
    document.addEventListener("click", tap, { capture: true });
    return () => { window.removeEventListener("unhandledrejection", failed); document.removeEventListener("click", tap, { capture: true }); };
  }, [t, toast]);
  const [points, setPoints] = useState<Points | null>(null);
  const refreshPoints = useCallback(() => {
    if (me.enabledFeatures.includes("points")) api<Points>("/v1/points").then(setPoints).catch(() => undefined);
  }, [me]);
  useEffect(() => { refreshPoints(); }, [refreshPoints]);
  useEffect(() => {
    const sent = () => { refreshHead(); refreshPoints(); };
    window.addEventListener(REPORT_SENT, sent);
    return () => window.removeEventListener(REPORT_SENT, sent);
  }, [refreshHead, refreshPoints]);
  const on = useCallback((f: string) => me.enabledFeatures.includes(f), [me]);
  const immersive = path.startsWith("/assessment") || path.startsWith("/learn/lesson");

  return (
    <Ctx.Provider value={{ me, points, refreshPoints, unread, refreshUnread, toast, on, band, setBand }}>
      <div className="app" data-perf={band ?? undefined}>
        {!immersive && <TopBar path={path} unread={unread} bell={on("notifications")} name={me.fullName.split(" ")[0]} day={today?.programmeDay} total={today?.totalDays} streak={today?.discipline?.streak} points={points?.balance} />}
        {(offline || trouble) && <div className="offline" role="status"><Icon name="notice" size={18} /><span className="grow">{t(offline ? "err.offline_bar" : "err.server")}</span>{!offline && <button type="button" onClick={() => retryFailed()}>{t("err.retry")}</button>}</div>}
        {children}
      </div>
      {alert && (
        <div className="alert-pop" role="alert">
          <button type="button" className="body" onClick={() => {
            api(`/v1/notifications/read?id=${alert.id}`, { method: "POST" }).then(refreshUnread).catch(() => undefined);
            router.push(alert.link ?? "/more/notifications"); setAlert(null);
          }}><Icon name="bell" size={22} /><span className="grow"><strong>{alert.title}</strong><span>{alert.body}</span></span></button>
          <button type="button" className="icon-btn" aria-label={t("common.close")} onClick={() => setAlert(null)}><Icon name="close" size={20} /></button>
        </div>
      )}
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

export { useLoad } from "@/lib/load";

/** Grey boxes while a screen loads. When the load fails they turn into one message with "Try again", so nobody waits for ever. */
export function Skeleton({ h = 80, n = 1 }: { h?: number; n?: number }) {
  const stuck = useStuck();
  if (stuck === "hidden") return null;
  if (stuck) return <TryAgain error={stuck.error} onRetry={retryFailed} />;
  return <div className="stack" aria-busy>{Array.from({ length: n }, (_, i) => <div key={i} className="skel" style={{ height: h }} />)}</div>;
}

export const inr = (n: number) => "₹" + Math.round(n).toLocaleString("en-IN");
export const shortInr = (n: number) => n >= 1e7 ? `₹${(n / 1e7).toFixed(1)}Cr` : n >= 1e5 ? `₹${(n / 1e5).toFixed(1)}L` : inr(n);
export function fmtDate(d: string, locale: string, opts: Intl.DateTimeFormatOptions = { day: "numeric", month: "short" }) {
  return new Date(d.length === 10 ? d + "T00:00:00" : d).toLocaleDateString(locale === "en" ? "en-IN" : `${locale}-IN`, opts);
}
