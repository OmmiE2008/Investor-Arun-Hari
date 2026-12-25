"use client";

import { useRef, useState } from "react";
import { ErrorBox } from "@/components/ui";
import { Icon } from "@/components/icons";
import { api } from "@/lib/api";
import { useI18n } from "@/lib/i18n";

type Voice = { id: string; transcript: string; extracted: Record<string, number>; status: string; notice: string; extractedNote?: string };
const CODES = ["calls", "prospects", "meetings", "presentations", "followups", "proposals", "policies", "premium"];

// The browser's own speech recognition (Chrome and Android support Indian languages). Nothing is recorded on our servers.
type Recognition = { lang: string; continuous: boolean; interimResults: boolean; start: () => void; stop: () => void;
  onresult: ((e: { results: ArrayLike<ArrayLike<{ transcript: string }> & { isFinal: boolean }> }) => void) | null; onend: (() => void) | null };
const recognizer = (): (new () => Recognition) | null =>
  typeof window === "undefined" ? null : ((window as unknown as Record<string, unknown>).SpeechRecognition ?? (window as unknown as Record<string, unknown>).webkitSpeechRecognition) as (new () => Recognition) | null;

/** Voice reporting: consent, speak, check the transcript, check the figures, confirm. Nothing is submitted without confirmation. */
export default function VoiceReportPage() {
  const { t, locale } = useI18n();
  const [consent, setConsent] = useState(false);
  const [transcript, setTranscript] = useState("");
  const [listening, setListening] = useState(false);
  const [typed, setTyped] = useState(false);
  const [report, setReport] = useState<Voice | null>(null);
  const [values, setValues] = useState<Record<string, string>>({});
  const [done, setDone] = useState(false);
  const [error, setError] = useState<unknown>(null);
  const rec = useRef<Recognition | null>(null);
  const Speech = recognizer();

  const start = () => {
    if (!Speech) return;
    const r = new Speech();
    r.lang = `${locale}-IN`; r.continuous = true; r.interimResults = false;
    r.onresult = (e) => { let s = ""; for (let i = 0; i < e.results.length; i++) s += e.results[i][0].transcript + " "; setTranscript(s.trim()); };
    r.onend = () => setListening(false);
    rec.current = r; r.start(); setListening(true);
  };

  if (done) return <div className="card"><strong>{t("voice.done")}</strong></div>;
  if (report)
    return (
      <div className="stack">
        <div className="alert">{report.notice}</div>
        <div className="bubble me">{report.transcript}</div>
        <strong>{t("voice.check")}</strong>
        <div className="pair">{CODES.map((c) => (
          <label key={c}>
            <span>{t(`act.${c}`) !== `act.${c}` ? t(`act.${c}`) : c}</span>
            <input type="number" min={0} inputMode="decimal" value={values[c] ?? ""} onChange={(e) => setValues({ ...values, [c]: e.target.value })} />
          </label>
        ))}</div>
        <ErrorBox error={error} />
        <div className="row">
          <button onClick={async () => {
            try {
              const json = { values: Object.fromEntries(Object.entries(values).filter(([, v]) => v !== "").map(([k, v]) => [k, Number(v)])), note: report.extractedNote ?? null };
              await api(`/v1/me/voice-reports/${report.id}/confirm`, { method: "POST", json }); setDone(true);
            } catch (e) { setError(e); }
          }}>{t("voice.confirm")}</button>
          <span className="spacer" />
          <button className="secondary" onClick={async () => { await api(`/v1/me/voice-reports/${report.id}/discard`, { method: "POST" }).catch(() => undefined); setReport(null); }}>{t("voice.discard")}</button>
        </div>
      </div>
    );

  return (
    <div className="stack">
      <p className="muted" style={{ margin: 0 }}>{t("voice.intro")}</p>
      <label className="check"><input type="checkbox" checked={consent} onChange={(e) => setConsent(e.target.checked)} /><span>{t("voice.consent")}</span></label>
      {Speech ? (
        <button disabled={!consent} className={`mic ${listening ? "live" : ""}`} onClick={() => (listening ? rec.current?.stop() : start())}><span><Icon name="mic" size={40} /></span>{listening ? t("voice.stop") : t("voice.record")}</button>
      ) : <div className="alert">{t("voice.no_mic")}</div>}
      <label className="stack" style={{ gap: 4 }}>
        <span>{t("voice.transcript")}</span>
        <textarea rows={4} value={transcript} onChange={(e) => { setTranscript(e.target.value); setTyped(true); }} />
      </label>
      <ErrorBox error={error} />
      <button disabled={!consent || !transcript.trim()} onClick={async () => {
        try {
          const v = await api<Voice>("/v1/me/voice-reports", { method: "POST", json: { consent, transcript, locale, transcriptSource: typed || !Speech ? "typed" : "device" } });
          setReport(v); setValues(Object.fromEntries(Object.entries(v.extracted).map(([k, n]) => [k, String(n)]))); setError(null);
        } catch (e) { setError(e); }
      }}>{t("voice.read")}</button>
    </div>
  );
}
