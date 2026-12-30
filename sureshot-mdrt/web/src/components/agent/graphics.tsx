export type Tint = "green" | "amber" | "red";
export type RingPart = { key: string; label: string; percent: number; band: Tint; icon: string };

/** The score as a watch face: 100 marks, one lit for each point, and a pointer at the score that starts the next colour. */
export function ScoreDial({ score, next, word, label }: { score: number | null; next?: number; word: string; label: string }) {
  const at = (n: number, r: number) => { const a = (n / 100) * 2 * Math.PI - Math.PI / 2; return `${(120 + r * Math.cos(a)).toFixed(2)} ${(120 + r * Math.sin(a)).toFixed(2)}`; };
  return (
    <svg className="score-dial" viewBox="0 0 240 240" role="img" aria-label={`${label}: ${score ?? "–"}. ${word}`}>
      {Array.from({ length: 100 }, (_, i) => <path key={i} d={`M${at(i, i % 25 === 0 ? 92 : 98)}L${at(i, 114)}`} className={score != null && i < score ? "lit" : ""} style={{ ["--i" as string]: i }} />)}
      {next != null && <path className="aim" d={`M${at(next, 91)}L${at(next, 119)}`} />}
      <text x="120" y="116" textAnchor="middle" dominantBaseline="central" className="num">{score ?? "–"}</text>
      <text x="120" y="164" textAnchor="middle" className="word">{word}</text>
    </svg>
  );
}

/** The Sureshot target: one ring per measure, filled by how much of it is done, with the overall score as the bullseye. */
export function Target({ parts, score, label }: { parts: RingPart[]; score: number | null; label: string }) {
  const outer = 60, width = 6.5, gap = 2;
  return (
    <svg className="target" viewBox="0 0 128 128" role="img" aria-label={`${label}: ${score ?? "–"}. ${parts.map((p) => `${p.label} ${p.percent}%`).join(", ")}`}>
      {parts.map((p, i) => {
        const r = outer - i * (width + gap), len = 2 * Math.PI * r;
        return (
          <g key={p.key} transform="rotate(-90 64 64)" fill="none" strokeWidth={width}>
            <circle cx="64" cy="64" r={r} className="track" />
            {p.percent > 0 && <circle cx="64" cy="64" r={r} className={`arc ${p.band}`} strokeLinecap="round" strokeDasharray={`${(len * Math.min(100, p.percent)) / 100} ${len}`} />}
          </g>
        );
      })}
      <text x="64" y="64" textAnchor="middle" dominantBaseline="central" className="num">{score ?? "–"}</text>
    </svg>
  );
}

/** One ring with a value in the middle. */
export function Dial({ percent, text, tint, size = 72 }: { percent: number; text: string; tint?: Tint; size?: number }) {
  const len = 2 * Math.PI * 26;
  return (
    <svg className={`dial ${tint ?? ""}`} viewBox="0 0 64 64" width={size} height={size} role="img" aria-label={text}>
      <g transform="rotate(-90 32 32)" fill="none" strokeWidth="7">
        <circle cx="32" cy="32" r="26" className="track" />
        {percent > 0 && <circle cx="32" cy="32" r="26" className="arc" strokeLinecap="round" strokeDasharray={`${(len * Math.min(100, percent)) / 100} ${len}`} />}
      </g>
      <text x="32" y="32" textAnchor="middle" dominantBaseline="central">{text}</text>
    </svg>
  );
}

/** From new names to closed policies. Bars share one yearly scale, so the drop at each step is the real drop. */
export function Funnel({ steps }: { steps: { icon: string; tone: string; label: string; value: string; yearly: number }[] }) {
  const max = Math.max(1, ...steps.map((s) => s.yearly));
  return (
    <div className="funnel">
      {steps.map((s) => (
        <div key={s.label} className="fstep">
          <div className="grow">
            <div className="ftext"><span>{s.label}</span><b>{s.value}</b></div>
            <div className="ftrack"><i className={s.tone} style={{ width: `${Math.max(3, (100 * s.yearly) / max)}%` }} /></div>
          </div>
        </div>
      ))}
    </div>
  );
}

/** Parts of a whole in one bar, each named with its count underneath. */
export function SplitBar({ items }: { items: { label: string; n: number; tint: Tint }[] }) {
  return (
    <div>
      <div className="splitbar" aria-hidden>{items.filter((i) => i.n > 0).map((i) => <i key={i.label} className={i.tint} style={{ flexGrow: i.n }} />)}</div>
      <div className="splitkey">{items.map((i) => <span key={i.label} className={i.tint}>{i.label}</span>)}</div>
    </div>
  );
}
