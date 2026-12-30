"use client";
/* Stands in for next/link and next/navigation inside the one-file demo. */
import React, { createContext, useContext, useMemo, useSyncExternalStore } from "react";

let url = "/home";
const past: string[] = [];
const heard = new Set<() => void>();
const tell = () => heard.forEach((f) => f());
const resolve = (to: string) => (to.startsWith("/") ? to : to.startsWith("?") ? url.split("?")[0] + to : `/${to}`);
export const go = {
  push(to: string) { past.push(url); url = resolve(to); window.scrollTo(0, 0); tell(); },
  replace(to: string) { url = resolve(to); tell(); },
  back() { url = past.pop() ?? "/home"; window.scrollTo(0, 0); tell(); },
  reset(to: string) { past.length = 0; url = to; window.scrollTo(0, 0); tell(); },
  refresh() { tell(); }, prefetch() {}, forward() {},
};
export const useUrl = () => useSyncExternalStore((f) => { heard.add(f); return () => heard.delete(f); }, () => url, () => url);
export const Params = createContext<Record<string, string>>({});
export const useRouter = () => go;
export const usePathname = () => useUrl().split(/[?#]/)[0];
export const useSearchParams = () => { const u = useUrl(); return useMemo(() => new URLSearchParams(u.split("?")[1]?.split("#")[0] ?? ""), [u]); };
export const useParams = <T,>() => useContext(Params) as T;

export default function Link({ href, onClick, replace, prefetch: _p, scroll: _s, ...rest }: React.AnchorHTMLAttributes<HTMLAnchorElement> & { href: string; replace?: boolean; prefetch?: boolean; scroll?: boolean }) {
  return <a href={`#${href}`} {...rest} onClick={(e) => { onClick?.(e); if (e.defaultPrevented) return; e.preventDefault(); if (replace) go.replace(href); else go.push(href); }} />;
}
