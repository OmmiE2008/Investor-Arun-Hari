"use client";

import { useEffect, useState } from "react";
import { useAgent } from "@/components/agent/shell";
import { Icon } from "@/components/icons";
import { canVibrate, isOn, setOn, sound, vibrate } from "@/lib/feedback";
import { fitOn, setFit } from "@/lib/fit";
import { useI18n } from "@/lib/i18n";
import { disablePush, enablePush, PushState, pushState } from "@/lib/push";

/** Switches for this phone: fit to screen, alerts when the app is closed, sound, and vibration. */
export function AlertsCard() {
  const { t } = useI18n();
  const { toast } = useAgent();
  const [push, setPush] = useState<PushState | null>(null);
  const [snd, setSnd] = useState(true);
  const [vib, setVib] = useState(true);
  const [fit, setFitted] = useState(true);
  const [can, setCan] = useState(true);
  const [busy, setBusy] = useState(false);
  useEffect(() => { setSnd(isOn("sound")); setVib(isOn("vibration")); setCan(canVibrate()); setFitted(fitOn()); pushState().then(setPush).catch(() => setPush("unsupported")); }, []);

  async function flip() {
    setBusy(true);
    try {
      const next = push === "on" ? await disablePush() : await enablePush();
      setPush(next);
      if (next === "on") toast(t("dev.push_on"), "notify");
    } catch { toast(t("dev.push_failed"), "error"); } finally { setBusy(false); }
  }
  const help = push === "install" ? t("dev.push_install") : push === "blocked" ? t("dev.push_blocked") : push === "unsupported" ? t("dev.push_unsupported") : t("dev.push_help");
  const row = (icon: string, label: string, sub: string | null, on: boolean, disabled: boolean, change: () => void) => (
    <div className="switch-row"><Icon name={icon} size={22} /><span className="grow"><strong>{label}</strong>{sub && <span className="sub">{sub}</span>}</span>
      <button type="button" role="switch" aria-checked={on} aria-label={label} disabled={disabled} className="toggle" onClick={change}><i /></button></div>
  );
  return (
    <section className="card switches" aria-label={t("dev.title")}>
      {row("phone", t("dev.fit"), null, fit, false, () => { setFit(!fit); setFitted(!fit); })}
      {row("bell", t("dev.push"), help, push === "on", busy || !push || !["on", "off"].includes(push), flip)}
      {row("megaphone", t("dev.sound"), null, snd, false, () => { setOn("sound", !snd); setSnd(!snd); if (!snd) sound("success"); })}
      {row("phone", t("dev.vibration"), can ? null : t("dev.no_vibration"), vib && can, !can, () => { setOn("vibration", !vib); setVib(!vib); if (!vib) vibrate("success"); })}
    </section>
  );
}
