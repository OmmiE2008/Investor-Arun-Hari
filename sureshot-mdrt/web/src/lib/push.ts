"use client";

import { api } from "./api";

/** Phone alerts that arrive when the app is closed (Web Push). */
export type PushState = "unsupported" | "install" | "blocked" | "off" | "on";

const isIos = () => /iPhone|iPad|iPod/.test(navigator.userAgent) || (navigator.platform === "MacIntel" && navigator.maxTouchPoints > 1);
const installed = () => window.matchMedia("(display-mode: standalone)").matches || (navigator as { standalone?: boolean }).standalone === true;
const bytes = (b64: string) => Uint8Array.from(atob(b64.replace(/-/g, "+").replace(/_/g, "/")), (c) => c.charCodeAt(0));

const registration = async () => {
  const r = await navigator.serviceWorker.getRegistration();
  return r ?? (await navigator.serviceWorker.register("/sw.js"));
};

export async function pushState(): Promise<PushState> {
  if (!("serviceWorker" in navigator) || !("PushManager" in window) || !("Notification" in window)) return isIos() && !installed() ? "install" : "unsupported";
  if (Notification.permission === "denied") return "blocked";
  const sub = await (await navigator.serviceWorker.getRegistration())?.pushManager.getSubscription();
  return sub && Notification.permission === "granted" ? "on" : "off";
}

/** Must be called from a tap: phones only show the permission question then. */
export async function enablePush(): Promise<PushState> {
  if ((await Notification.requestPermission()) !== "granted") return pushState();
  const reg = await registration();
  await navigator.serviceWorker.ready;
  const { publicKey } = await api<{ publicKey: string }>("/v1/me/devices/key");
  const options = { userVisibleOnly: true, applicationServerKey: bytes(publicKey) };
  let sub: PushSubscription;
  try {
    sub = await reg.pushManager.subscribe(options);
  } catch {
    // An old subscription made with another key blocks a new one.
    await (await reg.pushManager.getSubscription())?.unsubscribe();
    sub = await reg.pushManager.subscribe(options);
  }
  await api("/v1/me/devices", { method: "POST", json: { platform: "web", token: JSON.stringify(sub.toJSON()) } });
  return "on";
}

export async function disablePush(): Promise<PushState> {
  if (!("serviceWorker" in navigator)) return "unsupported";
  const sub = await (await navigator.serviceWorker.getRegistration())?.pushManager?.getSubscription();
  if (sub) {
    await api("/v1/me/devices/remove", { method: "POST", json: { token: JSON.stringify(sub.toJSON()) } }).catch(() => undefined);
    await sub.unsubscribe();
  }
  return "off";
}

/** Registers this phone again after sign-in, so alerts follow the person who is signed in. */
export async function renewPush() {
  if ((await pushState()) !== "on") return;
  const sub = await (await registration()).pushManager.getSubscription();
  if (sub) await api("/v1/me/devices", { method: "POST", json: { platform: "web", token: JSON.stringify(sub.toJSON()) } });
}
