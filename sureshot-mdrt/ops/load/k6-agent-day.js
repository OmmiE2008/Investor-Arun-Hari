// Load test: 150 agents doing a normal day in the 30 minutes before the report cut-off (the busiest time).
// Run against STAGING only:  k6 run -e API=https://api-staging.example.in -e AGENTS=agents.csv ops/load/k6-agent-day.js
// agents.csv has a header "identifier,password" and one test agent per line (create them with the bulk import).
import http from "k6/http";
import { check, sleep } from "k6";
import { SharedArray } from "k6/data";
import papaparse from "https://jslib.k6.io/papaparse/5.1.1/index.js";

const API = __ENV.API;
const agents = new SharedArray("agents", () => papaparse.parse(open(__ENV.AGENTS || "agents.csv"), { header: true }).data.filter((a) => a.identifier));

export const options = {
  scenarios: {
    cutoff_rush: { executor: "ramping-vus", startVUs: 0, stages: [{ duration: "5m", target: 150 }, { duration: "20m", target: 150 }, { duration: "5m", target: 0 }] },
  },
  thresholds: {
    http_req_failed: ["rate<0.01"],
    "http_req_duration{name:report}": ["p(95)<800"],
    "http_req_duration{name:today}": ["p(95)<600"],
    http_req_duration: ["p(95)<1500"],
  },
};

const json = (token) => ({ headers: { "content-type": "application/json", authorization: `Bearer ${token}` } });

export function setup() {
  if (!API) throw new Error("Set -e API=https://api-staging...");
}

export default function () {
  const a = agents[(__VU - 1) % agents.length];
  const login = http.post(`${API}/v1/auth/login`, JSON.stringify({ identifier: a.identifier, password: a.password, deviceName: "k6" }), { headers: { "content-type": "application/json" }, tags: { name: "login" } });
  if (!check(login, { "signed in": (r) => r.status === 200 })) return sleep(5);
  const token = login.json("accessToken");

  for (let i = 0; i < 5; i++) {
    const today = http.get(`${API}/v1/today`, { ...json(token), tags: { name: "today" } });
    check(today, { "today ok": (r) => r.status === 200 });
    http.get(`${API}/v1/notifications`, { ...json(token), tags: { name: "notifications" } });
    http.get(`${API}/v1/academy/courses`, { ...json(token), tags: { name: "courses" } });
    const date = today.status === 200 ? today.json("today") : null;
    if (date) {
      const values = { calls: 10 + i, prospects: 4, meetings: 2, presentations: 1, policies: i % 3 === 0 ? 1 : 0, premium: 0 };
      const r = http.put(`${API}/v1/daily/report`, JSON.stringify({ date, values }), { ...json(token), tags: { name: "report" } });
      check(r, { "report saved": (x) => x.status === 200 || x.status === 409 || x.status === 422 });
    }
    sleep(20 + Math.random() * 40);
  }
}
