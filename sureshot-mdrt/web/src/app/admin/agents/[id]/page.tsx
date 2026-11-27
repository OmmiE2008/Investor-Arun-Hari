"use client";

import { useParams, useRouter } from "next/navigation";
import { Agent360Drawer } from "@/components/admin/agent360";

/** A direct link to one agent (used by alerts and notifications); opens the same Agent 360 view as the lists. */
export default function AgentPage() {
  const { id } = useParams<{ id: string }>();
  const router = useRouter();
  return <Agent360Drawer agentId={id} onClose={() => router.push("/admin/agents")} />;
}
