"use client";

import { FormEvent, useEffect, useState } from "react";
import { useRouter } from "next/navigation";
import QRCode from "qrcode";
import { Brand, ErrorBox, Loading, TryAgain } from "@/components/ui";
import { api, routeForStep, SessionResponse, setSession } from "@/lib/api";
import { useSession } from "@/lib/useSession";

/** Staff with approve or configure rights must set up an authenticator app (English only: staff screen). */
export default function MfaSetupPage() {
  const router = useRouter();
  const { me, loading, error: down, retry } = useSession({ step: "mfa_setup" });
  const [setup, setSetup] = useState<{ secret: string; otpAuthUri: string } | null>(null);
  const [qr, setQr] = useState<string | null>(null);
  const [code, setCode] = useState("");
  const [error, setError] = useState<unknown>(null);

  useEffect(() => {
    if (loading) return;
    api<{ secret: string; otpAuthUri: string }>("/v1/auth/mfa/setup", { method: "POST" })
      .then(async (s) => {
        setSetup(s);
        setQr(await QRCode.toDataURL(s.otpAuthUri, { margin: 1, width: 220 }));
      })
      .catch(setError);
  }, [loading]);

  async function submit(e: FormEvent) {
    e.preventDefault();
    setError(null);
    try {
      const s = await api<SessionResponse>("/v1/auth/mfa/enable", { method: "POST", json: { code } });
      setSession(s);
      router.replace(routeForStep(s.nextStep, me?.kind));
    } catch (err) {
      setError(err);
    }
  }

  if (down) return <main className="agent-shell"><Brand /><TryAgain error={down} onRetry={retry} /></main>;
  if (loading) return <main className="agent-shell"><Loading /></main>;
  return (
    <main className="agent-shell">
      <Brand />
      <h1>Set up your authenticator</h1>
      <p className="muted">Your role can approve, configure or export, so every sign-in needs a code from an authenticator app such as Google Authenticator or Microsoft Authenticator.</p>
      <ErrorBox error={error} />
      {setup && (
        <form className="stack" onSubmit={submit}>
          <ol>
            <li>Open your authenticator app and add an account.</li>
            <li>Scan this code, or type the key below.</li>
          </ol>
          {qr && <img src={qr} alt="Authenticator QR code" width={220} height={220} />}
          <code className="secret">{setup.secret}</code>
          <label>6-digit code from the app<input inputMode="numeric" autoComplete="one-time-code" required value={code} onChange={(e) => setCode(e.target.value)} /></label>
          <button>Turn on and continue</button>
        </form>
      )}
    </main>
  );
}
