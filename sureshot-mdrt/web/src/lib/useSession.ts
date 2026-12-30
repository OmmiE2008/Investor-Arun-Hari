"use client";

import { useCallback, useEffect, useState } from "react";
import { useRouter } from "next/navigation";
import { ApiError, getMe, isServerDown, Me, routeForStep, SIGNED_OUT } from "./api";

/**
 * Loads the signed-in user, restoring the session from the refresh cookie after a reload.
 * Sends the user to sign-in, or to the onboarding step they still owe.
 * A lost connection is not a sign-out: `error` is set and the screen offers to try again.
 */
export function useSession(options: { require?: "agent" | "staff" | "any"; step?: Me["nextStep"] } = {}) {
  const router = useRouter();
  const { require, step } = options;
  const [me, setMe] = useState<Me | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<unknown>(null);

  const reload = useCallback(async () => {
    try {
      const m = await getMe();
      setMe(m);
      return m;
    } catch {
      return null;
    }
  }, []);

  const start = useCallback(async () => {
    setError(null);
    let m: Me;
    try {
      // A 401 here triggers one cookie refresh inside api(), which restores the session after a reload.
      m = await getMe();
    } catch (e) {
      if (isServerDown(e) || (e instanceof ApiError && e.status === 429)) setError(e);
      else router.replace("/login");
      return;
    }
    setMe(m);
    if (m.nextStep !== (step ?? "complete")) router.replace(routeForStep(m.nextStep, m.kind));
    else if (require === "staff" && m.kind !== "Staff") router.replace("/home");
    else if (require === "agent" && m.kind !== "Agent") router.replace("/admin");
    else setLoading(false);
  }, [router, require, step]);

  useEffect(() => { start(); }, [start]);

  useEffect(() => {
    const out = () => router.replace("/login?ended=1");
    window.addEventListener(SIGNED_OUT, out);
    return () => window.removeEventListener(SIGNED_OUT, out);
  }, [router]);

  // Comes back by itself: when the phone is online again, and every 15 seconds while the server is not answering.
  useEffect(() => {
    if (!error) return;
    window.addEventListener("online", start);
    const timer = setInterval(start, 15_000);
    return () => { window.removeEventListener("online", start); clearInterval(timer); };
  }, [error, start]);

  return { me, loading, reload, error, retry: start };
}
