"use client";

import { useRouter } from "next/navigation";
import { useEffect } from "react";

/** Development-plan notifications link here; the plan lives on the growth screen. */
export default function PlanRedirect() {
  const router = useRouter();
  useEffect(() => { router.replace("/more/growth"); }, [router]);
  return null;
}
