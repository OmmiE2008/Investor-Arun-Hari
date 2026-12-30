"use client";

import { useCallback, useEffect, useId, useRef, useState, useSyncExternalStore } from "react";
import { api, ApiError, isServerDown } from "./api";

type Failure = { error: unknown; retry: () => Promise<void> };
const failures = new Map<string, Failure>();
const placeholders: string[] = [];
const listeners = new Set<() => void>();
let version = 0;
const changed = () => { version++; listeners.forEach((l) => l()); };
const subscribe = (l: () => void) => { listeners.add(l); return () => { listeners.delete(l); }; };

/** Loads JSON from the API and reloads on demand. A first load that fails is announced to the loading placeholder on the same screen. */
export function useLoad<T>(path: string | null) {
  const id = useId();
  const [data, setData] = useState<T | null>(null);
  const [error, setError] = useState<unknown>(null);
  const [loading, setLoading] = useState(path !== null);
  const latest = useRef(0);
  const reload = useCallback(async () => {
    const mine = ++latest.current;
    if (!path) { setLoading(false); return; }
    try {
      const d = await api<T>(path);
      if (mine !== latest.current) return; // An older answer must never replace a newer one.
      setData(d);
      setError(null);
      if (failures.delete(id)) changed();
    } catch (e) {
      if (mine !== latest.current) return;
      setError(e);
      failures.set(id, { error: e, retry: reload });
      changed();
    } finally {
      if (mine === latest.current) setLoading(false);
    }
  }, [path, id]);
  useEffect(() => {
    reload();
    return () => { latest.current++; if (failures.delete(id)) changed(); };
  }, [reload, id]);
  return { data, error, loading, reload, setData };
}

/** Repeats every load that failed on this screen. */
export const retryFailed = () => Promise.all([...failures.values()].map((f) => f.retry()));

if (typeof window !== "undefined") window.addEventListener("online", () => { retryFailed(); });

/**
 * For a loading placeholder: returns the reason when this screen cannot finish loading, or null while there is still hope.
 * Only the first placeholder on a screen shows the message; the others return "hidden".
 */
export function useStuck(): { error: unknown } | "hidden" | null {
  const id = useId();
  useSyncExternalStore(subscribe, () => version, () => 0);
  const [waited, setWaited] = useState(false);
  useEffect(() => {
    placeholders.push(id);
    const timer = setTimeout(() => setWaited(true), 700);
    return () => { clearTimeout(timer); placeholders.splice(placeholders.indexOf(id), 1); };
  }, [id]);
  if (!waited || failures.size === 0) return null;
  if (placeholders[0] !== id) return "hidden";
  const all = [...failures.values()].map((f) => f.error);
  return { error: all.find(isServerDown) ?? all.find((e) => e instanceof ApiError) ?? all[0] };
}

/** True while a part of this screen could not be loaded because the connection or the server failed, and no placeholder is already saying so. */
export function useTrouble(): boolean {
  useSyncExternalStore(subscribe, () => version, () => 0);
  return placeholders.length === 0 && [...failures.values()].some((f) => isServerDown(f.error));
}
