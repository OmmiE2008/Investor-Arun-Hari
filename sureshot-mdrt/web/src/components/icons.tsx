"use client";

import Link from "next/link";

/** One small line-icon set for the whole app (24px grid, stroke only), so every screen reads the same way. */
const P: Record<string, React.ReactNode> = {
  home: <path d="M3 11l9-7 9 7v9a1 1 0 0 1-1 1h-5v-6h-6v6H4a1 1 0 0 1-1-1z" />,
  plan: <><circle cx="12" cy="12" r="8" /><circle cx="12" cy="12" r="4" /><circle cx="12" cy="12" r="0.5" /></>,
  learn: <><path d="M3 6l9-3 9 3-9 3z" /><path d="M7 8v5c0 1.5 2.2 3 5 3s5-1.5 5-3V8" /></>,
  mentor: <path d="M4 5h16v10H9l-5 4z" />,
  more: <><rect x="4" y="4" width="6" height="6" rx="1.5" /><rect x="14" y="4" width="6" height="6" rx="1.5" /><rect x="4" y="14" width="6" height="6" rx="1.5" /><rect x="14" y="14" width="6" height="6" rx="1.5" /></>,
  bell: <><path d="M6 16V11a6 6 0 0 1 12 0v5l2 2H4z" /><path d="M10 20a2 2 0 0 0 4 0" /></>,
  calendar: <><rect x="3" y="5" width="18" height="16" rx="2" /><path d="M3 10h18M8 3v4M16 3v4" /></>,
  leave: <><circle cx="12" cy="12" r="4" /><path d="M12 2v2M12 20v2M4.9 4.9l1.4 1.4M17.7 17.7l1.4 1.4M2 12h2M20 12h2M4.9 19.1l1.4-1.4M17.7 6.3l1.4-1.4" /></>,
  trophy: <><path d="M8 4h8v5a4 4 0 0 1-8 0z" /><path d="M8 6H5a3 3 0 0 0 3 4M16 6h3a3 3 0 0 1-3 4M12 13v4M8 21h8M9 17h6" /></>,
  notice: <><rect x="5" y="4" width="14" height="17" rx="2" /><path d="M9 4V3h6v1M9 10h6M9 14h6M9 18h3" /></>,
  compass: <><circle cx="12" cy="12" r="9" /><path d="M15.5 8.5l-2 5-5 2 2-5z" /></>,
  phone: <path d="M5 4h4l2 5-2.5 1.5a11 11 0 0 0 5 5L15 13l5 2v4a1 1 0 0 1-1 1A16 16 0 0 1 4 5a1 1 0 0 1 1-1z" />,
  userplus: <><circle cx="9" cy="8" r="4" /><path d="M2 21a7 7 0 0 1 14 0M19 8v6M16 11h6" /></>,
  users: <><circle cx="9" cy="8" r="3.5" /><path d="M2 20a7 7 0 0 1 14 0" /><path d="M16 4.5a3.5 3.5 0 0 1 0 7M18 14a6 6 0 0 1 4 6" /></>,
  handshake: <><path d="M2 12l4-4 4 2 3-2 4 1 5 3" /><path d="M6 8l-4 4 6 6 2-2M22 12l-6 6-3-3M10 14l2 2M12 12l3 3" /></>,
  present: <><rect x="3" y="4" width="18" height="12" rx="1" /><path d="M12 16v4M8 20h8M7 12l3-3 3 2 4-4" /></>,
  policy: <><path d="M6 3h9l4 4v14H6z" /><path d="M14 3v5h5M9 14l2 2 4-4" /></>,
  rupee: <path d="M7 4h10M7 8h10M7 4c6 0 6 8 0 8h-1l8 8" />,
  sparkle: <path d="M12 3l1.8 5.2L19 10l-5.2 1.8L12 17l-1.8-5.2L5 10l5.2-1.8zM19 16l.7 2 2 .7-2 .7-.7 2-.7-2-2-.7 2-.7z" />,
  book: <><path d="M4 5a2 2 0 0 1 2-2h13v16H6a2 2 0 0 0-2 2z" /><path d="M4 19V5M8 7h7" /></>,
  library: <><path d="M4 4h4v16H4zM10 4h4v16h-4z" /><path d="M16 5l3.5-1 3 15.5-3.5 1z" /></>,
  chat: <><path d="M4 5h16v10H9l-5 4z" /><path d="M8 9h8M8 12h5" /></>,
  video: <><rect x="3" y="6" width="13" height="12" rx="2" /><path d="M16 10l5-3v10l-5-3z" /></>,
  briefcase: <><rect x="3" y="7" width="18" height="13" rx="2" /><path d="M9 7V5h6v2M3 13h18" /></>,
  check: <><circle cx="12" cy="12" r="9" /><path d="M8 12l3 3 5-6" /></>,
  chart: <><path d="M4 20V4M4 20h16" /><path d="M8 16v-5M12 16V8M16 16v-8M20 16v-3" /></>,
  settings: <><circle cx="12" cy="12" r="3" /><path d="M19.4 15a1.7 1.7 0 0 0 .3 1.8l.1.1a2 2 0 1 1-2.8 2.8l-.1-.1a1.7 1.7 0 0 0-2.9 1.2V21a2 2 0 0 1-4 0v-.1a1.7 1.7 0 0 0-2.9-1.2l-.1.1a2 2 0 1 1-2.8-2.8l.1-.1A1.7 1.7 0 0 0 3 14H3a2 2 0 0 1 0-4h.1a1.7 1.7 0 0 0 1.2-2.9l-.1-.1A2 2 0 1 1 7 4.2l.1.1A1.7 1.7 0 0 0 10 3.1V3a2 2 0 0 1 4 0v.1a1.7 1.7 0 0 0 2.9 1.2l.1-.1A2 2 0 1 1 19.8 7l-.1.1A1.7 1.7 0 0 0 21 10h.1a2 2 0 0 1 0 4z" /></>,
  shield: <path d="M12 3l8 3v6c0 5-3.5 8-8 9-4.5-1-8-4-8-9V6z" />,
  toggle: <><rect x="2" y="7" width="20" height="10" rx="5" /><circle cx="16" cy="12" r="3" /></>,
  globe: <><circle cx="12" cy="12" r="9" /><path d="M3 12h18M12 3a14 14 0 0 1 0 18M12 3a14 14 0 0 0 0 18" /></>,
  list: <><path d="M9 6h11M9 12h11M9 18h11" /><circle cx="4.5" cy="6" r="1" /><circle cx="4.5" cy="12" r="1" /><circle cx="4.5" cy="18" r="1" /></>,
  upload: <><path d="M12 16V4M7 9l5-5 5 5" /><path d="M4 16v4h16v-4" /></>,
  key: <><circle cx="8" cy="15" r="4" /><path d="M11 12l9-9M17 6l3 3M15 8l2 2" /></>,
  inbox: <><path d="M3 13l3-8h12l3 8v6H3z" /><path d="M3 13h5l1 3h6l1-3h5" /></>,
  cohort: <><circle cx="7" cy="9" r="2.5" /><circle cx="17" cy="9" r="2.5" /><circle cx="12" cy="7" r="2.5" /><path d="M2 19a5 5 0 0 1 9-3M22 19a5 5 0 0 0-9-3M7 20a5 5 0 0 1 10 0" /></>,
  megaphone: <><path d="M3 10v4h4l8 5V5L7 10z" /><path d="M18 9a4 4 0 0 1 0 6" /></>,
  logout: <><path d="M15 4h4v16h-4M10 8l-4 4 4 4M6 12h11" /></>,
  plus: <path d="M12 5v14M5 12h14" />,
  minus: <path d="M5 12h14" />,
  fire: <path d="M12 3c1 4 6 6 6 11a6 6 0 0 1-12 0c0-3 2-4 2-7 2 1 3 3 3 5 1-2 1-6 1-9z" />,
  lock: <><rect x="5" y="11" width="14" height="10" rx="2" /><path d="M8 11V8a4 4 0 0 1 8 0v3" /></>,
  arrow: <path d="M9 5l7 7-7 7" />,
  moon: <path d="M20 14a8 8 0 1 1-10-10 7 7 0 0 0 10 10z" />,
  download: <path d="M12 4v11M7 11l5 5 5-5M5 20h14" />,
  tick: <path d="M5 13l4 4L19 7" />,
  back: <path d="M15 5l-7 7 7 7" />,
  dots: <><circle cx="12" cy="5" r="1.2" fill="currentColor" /><circle cx="12" cy="12" r="1.2" fill="currentColor" /><circle cx="12" cy="19" r="1.2" fill="currentColor" /></>,
  close: <path d="M6 6l12 12M18 6L6 18" />,
  mic: <><rect x="9" y="3" width="6" height="11" rx="3" /><path d="M5 11a7 7 0 0 0 14 0M12 18v3" /></>,
  send: <path d="M4 12l16-8-6 16-3-7z" />,
  filter: <path d="M4 6h16M7 12h10M10 18h4" />,
  person: <><circle cx="12" cy="8" r="4" /><path d="M4 21a8 8 0 0 1 16 0" /></>,
};

export function Icon({ name, size = 24 }: { name: string; size?: number }) {
  return (
    <svg viewBox="0 0 24 24" width={size} height={size} fill="none" stroke="currentColor" strokeWidth={1.9} strokeLinecap="round" strokeLinejoin="round" aria-hidden>
      {P[name] ?? P.more}
    </svg>
  );
}

export type Tone = "red" | "blue" | "green" | "amber" | "purple" | "teal" | "gray";
export type TileItem = { key?: string; href?: string; onClick?: () => void; icon: string; label: string; tone?: Tone; badge?: number | string; sub?: string };

/** A grid of big icon tiles: one tap to get anywhere. */
export function Tiles({ items, cols = 3 }: { items: TileItem[]; cols?: number }) {
  return (
    <div className="tiles" style={{ ["--cols" as string]: cols }}>
      {items.map((i) => {
        const body = (
          <>
            <span className={`ic ${i.tone ?? "gray"}`}><Icon name={i.icon} size={22} />{i.badge ? <span className="dot">{i.badge}</span> : null}</span>
            <span className="lb">{i.label}</span>
            {i.sub && <span className="sb">{i.sub}</span>}
          </>
        );
        const k = i.key ?? i.href ?? i.label;
        return i.href ? <Link key={k} href={i.href} className="tile">{body}</Link> : <button key={k} type="button" className="tile" onClick={i.onClick}>{body}</button>;
      })}
    </div>
  );
}

/** Tab switch with an icon above each label, so a screen shows one thing at a time instead of a long scroll. */
export function IconSeg<T extends string>({ items, value, onChange }: { items: { key: T; icon: string; label: string; badge?: number }[]; value: T; onChange: (v: T) => void }) {
  return (
    <div className="iseg" role="tablist">
      {items.map((i) => (
        <button key={i.key} type="button" role="tab" aria-selected={value === i.key} className={value === i.key ? "on" : ""} onClick={() => onChange(i.key)}>
          <span className="ib"><Icon name={i.icon} size={20} />{i.badge ? <span className="dot">{i.badge}</span> : null}</span>{i.label}
        </button>
      ))}
    </div>
  );
}
