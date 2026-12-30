"use client";

import Link from "next/link";
import { usePathname, useRouter } from "next/navigation";
import { useEffect, useRef, useState } from "react";
import { Brand, errorText, Loading, TryAgain } from "@/components/ui";
import { api, ApiError, logout } from "@/lib/api";
import { useI18n } from "@/lib/i18n";
import { retryFailed, useTrouble } from "@/lib/load";
import { can, MeContext } from "@/components/admin/context";
import { useSession } from "@/lib/useSession";
import { allowed, DAILY, NAV } from "@/components/admin/nav";
import { Icon, Tiles } from "@/components/icons";

type Counts = { pendingVerification: number; pendingLeave: number; pendingPosts: number; openQueries: number };

export default function AdminLayout({ children }: { children: React.ReactNode }) {
  const { me, loading, error, retry } = useSession({ require: "staff" });
  const path = usePathname();
  const router = useRouter();
  const main = useRef<HTMLElement>(null);
  const here = NAV.find((s) => s.items.some((i) => path.startsWith(i.href)))?.section ?? null;
  const [group, setGroup] = useState<string | null>(null);
  const { t } = useI18n();
  const trouble = useTrouble();
  const [failed, setFailed] = useState<string | null>(null);
  const [menu, setMenu] = useState(false);
  const [counts, setCounts] = useState<Counts | null>(null);

  // A click whose request fails always says so, even on a button that has no message of its own.
  useEffect(() => {
    let timer: ReturnType<typeof setTimeout>;
    const show = (e: PromiseRejectionEvent) => {
      if (!(e.reason instanceof ApiError)) return;
      e.preventDefault();
      setFailed(errorText(e.reason, t));
      clearTimeout(timer);
      timer = setTimeout(() => setFailed(null), 5000);
    };
    window.addEventListener("unhandledrejection", show);
    return () => { clearTimeout(timer); window.removeEventListener("unhandledrejection", show); };
  }, [t]);
  useEffect(() => { setGroup(here); setMenu(false); }, [here, path]);
  useEffect(() => { if (me && can(me, "reports.view")) api<Counts>("/v1/admin/reports/summary").then(setCounts).catch(() => undefined); }, [me, path]);

  // On a phone every table row becomes a small card, so each cell carries its column name.
  useEffect(() => {
    if (loading || !main.current) return;
    const label = () => main.current?.querySelectorAll<HTMLTableElement>("table").forEach((t) => {
      const heads = [...(t.tHead?.rows[0]?.cells ?? [])].map((h) => (h.textContent ?? "").replace(/[↑↓]/g, "").trim());
      for (const b of t.tBodies) for (const r of b.rows) [...r.cells].forEach((c, i) => { if (c.dataset.l !== (heads[i] ?? "")) c.dataset.l = heads[i] ?? ""; });
    });
    label();
    const seen = new MutationObserver(label);
    seen.observe(main.current, { childList: true, subtree: true });
    return () => seen.disconnect();
  }, [loading, me]);

  if (error) return <main className="agent-shell"><Brand /><TryAgain error={error} onRetry={retry} /></main>;
  if (loading || !me) return <main className="agent-shell"><Loading /></main>;

  const daily = DAILY.filter((i) => allowed(me, i.permission));
  const groups = NAV.map((s) => ({ ...s, items: s.items.filter((i) => allowed(me, i.permission)) })).filter((s) => s.items.length > 0);
  // The phone bar holds four daily pages; the others open the "More" list.
  const phoneGroups = daily.length > 4 ? [{ section: "Daily", items: daily.slice(4) }, ...groups] : groups;
  const waiting: Record<string, number> = counts ? { "/admin/approvals": counts.pendingVerification + counts.pendingLeave + counts.pendingPosts, "/admin/mentoring": counts.openQueries } : {};
  const active = (href: string) => (path.startsWith(href) ? "active" : "");
  const signOut = async () => { await logout(); router.replace("/login"); };
  const title = path === "/admin" ? "Today" : [...DAILY, ...NAV.flatMap((s) => s.items)].find((i) => path.startsWith(i.href))?.label ?? "Admin";
  const badge = (href: string) => (waiting[href] ? <span className="count-pill">{waiting[href]}</span> : null);

  return (
    <MeContext.Provider value={me}>
      <div className="admin">
        <nav className="side" aria-label="Admin">
          <div className="brand">SURESHOT <span>MDRT</span></div>
          <Link href="/admin" className={path === "/admin" ? "active" : ""}><Icon name="home" size={19} />Today</Link>
          {daily.map((i) => <Link key={i.href} href={i.href} className={active(i.href)}><Icon name={i.icon} size={19} />{i.label}{badge(i.href)}</Link>)}
          <div className="groups">
            {groups.map((s) => (
              <div key={s.section}>
                <button type="button" className="group" aria-expanded={group === s.section} onClick={() => setGroup(group === s.section ? null : s.section)}>{s.section}</button>
                {group === s.section && s.items.map((i) => <Link key={i.href} href={i.href} className={active(i.href)}><Icon name={i.icon} size={18} />{i.label}</Link>)}
              </div>
            ))}
          </div>
          <button type="button" className="out" onClick={signOut}><Icon name="logout" size={18} />Sign out {me.fullName.split(" ")[0]}</button>
        </nav>

        <header className="phone-top"><strong>{menu ? "All pages" : title}</strong></header>
        <main ref={main} hidden={menu}>
          {trouble && <div className="offline" role="alert"><Icon name="notice" size={18} /><span className="grow">Part of this page did not load. {t("err.server")}</span><button type="button" onClick={() => retryFailed()}>{t("err.retry")}</button></div>}
          {children}
        </main>
        {failed && <div className="toast bad" role="alert">{failed}</div>}
        {menu && (
          <section className="phone-menu">
            {phoneGroups.map((s) => <div key={s.section}><h2>{s.section}</h2><Tiles cols={4} items={s.items.map((i) => ({ href: i.href, icon: i.icon, label: i.label, tone: i.tone }))} /></div>)}
            <button type="button" className="secondary" onClick={signOut}>Sign out</button>
          </section>
        )}
        <nav className="phone-tabs" aria-label="Main pages">
          <Link href="/admin" className={path === "/admin" && !menu ? "active" : ""} onClick={() => setMenu(false)}><Icon name="home" size={22} />Today</Link>
          {daily.slice(0, 4).map((i) => <Link key={i.href} href={i.href} className={menu ? "" : active(i.href)} onClick={() => setMenu(false)}><span className="ib"><Icon name={i.icon} size={22} />{badge(i.href)}</span>{i.label}</Link>)}
          <button type="button" className={menu ? "active" : ""} aria-expanded={menu} onClick={() => setMenu(!menu)}><Icon name="more" size={22} />More</button>
        </nav>
      </div>
    </MeContext.Provider>
  );
}
