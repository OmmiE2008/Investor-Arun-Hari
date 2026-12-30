"use client";

import { AgentShell, Skeleton } from "@/components/agent/shell";
import { Brand, TryAgain } from "@/components/ui";
import { useSession } from "@/lib/useSession";

export default function AgentLayout({ children }: { children: React.ReactNode }) {
  const { me, loading, error, retry } = useSession({ require: "agent" });
  if (error) return <main className="app" style={{ paddingTop: 24 }}><Brand /><TryAgain error={error} onRetry={retry} /></main>;
  if (loading || !me) return <main className="app" style={{ paddingTop: 24 }}><Skeleton h={120} n={3} /></main>;
  return <AgentShell me={me}>{children}</AgentShell>;
}
