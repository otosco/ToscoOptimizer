// Gera os prints do README: serve src/Tosco.App/wwwroot, injeta mock-bridge.js e usa o Edge headless.
// Uso: node docs/screenshots/serve-and-shoot.mjs   (nao faz parte do app)
import http from "node:http";
import fs from "node:fs";
import path from "node:path";
import { spawn } from "node:child_process";
import { fileURLToPath } from "node:url";

const here = path.dirname(fileURLToPath(import.meta.url));
const root = path.resolve(here, "../..");
const www = path.join(root, "src/Tosco.App/wwwroot");
const data = path.join(root, "src/Tosco.App/Data");
const edge = process.env.EDGE || "C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe";
const mime = { ".html": "text/html; charset=utf-8", ".js": "text/javascript; charset=utf-8", ".css": "text/css", ".json": "application/json; charset=utf-8", ".png": "image/png", ".ico": "image/x-icon" };

const server = http.createServer((req, res) => {
  const u = new URL(req.url, "http://x");
  let file;
  if (u.pathname === "/mock-bridge.js") file = path.join(here, "mock-bridge.js");
  else if (u.pathname.startsWith("/__data/")) file = path.join(data, u.pathname.slice(8));
  else file = path.join(www, u.pathname === "/" ? "index.html" : u.pathname);
  if (!fs.existsSync(file) || fs.statSync(file).isDirectory()) { res.writeHead(404); res.end(); return; }
  let body = fs.readFileSync(file);
  if (u.pathname === "/" || u.pathname === "/index.html") body = Buffer.from(body.toString("utf8").replace(/<script[^>]*src="app\.js"/, '<script src="/mock-bridge.js"></script>\n$&'));
  res.writeHead(200, { "content-type": mime[path.extname(file)] || "application/octet-stream", "cache-control": "no-store" });
  res.end(body);
});

const only = process.env.ONLY;
const shots0 = [
  ["dashboard", "pt-BR", 1440, 900], ["catalog", "pt-BR", 1440, 1100], ["filter", "pt-BR", 1440, 1000], ["card", "pt-BR", 1440, 1000],
  ["detail", "pt-BR", 1440, 1000], ["apps", "pt-BR", 1440, 1200], ["analise", "pt-BR", 1440, 1000], ["medicao", "pt-BR", 1440, 1200], ["light", "pt-BR", 1440, 1000],
  ["cache", "pt-BR", 1440, 1000], ["about", "pt-BR", 1440, 1580], ["about", "en", 1440, 1580], ["about", "es", 1440, 1580], ["extractor", "pt-BR", 1440, 1100], ["profiles", "pt-BR", 1440, 1350],
  ["dashboard", "en", 1440, 900], ["card", "en", 1440, 1000], ["filter", "en", 1440, 1000], ["extractor", "en", 1440, 1100], ["apps", "en", 1440, 1200],
  ["dashboard", "es", 1440, 900], ["apps", "es", 1440, 1200]
];
const shots = only ? shots0.filter((x) => x[0] === only) : shots0;
server.listen(0, "127.0.0.1", async () => {
  const port = server.address().port;
  const prof = fs.mkdtempSync(path.join(process.env.TEMP || ".", "edgeshot-"));
  for (const [name, lang, w, h] of shots) {
    const suffix = lang === "pt-BR" ? "" : "." + lang;
    const out = path.join(here, `${name}${suffix}.png`);
    const url = `http://127.0.0.1:${port}/?shot=${name}&lang=${lang}`;
    await new Promise((ok) => spawn(edge, ["--headless=new", "--disable-gpu", "--hide-scrollbars", `--user-data-dir=${prof}`, `--window-size=${w},${h}`, "--virtual-time-budget=9000", `--screenshot=${out}`, url], { stdio: "ignore" }).on("exit", ok));
    console.log(name, lang, fs.existsSync(out) ? "ok" : "FALHOU");
  }
  server.close();
  fs.rmSync(prof, { recursive: true, force: true });
});
