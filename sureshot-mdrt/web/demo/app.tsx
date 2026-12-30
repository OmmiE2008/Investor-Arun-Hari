import React, { useState } from "react";
import { createRoot } from "react-dom/client";
import { I18nProvider } from "@/lib/i18n";
import { clearSession } from "@/lib/api";
import { applyFit } from "@/lib/fit";
import { go, Params, usePathname } from "./router";
import { setWho, who } from "./mock";

type Page = [string, React.ComponentType, React.ComponentType<{ children: React.ReactNode }> | null];
const PEOPLE = [["rahul", "Agent: Rahul, orange"], ["priya", "Agent: Priya, green"], ["anita", "Agent: Anita, red"], ["owner", "Admin"]];
const OLD: Record<string, string> = { "/": "/home", "/goals": "/plan", "/calendar": "/more/calendar", "/notifications": "/more/notifications", "/rewards": "/more/rewards", "/report": "/home", "/today": "/home" };

function match(pages: Page[], path: string) {
  const want = path.split("/");
  const fits = pages.filter(([p]) => { const s = p.split("/"); return s.length === want.length && s.every((x, i) => x === want[i] || x.startsWith("[")); }).sort((a, b) => a[0].split("[").length - b[0].split("[").length);
  const hit = fits[0];
  if (!hit) return null;
  return { page: hit, params: Object.fromEntries(hit[0].split("/").map((x, i) => [x.replace(/[[\]]/g, ""), want[i]]).filter((_, i) => hit[0].split("/")[i].startsWith("["))) };
}

function Demo({ pages }: { pages: Page[] }) {
  const at = usePathname(), path = OLD[at] ?? at;
  const [person, setPerson] = useState(who);
  const m = match(pages, path) ?? match(pages, person === "owner" ? "/admin" : "/home")!;
  const [, Screen, Layout] = m.page;
  const pick = (w: string) => { setWho(w); clearSession(); setPerson(w); go.reset(w === "owner" ? "/admin" : "/home"); if (w === "owner") document.documentElement.style.removeProperty("zoom"); else applyFit(); };
  const screen = <Params.Provider value={m.params}><Screen key={path} /></Params.Provider>;
  return (
    <>
      <label className="demo-bar"><span>Demo, sample data</span>
        <select value={person} onChange={(e) => pick(e.target.value)} aria-label="Whose screen to show">{PEOPLE.map(([k, l]) => <option key={k} value={k}>{l}</option>)}</select></label>
      <React.Fragment key={person}><I18nProvider>{Layout ? <Layout>{screen}</Layout> : screen}</I18nProvider></React.Fragment>
    </>
  );
}
export const start = (pages: Page[]) => createRoot(document.getElementById("root")!).render(<Demo pages={pages} />);
