"use client";

import { useRef, useState } from "react";
import { ErrorBox } from "@/components/ui";
import { openFile, uploadFile, UploadedFile } from "@/lib/api";
import { useI18n } from "@/lib/i18n";

/** Picks and uploads attachments for a purpose (query, post, evidence). Shows a privacy reminder before the picker. */
export function Attach({ purpose, files, onChange, max = 3, accept = "image/*,application/pdf" }:
  { purpose: string; files: UploadedFile[]; onChange: (f: UploadedFile[]) => void; max?: number; accept?: string }) {
  const { t } = useI18n();
  const input = useRef<HTMLInputElement>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);
  return (
    <div className="stack" style={{ gap: 6 }}>
      <div className="row" style={{ flexWrap: "wrap", gap: 6 }}>
        {files.map((f) => (
          <span key={f.id} className="chip">📎 {f.fileName}
            <button className="secondary small" style={{ minHeight: 0, padding: "0 6px", marginLeft: 4 }} aria-label={t("files.remove")} onClick={() => onChange(files.filter((x) => x.id !== f.id))}>×</button>
          </span>
        ))}
        {files.length < max && (
          <button type="button" className="secondary small" disabled={busy} onClick={() => input.current?.click()}>{busy ? t("files.uploading") : `📎 ${t("files.attach")}`}</button>
        )}
      </div>
      <div className="muted" style={{ fontSize: "0.75rem" }}>{t("files.privacy")}</div>
      <input ref={input} type="file" accept={accept} hidden onChange={async (e) => {
        const f = e.target.files?.[0];
        e.target.value = "";
        if (!f) return;
        setBusy(true); setError(null);
        try { onChange([...files, await uploadFile(f, purpose)]); } catch (err) { setError(err); } finally { setBusy(false); }
      }} />
      <ErrorBox error={error} />
    </div>
  );
}

/** Buttons that open private attachments by id. */
export function FileLinks({ ids }: { ids?: (string | null | undefined)[] }) {
  const { t } = useI18n();
  const list = (ids ?? []).filter(Boolean) as string[];
  if (list.length === 0) return null;
  return (
    <div className="row" style={{ flexWrap: "wrap", gap: 6 }}>
      {list.map((id, i) => <button key={id} type="button" className="secondary small" onClick={() => openFile(id).catch(() => undefined)}>📎 {t("files.open")} {list.length > 1 ? i + 1 : ""}</button>)}
    </div>
  );
}
