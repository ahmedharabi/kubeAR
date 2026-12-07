// Mock of the Express backend's GET /api/cluster, for testing K8s AR Explorer without a cluster.
// No dependencies: run with `node server.js` (default port 3000, override with PORT=3001).
// The cluster changes over time so you can watch differential updates in Unity:
// pods are created/deleted, go Pending -> Running, fail, get rescheduled, and a node flaps NotReady.
//
// Control endpoints (for testing error handling):
//   GET /mock/outage?on=1   -> /api/cluster answers 503 until /mock/outage?on=0
//   GET /mock/static?on=1   -> freeze the cluster (no more changes)
//   GET /mock/state         -> current state + settings

const http = require("http");
const { URL } = require("url");

const PORT = Number(process.env.PORT || 3000);
const TICK_MS = Number(process.env.TICK_MS || 7000);

let outage = false;
let frozen = false;
let tick = 0;
let ipCounter = 20;

const nodes = [
  { name: "master", status: "Ready", cpu: "4", memory: "8192Mi" },
  { name: "worker1", status: "Ready", cpu: "2", memory: "2048Mi" },
  { name: "worker2", status: "Ready", cpu: "2", memory: "4096Mi" },
];

const rand = (n) => Math.floor(Math.random() * n);
const suffix = () => Math.random().toString(36).slice(2, 7);
const nextIp = () => `10.42.${rand(3)}.${ipCounter++ % 250}`;

const pods = [
  { name: "coredns-7b98449c4-x2kfq", node: "master", status: "Running", ip: "10.42.0.2" },
  { name: "metrics-server-5985cbc9d7-l8z4m", node: "master", status: "Running", ip: "10.42.0.3" },
  { name: "nginx-6799fc88d8-abc12", node: "worker1", status: "Running", ip: "10.42.1.15" },
  { name: "nginx-6799fc88d8-def34", node: "worker1", status: "Running", ip: "10.42.1.16" },
  { name: "redis-0", node: "worker2", status: "Running", ip: "10.42.2.7" },
  { name: "api-5d8f7c9b6-qq9rt", node: "worker2", status: "Pending", ip: "" },
];

function evolve() {
  if (frozen) return;
  tick++;
  const events = [];
  const workers = nodes.filter((n) => n.status === "Ready").map((n) => n.name);

  // Pending pods start running.
  for (const p of pods)
    if (p.status === "Pending" && p.node && Math.random() < 0.7) {
      p.status = "Running";
      p.ip = p.ip || nextIp();
      events.push(`${p.name} Running`);
    }

  switch (tick % 6) {
    case 1: { // scale up
      const node = workers[rand(workers.length)] || "worker1";
      const p = { name: `web-${suffix()}`, node, status: "Pending", ip: "" };
      pods.push(p);
      events.push(`created ${p.name} on ${node}`);
      break;
    }
    case 2: { // a pod crashes
      const running = pods.filter((p) => p.status === "Running" && !p.name.startsWith("coredns"));
      if (running.length) { const p = running[rand(running.length)]; p.status = "Failed"; events.push(`${p.name} Failed`); }
      break;
    }
    case 3: { // failed pods are deleted, replacement scheduled elsewhere
      for (let i = pods.length - 1; i >= 0; i--)
        if (pods[i].status === "Failed") {
          const old = pods.splice(i, 1)[0];
          const node = workers[rand(workers.length)] || "worker2";
          pods.push({ name: old.name.replace(/-[a-z0-9]{5}$/, "") + "-" + suffix(), node, status: "Pending", ip: "" });
          events.push(`deleted ${old.name}, replacement on ${node}`);
        }
      break;
    }
    case 4: { // node flaps
      const w2 = nodes.find((n) => n.name === "worker2");
      w2.status = w2.status === "Ready" ? "NotReady" : "Ready";
      events.push(`worker2 ${w2.status}`);
      break;
    }
    case 5: { // reschedule (same pod name on another node, like a StatefulSet pod)
      const r = pods.find((p) => p.name === "redis-0");
      if (r) { r.node = r.node === "worker2" ? "worker1" : "worker2"; r.status = "Pending"; r.ip = ""; events.push(`redis-0 -> ${r.node}`); }
      break;
    }
    case 0: { // scale down / add or remove a node occasionally
      const web = pods.findIndex((p) => p.name.startsWith("web-"));
      if (web >= 0) events.push(`deleted ${pods.splice(web, 1)[0].name}`);
      const w3 = nodes.findIndex((n) => n.name === "worker3");
      if (w3 < 0) { nodes.push({ name: "worker3", status: "Ready", cpu: "2", memory: "2048Mi" }); events.push("node worker3 joined"); }
      else if (!pods.some((p) => p.node === "worker3")) { nodes.splice(w3, 1); events.push("node worker3 removed"); }
      break;
    }
  }
  if (events.length) console.log(`[tick ${tick}] ${events.join("; ")}`);
}

setInterval(evolve, TICK_MS);

const server = http.createServer((req, res) => {
  const url = new URL(req.url, `http://localhost:${PORT}`);
  const json = (code, body) => {
    res.writeHead(code, { "Content-Type": "application/json", "Access-Control-Allow-Origin": "*" });
    res.end(JSON.stringify(body, null, 2));
  };

  if (url.pathname === "/api/cluster") {
    if (outage) return json(503, { error: "mock outage" });
    return json(200, { nodes, pods });
  }
  if (url.pathname === "/mock/outage") { outage = url.searchParams.get("on") === "1"; console.log("outage:", outage); return json(200, { outage }); }
  if (url.pathname === "/mock/static") { frozen = url.searchParams.get("on") === "1"; console.log("frozen:", frozen); return json(200, { frozen }); }
  if (url.pathname === "/mock/state") return json(200, { outage, frozen, tick, nodes, pods });
  json(404, { error: "not found" });
});

server.on("error", (e) => {
  if (e.code === "EADDRINUSE") console.error(`Port ${PORT} is in use (is the real backend running?). Use PORT=3001 node server.js`);
  else console.error(e);
  process.exit(1);
});

server.listen(PORT, () => {
  console.log(`Mock K8s backend on http://localhost:${PORT}/api/cluster (changes every ${TICK_MS / 1000}s)`);
});
