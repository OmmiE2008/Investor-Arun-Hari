"use client";

import Link from "next/link";
import { usePathname, useRouter } from "next/navigation";
import { Loading } from "@/components/ui";
import { logout } from "@/lib/api";
import { can, MeContext } from "@/components/admin/context";
import { useSession } from "@/lib/useSession";
import { NAV } from "@/components/admin/nav";
import { Icon } from "@/components/icons";



const allowed = (me: Parameters<typeof can>[0], p: string | string[]) => (Array.isArray(p) ? p.some((x) => can(me, x)) : can(me, p));

export default function AdminLayout({ children }: { children: React.ReactNode }) {
  const { me, loading } = useSession({ require: "staff" });
  const path = usePathname();
  const router = useRouter();
  if (loading || !me) return <main className="agent-shell"><Loading /></main>;

  return (
    <MeContext.Provider value={me}>
      <div className="admin">
        <nav aria-label="Admin">
          <div className="brand">SURESHOT <span>MDRT</span></div>
          <Link href="/admin" className={path === "/admin" ? "active" : ""}><Icon name="home" size={18} />Dashboard</Link>
          {NAV.map((s) => {
            const items = s.items.filter((i) => allowed(me, i.permission));
            if (items.length === 0) return null;
            return (
              <div key={s.section} style={{ display: "contents" }}>
                <div className="nav-section">{s.section}</div>
                {items.map((i) => <Link key={i.href} href={i.href} className={path.startsWith(i.href) ? "active" : ""}><Icon name={i.icon} size={18} />{i.label}</Link>)}
              </div>
            );
          })}
          <div className="nav-section">{me.fullName}</div>
          <a href="#" onClick={async (e) => { e.preventDefault(); await logout(); router.replace("/login"); }}><Icon name="logout" size={18} />Sign out</a>
        </nav>
        <main>{children}</main>
      </div>
    </MeContext.Provider>
  );
}
