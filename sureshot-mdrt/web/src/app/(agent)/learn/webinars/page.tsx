"use client";

import { useRouter } from "next/navigation";
import { useEffect } from "react";

/** Older notification links point here; the list lives under More. */
export default function WebinarsRedirect() {
  const router = useRouter();
  useEffect(() => { router.replace("/more/webinars"); }, [router]);
  return null;
}
