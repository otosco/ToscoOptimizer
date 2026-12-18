// Gera o icone do Tosco a partir de docs/assets/logo.svg (e tools/icon/simple.svg para tamanhos pequenos).
// Saidas: src/Tosco.App/Assets/tosco.ico, docs/assets/logo.png, docs/assets/icon_preview.png.
// Uso: node tools/icon/build-icon.mjs   (usa o Edge headless para rasterizar; nada e baixado)
import fs from "node:fs";
import path from "node:path";
import os from "node:os";
import { spawnSync } from "node:child_process";
import { fileURLToPath } from "node:url";

const here = path.dirname(fileURLToPath(import.meta.url));
const root = path.resolve(here, "../..");
const edge = process.env.EDGE || "C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe";
const full = fs.readFileSync(path.join(root, "docs/assets/logo.svg"), "utf8");
const simple = fs.readFileSync(path.join(here, "simple.svg"), "utf8");
const SIZES = [16, 24, 32, 48, 64, 128, 256];

const page = `<!doctype html><meta charset="utf-8"><body><pre id="o"></pre><script>
const SVG={full:${JSON.stringify(full)},simple:${JSON.stringify(simple)}};
const load=(s)=>new Promise((ok)=>{const i=new Image();i.onload=()=>ok(i);i.src="data:image/svg+xml;charset=utf-8,"+encodeURIComponent(s);});
const px=(img,n)=>{const c=document.createElement("canvas");c.width=c.height=n;const x=c.getContext("2d");x.imageSmoothingQuality="high";x.drawImage(img,0,0,n,n);return c;};
(async()=>{
  const f=await load(SVG.full), s=await load(SVG.simple), out={sizes:{}};
  for(const n of ${JSON.stringify(SIZES)}) out.sizes[n]=px(n<=48?s:f,n).toDataURL("image/png").split(",")[1];
  out.logo=px(f,512).toDataURL("image/png").split(",")[1];
  // grade de previa: duas linhas (fundo escuro e claro) com todos os tamanhos
  const W=780,RH=330,c=document.createElement("canvas");c.width=W;c.height=RH*2;const x=c.getContext("2d");x.textBaseline="top";
  [["#0a0c11","#e8ebf3"],["#eef1f6","#1a2233"]].forEach(([bg,col],r)=>{
    const oy=r*RH;x.fillStyle=bg;x.fillRect(0,oy,W,RH);let px0=30;
    for(const n of ${JSON.stringify(SIZES)}){
      x.imageSmoothingQuality="high";x.drawImage(n<=48?s:f,px0,oy+30+(256-n)/2,n,n);
      x.fillStyle=col;x.font="600 13px Segoe UI, sans-serif";x.fillText(n+"px",px0,oy+300);
      px0+=n+22;
    }
  });
  out.preview=c.toDataURL("image/png").split(",")[1];
  document.getElementById("o").textContent="@@"+JSON.stringify(out)+"@@";
})();
</script>`;

const tmp = fs.mkdtempSync(path.join(os.tmpdir(), "toscoicon-"));
const html = path.join(tmp, "p.html");
fs.writeFileSync(html, page);
const r = spawnSync(edge, ["--headless=new", "--disable-gpu", `--user-data-dir=${path.join(tmp, "prof")}`, "--virtual-time-budget=8000", "--dump-dom", "file:///" + html.replace(/\\/g, "/")], { encoding: "utf8", maxBuffer: 256 * 1024 * 1024 });
const m = /@@(\{[\s\S]*\})@@/.exec(r.stdout || "");
if (!m) { console.error("falha ao rasterizar", r.stderr); process.exit(1); }
const out = JSON.parse(m[1].replace(/&quot;/g, '"').replace(/&amp;/g, "&"));

// ICO com quadros PNG
const imgs = SIZES.map((n) => ({ n, buf: Buffer.from(out.sizes[n], "base64") }));
const hdr = Buffer.alloc(6); hdr.writeUInt16LE(0, 0); hdr.writeUInt16LE(1, 2); hdr.writeUInt16LE(imgs.length, 4);
let off = 6 + 16 * imgs.length;
const dir = imgs.map(({ n, buf }) => {
  const e = Buffer.alloc(16);
  e[0] = n >= 256 ? 0 : n; e[1] = n >= 256 ? 0 : n; e[2] = 0; e[3] = 0; e.writeUInt16LE(1, 4); e.writeUInt16LE(32, 6);
  e.writeUInt32LE(buf.length, 8); e.writeUInt32LE(off, 12); off += buf.length; return e;
});
fs.writeFileSync(path.join(root, "src/Tosco.App/Assets/tosco.ico"), Buffer.concat([hdr, ...dir, ...imgs.map((i) => i.buf)]));
fs.writeFileSync(path.join(root, "docs/assets/logo.png"), Buffer.from(out.logo, "base64"));
fs.writeFileSync(path.join(root, "docs/assets/icon_preview.png"), Buffer.from(out.preview, "base64"));
fs.rmSync(tmp, { recursive: true, force: true });
console.log("ok", imgs.map((i) => i.n + ":" + i.buf.length).join(" "));
