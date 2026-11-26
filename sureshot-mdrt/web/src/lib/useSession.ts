"use client";

import { useEffect, useState } from "react";
import { useRouter } from "next/navigation";
import { getMe, Me, routeForStep } from "./api";

/**
 * Loads the signed-in user, restoring the session from the refresh cookie after a reload.
 * Sends the user to sign-in, or to the onboarding step they still owe.
 */
export function useSession(options: { require?: "agent" | "staff" | "any"; step?: Me["nextStep"] } = {}) {
  const router = useRouter();
  const [me, setMe] = useState<Me | null>(null);
  const [loading, setLoading] = useState(true);

  const reload = async () => {
    try {
      const m = await getMe();
      setMe(m);
      return m;
    } catch {
      return null;
    }
  };

  useEffect(() => {
    (async () => {
      // A 401 here triggers one cookie refresh inside api(), which restores the session after a reload.
      const m = await reload();
      if (!m) {
        router.replace("/login");
        return;
      }
      const wanted = options.step ?? "complete";
      if (m.nextStep !== wanted) {
        router.replace(routeForStep(m.nextStep, m.kind));
        return;
      }
      if (options.require === "staff" && m.kind !== "Staff") router.replace("/home");
      else if (options.require === "agent" && m.kind !== "Agent") router.replace("/admin");
      else setLoading(false);
    })();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  return { me, loading, reload };
}
