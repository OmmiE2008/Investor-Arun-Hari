"use client";

import { AgentShell, Skeleton } from "@/components/agent/shell";
import { useSession } from "@/lib/useSession";

export default function AgentLayout({ children }: { children: React.ReactNode }) {
  const { me, loading } = useSession({ require: "agent" });
  if (loading || !me) return <main className="app" style={{ paddingTop: 24 }}><Skeleton h={120} n={3} /></main>;
  return <AgentShell me={me}>{children}</AgentShell>;
}
