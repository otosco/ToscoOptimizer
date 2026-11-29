// Gera docs/bios/bios_items.{lang}.json e BIOS_Reference.{lang}.pdf a partir de tools/bios/src/*.txt.
// Uso: node tools/bios/build_bios.js [--no-pdf]   (PDF via Edge headless --print-to-pdf)
const fs = require("fs"), path = require("path"), cp = require("child_process"), os = require("os");
const root = path.join(__dirname, "..", "..");
const srcDir = path.join(__dirname, "src");
const outDir = path.join(root, "docs", "bios");
const LANGS = ["pt-BR", "en", "es"];
const SHORT = { "pt-BR": "P", en: "E", es: "S" };

const CATS = ["cpu", "memoria", "pcie", "energia", "armazenamento", "usb", "rede", "audio", "seguranca", "virtualizacao", "boot", "overclock", "termico", "igpu", "legado", "diversos"];
const CAT_NAME = {
  cpu: ["CPU", "CPU", "CPU"], memoria: ["Memória / RAM", "Memory / RAM", "Memoria / RAM"], pcie: ["PCIe / GPU", "PCIe / GPU", "PCIe / GPU"],
  energia: ["Energia / C-states", "Power / C-states", "Energía / C-states"], armazenamento: ["Armazenamento (NVMe/SATA)", "Storage (NVMe/SATA)", "Almacenamiento (NVMe/SATA)"],
  usb: ["USB", "USB", "USB"], rede: ["Rede / Wi-Fi / LAN", "Network / Wi-Fi / LAN", "Red / Wi-Fi / LAN"], audio: ["Áudio", "Audio", "Audio"],
  seguranca: ["Segurança (TPM / Secure Boot)", "Security (TPM / Secure Boot)", "Seguridad (TPM / Secure Boot)"], virtualizacao: ["Virtualização", "Virtualization", "Virtualización"],
  boot: ["Boot", "Boot", "Arranque (Boot)"], overclock: ["Overclock / Tensões", "Overclock / Voltages", "Overclock / Voltajes"], termico: ["Ventoinhas / Térmico", "Fans / Thermal", "Ventiladores / Térmico"],
  igpu: ["GPU integrada (iGPU)", "Integrated GPU (iGPU)", "GPU integrada (iGPU)"], legado: ["Legado", "Legacy", "Legado"], diversos: ["Diversos", "Miscellaneous", "Varios"]
};
const CLS = ["ganho_comprovado", "marginal", "placebo", "risco"];
const CLS_CODE = { G: "ganho_comprovado", M: "marginal", P: "placebo", R: "risco" };
const RISK_CODE = { b: "baixo", m: "medio", a: "alto" };
const VALS = {
  on: ["Ativado", "Enabled", "Activado"], off: ["Desativado", "Disabled", "Desactivado"], auto: ["Auto", "Auto", "Auto"],
  keep: ["Manter o padrão (não mexer)", "Keep default (leave alone)", "Mantener el valor por defecto (no tocar)"],
  tune: ["Ajuste manual (só quem sabe; senão Auto)", "Manual tuning (experts only; otherwise Auto)", "Ajuste manual (solo expertos; si no, Auto)"],
  info: ["Não se aplica (informativo)", "Not applicable (informational)", "No aplica (informativo)"],
  varies: ["Varia conforme a placa", "Varies by board", "Varía según la placa"], na: ["Não se aplica", "Not applicable", "No aplica"]
};
const CLS_LABEL = {
  ganho_comprovado: ["Ganho comprovado", "Proven gain", "Ganancia comprobada"], marginal: ["Marginal", "Marginal", "Marginal"],
  placebo: ["Placebo", "Placebo", "Placebo"], risco: ["Risco", "Risk", "Riesgo"]
};
const RISK_LABEL = { baixo: ["Baixo", "Low", "Bajo"], medio: ["Médio", "Medium", "Medio"], alto: ["Alto", "High", "Alto"] };
const CLS_DESC = {
  ganho_comprovado: ["Efeito mensurável em testes independentes de jogos ou latência.", "Measurable effect in independent game or latency tests.", "Efecto medible en pruebas independientes de juegos o latencia."],
  marginal: ["Efeito pequeno, dependente de hardware/jogo ou difícil de medir.", "Small effect, depends on hardware/game or hard to measure.", "Efecto pequeño, depende del hardware/juego o difícil de medir."],
  placebo: ["Sem efeito mensurável em FPS ou latência de jogos.", "No measurable effect on game FPS or latency.", "Sin efecto medible en FPS ni latencia de juegos."],
  risco: ["Pode dar instabilidade, dano ou bloquear anti-cheat/boot; só com conhecimento.", "May cause instability, damage or block anti-cheat/boot; only with knowledge.", "Puede causar inestabilidad, daño o bloquear anti-cheat/arranque; solo con conocimiento."]
};
const UI = {
  "pt-BR": {
    title: "Referência de Ajustes de BIOS/UEFI", sub: "Guia de conhecimento do Tosco: o que cada opção faz, o que não faz e se vale a pena em jogos",
    warnTitle: "Aviso importante", warn: [
      "Alterar a BIOS/UEFI pode deixar o computador sem funcionar ou instável. Faça isso por sua conta e risco.",
      "Atualize a BIOS somente com no-break (UPS) ou energia estável: uma queda de energia durante a gravação pode inutilizar a placa-mãe.",
      "Antes de mexer, anote (ou fotografe) os valores atuais de cada opção que for alterar.",
      "Para voltar ao estado seguro use Load Optimized Defaults (Carregar Padrões Otimizados) e, em último caso, o jumper/botão Clear CMOS.",
      "O Vanguard (Valorant) no Windows 11 exige TPM 2.0 e Secure Boot ligados; não desative essas opções se joga com anti-cheat.",
      "Os nomes e a posição das opções variam por fabricante e versão de BIOS. Este material é informativo; o Tosco nunca escreve na BIOS."],
    toc: "Sumário por categoria", summary: "Tabela-resumo", detail: "Lista detalhada", total: "itens", legend: "Classificação (efeito em jogos/latência)",
    riskLegend: "Risco", h: { item: "Opção", cat: "Categoria", cls: "Classificação", risk: "Risco", rec: "Recomendado (competitivo)" },
    f: { alias: "Também aparece como", faz: "O que faz", nao: "O que NÃO faz", efeito: "Efeito em jogos/latência", quando: "Quando usar", rec: "Valor recomendado (competitivo)", def: "Valor padrão comum", risk: "Risco", ac: "Anti-cheat: pode afetar Vanguard/FACEIT", cls: "Classificação" },
    honest: "Resumo honesto: a maioria das opções de BIOS é marginal ou placebo para jogos. Os ganhos reais costumam vir de XMP/EXPO, Resizable BAR, BIOS atualizada e, com cautela, PBO/Curve Optimizer e timings de memória.",
    counts: "Distribuição por classificação", date: "Gerado pelo Tosco"
  },
  en: {
    title: "BIOS/UEFI Settings Reference", sub: "Tosco knowledge guide: what each option does, what it does not, and whether it matters for gaming",
    warnTitle: "Important notice", warn: [
      "Changing BIOS/UEFI settings can leave the computer unusable or unstable. You do it at your own risk.",
      "Update the BIOS only with a UPS or stable power: a power loss while flashing can brick the motherboard.",
      "Before changing anything, write down (or photograph) the current value of every option you will touch.",
      "To return to a safe state use Load Optimized Defaults and, as a last resort, the Clear CMOS jumper/button.",
      "Vanguard (Valorant) on Windows 11 requires TPM 2.0 and Secure Boot on; do not turn those off if you play with anti-cheat.",
      "Option names and locations vary by vendor and BIOS version. This material is informational; Tosco never writes to the BIOS."],
    toc: "Contents by category", summary: "Summary table", detail: "Detailed list", total: "items", legend: "Classification (effect on games/latency)",
    riskLegend: "Risk", h: { item: "Option", cat: "Category", cls: "Classification", risk: "Risk", rec: "Recommended (competitive)" },
    f: { alias: "Also called", faz: "What it does", nao: "What it does NOT do", efeito: "Effect on games/latency", quando: "When to use", rec: "Recommended value (competitive)", def: "Common default", risk: "Risk", ac: "Anti-cheat: may affect Vanguard/FACEIT", cls: "Classification" },
    honest: "Honest summary: most BIOS options are marginal or placebo for gaming. Real gains usually come from XMP/EXPO, Resizable BAR, an updated BIOS and, with caution, PBO/Curve Optimizer and memory timings.",
    counts: "Distribution by classification", date: "Generated by Tosco"
  },
  es: {
    title: "Referencia de Ajustes de BIOS/UEFI", sub: "Guía de conocimiento de Tosco: qué hace cada opción, qué no hace y si vale la pena en juegos",
    warnTitle: "Aviso importante", warn: [
      "Cambiar la BIOS/UEFI puede dejar el equipo inutilizable o inestable. Lo hace bajo su propio riesgo.",
      "Actualice la BIOS solo con UPS o energía estable: un corte durante la grabación puede inutilizar la placa base.",
      "Antes de tocar nada, anote (o fotografíe) el valor actual de cada opción que vaya a cambiar.",
      "Para volver a un estado seguro use Load Optimized Defaults y, como último recurso, el jumper/botón Clear CMOS.",
      "Vanguard (Valorant) en Windows 11 exige TPM 2.0 y Secure Boot activados; no los desactive si juega con anti-cheat.",
      "Los nombres y la ubicación de las opciones varían según el fabricante y la versión de BIOS. Este material es informativo; Tosco nunca escribe en la BIOS."],
    toc: "Índice por categoría", summary: "Tabla resumen", detail: "Lista detallada", total: "elementos", legend: "Clasificación (efecto en juegos/latencia)",
    riskLegend: "Riesgo", h: { item: "Opción", cat: "Categoría", cls: "Clasificación", risk: "Riesgo", rec: "Recomendado (competitivo)" },
    f: { alias: "También aparece como", faz: "Qué hace", nao: "Qué NO hace", efeito: "Efecto en juegos/latencia", quando: "Cuándo usar", rec: "Valor recomendado (competitivo)", def: "Valor por defecto común", risk: "Riesgo", ac: "Anti-cheat: puede afectar a Vanguard/FACEIT", cls: "Clasificación" },
    honest: "Resumen honesto: la mayoría de las opciones de BIOS son marginales o placebo para juegos. Las ganancias reales suelen venir de XMP/EXPO, Resizable BAR, BIOS actualizada y, con cautela, PBO/Curve Optimizer y timings de memoria.",
    counts: "Distribución por clasificación", date: "Generado por Tosco"
  }
};

function parse() {
  const items = [];
  for (const cat of CATS) {
    const f = path.join(srcDir, cat + ".txt");
    if (!fs.existsSync(f)) throw new Error("falta " + f);
    const blocks = fs.readFileSync(f, "utf8").replace(/\r/g, "").split(/\n(?=@)/).map((b) => b.trim()).filter((b) => b && !b.startsWith("#"));
    for (const b of blocks) {
      const lines = b.split("\n");
      const hd = lines[0].slice(1).split("|").map((x) => x.trim());
      if (hd.length !== 6) throw new Error(`${cat}: cabeçalho inválido: ${lines[0]}`);
      const [id, cls, risk, rec, def, ac] = hd;
      const it = { id, categoria: cat, classificacao: CLS_CODE[cls], risco: RISK_CODE[risk], rec, def, anticheat: ac === "1", txt: {} };
      for (const l of lines.slice(1)) {
        const m = /^([NAPES]):\s*(.*)$/.exec(l);
        if (!m) throw new Error(`${id}: linha inválida: ${l}`);
        if (m[1] === "N") it.nome = m[2];
        else if (m[1] === "A") it.aliases = m[2].split(";").map((x) => x.trim()).filter(Boolean);
        else {
          const parts = m[2].split("||").map((x) => x.trim());
          if (parts.length !== 4 || parts.some((x) => !x)) throw new Error(`${id}: ${m[1]} precisa de 4 campos`);
          const lang = Object.keys(SHORT).find((k) => SHORT[k] === m[1]);
          it.txt[lang] = { faz: parts[0], nao_faz: parts[1], efeito: parts[2], quando: parts[3] };
        }
      }
      if (!it.nome || !it.aliases || LANGS.some((l) => !it.txt[l])) throw new Error(`${id}: campos faltando`);
      if (!it.classificacao || !it.risco || !VALS[rec] || !VALS[def]) throw new Error(`${id}: códigos inválidos`);
      items.push(it);
    }
  }
  const ids = new Set();
  for (const i of items) { if (ids.has(i.id)) throw new Error("id duplicado " + i.id); ids.add(i.id); }
  const nomes = new Set();
  for (const i of items) { const n = i.nome.toLowerCase(); if (nomes.has(n)) throw new Error("nome duplicado " + i.nome); nomes.add(n); }
  return items;
}

const esc = (s) => String(s).replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;").replace(/"/g, "&quot;");

function localized(items, lang) {
  const li = LANGS.indexOf(lang);
  const cont = {};
  for (const c of CLS) cont[c] = items.filter((i) => i.classificacao === c).length;
  return {
    idioma: lang, total: items.length, contagem: cont,
    categorias: CATS.map((c) => ({ id: c, nome: CAT_NAME[c][li], total: items.filter((i) => i.categoria === c).length })),
    itens: items.map((i) => ({
      id: i.id, categoria: i.categoria, nome: i.nome, aliases: i.aliases, classificacao: i.classificacao, risco: i.risco,
      recomendado: VALS[i.rec][li], padrao: VALS[i.def][li], anticheat: i.anticheat, ...i.txt[lang]
    }))
  };
}

function html(d, lang) {
  const u = UI[lang], li = LANGS.indexOf(lang);
  const catName = Object.fromEntries(d.categorias.map((c) => [c.id, c.nome]));
  const row = (i) => `<tr><td><a href="#${i.id}">${esc(i.nome)}</a></td><td>${esc(catName[i.categoria])}</td><td class="c-${i.classificacao}">${esc(CLS_LABEL[i.classificacao][li])}</td><td>${esc(RISK_LABEL[i.risco][li])}</td><td>${esc(i.recomendado)}</td></tr>`;
  let out = `<!doctype html><html lang="${lang}"><head><meta charset="utf-8"><title>${esc(u.title)}</title><style>
@page{size:A4;margin:14mm 12mm 14mm 12mm}
*{box-sizing:border-box}body{font:9.2pt/1.35 "Segoe UI",Arial,sans-serif;color:#1a1d24;margin:0}
h1{font-size:26pt;margin:0 0 6pt}h2{font-size:14pt;border-bottom:2px solid #2f6fed;padding-bottom:3pt;margin:16pt 0 8pt;break-after:avoid}
h3{font-size:10.5pt;margin:0 0 3pt}.cover{height:255mm;display:flex;flex-direction:column;justify-content:center;page-break-after:always}
.cover .sub{font-size:12pt;color:#4b5565;margin-bottom:24pt}.cover .big{font-size:40pt;font-weight:700;color:#2f6fed}
.warn{border:2px solid #c0392b;background:#fdecea;padding:9pt 12pt;border-radius:6pt;margin:10pt 0}.warn li{margin:3pt 0}
table{width:100%;border-collapse:collapse;font-size:8pt}th,td{border:1px solid #d0d5dd;padding:2.5pt 4pt;text-align:left;vertical-align:top}th{background:#eef2f9}
tr{break-inside:avoid}a{color:inherit;text-decoration:none}
.c-ganho_comprovado{color:#0a7a3d;font-weight:600}.c-marginal{color:#8a6d00}.c-placebo{color:#5b6472}.c-risco{color:#b3261e;font-weight:600}
.item{border:1px solid #d0d5dd;border-radius:5pt;padding:6pt 8pt;margin:0 0 6pt;break-inside:avoid}
.item .al{color:#5b6472;font-size:8pt;margin-bottom:3pt}.item p{margin:2pt 0}.tags span{display:inline-block;border:1px solid #d0d5dd;border-radius:9pt;padding:0 6pt;margin-right:4pt;font-size:7.8pt}
.tags .ac{border-color:#c0392b;color:#c0392b}.pb{page-break-before:always}ul.toc{columns:2;margin:0;padding-left:14pt}
</style></head><body>
<section class="cover"><div class="big">TOSCO</div><h1>${esc(u.title)}</h1><div class="sub">${esc(u.sub)}</div>
<div><strong>${d.total}</strong> ${esc(u.total)} &middot; ${CATS.length} ${esc(u.h.cat.toLowerCase())}</div></section>
<h2 style="margin-top:0">${esc(u.warnTitle)}</h2><div class="warn"><ul>${u.warn.map((w) => `<li>${esc(w)}</li>`).join("")}</ul></div>
<p>${esc(u.honest)}</p>
<h2>${esc(u.legend)}</h2><table><tr><th>${esc(u.h.cls)}</th><th></th><th>${esc(u.counts)}</th></tr>${CLS.map((c) => `<tr><td class="c-${c}">${esc(CLS_LABEL[c][li])}</td><td>${esc(CLS_DESC[c][li])}</td><td>${d.contagem[c]}</td></tr>`).join("")}</table>
<h2 class="pb">${esc(u.toc)}</h2><ul class="toc">${d.categorias.map((c) => `<li>${esc(c.nome)} (${c.total})</li>`).join("")}</ul>
<h2>${esc(u.summary)}</h2><table><tr><th>${esc(u.h.item)}</th><th>${esc(u.h.cat)}</th><th>${esc(u.h.cls)}</th><th>${esc(u.h.risk)}</th><th>${esc(u.h.rec)}</th></tr>${d.itens.map(row).join("")}</table>
<h2 class="pb">${esc(u.detail)}</h2>`;
  for (const c of d.categorias) {
    out += `<h2>${esc(c.nome)} (${c.total})</h2>`;
    for (const i of d.itens.filter((x) => x.categoria === c.id)) {
      out += `<div class="item" id="${i.id}"><h3>${esc(i.nome)}</h3><div class="al">${esc(u.f.alias)}: ${esc(i.aliases.join(" / "))}</div>
<div class="tags"><span class="c-${i.classificacao}">${esc(u.f.cls)}: ${esc(CLS_LABEL[i.classificacao][li])}</span><span>${esc(u.f.risk)}: ${esc(RISK_LABEL[i.risco][li])}</span>${i.anticheat ? `<span class="ac">${esc(u.f.ac)}</span>` : ""}</div>
<p><b>${esc(u.f.faz)}:</b> ${esc(i.faz)}</p><p><b>${esc(u.f.nao)}:</b> ${esc(i.nao_faz)}</p><p><b>${esc(u.f.efeito)}:</b> ${esc(i.efeito)}</p>
<p><b>${esc(u.f.rec)}:</b> ${esc(i.recomendado)} &nbsp;|&nbsp; <b>${esc(u.f.def)}:</b> ${esc(i.padrao)}</p><p><b>${esc(u.f.quando)}:</b> ${esc(i.quando)}</p></div>`;
    }
  }
  return out + "</body></html>";
}

function findEdge() {
  const c = ["C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe", "C:/Program Files/Microsoft/Edge/Application/msedge.exe", "C:/Program Files/Google/Chrome/Application/chrome.exe"];
  return c.find((p) => fs.existsSync(p));
}

const items = parse();
fs.mkdirSync(outDir, { recursive: true });
const noPdf = process.argv.includes("--no-pdf");
const tmp = fs.mkdtempSync(path.join(os.tmpdir(), "tosco-bios-"));
for (const lang of LANGS) {
  const d = localized(items, lang);
  fs.writeFileSync(path.join(outDir, `bios_items.${lang}.json`), JSON.stringify(d));
  if (noPdf) continue;
  const h = path.join(tmp, `ref.${lang}.html`);
  fs.writeFileSync(h, html(d, lang));
  const pdf = path.join(outDir, `BIOS_Reference.${lang}.pdf`);
  const edge = findEdge();
  if (!edge) throw new Error("Edge/Chrome não encontrado");
  cp.execFileSync(edge, ["--headless=new", "--disable-gpu", "--no-pdf-header-footer", "--disable-features=ExportTaggedPDF", "--no-export-tagged-pdf", `--user-data-dir=${path.join(tmp, "prof")}`, `--print-to-pdf=${pdf}`, "file:///" + h.replace(/\\/g, "/")], { stdio: "ignore", timeout: 120000 });
  console.log(lang, fs.statSync(pdf).size, "bytes");
}
const cont = {};
for (const i of items) cont[i.classificacao] = (cont[i.classificacao] || 0) + 1;
console.log("TOTAL", items.length, JSON.stringify(cont));
