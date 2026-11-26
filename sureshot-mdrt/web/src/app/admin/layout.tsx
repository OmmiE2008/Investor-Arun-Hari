"use client";

import Link from "next/link";
import { usePathname, useRouter } from "next/navigation";
import { Loading } from "@/components/ui";
import { logout } from "@/lib/api";
import { can, MeContext } from "@/components/admin/context";
import { useSession } from "@/lib/useSession";


const NAV: { section: string; items: { href: string; label: string; permission: string }[] }[] = [
  { section: "People", items: [
    { href: "/admin/agents", label: "Agents", permission: "users.view" },
    { href: "/admin/import", label: "Bulk import", permission: "users.create" },
    { href: "/admin/access-requests", label: "Access requests", permission: "users.approve" },
    { href: "/admin/staff", label: "Staff and roles", permission: "roles.manage" },
  ] },
  { section: "Programme", items: [
    { href: "/admin/cohorts", label: "Cohorts", permission: "cohorts.view" },
  ] },
  { section: "Governance", items: [
    { href: "/admin/switches", label: "Module switches", permission: "flags.manage" },
    { href: "/admin/languages", label: "Languages", permission: "translations.manage" },
    { href: "/admin/audit", label: "Audit log", permission: "audit.view" },
  ] },
];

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
          <Link href="/admin" className={path === "/admin" ? "active" : ""}>Dashboard</Link>
          {NAV.map((s) => {
            const items = s.items.filter((i) => can(me, i.permission));
            if (items.length === 0) return null;
            return (
              <div key={s.section} style={{ display: "contents" }}>
                <div className="nav-section">{s.section}</div>
                {items.map((i) => <Link key={i.href} href={i.href} className={path.startsWith(i.href) ? "active" : ""}>{i.label}</Link>)}
              </div>
            );
          })}
          <div className="nav-section">{me.fullName}</div>
          <a href="#" onClick={async (e) => { e.preventDefault(); await logout(); router.replace("/login"); }}>Sign out</a>
        </nav>
        <main>{children}</main>
      </div>
    </MeContext.Provider>
  );
}
