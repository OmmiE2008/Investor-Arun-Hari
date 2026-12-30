"use client";

import Link from "next/link";
import { useState } from "react";
import { fmtDate, Points, Sheet, Skeleton, useAgent, useLoad } from "@/components/agent/shell";
import { Icon, IconSeg } from "@/components/icons";
import { ErrorBox } from "@/components/ui";
import { api } from "@/lib/api";
import { cue } from "@/lib/feedback";
import { useI18n } from "@/lib/i18n";

type Row = { id: string; kind: "Earned" | "Bonus" | "Spent" | "Refund"; points: number; ruleCode?: string; reason: string; at: string };
type Rule = { code: string; points: number; isActive: boolean };
type Rank = { rank: number; name: string; city?: string; points: number; me: boolean };
type Item = { id: string; name: string; description: string; icon: string; cost: number; stock?: number };
type View = Points & { history: Row[]; rules: Rule[]; league?: { weekStart: string; players: number; top: Rank[]; mine?: Rank; toNext?: number }; shop: Item[] };

const RULE: Record<string, [string, string]> = {
  report_on_time: ["check", "/home#report"], targets_hit: ["plan", "/home#report"], streak_week: ["fire", "/more/discipline"], lesson_done: ["book", "/learn"],
  session_attended: ["video", "/more/webinars"], policy_verified: ["policy", "/plan?tab=business&add=1"], badge_earned: ["sparkle", "/more/achievements"],
};

/** Points, level, weekly league and the reward shop. One part shows at a time, so the screen stays short. */
export default function RewardsPage() {
  const { t, locale } = useI18n();
  const { on, toast, refreshPoints } = useAgent();
  const { data, reload } = useLoad<View>(on("points") ? "/v1/points" : null);
  const [tab, setTab] = useState<"shop" | "league" | "earn" | "history">("shop");
  const [picked, setPicked] = useState<Item | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);
  if (!on("points")) return <div className="empty">{t("common.off_module")}</div>;
  if (!data) return <Skeleton h={120} n={3} />;
  const lv = data.level;

  async function redeem(item: Item) {
    setBusy(true); setError(null);
    try {
      await api("/v1/points/redeem", { method: "POST", json: { itemId: item.id } });
      setPicked(null);
      cue("celebrate"); toast(t("pts.redeemed"), null);
      await reload(); refreshPoints();
    } catch (e) { setError(e); reload(); } finally { setBusy(false); }
  }

  return (
    <div className="stack">
      <section className="points-card">
        <div className="row"><span className={`lv ${lv.code}`}><Icon name="trophy" size={26} /></span>
          <span className="grow"><b className="big">{data.balance.toLocaleString("en-IN")}</b><span>{t("pts.to_spend")}</span></span>
          <span className="end"><b>{t(`level.${lv.code}`)}</b><span>{t("pts.week", { n: data.thisWeek })}</span></span></div>
        <div className="bar"><div style={{ width: `${lv.percent}%` }} /></div>
        <span>{lv.nextCode ? t("pts.next_level", { n: (lv.nextFrom! - data.earned).toLocaleString("en-IN"), level: t(`level.${lv.nextCode}`) }) : t("pts.top_level")}</span>
      </section>
      <IconSeg value={tab} onChange={setTab} items={[
        { key: "shop", icon: "sparkle", label: t("pts.shop") }, { key: "league", icon: "trophy", label: t("pts.league") },
        { key: "earn", icon: "plus", label: t("pts.earn") }, { key: "history", icon: "list", label: t("pts.history") }]} />

      {tab === "shop" && (data.shop.length === 0 ? <div className="empty">{t("pts.shop_empty")}</div> : (
        <div className="list">
          {data.shop.map((i) => {
            const short = i.cost - data.balance, out = i.stock === 0;
            return (
              <div key={i.id}>
                <span className="ic purple"><Icon name={i.icon} size={22} /></span>
                <div className="grow"><strong>{i.name}</strong><div className="sub">{i.description}</div>
                  {short > 0 && !out && <div className="bar mini"><div style={{ width: `${Math.round((100 * Math.max(0, data.balance)) / i.cost)}%` }} /></div>}</div>
                {out ? <span className="chip">{t("pts.sold_out")}</span>
                  : short > 0 ? <span className="sub need">{t("pts.more_needed", { n: short.toLocaleString("en-IN") })}</span>
                  : <button type="button" className="small" onClick={() => { setError(null); setPicked(i); }}>{t("pts.get", { n: i.cost })}</button>}
              </div>
            );
          })}
        </div>
      ))}

      {tab === "league" && (!data.league || data.league.top.length === 0 ? <div className="empty">{t("pts.league_empty")}</div> : <>
        <div className="sub">{data.league.mine ? data.league.toNext ? t("pts.league_next", { n: data.league.toNext }) : t("pts.league_first") : t("pts.league_join")}</div>
        <ol className="league">
          {[...data.league.top, ...(data.league.mine && !data.league.top.some((r) => r.me) ? [data.league.mine] : [])].map((r) => (
            <li key={`${r.rank}-${r.name}`} className={r.me ? "me" : ""}><b className={`rank r${r.rank}`}>{r.rank}</b><span className="grow">{r.me ? t("pts.you") : r.name}{r.city && !r.me ? <small> {r.city}</small> : null}</span><b>{r.points}</b></li>
          ))}
        </ol>
        <div className="sub">{t("pts.league_rule")}</div>
      </>)}

      {tab === "earn" && (
        <div className="list">
          {data.rules.filter((r) => r.isActive).map((r) => (
            <Link key={r.code} href={RULE[r.code]?.[1] ?? "/home"} className="list-row"><span className="ic green"><Icon name={RULE[r.code]?.[0] ?? "check"} size={22} /></span><span className="grow">{t(`pts.rule.${r.code}`)}</span><b className="plus">+{r.points}</b></Link>
          ))}
        </div>
      )}

      {tab === "history" && (data.history.length === 0 ? <div className="empty">{t("pts.history_empty")}</div> : (
        <div className="list">
          {data.history.map((h) => (
            <div key={h.id}><div className="grow"><div>{h.kind === "Earned" && h.ruleCode ? t(`pts.rule.${h.ruleCode}`) : h.reason}</div><div className="sub">{fmtDate(h.at, locale)}{h.kind !== "Earned" ? ` · ${t(`pts.kind.${h.kind}`)}` : ""}</div></div>
              <b className={h.points > 0 ? "plus" : "less"}>{h.points > 0 ? "+" : "−"}{Math.abs(h.points)}</b></div>
          ))}
        </div>
      ))}

      {picked && (
        <Sheet title={picked.name} onClose={() => setPicked(null)}>
          <div>{t("pts.confirm", { n: picked.cost, left: (data.balance - picked.cost).toLocaleString("en-IN") })}</div>
          <div className="sub">{t("pts.confirm_help")}</div>
          <ErrorBox error={error} />
          <button type="button" disabled={busy} onClick={() => redeem(picked)}>{t("pts.get", { n: picked.cost })}</button>
        </Sheet>
      )}
    </div>
  );
}
