// Bundles the real screens, the stand-in router and the sample data into one HTML file.
import fs from "node:fs"; import path from "node:path"; import { createRequire } from "node:module"; import { fileURLToPath } from "node:url";
const here = path.dirname(fileURLToPath(import.meta.url)), web = path.dirname(here), require = createRequire(import.meta.url);
const esbuild = require(process.env.ESBUILD ?? "esbuild"), out = process.argv[2] ?? "demo.html", app = path.join(web, "src/app");
const pages = []; const walk = (d) => { for (const f of fs.readdirSync(d, { withFileTypes: true })) { const p = path.join(d, f.name); if (f.isDirectory()) walk(p); else if (f.name === "page.tsx" && !/onboarding|request-access/.test(p) && p !== path.join(app, "page.tsx")) pages.push(p); } }; walk(app);
const route = (p) => "/" + path.relative(app, path.dirname(p)).split(path.sep).filter((s) => !s.startsWith("(")).join("/");
const entry = `import "@fontsource-variable/red-hat-display"; import "@fontsource-variable/red-hat-text"; import "@/app/globals.css"; import "@/app/theme.css"; import "./demo.css"; import "./mock"; import { start } from "./app";
import Agent from "@/app/(agent)/layout"; import Admin from "@/app/admin/layout";
${pages.map((p, i) => `import P${i} from "@/${path.relative(path.join(web, "src"), p)}";`).join("\n")}
start([${pages.map((p, i) => `[${JSON.stringify(route(p))}, P${i}, ${p.includes("(agent)") ? "Agent" : p.includes("/admin/") ? "Admin" : "null"}]`).join(",")}] as never);`;
const r = await esbuild.build({
  stdin: { contents: entry, resolveDir: here, loader: "tsx" }, bundle: true, minify: true, write: false, outdir: "/out", format: "iife", target: "es2020", jsx: "automatic", legalComments: "none",
  define: { "process.env.NODE_ENV": '"production"', "process.env.SURESHOT_API_URL": '""' }, loader: { ".woff2": "dataurl" }, alias: { "next/link": path.join(here, "router.tsx"), "next/navigation": path.join(here, "router.tsx") }, tsconfig: path.join(web, "tsconfig.json"), nodePaths: [path.join(web, "node_modules")], logLevel: "error",
});
const js = r.outputFiles.find((f) => f.path.endsWith(".js")).text.replace(/<\/script/gi, "<\\/script").replace(/<!--/g, "<\\!--"), css = r.outputFiles.find((f) => f.path.endsWith(".css")).text;
fs.writeFileSync(out, `<!DOCTYPE html>
<html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1,viewport-fit=cover">
<title>Sureshot MDRT Demo</title>
<meta name="claude:search" content="Clickable demo of Sureshot MDRT, a daily performance app for insurance agents, with sample data. Log calls, meetings and policies, watch the score dial change colour, plan yearly goals, tick daily tasks and spend points. Switch between three sample agents, or open the admin with approvals, reports and agent lists.">
<meta name="color-scheme" content="light">
<style>${css}</style></head><body><div id="root"></div><script>${js}</script></body></html>`);
console.log(out, Math.round(fs.statSync(out).size / 1024) + " KB", pages.length + " screens");
