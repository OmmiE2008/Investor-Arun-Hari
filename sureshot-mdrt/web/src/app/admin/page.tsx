"use client";

import { useEffect, useState } from "react";
import Link from "next/link";
import { api } from "@/lib/api";
import { can, useAdminMe } from "@/components/admin/context";

type Paged = { total: number };

export default function AdminDashboard() {
  const me = useAdminMe();
  const [stats, setStats] = useState<{ label: string; value: number | string; href?: string }[]>([]);

  useEffect(() => {
    (async () => {
      const out: typeof stats = [];
      if (can(me, "users.view")) {
        for (const status of ["Invited", "Active", "Suspended"]) {
          const r = await api<Paged>(`/v1/admin/agents?status=${status}&pageSize=1`);
          out.push({ label: `${status} agents`, value: r.total, href: "/admin/agents" });
        }
      }
      if (can(me, "users.approve")) {
        const r = await api<unknown[]>("/v1/admin/access-requests?status=Pending");
        out.push({ label: "Pending access requests", value: r.length, href: "/admin/access-requests" });
      }
      if (can(me, "cohorts.view")) {
        const r = await api<unknown[]>("/v1/admin/cohorts");
        out.push({ label: "Cohorts", value: r.length, href: "/admin/cohorts" });
      }
      setStats(out);
    })().catch(() => undefined);
  }, [me]);

  return (
    <>
      <h1>Dashboard</h1>
      <p className="muted">Signed in as {me.fullName} ({me.roles.join(", ")}).</p>
      <div className="kpis">
        {stats.map((s) => (
          <Link key={s.label} href={s.href ?? "#"} className="card kpi" style={{ color: "inherit", textDecoration: "none" }}>
            <div className="muted">{s.label}</div>
            <div className="value">{s.value}</div>
          </Link>
        ))}
      </div>
      <p className="muted">Sprint 1 covers people, cohorts, module switches, languages and the audit log. Assessment and goals arrive in sprint 2.</p>
    </>
  );
}
