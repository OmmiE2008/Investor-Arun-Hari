"use client";

/** Talks to the API through the same-origin proxy. The access token lives only in memory. */

export class ApiError extends Error {
  constructor(public status: number, public code: string, message: string, public details?: unknown) {
    super(message);
  }
}

export type SessionResponse = {
  status: "ok" | "mfa_required";
  accessToken?: string;
  mfaToken?: string;
  nextStep?: NextStep;
};

export type NextStep = "change_password" | "mfa_setup" | "consent" | "profile" | "complete";

let accessToken: string | null = null;
let refreshing: Promise<boolean> | null = null;

export function setSession(s: SessionResponse) {
  if (s.accessToken) accessToken = s.accessToken;
}

export function clearSession() {
  accessToken = null;
}

/** Uses the httpOnly refresh cookie to get a new access token. */
export function refreshSession(): Promise<boolean> {
  refreshing ??= (async () => {
    try {
      const res = await fetch("/api/proxy/v1/auth/refresh", { method: "POST" });
      if (!res.ok) {
        accessToken = null;
        return false;
      }
      setSession(await res.json());
      return true;
    } finally {
      setTimeout(() => (refreshing = null), 0);
    }
  })();
  return refreshing;
}

export async function api<T = unknown>(path: string, init: RequestInit & { json?: unknown } = {}, retry = true): Promise<T> {
  const headers = new Headers(init.headers);
  if (accessToken) headers.set("authorization", `Bearer ${accessToken}`);
  let body = init.body;
  if (init.json !== undefined) {
    headers.set("content-type", "application/json");
    body = JSON.stringify(init.json);
  }
  const res = await fetch(`/api/proxy${path}`, { ...init, headers, body });
  if (res.status === 401 && retry && !path.startsWith("/v1/auth/")) {
    if (await refreshSession()) return api<T>(path, init, false);
  }
  if (!res.ok) {
    const data = await res.json().catch(() => ({}));
    throw new ApiError(res.status, data.code ?? "error", data.message ?? "Something went wrong.", data.details);
  }
  if (res.status === 204 || res.status === 202) return undefined as T;
  const type = res.headers.get("content-type") ?? "";
  return (type.includes("json") ? res.json() : res.text()) as Promise<T>;
}

/** Downloads a file (CSV, Excel, JSON) through the proxy with the session token. */
export async function apiBlob(path: string, retry = true): Promise<Blob> {
  const headers = new Headers();
  if (accessToken) headers.set("authorization", `Bearer ${accessToken}`);
  const res = await fetch(`/api/proxy${path}`, { headers });
  if (res.status === 401 && retry && (await refreshSession())) return apiBlob(path, false);
  if (!res.ok) {
    const data = await res.json().catch(() => ({}));
    throw new ApiError(res.status, data.code ?? "error", data.message ?? "Something went wrong.", data.details);
  }
  return res.blob();
}

export async function logout() {
  await fetch("/api/proxy/v1/auth/logout", { method: "POST" }).catch(() => undefined);
  clearSession();
}

export function routeForStep(step: NextStep | undefined, kind: string | undefined): string {
  switch (step) {
    case "change_password": return "/onboarding/password";
    case "mfa_setup": return "/onboarding/mfa";
    case "consent": return "/onboarding/consent";
    case "profile": return "/onboarding/profile";
    default: return kind === "Staff" ? "/admin" : "/home";
  }
}

export type Me = {
  id: string;
  fullName: string;
  kind: "Agent" | "Staff";
  status: string;
  locale: string;
  mobile?: string;
  email?: string;
  loginId?: string;
  mfaEnabled: boolean;
  nextStep: NextStep;
  permissions: string[];
  roles: string[];
  profile?: { city?: string; state?: string; agencyCode?: string; branch?: string; division?: string; dateOfBirth?: string; yearsAsAgent?: number; completed: boolean };
  cohort?: { id: string; name: string; day1Date?: string; day1Time: string; endDate?: string; timeZone: string; programmeDay?: number };
  enabledFeatures: string[];
};

export const getMe = () => api<Me>("/v1/me");
