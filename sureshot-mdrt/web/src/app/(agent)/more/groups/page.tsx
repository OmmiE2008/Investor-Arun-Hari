"use client";

import Link from "next/link";
import { Skeleton, useAgent, useLoad } from "@/components/agent/shell";
import { useI18n } from "@/lib/i18n";

type Group = { id: string; name: string; description: string; kind: string; hasRoom: boolean; members: number; pinnedMessage?: string };

/** The agent's groups (language, experience, region, achievement...). Groups with a room open A33 Group room. */
export default function GroupsPage() {
  const { t } = useI18n();
  const { on } = useAgent();
  const { data } = useLoad<Group[]>(on("groups") ? "/v1/groups" : null);
  if (!on("groups")) return <div className="empty">{t("common.off_module")}</div>;
  if (!data) return <Skeleton h={70} n={3} />;
  return (
    <div className="stack">
      <h2 style={{ margin: 0 }}>{t("groups.title")}</h2>
      {data.length === 0 && <div className="empty">{t("groups.none")}</div>}
      <div className="list">
        {data.map((g) => {
          const inner = (<><div className="grow"><div style={{ fontWeight: 700 }}>{g.name}</div><div className="sub">{t(`gkind.${g.kind}`)} · {t("groups.members", { n: g.members })}{g.description ? ` · ${g.description}` : ""}</div></div>
            {g.hasRoom ? <span className="chip green">{t("groups.room")}</span> : <span className="chip">{t("groups.no_room")}</span>}</>);
          return g.hasRoom ? <Link key={g.id} href={`/more/groups/${g.id}`} style={{ color: "inherit", textDecoration: "none" }}>{inner}</Link> : <div key={g.id}>{inner}</div>;
        })}
      </div>
      <Link href="/community" className="button secondary">{t("comm.open_feed")}</Link>
    </div>
  );
}
