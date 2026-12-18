/* Tosco SPA - fala com o host WebView2 via ponte IPC: {id, cmd, args} -> {id, ok, data | erro}.
   Todo texto vindo do Windows/catálogo entra no DOM como nó de texto, nunca como marcação.
   i18n: pt-BR (padrão e fonte), en e es em i18n/*.json; t(chave, params) com fallback pt-BR -> chave. */
(() => {
  "use strict";

  // ============================================================ i18n
  const LANGS = ["pt-BR", "en", "es"];
  const LANG_STORAGE = "tosco.lang";
  const LANG_NAME = { "pt-BR": "lang.name.pt", en: "lang.name.en", es: "lang.name.es" };
  const LOCALE_TAG = { "pt-BR": "pt-BR", en: "en-US", es: "es-ES" };
  const I18N = {};
  let LANG = "pt-BR";

  function normLang(l) {
    const s = String(l || "").toLowerCase();
    if (s.startsWith("pt")) return "pt-BR";
    if (s.startsWith("es")) return "es";
    return "en";
  }
  function t(key, params) {
    const cur = I18N[LANG], base = I18N["pt-BR"];
    let s = cur && cur[key] !== undefined ? cur[key] : base && base[key] !== undefined ? base[key] : key;
    if (params) s = s.replace(/\{(\w+)\}/g, (m, k) => (k in params ? String(params[k]) : m));
    return s;
  }
  async function loadLocale(l) {
    if (I18N[l]) return;
    try {
      const r = await fetch("i18n/" + l + ".json", { cache: "no-store" });
      I18N[l] = await r.json();
    } catch { I18N[l] = {}; }
  }
  function storedLang() { try { return localStorage.getItem(LANG_STORAGE); } catch { return null; } }
  function detectLang() { return normLang(storedLang() || (navigator.languages && navigator.languages[0]) || navigator.language); }
  /** Aplica data-i18n / data-i18n-title / data-i18n-placeholder / data-i18n-aria no HTML estático. */
  function applyStatic() {
    document.documentElement.lang = LANG;
    document.querySelectorAll("[data-i18n]").forEach((e) => { e.textContent = t(e.dataset.i18n); });
    document.querySelectorAll("[data-i18n-title]").forEach((e) => { e.title = t(e.dataset.i18nTitle); });
    document.querySelectorAll("[data-i18n-placeholder]").forEach((e) => { e.placeholder = t(e.dataset.i18nPlaceholder); });
    document.querySelectorAll("[data-i18n-aria]").forEach((e) => { e.setAttribute("aria-label", t(e.dataset.i18nAria)); });
    document.title = t("app.title");
    if (!logs.length) { const dl = $("#drawer-last"); if (dl) dl.textContent = t("log.none"); }
  }

  // ============================================================ utilidades
  const $ = (s, r = document) => r.querySelector(s);
  const $$ = (s, r = document) => Array.from(r.querySelectorAll(s));

  /** Cria elemento: h("div", {class:"x", onclick: fn, dataset:{a:1}}, "texto", outroEl) */
  function h(tag, props, ...kids) {
    const e = document.createElement(tag);
    if (props) {
      for (const [k, v] of Object.entries(props)) {
        if (v === undefined || v === null || v === false) continue;
        if (k === "class") e.className = v;
        else if (k === "text") e.textContent = v;
        else if (k === "dataset") Object.assign(e.dataset, v);
        else if (k.startsWith("on") && typeof v === "function") e.addEventListener(k.slice(2), v);
        else e.setAttribute(k, v === true ? "" : v);
      }
    }
    for (const c of kids.flat()) {
      if (c === null || c === undefined || c === false) continue;
      e.appendChild(typeof c === "string" || typeof c === "number" ? document.createTextNode(String(c)) : c);
    }
    return e;
  }
  const clear = (n) => { while (n.firstChild) n.removeChild(n.firstChild); return n; };
  const norm = (s) => String(s ?? "").normalize("NFD").replace(/[̀-ͯ]/g, "").toLowerCase();
  const num = (n, d = 1) => (typeof n === "number" ? n.toLocaleString(LOCALE_TAG[LANG], { maximumFractionDigits: d }) : "-");
  const fmtMb = (mb) => (mb >= 1024 ? num(mb / 1024, 2) + " GB" : num(mb, 0) + " MB");
  const pad = (n) => String(n).padStart(2, "0");
  const hora = () => { const d = new Date(); return `${pad(d.getHours())}:${pad(d.getMinutes())}:${pad(d.getSeconds())}`; };
  const len = (x) => (Array.isArray(x) ? x.length : typeof x === "number" ? x : 0);

  // ============================================================ ponte IPC
  const pending = new Map();
  let seq = 0;
  const host = window.chrome && window.chrome.webview ? window.chrome.webview : null;

  if (host) {
    host.addEventListener("message", (ev) => {
      let msg;
      try { msg = typeof ev.data === "string" ? JSON.parse(ev.data) : ev.data; } catch { return; }
      const p = pending.get(String(msg.id));
      if (!p) return;
      pending.delete(String(msg.id));
      if (msg.ok) p.resolve(msg.data); else p.reject(new Error(msg.erro || t("err.unknown")));
    });
  }

  function call(cmd, args) {
    return new Promise((resolve, reject) => {
      if (!host) { reject(new Error(t("err.noHost"))); return; }
      const id = String(++seq);
      pending.set(id, { resolve, reject });
      host.postMessage(JSON.stringify({ id, cmd, args: args || {} }));
    });
  }

  // ============================================================ log de auditoria
  const LOG_MAX = 600;
  const logs = [];
  const LOG_LEVEL = { ok: "log.lvOk", err: "log.lvErr", warn: "log.lvWarn", info: "log.lvInfo" };
  function log(nivel, msg) {
    const e = { ts: hora(), nivel, msg: String(msg) };
    logs.push(e);
    if (logs.length > LOG_MAX) logs.shift();
    const body = $("#drawer-body");
    const stick = body.scrollTop + body.clientHeight >= body.scrollHeight - 30;
    body.appendChild(logLine(e));
    while (body.childElementCount > LOG_MAX) body.removeChild(body.firstChild);
    if (stick) body.scrollTop = body.scrollHeight;
    $("#log-count").textContent = String(logs.length);
    $("#drawer-last").textContent = `[${e.ts}] ${e.msg.split("\n")[0]}`;
  }
  function logLine(e) {
    const lv = t(LOG_LEVEL[e.nivel] || "log.lvInfo");
    return h("div", { class: "ll " + e.nivel }, h("span", { class: "ts", text: e.ts }), h("span", { class: "lv", text: lv }), h("span", { class: "msg", text: e.msg }));
  }
  function setupDrawer() {
    const d = $("#drawer");
    const toggle = () => {
      const open = d.classList.toggle("open");
      $("#drawer-toggle").setAttribute("aria-expanded", String(open));
      if (open) { const b = $("#drawer-body"); b.scrollTop = b.scrollHeight; }
    };
    $("#drawer-toggle").addEventListener("click", toggle);
    $("#drawer-last").addEventListener("click", toggle);
    $("#log-clear").addEventListener("click", () => { logs.length = 0; clear($("#drawer-body")); $("#log-count").textContent = "0"; $("#drawer-last").textContent = t("log.cleared"); });
    $("#log-copy").addEventListener("click", async () => {
      const texto = logs.map((l) => `[${l.ts}] ${l.nivel.toUpperCase()} ${l.msg}`).join("\n");
      try { await navigator.clipboard.writeText(texto); toast(t("log.copiedClipboard"), "ok"); }
      catch {
        const ta = h("textarea", { style: "position:fixed;opacity:0" }); ta.value = texto; document.body.appendChild(ta); ta.select();
        try { document.execCommand("copy"); toast(t("log.copied"), "ok"); } catch { toast(t("log.copyFail"), "err"); }
        ta.remove();
      }
    });
    window.__toggleDrawer = toggle;
  }

  // ============================================================ toast / modal
  function toast(msg, tipo = "info", sub) {
    const el = h("div", { class: "toast " + tipo, role: "status" }, msg, sub ? h("small", { text: sub }) : null);
    $("#toasts").appendChild(el);
    const ttl = tipo === "err" || tipo === "warn" ? 7000 : 3800;
    setTimeout(() => { el.classList.add("out"); setTimeout(() => el.remove(), 350); }, ttl);
    while ($("#toasts").childElementCount > 5) $("#toasts").firstChild.remove();
  }

  function confirmar(titulo, texto, rotulo) {
    return new Promise((resolve) => {
      const m = $("#modal");
      $("#modal-title").textContent = titulo;
      $("#modal-text").textContent = texto;
      const ok = $("#modal-ok"), cancel = $("#modal-cancel");
      ok.textContent = rotulo || t("common.confirm");
      cancel.textContent = t("common.cancel");
      m.hidden = false;
      cancel.focus();
      const done = (v) => { m.hidden = true; ok.removeEventListener("click", yes); cancel.removeEventListener("click", no); document.removeEventListener("keydown", key, true); resolve(v); };
      const yes = () => done(true), no = () => done(false);
      const key = (e) => { if (e.key === "Escape") { e.stopPropagation(); no(); } };
      ok.addEventListener("click", yes); cancel.addEventListener("click", no); document.addEventListener("keydown", key, true);
    });
  }

  // ============================================================ estado
  const VIEWS = {
    dashboard: { tk: "view.dashboard.title", dk: "view.dashboard.desc" },
    catalogo: { tk: "view.catalogo.title", dk: "view.catalogo.desc", cat: "*" },
    cpu: { tk: "view.cpu.title", dk: "view.cpu.desc", cat: "cpu" },
    gpu: { tk: "view.gpu.title", dk: "view.gpu.desc", cat: "gpu" },
    network: { tk: "view.network.title", dk: "view.network.desc", cat: "network" },
    input: { tk: "view.input.title", dk: "view.input.desc", cat: "input" },
    debloat: { tk: "view.debloat.title", dk: "view.debloat.desc", cat: "debloat" },
    kernel: { tk: "view.kernel.title", dk: "view.kernel.desc", cat: "kernel" },
    privacidade: { tk: "view.privacidade.title", dk: "view.privacidade.desc", cat: "privacidade" },
    interface: { tk: "view.interface.title", dk: "view.interface.desc", cat: "interface" },
    apps: { tk: "view.apps.title", dk: "view.apps.desc" },
    booster: { tk: "view.booster.title", dk: "view.booster.desc" },
    analise: { tk: "view.analise.title", dk: "view.analise.desc" },
    medicao: { tk: "view.medicao.title", dk: "view.medicao.desc" },
    diag: { tk: "view.diag.title", dk: "view.diag.desc" },
    extrator: { tk: "view.extrator.title", dk: "view.extrator.desc" },
    bios: { tk: "view.bios.title", dk: "view.bios.desc" },
    sobre: { tk: "view.sobre.title", dk: "view.sobre.desc" }
  };
  const vTitle = (k) => t(VIEWS[k].tk);
  const vDesc = (k) => t(VIEWS[k].dk);
  const CAT_VIEWS = Object.keys(VIEWS).filter((k) => VIEWS[k].cat && VIEWS[k].cat !== "*");
  const viewDeCategoria = (c) => CAT_VIEWS.find((k) => VIEWS[k].cat === c);
  const catRotulo = (c) => { const v = viewDeCategoria(c); return v ? vTitle(v) : c; };
  const isTweakView = (v) => !!(VIEWS[v] && VIEWS[v].cat);
  const RISCO = { seguro: "risk.seguro", moderado: "risk.moderado", avancado: "risk.avancado" };
  // Classificação honesta do efeito em desempenho (campo "classificacao" do catálogo).
  const CLASSE = {
    ganho_comprovado: "class.ganho_comprovado",
    marginal: "class.marginal",
    placebo: "class.placebo",
    risco_seguranca: "class.risco_seguranca"
  };
  const CLASSE_DICA = {
    ganho_comprovado: "class.tip.ganho_comprovado",
    marginal: "class.tip.marginal",
    placebo: "class.tip.placebo",
    risco_seguranca: "class.tip.risco_seguranca"
  };
  const ESTADO = { Ativo: "state.Ativo", Inativo: "state.Inativo", Parcial: "state.Parcial", NaoAplicavel: "state.NaoAplicavel" };

  const S = {
    state: null,     // resposta de getState
    view: "dashboard",
    riskFilter: "todos",
    classFilter: "todas",
    catFilter: "todas",
    stateFilter: "todos", // todos | ativos | inativos
    acOnly: false,
    query: "",
    sel: new Set(),    // ids de ajustes selecionados (persistem entre seções)
    appSel: new Set(), // pacotes de apps selecionados
    apps: null,
    detailId: null,
    busy: false,
    timer: null      // polling do booster
  };

  // ---------- ícones SVG inline (sem imagens externas: a CSP só permite 'self') ----------
  const SVG_NS = "http://www.w3.org/2000/svg";
  const ICONS = {
    close: "M6 6l12 12M18 6 6 18",
    lock: "M6 11h12v9H6zM8 11V8a4 4 0 0 1 8 0v3",
    box: "M21 8 12 3 3 8v8l9 5 9-5zM3 8l9 5 9-5M12 13v8",
    search: "M11 4a7 7 0 1 0 0 14 7 7 0 0 0 0-14zM20 20l-3.5-3.5",
    undo: "M3 7v6h6M3 13a9 9 0 1 0 3-7"
  };
  function ico(nome) {
    const s = document.createElementNS(SVG_NS, "svg");
    s.setAttribute("viewBox", "0 0 24 24"); s.setAttribute("class", "ico"); s.setAttribute("aria-hidden", "true");
    const p = document.createElementNS(SVG_NS, "path");
    p.setAttribute("d", ICONS[nome]);
    s.appendChild(p);
    return s;
  }

  const tweaks = () => (S.state ? S.state.tweaks : []);
  const findItem = (id) => tweaks().find((i) => i.tweak.id === id);

  async function loadState() {
    S.state = await call("getState");
    $("#ac-mode").checked = !!S.state.modo_seguro_anticheat;
    renderHardware();
    renderCounts();
    return S.state;
  }

  // ============================================================ header
  function renderHardware() {
    const hw = S.state.hardware;
    const box = $("#hw-summary");
    clear(box);
    const na = t("common.na");
    const chip = (k, valor) => box.appendChild(h("span", { class: "hw-chip", title: valor }, h("b", { text: k + ": " }), valor));
    chip("CPU", (hw.cpu_nome || na) + (hw.cpu_nucleos ? ` (${hw.cpu_nucleos}N)` : ""));
    chip("GPU", hw.gpus.length ? hw.gpus[0] + (hw.gpus.length > 1 ? ` +${hw.gpus.length - 1}` : "") : na);
    const ramPartes = [hw.ram_gb ? num(hw.ram_gb, 1) + " GB" : na];
    if (hw.ram_tipo && hw.ram_tipo !== "desconhecido") ramPartes.push(hw.ram_tipo);
    if (hw.ram_mhz_configurado) ramPartes.push("@ " + hw.ram_mhz_configurado + " MHz");
    chip("RAM", ramPartes.join(" "));
    chip("NIC", hw.redes.length ? hw.redes[0] : na);
    chip(t("hw.os"), hw.windows_nome ? `${hw.windows_nome} (${hw.windows_build})` : na);
  }
  function renderCounts() {
    const cont = {};
    tweaks().forEach((i) => { cont[i.tweak.categoria] = (cont[i.tweak.categoria] || 0) + 1; });
    cont["*"] = tweaks().length;
    $$(".count[data-count]").forEach((c) => { c.textContent = cont[c.dataset.count] ? String(cont[c.dataset.count]) : ""; });
  }

  // ============================================================ card de tweak
  function fmtAcao(a) {
    const rem = t("action.removeValue");
    switch (a.tipo) {
      case "registry": return `${a.hive}\\${a.caminho}  ->  ${a.nome}${a.valor_tipo ? " (" + a.valor_tipo + ")" : ""}${a.ausente ? "  " + rem : " = " + a.valor}`;
      case "service": return t("action.service", { nome: a.nome, inicio: a.inicio || a.valor });
      case "bcdedit": return a.ausente ? `bcdedit /deletevalue ${a.configuracao}` : `bcdedit /set ${a.configuracao} ${a.valor}`;
      case "powercfg": return t("action.powercfg", { subgrupo: a.subgrupo || "-", configuracao: a.configuracao, valor: a.valor });
      case "nic_property": return t("action.nicProperty", { chave: a.palavra_chave, valor: a.valor });
      case "schtask": return t("action.schtask", { nome: a.nome, valor: a.valor });
      case "tcp_interface": return `${t("action.tcpInterface")}  ->  ${a.nome}${a.ausente ? "  " + rem : " = " + a.valor}`;
      case "device_property": return `${t("action.device")} ${a.palavra_chave}  ->  ${a.caminho}\\${a.nome}${a.ausente ? "  " + rem : " = " + a.valor}`;
      default: return `${a.tipo}: ${JSON.stringify(a)}`;
    }
  }
  function impactoClasse() { return "badge b-imp"; }

  /** Selos do ajuste: risco, classificação honesta, anti-cheat, categoria, reinício/logoff. Compartilhado entre o cartão e o painel. */
  function buildBadges(tw, completo) {
    const ac = tw.anticheat_safe === true ? h("span", { class: "badge b-ac-ok", text: t("badge.acSafe"), "data-tip": t("badge.acSafeTip"), tabindex: "0" })
      : tw.anticheat_safe === false ? h("span", { class: "badge b-ac-bad", text: t("badge.acConflict"), "data-tip": t("badge.acConflictTip"), tabindex: "0" })
      : h("span", { class: "badge b-ac-na", text: t("badge.acNotRated") });
    const cls = tw.classificacao
      ? h("span", { class: "badge b-cls b-cls-" + tw.classificacao, text: CLASSE[tw.classificacao] ? t(CLASSE[tw.classificacao]) : tw.classificacao,
        "data-tip": CLASSE_DICA[tw.classificacao] ? t(CLASSE_DICA[tw.classificacao]) : tw.justificativa_classificacao || "", tabindex: "0" })
      : null;
    return h("div", { class: "badges" },
      cls,
      h("span", { class: "badge b-" + tw.risco, text: RISCO[tw.risco] ? t(RISCO[tw.risco]) : tw.risco, "data-tip": t("risk.tip"), tabindex: "0" }),
      ac,
      completo ? h("span", { class: "badge b-cat", text: catRotulo(tw.categoria) }) : null,
      tw.requer_reinicio ? h("span", { class: "badge b-restart", text: t("badge.restart"), "data-tip": t("badge.restartTip"), tabindex: "0" }) : null,
      tw.requer_logoff ? h("span", { class: "badge b-restart", text: t("badge.logoff"), "data-tip": t("badge.logoffTip"), tabindex: "0" }) : null,
      tw.personalizado ? h("span", { class: "badge b-custom", text: t("badge.custom") }) : null);
  }

  /** Cartão compacto: título, selos, resumo de uma linha, estado e botão de detalhes. O texto completo fica no painel lateral. */
  function buildCard(item) {
    const tw = item.tweak;
    const ativo = item.estado === "Ativo";
    const parcial = item.estado === "Parcial";
    const na = item.estado === "NaoAplicavel";

    // --- seleção em lote ---
    const sel = h("input", { type: "checkbox", class: "sel", "aria-label": t("card.select", { titulo: tw.titulo }) });
    sel.checked = S.sel.has(tw.id);

    // --- toggle animado ---
    const input = h("input", { type: "checkbox", class: "tg", "aria-label": t("card.enable", { titulo: tw.titulo }) });
    input.checked = ativo;
    input.disabled = na;
    const slider = h("span", { class: "slider" + (parcial ? " partial" : "") });
    const sw = h("label", { class: "switch", title: na ? t("card.notApplicable") : parcial ? t("card.partialHint") : "" }, input, slider);
    input.addEventListener("change", () => toggleTweak(item, input, slider));

    const estadoTxt = ESTADO[item.estado] ? t(ESTADO[item.estado]) : item.estado;
    const card = h("div", { class: "card" + (ativo ? " on" : "") + (sel.checked ? " selected" : ""), dataset: { id: tw.id } },
      h("div", { class: "card-head" }, sel,
        h("h3", null, h("button", { type: "button", onclick: () => openDetail(tw.id), "aria-label": t("card.openDetails", { titulo: tw.titulo }) }, tw.titulo)),
        sw),
      buildBadges(tw, false),
      tw.impacto_badge ? h("div", { class: "card-sum", text: tw.impacto_badge }) : null,
      h("div", { class: "card-foot" },
        h("span", { class: "state " + item.estado.toLowerCase(), text: estadoTxt }),
        h("span", { class: "grow" }),
        h("button", { class: "btn small ghost", type: "button", onclick: () => openDetail(tw.id) }, t("card.details"))));
    sel.addEventListener("change", () => { toggleSel(tw.id, sel.checked); card.classList.toggle("selected", sel.checked); });
    return card;
  }

  // ============================================================ painel lateral de detalhes
  function buildDetail(item) {
    const tw = item.tweak;
    const ativo = item.estado === "Ativo";
    const tx = (c, rot, texto) => (texto ? h("div", { class: "row-t " + c }, h("b", { text: rot }), texto) : null);
    const m = tw.metricas || {};
    const metricas = [[t("metric.fpsAvg"), m.fps_medio], [t("metric.fps1Low"), m.fps_1_low], [t("metric.inputLag"), m.input_lag], [t("metric.ping"), m.rede_ping], [t("metric.ramCpu"), m.ram_cpu]]
      .filter(([, v]) => v).map(([k, v]) => h("div", { class: "metric" }, h("b", { text: k }), v));

    const condEls = (item.condicoes || []).map((c) =>
      h("div", { class: "cond" }, h("span", { class: "mk " + (c.confere ? "ok" : "no"), text: c.confere ? "✓" : "✗" }),
        h("div", null, c.descricao, h("div", { class: "val mono", text: t("tech.currentTarget", { atual: c.atual, alvo: c.esperado }) }))));
    const alvos = (tw.aplicar || []).map((a) => h("code", { class: "cmdline", text: fmtAcao(a) }));
    const reversao = (tw.reverter || []).length
      ? tw.reverter.map((a) => h("code", { class: "cmdline", text: fmtAcao(a) }))
      : [h("div", { class: "muted", text: t("tech.revertUsesBackup") })];
    const tech = h("details", { class: "tech" },
      h("summary", { text: t("tech.summary") }),
      h("div", { class: "tech-body" },
        h("div", null, h("h4", { text: t("tech.currentValue") }), condEls.length ? condEls : h("div", { class: "muted", text: t("tech.noReadings") })),
        h("div", null, h("h4", { text: t("tech.targetValue") }), alvos),
        h("div", null, h("h4", { text: t("tech.onRevert") }), reversao),
        h("div", { class: "muted mono", text: t("tech.idLine", { id: tw.id, categoria: tw.categoria }) + (tw.build_minimo ? t("tech.minBuild", { build: tw.build_minimo }) : "") })));

    const notas = [];
    if (tw.requer_reinicio) notas.push(t("detail.noteRestart"));
    if (tw.requer_logoff) notas.push(t("detail.noteLogoff"));
    if (tw.anticheat_safe === false) notas.push(t("detail.noteAnticheat"));
    (item.avisos || []).forEach((a) => notas.push(a));

    const sel = h("input", { type: "checkbox", id: "detail-sel" });
    sel.checked = S.sel.has(tw.id);
    sel.addEventListener("change", () => { toggleSel(tw.id, sel.checked); const c = $(`.card[data-id="${CSS.escape(tw.id)}"]`); if (c) { c.classList.toggle("selected", sel.checked); const cb = $("input.sel", c); if (cb) cb.checked = sel.checked; } });

    return h("div", null,
      h("div", { class: "detail-top" },
        h("span", { class: "state " + item.estado.toLowerCase(), text: ESTADO[item.estado] ? t(ESTADO[item.estado]) : item.estado }),
        h("span", { class: "grow" }),
        h("button", { class: "iconbtn detail-close", type: "button", "aria-label": t("common.close"), onclick: closeDetail }, ico("close"))),
      h("h2", { text: tw.titulo }),
      buildBadges(tw, true),
      tw.impacto_badge ? h("div", { class: "badges", style: "margin-top:8px" }, h("span", { class: impactoClasse(), text: tw.impacto_badge })) : null,
      h("div", { class: "tx" },
        tx("faz", t("card.whatItDoes"), tw.o_que_faz),
        tx("nao", t("card.whatItDoesNot"), tw.o_que_nao_faz),
        tx("ganho", t("card.potentialGain"), tw.ganho_real),
        tx("classe", t("card.classification"), tw.justificativa_classificacao),
        tx("quando", t("card.whenToUse"), tw.quando_usar),
        tx("reverte", t("detail.howRevert"), t("detail.howRevertText"))),
      notas.length ? h("div", { class: "note" }, notas.map((n) => h("div", { text: "• " + n }))) : null,
      metricas.length ? h("div", { class: "metrics", style: "margin:12px 0" }, metricas) : null,
      tech,
      h("div", { class: "detail-actions" },
        ativo
          ? h("button", { class: "btn danger", type: "button", onclick: () => executarLote([tw.id], "reverter") }, t("summary.revert"))
          : h("button", { class: "btn primary", type: "button", onclick: () => executarLote([tw.id], "aplicar") }, t("summary.apply")),
        h("button", { class: "btn", type: "button", onclick: () => previsualizar([tw.id], ativo ? "reverter" : "aplicar") }, t("summary.preview")),
        h("label", { class: "chip", for: "detail-sel" }, sel, " ", t("detail.select"))));
  }

  let ultimoFoco = null;
  function openDetail(id) {
    const item = findItem(id);
    if (!item) return;
    if (!S.detailId) ultimoFoco = document.activeElement;
    S.detailId = id;
    const d = clear($("#detail"));
    d.appendChild(buildDetail(item));
    d.classList.add("open");
    d.setAttribute("aria-hidden", "false");
    document.body.classList.add("detail-open");
    const b = $(".detail-close", d);
    if (b) b.focus();
  }
  function closeDetail() {
    if (!S.detailId) return;
    S.detailId = null;
    const d = $("#detail");
    d.classList.remove("open");
    d.setAttribute("aria-hidden", "true");
    document.body.classList.remove("detail-open");
    if (ultimoFoco && document.contains(ultimoFoco)) ultimoFoco.focus();
    ultimoFoco = null;
  }

  async function toggleTweak(item, input, slider) {
    const tw = item.tweak;
    const quer = input.checked;
    input.disabled = true;
    slider.classList.add("busy");
    log("info", t(quer ? "tweak.applying" : "tweak.reverting", { titulo: tw.titulo, id: tw.id }));
    try {
      // Pré-checagem: avisos calculados pelo backend (anti-cheat detectado, notebook, ajuste que reduz segurança).
      const avisos = Array.isArray(item.avisos) ? item.avisos : [];
      if (quer && (tw.risco === "avancado" || avisos.length)) {
        const partes = [];
        if (tw.risco === "avancado") partes.push(t("tweak.advancedWarn", { titulo: tw.titulo, nao: tw.o_que_nao_faz || "" }));
        else partes.push(t("tweak.beforeApply", { titulo: tw.titulo }));
        avisos.forEach((a) => partes.push("• " + a));
        partes.push(t("tweak.backupNote"));
        const ok = await confirmar(tw.risco === "avancado" ? t("tweak.advancedTitle") : t("tweak.confirmTitle"), partes.join("\n\n"), t("tweak.applyAnyway"));
        if (!ok) { input.checked = !quer; log("warn", t("tweak.cancelled", { titulo: tw.titulo })); return; }
      }
      const r = await call(quer ? "aplicar" : "reverter", { id: tw.id });
      (r.detalhes || []).forEach((d) => log("info", "  " + d));
      if (r.ok) {
        log("ok", t(quer ? "tweak.appliedLog" : "tweak.revertedLog", { titulo: tw.titulo, estado: ESTADO[r.estado] ? t(ESTADO[r.estado]) : r.estado }));
        toast(t(quer ? "tweak.appliedToast" : "tweak.revertedToast", { titulo: tw.titulo }), "ok");
        if (r.requer_reinicio) { toast(t("tweak.restartToast"), "warn", tw.titulo); log("warn", t("tweak.restartLog", { titulo: tw.titulo })); }
      } else {
        const msg = (r.erros || []).join("; ") || t("tweak.unknownFailure");
        log("err", t("tweak.failLog", { titulo: tw.titulo, msg }));
        toast(t("tweak.failToast", { titulo: tw.titulo }), "err", msg);
      }
    } catch (e) {
      log("err", t("tweak.errLog", { titulo: tw.titulo, msg: e.message }));
      toast(t("common.errorPrefix", { msg: e.message }), "err");
    } finally {
      // Sempre re-sincroniza com o estado real do Windows (Verify-on-Load), nunca confia no clique.
      try { await loadState(); } catch (e) { log("err", t("tweak.rereadFail", { msg: e.message })); }
      const novo = findItem(tw.id);
      const antigo = $(`.card[data-id="${CSS.escape(tw.id)}"]`);
      if (novo && antigo) antigo.replaceWith(buildCard(novo));
      if (S.detailId === tw.id && novo) { S.detailId = null; document.body.classList.remove("detail-open"); openDetail(tw.id); }
    }
  }

  // ============================================================ seleção, resumo e lote
  function toggleSel(id, on) {
    if (on) S.sel.add(id); else S.sel.delete(id);
    renderSummary();
  }

  function renderSummary() {
    const bar = $("#summary");
    const apps = S.view === "apps";
    const n = apps ? S.appSel.size : S.sel.size;
    const show = (apps || isTweakView(S.view)) && n > 0;
    bar.hidden = !show;
    if (!show) return;
    $("#summary-count").textContent = String(n);
    $("#summary-label").textContent = t(apps ? "summary.labelApps" : "summary.labelTweaks");
    $("#sum-apply").textContent = t(apps ? "apps.removeBtn" : "summary.apply");
    $("#sum-revert").hidden = apps;
    $("#sum-export").hidden = apps;
    ["sum-preview", "sum-apply", "sum-revert", "sum-export", "sum-clear"].forEach((id) => { $("#" + id).disabled = S.busy; });
  }

  function limparSelecao() {
    if (S.view === "apps") S.appSel.clear(); else S.sel.clear();
    renderView();
  }

  // ---------- janela de pré-visualização / detalhes ----------
  let sheetFoco = null;
  function openSheet(titulo, corpo, botoes) {
    sheetFoco = document.activeElement;
    $("#sheet-title").textContent = titulo;
    const b = clear($("#sheet-body"));
    b.appendChild(corpo);
    const f = clear($("#sheet-foot"));
    (botoes || []).forEach((x) => f.appendChild(x));
    f.appendChild(h("button", { class: "btn", type: "button", onclick: closeSheet }, t("common.close")));
    $("#sheet").hidden = false;
    $("#sheet-close").focus();
  }
  function closeSheet() {
    if ($("#sheet").hidden) return;
    $("#sheet").hidden = true;
    if (sheetFoco && document.contains(sheetFoco)) sheetFoco.focus();
  }

  function pvCard(x) {
    const cls = x.bloqueado ? " blocked" : x.muda ? "" : " same";
    const rot = x.bloqueado ? x.motivo : x.muda ? t("preview.willChange") : t("preview.noChange");
    return h("div", { class: "pv" + cls },
      h("h4", null, x.titulo, h("span", { class: "badge " + (x.bloqueado ? "b-ac-bad" : x.muda ? "b-seguro" : "b-info"), text: rot })),
      (x.itens || []).map((i) => h("div", { class: "chg" },
        h("span", { text: i.descricao }),
        h("span", { class: "mono", text: i.erro ? t("preview.readError", { msg: i.erro }) : t("preview.fromTo", { atual: i.atual, alvo: i.alvo }) }))));
  }

  /** Dry-run: lista exatamente o que mudaria, sem escrever nada no Windows. */
  async function previsualizar(ids, modo) {
    ids = Array.from(new Set(ids)).filter(Boolean);
    if (!ids.length) { toast(t("preview.nothing"), "warn"); return; }
    const aplicar = modo !== "reverter";
    openSheet(t(aplicar ? "preview.titleApply" : "preview.titleRevert"), h("div", { class: "loading", text: t("common.loading") }), []);
    try {
      const r = await call("previsualizar", { ids, modo });
      const mudam = r.tweaks.filter((x) => x.muda && !x.bloqueado).map((x) => x.id);
      const corpo = h("div", null,
        h("div", { class: "banner info", text: t("preview.dryRunNote") }),
        h("p", { text: t("preview.summary", { mudam: r.com_mudanca, iguais: r.sem_mudanca, bloq: r.bloqueados }) }),
        r.requer_reinicio ? h("div", { class: "banner warn", text: t("detail.noteRestart") }) : null,
        r.requer_logoff ? h("div", { class: "banner warn", text: t("detail.noteLogoff") }) : null,
        h("div", { style: "margin-top:10px" }, r.tweaks.map(pvCard)));
      const botoes = [];
      botoes.push(h("button", { class: "btn ghost", type: "button", onclick: () => { closeSheet(); previsualizar(ids, aplicar ? "reverter" : "aplicar"); } },
        t(aplicar ? "preview.switchRevert" : "preview.switchApply")));
      if (mudam.length) botoes.push(h("button", { class: "btn " + (aplicar ? "primary" : "danger"), type: "button", onclick: () => { closeSheet(); executarLote(mudam, aplicar ? "aplicar" : "reverter"); } },
        t(aplicar ? "preview.applyNow" : "preview.revertNow", { n: mudam.length })));
      openSheet(t(aplicar ? "preview.titleApply" : "preview.titleRevert"), corpo, botoes);
      log("info", t("preview.log", { n: ids.length, mudam: r.com_mudanca }));
    } catch (e) {
      openSheet(t("preview.titleApply"), h("div", { class: "banner bad", text: t("common.errorPrefix", { msg: e.message }) }), []);
    }
  }

  /** Aplica ou reverte vários ajustes em sequência, com confirmação única e resumo no log. */
  async function executarLote(ids, modo) {
    ids = Array.from(new Set(ids)).filter((id) => findItem(id));
    if (!ids.length || S.busy) return;
    const aplicar = modo === "aplicar";
    const itens = ids.map(findItem);
    const avancados = itens.filter((i) => aplicar && i.tweak.risco === "avancado");
    const avisos = [];
    itens.forEach((i) => (i.avisos || []).forEach((a) => avisos.push("• " + i.tweak.titulo + ": " + a)));
    const lista = itens.slice(0, 12).map((i) => "• " + i.tweak.titulo).join("\n") + (itens.length > 12 ? "\n" + t("batch.more", { n: itens.length - 12 }) : "");
    const partes = [t(aplicar ? "batch.confirmApply" : "batch.confirmRevert", { n: ids.length }), lista];
    if (avancados.length) partes.push(t("batch.advancedWarn", { n: avancados.length }));
    if (avisos.length) partes.push(t("profile.preChecks") + "\n" + avisos.slice(0, 8).join("\n") + (avisos.length > 8 ? "\n..." : ""));
    if (aplicar) partes.push(t("tweak.backupNote"));
    const ok = await confirmar(t(aplicar ? "batch.titleApply" : "batch.titleRevert"), partes.join("\n\n"), t(aplicar ? "summary.apply" : "summary.revert"));
    if (!ok) return;

    S.busy = true; renderSummary();
    let certos = 0, falhas = 0, reinicio = false, logoff = false;
    log("info", t(aplicar ? "batch.startApply" : "batch.startRevert", { n: ids.length }));
    for (const id of ids) {
      const it = findItem(id);
      const titulo = it ? it.tweak.titulo : id;
      try {
        const r = await call(aplicar ? "aplicar" : "reverter", { id });
        (r.detalhes || []).forEach((d) => log("info", "  " + d));
        if (r.ok) {
          certos++;
          S.sel.delete(id);
          reinicio = reinicio || !!r.requer_reinicio;
          logoff = logoff || !!(it && it.tweak.requer_logoff);
          log("ok", t(aplicar ? "tweak.appliedLog" : "tweak.revertedLog", { titulo, estado: ESTADO[r.estado] ? t(ESTADO[r.estado]) : r.estado }));
        } else {
          falhas++;
          const msg = (r.erros || []).join("; ") || t("tweak.unknownFailure");
          log("err", t("tweak.failLog", { titulo, msg }));
        }
      } catch (e) {
        falhas++;
        log("err", t("tweak.errLog", { titulo, msg: e.message }));
      }
    }
    S.busy = false;
    log(falhas ? "warn" : "ok", t("batch.doneLog", { ok: certos, falhas }));
    toast(t(falhas ? "batch.doneWithFails" : "batch.doneOk", { ok: certos, falhas }), falhas ? "warn" : "ok");
    if (reinicio) toast(t("tweak.restartToast"), "warn");
    if (logoff) toast(t("batch.logoffToast"), "warn");
    try { await loadState(); } catch (e) { log("err", t("tweak.rereadFail", { msg: e.message })); }
    if (S.detailId) { const id = S.detailId; S.detailId = null; document.body.classList.remove("detail-open"); openDetail(id); }
    renderView();
  }

  // ---------- exportar / importar perfil (JSON) ----------
  async function exportarPerfil() {
    const ids = Array.from(S.sel);
    if (!ids.length) { toast(t("preview.nothing"), "warn"); return; }
    try {
      const r = await call("perfilExportar", { ids, nome: "" });
      if (r.cancelado) return;
      log("ok", t("profile.exportedLog", { n: r.total, caminho: r.caminho }));
      toast(t("profile.exportedToast", { n: r.total }), "ok", r.caminho);
    } catch (e) { log("err", e.message); toast(e.message, "err"); }
  }
  async function importarPerfil() {
    try {
      const r = await call("perfilImportar");
      if (r.cancelado) return;
      const validos = (r.validos || []).filter((id) => findItem(id));
      S.sel = new Set(validos);
      const pulados = len(r.desconhecidos) + len(r.incompativeis) + ((r.validos || []).length - validos.length);
      log("ok", t("profile.importedLog", { n: validos.length, pulados }));
      toast(t("profile.importedToast", { n: validos.length }), validos.length ? "ok" : "warn", pulados ? t("profile.importedSkipped", { n: pulados }) : "");
      S.riskFilter = "todos"; S.classFilter = "todas"; S.catFilter = "todas"; S.stateFilter = "todos"; S.acOnly = false; S.query = "";
      navigate("catalogo");
    } catch (e) { log("err", e.message); toast(t("profile.importFail", { msg: e.message }), "err"); }
  }

  // ============================================================ views de categoria
  function chipRow(rotuloKey, itens, atual, onPick, extraClass) {
    const row = h("div", { class: "filters", role: "group", "aria-label": t(rotuloKey) }, h("span", { class: "flabel", text: t(rotuloKey) }));
    itens.forEach(([k, rot, cls]) => row.appendChild(h("button", { class: "chip" + (extraClass || "") + (cls ? " " + cls : ""), type: "button", "aria-pressed": String(atual === k), onclick: () => onPick(k) }, rot)));
    return row;
  }

  function filtrarLista(lista) {
    const q = norm(S.query).split(/\s+/).filter(Boolean);
    return lista.filter((i) => {
      const w = i.tweak;
      if (S.riskFilter !== "todos" && w.risco !== S.riskFilter) return false;
      if (S.classFilter !== "todas" && w.classificacao !== S.classFilter) return false;
      if (S.catFilter !== "todas" && w.categoria !== S.catFilter) return false;
      if (S.acOnly && w.anticheat_safe !== true) return false;
      if (S.stateFilter === "ativos" && i.estado !== "Ativo") return false;
      if (S.stateFilter === "inativos" && i.estado === "Ativo") return false;
      if (q.length) {
        const txt = norm([w.titulo, w.id, w.o_que_faz, w.quando_usar, catRotulo(w.categoria)].join(" "));
        if (!q.every((x) => txt.includes(x))) return false;
      }
      return true;
    });
  }

  function renderCategory(viewKey) {
    const c = $("#content");
    clear(c);
    c.appendChild(h("div", { class: "view-head" }, h("h2", { text: vTitle(viewKey) }), h("p", { text: vDesc(viewKey) })));
    if (S.state.modo_seguro_anticheat && S.state.ocultos_anticheat > 0)
      c.appendChild(h("div", { class: "banner info", text: t("cat.acHidden", { n: S.state.ocultos_anticheat }) }));

    if (len(S.state.anticheats_detectados))
      c.appendChild(h("div", { class: "banner info", text: t("cat.acDetected", { lista: S.state.anticheats_detectados.join(", ") }) }));

    if (viewKey === "gpu" && S.state.nvidia) {
      const nv = S.state.nvidia;
      const box = h("div", { class: "banner " + (nv.disponivel ? "info" : "warn") }, h("b", { text: t("nv.title") }));
      if (nv.disponivel) {
        box.appendChild(h("div", { text: t("nv.gpuDriver", { gpu: nv.gpu || t("common.na"), driver: nv.driver || t("common.na") }) }));
        box.appendChild(h("div", { class: "muted", text: t("nv.info") }));
      } else {
        box.appendChild(h("div", { text: t("nv.unavailable", { motivo: nv.motivo || t("common.na") }) }));
      }
      c.appendChild(box);
    }
    if (viewKey === "privacidade" || viewKey === "interface")
      c.appendChild(h("div", { class: "banner info", text: t("cat.honestNote") }));

    const cat = VIEWS[viewKey].cat;
    const todos = cat === "*";
    const lista = todos ? tweaks() : tweaks().filter((i) => i.tweak.categoria === cat);
    const redesenhar = () => renderCategory(viewKey);

    const filtros = h("div", { class: "filterbox" });
    const finder = h("input", { type: "search", class: "finder", value: S.query, placeholder: t("filter.searchPlaceholder"), "aria-label": t("filter.searchPlaceholder"), autocomplete: "off", spellcheck: "false" });
    finder.addEventListener("input", () => { S.query = finder.value; pintar(); });
    const contagem = h("span", { class: "muted", "aria-live": "polite" });
    const selVisiveis = h("button", { class: "btn small", type: "button" }, t("filter.selectVisible"));
    const importar = h("button", { class: "btn small ghost", type: "button", onclick: importarPerfil }, t("profile.import"));
    filtros.appendChild(h("div", { class: "filters" }, finder, contagem, h("span", { class: "grow" }), selVisiveis, importar));

    if (todos) {
      const cats = Array.from(new Set(lista.map((i) => i.tweak.categoria)));
      filtros.appendChild(chipRow("filter.categoryLabel", [["todas", t("filter.allF") + " (" + lista.length + ")"],
        ...cats.map((k) => [k, catRotulo(k) + " (" + lista.filter((i) => i.tweak.categoria === k).length + ")"])], S.catFilter, (k) => { S.catFilter = k; redesenhar(); }));
    }
    filtros.appendChild(chipRow("filter.riskLabel", [["todos", t("filter.all")], ["seguro", t("risk.seguro")], ["moderado", t("risk.moderado")], ["avancado", t("risk.avancado")]],
      S.riskFilter, (k) => { S.riskFilter = k; redesenhar(); }));
    // Filtro por classificação (ganho comprovado / marginal / placebo / risco de segurança), com contagem da categoria.
    filtros.appendChild(chipRow("filter.classificationLabel", [["todas", t("filter.allF") + " (" + lista.length + ")"],
      ...Object.entries(CLASSE).map(([k, rot]) => [k, t(rot) + " (" + lista.filter((i) => i.tweak.classificacao === k).length + ")", "chip-cls b-cls-" + k])],
      S.classFilter, (k) => { S.classFilter = k; redesenhar(); }));
    filtros.appendChild(chipRow("filter.stateLabel", [["todos", t("filter.all")], ["ativos", t("filter.onlyActive")], ["inativos", t("filter.notApplied")]],
      S.stateFilter, (k) => { S.stateFilter = k; redesenhar(); }));
    filtros.appendChild(h("div", { class: "filters" }, h("span", { class: "flabel", text: t("filter.anticheatLabel") }),
      h("button", { class: "chip", type: "button", "aria-pressed": String(S.acOnly), onclick: () => { S.acOnly = !S.acOnly; redesenhar(); } }, t("filter.acSafeOnly"))));
    c.appendChild(filtros);

    const gridBox = h("div");
    c.appendChild(gridBox);
    function pintar() {
      const f = filtrarLista(lista);
      contagem.textContent = t("cat.showing", { n: f.length, total: lista.length });
      selVisiveis.onclick = () => { f.forEach((i) => S.sel.add(i.tweak.id)); renderCategory(viewKey); renderSummary(); };
      clear(gridBox);
      if (!f.length) {
        gridBox.appendChild(h("div", { class: "empty" }, ico("search"), h("div", { text: t("cat.empty") }),
          h("div", { style: "margin-top:10px" }, h("button", { class: "btn small", type: "button", onclick: () => { S.riskFilter = "todos"; S.classFilter = "todas"; S.catFilter = "todas"; S.stateFilter = "todos"; S.acOnly = false; S.query = ""; redesenhar(); } }, t("filter.reset")))));
        return;
      }
      const grid = h("div", { class: "grid cols-2" });
      f.forEach((i) => grid.appendChild(buildCard(i)));
      gridBox.appendChild(grid);
    }
    pintar();
  }

  // ============================================================ dashboard
  async function renderDashboard() {
    const c = $("#content");
    clear(c);
    c.appendChild(h("div", { class: "view-head" }, h("h2", { text: vTitle("dashboard") }), h("p", { text: vDesc("dashboard") })));
    const s = S.state;
    const ativos = tweaks().filter((i) => i.estado === "Ativo").length;
    c.appendChild(h("div", { class: "grid stats" },
      stat(tweaks().length, t("dash.statCompatible")), stat(ativos, t("dash.statActive")),
      stat(s.ocultos_hardware, t("dash.statHiddenHw")), stat(s.ocultos_anticheat, t("dash.statHiddenAc")),
      stat(s.backup_entradas, t("dash.statBackup"))));
    if (s.modo_seguro_anticheat)
      c.appendChild(h("div", { class: "banner info", style: "margin-top:14px", text: t("dash.acOn") }));
    else
      c.appendChild(h("div", { class: "banner warn", style: "margin-top:14px", text: t("dash.acOff") }));

    c.appendChild(h("div", { class: "toolbar", style: "margin-top:14px" },
      h("button", { class: "btn primary", type: "button", onclick: () => navigate("apps") }, t("dash.quickApps")),
      h("button", { class: "btn", type: "button", onclick: () => navigate("catalogo") }, t("dash.quickCatalog")),
      h("button", { class: "btn", type: "button", onclick: importarPerfil }, t("profile.import")),
      h("button", { class: "btn ghost", type: "button", onclick: abrirOnboarding }, t("onb.reopen"))));
    const secD = h("div", { class: "panel", style: "margin-top:14px" }, h("h3", { text: t("dash.diagTitle") }), h("div", { class: "loading", text: t("dash.diagLoading") }));
    c.appendChild(secD);
    const secA = h("div", { class: "section" }, h("h3", { text: t("dash.honestTitle") }), h("div", { class: "loading", text: t("dash.analyzing") }));
    c.appendChild(secA);
    const secP = h("div", { class: "section" }, h("h3", { text: t("dash.profilesTitle") }), h("div", { class: "loading", text: t("common.loading") }));
    c.appendChild(secP);
    c.appendChild(h("div", { class: "section" }, h("h3", { text: t("dash.revertAllTitle") }),
      h("div", { class: "panel" },
        h("p", { class: "muted", text: t("dash.revertAllDesc") }),
        h("div", { class: "toolbar" }, h("button", { class: "btn danger", type: "button", onclick: restaurarFabrica }, t("dash.revertAllBtn"))),
        h("div", { class: "muted mono", text: s.backup_caminho ? t("dash.backupPath", { caminho: s.backup_caminho }) : "" }))));

    const viewAtual = S.view;
    const linkDiag = h("div", { class: "toolbar" }, h("button", { class: "btn primary", type: "button", onclick: () => navigate("analise") }, t("dash.openDiag")));
    call("diagnosticoSistema").then((r) => {
      if (S.view !== viewAtual) return;
      const n = r && r.resumo ? r.resumo.pontosDeAtencao : 0;
      secD.replaceChildren(h("h3", { text: t("dash.diagTitle") }), h("p", { text: n > 0 ? t("dash.diagSummary", { n }) : t("dash.diagNone") }), linkDiag);
    }).catch(() => {
      if (S.view === viewAtual) secD.replaceChildren(h("h3", { text: t("dash.diagTitle") }), h("p", { class: "muted", text: t("dash.diagFail") }), linkDiag);
    });
    try {
      const d = await call("dashboard");
      if (S.view !== viewAtual) return;
      secA.replaceChildren(h("h3", { text: t("dash.honestTitle") }), ...d.achados.map(buildAchado));
    } catch (e) { secA.replaceChildren(h("h3", { text: t("dash.honestTitle") }), h("div", { class: "banner bad", text: t("dash.analysisFail", { msg: e.message }) })); log("err", t("dash.logErr", { msg: e.message })); }
    try {
      const ps = await call("perfisListar");
      if (S.view !== viewAtual) return;
      secP.replaceChildren(h("h3", { text: t("dash.profilesTitle") }), h("div", { class: "grid cols-2" }, ...ps.map(buildPerfil)));
    } catch (e) { secP.replaceChildren(h("h3", { text: t("dash.profilesTitle") }), h("div", { class: "banner bad", text: t("dash.profilesFail", { msg: e.message }) })); }
  }
  const stat = (v, l) => h("div", { class: "stat" }, h("div", { class: "v", text: String(v) }), h("div", { class: "l", text: l }));

  function buildAchado(a) {
    const links = [];
    if (a.categoria && VIEWS[a.categoria]) links.push(h("button", { class: "btn small", type: "button", onclick: () => navigate(a.categoria) }, t("dash.open", { secao: vTitle(a.categoria) })));
    (a.tweakIds || []).forEach((id) => {
      const it = findItem(id);
      if (it) links.push(h("button", { class: "btn small ghost", type: "button", onclick: () => goToTweak(id) }, it.tweak.titulo));
    });
    return h("div", { class: "achado " + a.nivel },
      h("span", { class: "dot" }),
      h("div", { class: "grow" }, h("h4", { text: a.titulo }), h("p", { text: a.detalhe }), a.ganho ? h("div", { class: "gain", text: t("dash.expectedGain", { ganho: a.ganho }) }) : null,
        links.length ? h("div", { class: "links" }, links) : null));
  }

  function buildPerfil(p) {
    const qtd = len(p.aplicar);
    return h("div", { class: "panel" },
      h("h3", { text: p.nome }), h("p", { class: "muted", text: p.descricao }),
      h("div", { class: "badges", style: "margin:8px 0" },
        h("span", { class: "badge b-info", text: p.reverter_tudo ? t("profile.revertsAll") : t("profile.count", { n: qtd }) }),
        p.modo_seguro_anticheat ? h("span", { class: "badge b-ac-ok", text: t("badge.acSafe") }) : h("span", { class: "badge b-ac-bad", text: t("profile.mayConflict") }),
        p.chave === "so_ganho" ? h("span", { class: "badge b-seguro", text: t("profile.noPlacebo") }) : null),
      h("div", { class: "toolbar", style: "margin:0" },
        h("button", { class: "btn primary", type: "button", onclick: (ev) => aplicarPerfil(p, ev.currentTarget) }, t("profile.apply")),
        h("button", { class: "btn", type: "button", onclick: () => previsualizar(p.reverter_tudo ? (p.reverter || []) : (p.aplicar || []), p.reverter_tudo ? "reverter" : "aplicar") }, t("summary.preview"))));
  }

  async function aplicarPerfil(p, btn) {
    // Pré-checagem existente (anti-cheat detectado, notebook, ajuste que reduz segurança): mostra os avisos dos ajustes do perfil antes de confirmar.
    const avisos = [];
    (p.aplicar || []).forEach((id) => {
      const it = findItem(id);
      if (it && Array.isArray(it.avisos)) it.avisos.forEach((a) => avisos.push("• " + it.tweak.titulo + ": " + a));
    });
    const extra = avisos.length ? "\n\n" + t("profile.preChecks") + "\n" + avisos.slice(0, 8).join("\n") + (avisos.length > 8 ? "\n..." : "") : "";
    const ok = await confirmar(t("profile.confirmTitle", { nome: p.nome }), t("profile.confirmText", { descricao: p.descricao }) + extra, t("profile.applyConfirm"));
    if (!ok) return;
    btn.disabled = true;
    log("info", t("profile.applyingLog", { nome: p.nome }));
    try {
      const r = await call("perfilAplicar", { perfil: p.chave });
      (r.detalhes || []).forEach((d) => log("info", "  " + d));
      (r.erros || []).forEach((d) => log("err", "  " + d));
      const cnt = { a: len(r.aplicados), r: len(r.revertidos), i: len(r.ignorados) };
      log(r.ok ? "ok" : "warn", t("profile.summaryLog", { nome: p.nome, ...cnt }));
      toast(t(r.ok ? "profile.appliedToast" : "profile.appliedErrToast", { nome: p.nome }), r.ok ? "ok" : "warn", t("profile.toastSub", cnt));
      if (r.requer_reinicio) toast(t("tweak.restartToast"), "warn");
    } catch (e) { log("err", t("profile.errLog", { nome: p.nome, msg: e.message })); toast(e.message, "err"); }
    btn.disabled = false;
    await loadState().catch(() => {});
    if (S.view === "dashboard") renderDashboard();
    else if (S.view === "analise") renderAnalise();
    else if (S.view === "medicao") renderMedicao();
  }

  async function restaurarFabrica() {
    const ok = await confirmar(t("factory.confirmTitle"), t("factory.confirmText"), t("factory.confirmBtn"));
    if (!ok) return;
    log("info", t("factory.logStart"));
    try {
      const r = await call("restaurarFabrica");
      (r.detalhes || []).forEach((d) => log("info", "  " + d));
      (r.erros || []).forEach((d) => log("err", "  " + d));
      log(r.ok ? "ok" : "warn", t("factory.logDone", { n: r.restaurados }));
      toast(r.ok ? t("factory.toastOk", { n: r.restaurados }) : t("factory.toastErr"), r.ok ? "ok" : "warn");
    } catch (e) { log("err", e.message); toast(e.message, "err"); }
    await loadState().catch(() => {});
    renderView();
  }

  // ============================================================ game booster
  async function renderBooster() {
    const c = $("#content");
    clear(c);
    c.appendChild(h("div", { class: "view-head" }, h("h2", { text: vTitle("booster") }), h("p", { text: vDesc("booster") })));
    c.appendChild(h("div", { class: "panel" },
      h("h3", { text: t("booster.transparency") }),
      h("div", { class: "tx" },
        h("div", { class: "row-t faz" }, h("b", { text: t("card.whatItDoes") }), t("booster.does")),
        h("div", { class: "row-t nao" }, h("b", { text: t("card.whatItDoesNot") }), t("booster.doesNot")),
        h("div", { class: "row-t quando" }, h("b", { text: t("card.whenToUse") }), t("booster.when")))));

    // Pré-checagem: PC ligado há muitos dias. Reiniciar é uma das causas reais de melhora percebida.
    const pre = h("div");
    c.appendChild(pre);
    call("boosterPreChecagem").then((r) => {
      if (S.view === "booster" && r && r.uptime && r.uptime.longo)
        pre.replaceChildren(h("div", { class: "banner warn", style: "margin-top:14px" }, h("b", { text: t("booster.uptimeTitle") + " " }), r.uptime.mensagem));
    }).catch(() => {});

    const timerChk = h("input", { type: "checkbox", id: "booster-timer", "aria-label": t("booster.timerLabel") });
    try { timerChk.checked = localStorage.getItem("tosco.boosterTimer") === "1"; } catch { /* sem armazenamento */ }
    timerChk.addEventListener("change", () => { try { localStorage.setItem("tosco.boosterTimer", timerChk.checked ? "1" : "0"); } catch { /* ignorar */ } });
    const timerBox = h("div", { class: "panel", style: "margin-top:14px" },
      h("label", { class: "list-row", for: "booster-timer" }, timerChk, h("b", { text: t("booster.timerLabel") })),
      h("p", { class: "muted", text: t("booster.timerHint") }));

    const status = h("div", { class: "panel", style: "margin-top:14px" }, h("div", { class: "loading", text: t("booster.readingStatus") }));
    const jogos = h("div", { class: "panel", style: "margin-top:14px" }, h("div", { class: "loading", text: t("booster.loadingList") }));
    c.appendChild(timerBox); c.appendChild(status); c.appendChild(jogos);

    const pintarJogos = (lista) => {
      const inp = h("input", { type: "text", placeholder: t("booster.exePlaceholder"), "aria-label": t("booster.exeAria"), spellcheck: "false" });
      const add = async () => {
        const exe = inp.value.trim();
        if (!exe) return;
        try { const l = await call("boosterAdicionarJogo", { exe }); log("ok", t("booster.gameAdded", { exe })); pintarJogos(l); } catch (e) { toast(e.message, "err"); }
      };
      inp.addEventListener("keydown", (e) => { if (e.key === "Enter") add(); });
      jogos.replaceChildren(h("h3", { text: t("booster.listTitle") }),
        ...lista.map((exe) => h("div", { class: "list-row" }, h("code", { text: exe }), h("span", { class: "grow" }),
          h("button", { class: "btn small ghost", type: "button", onclick: async () => { try { const l = await call("boosterRemoverJogo", { exe }); log("info", t("booster.gameRemoved", { exe })); pintarJogos(l); } catch (e) { toast(e.message, "err"); } } }, t("common.remove")))),
        h("div", { class: "toolbar" }, inp, h("button", { class: "btn", type: "button", onclick: add }, t("common.add"))));
    };

    const pintarStatus = (st) => {
      const jogosAtivos = st.jogos || [];
      status.replaceChildren(
        h("h3", { text: t("booster.session") }),
        h("div", { class: "badges" },
          h("span", { class: "badge " + (st.ativa ? "b-seguro" : "b-info"), text: st.ativa ? t("booster.sessionActive") : t("booster.sessionEnded") }),
          st.ativa ? h("span", { class: "badge " + (st.tocaProcessoDoJogo ? "b-moderado" : "b-ac-ok"), text: st.tocaProcessoDoJogo ? t("booster.touchesGame") : t("booster.acSafeNoTouch") }) : null,
          st.ativa && st.timerPedido ? h("span", { class: "badge " + (st.timerAtivo ? "b-seguro" : "b-info"), text: st.timerAtivo ? t("booster.timerActive", { ms: st.timerAtualMs }) : t("booster.timerWaiting") }) : null),
        h("div", { class: "toolbar" },
          st.ativa
            ? h("button", { class: "btn danger", type: "button", onclick: encerrar }, t("booster.endBtn"))
            : h("button", { class: "btn primary", type: "button", onclick: iniciar }, t("booster.startBtn"))),
        st.topologiaDescricao ? h("p", { class: "muted", text: t("booster.topology", { desc: st.topologiaDescricao }) }) : null,
        st.ativa ? h("p", { text: t("booster.counts", { jogos: jogosAtivos.length, apps: st.appsIsoladosNoFundo || 0 }) }) : null,
        ...jogosAtivos.map((j) => h("div", { class: "list-row" }, h("code", { text: `${j.processo} (PID ${j.pid})` }), h("span", { class: "grow muted", text: t("booster.originalPriority", { prio: j.prioridadeOriginal }) }),
          h("span", { class: "badge " + (j.prioridadeAplicada ? "b-seguro" : "b-info"), text: j.prioridadeAplicada ? t("booster.highApplied") : t("booster.priorityIntact") }))),
        (st.eventos || []).length ? h("pre", { class: "out", text: st.eventos.join("\n") }) : null);
    };

    const atualizar = async () => {
      try { const st = await call("boosterSessaoStatus"); if (S.view === "booster") pintarStatus(st); return st; } catch (e) { status.replaceChildren(h("div", { class: "banner bad", text: e.message })); return null; }
    };
    const iniciar = async () => {
      try {
        const st = await call("boosterSessaoIniciar", { timer: timerChk.checked });
        log("ok", t("booster.logStarted") + (st.tocaProcessoDoJogo ? "" : t("booster.logSafeSuffix")));
        toast(t("booster.toastActive"), "ok"); pintarStatus(st); poll();
      } catch (e) { toast(e.message, "err"); log("err", t("booster.logErr", { msg: e.message })); }
    };
    const encerrar = async () => {
      try { const st = await call("boosterSessaoEncerrar"); log("ok", t("booster.logEnded")); toast(t("booster.toastEnded"), "ok"); pintarStatus(st); stopPoll(); } catch (e) { toast(e.message, "err"); }
    };
    const poll = () => { stopPoll(); S.timer = setInterval(async () => { if (S.view !== "booster") { stopPoll(); return; } await atualizar(); }, 2000); };

    try { pintarJogos(await call("boosterJogos")); } catch (e) { jogos.replaceChildren(h("div", { class: "banner bad", text: e.message })); }
    const st = await atualizar();
    if (st && st.ativa) poll();
  }
  function stopPoll() { if (S.timer) { clearInterval(S.timer); S.timer = null; } }

  // ============================================================ diagnóstico / limpeza
  async function renderDiag() {
    const c = $("#content");
    clear(c);
    c.appendChild(h("div", { class: "view-head" }, h("h2", { text: vTitle("diag") }), h("p", { text: vDesc("diag") })));

    const secEstado = h("div", { class: "panel" }, h("h3", { text: t("diag.stateTitle") }), h("div", { class: "loading", text: t("diag.reading") }));
    const secTimer = h("div", { class: "panel" });
    const secMem = h("div", { class: "panel" });
    const secCache = h("div", { class: "panel" });
    const secNet = h("div", { class: "panel" });
    const grid = h("div", { class: "grid cols-2" }, secTimer, secMem);
    c.appendChild(grid);
    [secCache, secNet, secEstado].forEach((s) => { s.style.marginTop = "14px"; c.appendChild(s); });

    // ---- timer ----
    const pintarTimer = async () => {
      secTimer.replaceChildren(h("h3", { text: t("diag.timerTitle") }), h("div", { class: "loading", text: t("diag.reading") }));
      try {
        const tm = await call("diagTimer");
        secTimer.replaceChildren(h("h3", { text: t("diag.timerTitle") }),
          tm.indisponivel ? h("p", { class: "muted", text: t("diag.timerUnavailable") })
            : h("div", null, h("div", { class: "stat" }, h("div", { class: "v", text: num(tm.atualMs, 3) + " ms" }), h("div", { class: "l", text: t("diag.timerLine", { melhor: num(tm.melhorMs, 3), padrao: num(tm.padraoMs, 3) }) }))),
          h("p", { class: "muted", style: "margin-top:8px", text: t("diag.timerNote") }),
          h("div", { class: "toolbar" }, h("button", { class: "btn small", type: "button", onclick: pintarTimer }, t("common.refresh"))));
      } catch (e) { secTimer.replaceChildren(h("div", { class: "banner bad", text: e.message })); }
    };

    // ---- memória ----
    const pintarMem = async () => {
      secMem.replaceChildren(h("h3", { text: t("diag.memTitle") }), h("div", { class: "loading", text: t("diag.reading") }));
      try {
        const m = await call("diagMemoria");
        if (m.indisponivel) { secMem.replaceChildren(h("h3", { text: t("diag.memTitle") }), h("p", { class: "muted", text: t("diag.memUnavailable") })); return; }
        const pc = (x) => Math.max(0, Math.min(100, (x / m.totalMb) * 100)).toFixed(1) + "%";
        secMem.replaceChildren(h("h3", { text: t("diag.memTitle") }),
          h("div", { class: "bar", role: "img", "aria-label": t("diag.memBarAria") },
            h("i", { class: "a", style: "width:" + pc(m.ativaMb) }), h("i", { class: "s", style: "width:" + pc(m.standbyMb) }), h("i", { class: "m", style: "width:" + pc(m.modificadaMb) }), h("i", { class: "l", style: "width:" + pc(m.livreMb) })),
          h("div", { class: "legend" },
            h("span", { class: "a" }, h("em", { text: t("diag.legendActive", { v: fmtMb(m.ativaMb) }) })), h("span", { class: "s" }, h("em", { text: t("diag.legendStandby", { v: fmtMb(m.standbyMb), p: num(m.standbyPercentual) }) })),
            h("span", { class: "m" }, h("em", { text: t("diag.legendModified", { v: fmtMb(m.modificadaMb) }) })), h("span", { class: "l" }, h("em", { text: t("diag.legendFree", { v: fmtMb(m.livreMb) }) }))),
          h("p", { class: "muted", style: "margin-top:8px", text: t("diag.memNote") }),
          h("div", { class: "toolbar" },
            h("button", { class: "btn primary", type: "button", onclick: async (ev) => {
              ev.currentTarget.disabled = true;
              try {
                const r = await call("diagLimparStandby");
                log(r.ok ? "ok" : "err", t("diag.standbyLog", { msg: r.mensagem, antes: fmtMb(r.standbyAntesMb), depois: fmtMb(r.standbyDepoisMb), lib: fmtMb(r.liberadoMb) }));
                toast(r.ok ? t("diag.standbyToastOk", { lib: fmtMb(r.liberadoMb) }) : r.mensagem, r.ok ? "ok" : "err");
              } catch (e) { toast(e.message, "err"); }
              pintarMem();
            } }, t("diag.clearStandby")),
            h("button", { class: "btn small", type: "button", onclick: pintarMem }, t("common.refresh"))));
      } catch (e) { secMem.replaceChildren(h("div", { class: "banner bad", text: e.message })); }
    };

    // ---- caches ----
    const pintarCache = async () => {
      secCache.replaceChildren(h("h3", { text: t("diag.cacheTitle") }), h("div", { class: "loading", text: t("diag.measuring") }));
      try {
        const lista = await call("diagMedirCaches");
        const checks = new Map();
        const linhas = lista.map((m) => {
          const cb = h("input", { type: "checkbox", "aria-label": m.nome }); cb.checked = m.existe && m.mb > 0 && m.marcadoPadrao !== false; cb.disabled = !m.existe;
          checks.set(m.id, cb);
          return h("div", { class: "list-row" }, cb, h("div", { class: "grow" }, h("strong", { text: m.nome }), h("div", { class: "muted mono", text: m.caminho }), m.aviso ? h("div", { class: "muted", text: m.aviso }) : null),
            h("div", null, m.existe ? t("diag.cacheSize", { v: fmtMb(m.mb), n: m.arquivos }) : t("diag.cacheMissing")));
        });
        const total = lista.reduce((a, m) => a + (m.existe ? m.mb : 0), 0);
        secCache.replaceChildren(h("h3", { text: t("diag.cacheTitle") }), ...linhas,
          h("p", { class: "muted", style: "margin-top:8px", text: t("diag.cacheTotal", { total: fmtMb(total) }) }),
          h("div", { class: "toolbar" },
            h("button", { class: "btn primary", type: "button", onclick: async (ev) => {
              const btn = ev.currentTarget; // currentTarget vira null após qualquer await
              const ids = [...checks].filter(([, cb]) => cb.checked).map(([id]) => id);
              if (!ids.length) { toast(t("diag.cacheSelectOne"), "warn"); return; }
              if (!(await confirmar(t("diag.cacheConfirmTitle"), t("diag.cacheConfirmText"), t("diag.cacheConfirmBtn")))) return;
              btn.disabled = true;
              try {
                const r = await call("diagLimparCaches", { ids });
                (r.falhas || []).forEach((f) => log("warn", "  " + f));
                log("ok", t("diag.cacheLog", { mb: num(r.liberadoMb, 1), rem: r.arquivosRemovidos, uso: r.arquivosEmUso }));
                const partes = [t("diag.cacheRemoved", { n: r.arquivosRemovidos })];
                if (r.arquivosEmUso) partes.push(t("diag.cacheSkipped", { n: r.arquivosEmUso }));
                if ((r.falhas || []).length) partes.push(t("diag.cacheWarnings", { n: r.falhas.length, primeira: r.falhas[0] }));
                toast(t("diag.cacheFreed", { v: fmtMb(r.liberadoMb) }), (r.falhas || []).length ? "warn" : "ok", partes.join(" | "));
              } catch (e) { toast(e.message, "err"); }
              btn.disabled = false;
              pintarCache();
            } }, t("diag.cacheClearSelected")),
            h("button", { class: "btn small", type: "button", onclick: pintarCache }, t("diag.cacheRemeasure"))));
      } catch (e) { secCache.replaceChildren(h("div", { class: "banner bad", text: e.message })); }
    };

    // ---- rede ----
    const amostras = h("input", { type: "number", min: "3", max: "50", value: "10", style: "width:80px", "aria-label": t("diag.samplesAria") });
    const saidaNet = h("div");
    const testar = async (ev) => {
      ev.currentTarget.disabled = true;
      const btn = ev.currentTarget;
      clear(saidaNet); saidaNet.appendChild(h("div", { class: "loading", text: t("diag.netMeasuring") }));
      try {
        const n = Math.max(3, Math.min(50, parseInt(amostras.value, 10) || 10));
        const r = await call("diagTestarRede", { amostras: n });
        log("ok", t("diag.netLog") + r.map((x) => `${x.nome} ${x.mediaMs == null ? t("diag.netNoReply") : num(x.mediaMs, 1) + " ms"}`).join(" | "));
        const tab = h("table", { class: "t" },
          h("thead", null, h("tr", null, ["diag.thServer", "diag.thMethod", "diag.thAvg", "diag.thMinMax", "diag.thJitter", "diag.thLoss"].map((x) => h("th", { text: t(x) })))),
          h("tbody", null, r.map((x) => h("tr", null,
            h("td", null, x.nome, h("div", { class: "muted mono", text: x.host })), h("td", { text: x.metodo }),
            h("td", { text: x.mediaMs == null ? "-" : num(x.mediaMs, 1) + " ms" }),
            h("td", { text: x.minMs == null ? "-" : `${num(x.minMs, 1)} / ${num(x.maxMs, 1)} ms` }),
            h("td", { text: x.jitterMs == null ? "-" : num(x.jitterMs, 1) + " ms" }),
            h("td", { class: x.perdaPercentual > 0 ? "lvl-atencao" : "", text: num(x.perdaPercentual, 1) + "%" })))));
        clear(saidaNet); saidaNet.appendChild(tab);
      } catch (e) { clear(saidaNet); saidaNet.appendChild(h("div", { class: "banner bad", text: e.message })); }
      btn.disabled = false;
    };
    secNet.replaceChildren(h("h3", { text: t("diag.netTitle") }),
      h("p", { class: "muted", text: t("diag.netNote") }),
      h("div", { class: "toolbar" }, h("label", { text: t("diag.samples") }), amostras, h("button", { class: "btn primary", type: "button", onclick: testar }, t("diag.netTest"))), saidaNet);

    pintarTimer(); pintarMem(); pintarCache();
    try {
      const itens = await call("diagnosticos");
      secEstado.replaceChildren(h("h3", { text: t("diag.stateTitle") }), ...itens.map((d) =>
        h("div", { class: "list-row" }, h("div", { class: "grow" }, h("strong", { text: d.titulo }), h("div", { class: "lvl-" + d.nivel, text: d.valor }), h("div", { class: "muted", text: d.explicacao })))));
    } catch (e) { secEstado.replaceChildren(h("div", { class: "banner bad", text: e.message })); }
  }

  // ============================================================ extrator / snapshot
  function renderExtrator() {
    const c = $("#content");
    clear(c);
    c.appendChild(h("div", { class: "view-head" }, h("h2", { text: vTitle("extrator") }), h("p", { text: vDesc("extrator") })));
    c.appendChild(h("div", { class: "panel" },
      h("h3", { text: t("ext.howTitle") }),
      h("ol", { class: "muted", style: "margin:0;padding-left:20px" },
        h("li", { text: t("ext.step1") }),
        h("li", { text: t("ext.step2") }),
        h("li", { text: t("ext.step3") }),
        h("li", { text: t("ext.step4") })),
      h("div", { class: "toolbar" })));
    const info = h("p", { class: "muted" });
    const saida = h("div", { style: "margin-top:14px" });
    const bar = $(".toolbar", c);
    const btnSnap = h("button", { class: "btn primary", type: "button" }, t("ext.capture"));
    const btnDiff = h("button", { class: "btn", type: "button" }, t("ext.compare"));
    bar.append(btnSnap, btnDiff);
    c.appendChild(info); c.appendChild(saida);

    btnSnap.addEventListener("click", async () => {
      btnSnap.disabled = true; info.textContent = t("ext.capturing");
      try {
        const r = await call("snapshotIniciar");
        info.textContent = t("ext.captured", { valores: r.valores, raizes: r.raizes, bcd: r.bcd }) + (r.ignoradas ? " " + t("ext.skippedKeys", { n: r.ignoradas }) : "") + " " + t("ext.runTool");
        log("ok", t("ext.logSnap", { valores: r.valores, bcd: r.bcd }));
        toast(t("ext.toastCaptured"), "ok");
      } catch (e) { info.textContent = e.message; toast(e.message, "err"); }
      btnSnap.disabled = false;
    });

    btnDiff.addEventListener("click", async () => {
      btnDiff.disabled = true; clear(saida); info.textContent = t("ext.comparing");
      try {
        const r = await call("snapshotDiff");
        if (!r.ok) { info.textContent = r.erro; toast(r.erro, "warn"); btnDiff.disabled = false; return; }
        info.textContent = t("ext.diffSummary", { bruto: r.total_bruto, ruido: r.ruido_descartado, validas: r.validas.length, placebos: r.placebos.length, info: r.informativas.length }) + (r.ignoradas ? " " + t("ext.skippedKeys", { n: r.ignoradas }) : "");
        log("ok", t("ext.logDiff", { validas: r.validas.length, placebos: r.placebos.length, info: r.informativas.length, ruido: r.ruido_descartado }));
        pintarDiff(saida, r);
      } catch (e) { info.textContent = e.message; toast(e.message, "err"); }
      btnDiff.disabled = false;
    });
  }

  function pintarDiff(box, r) {
    const checks = new Map();
    const linha = (m, selecionavel) => {
      let cb = null;
      if (selecionavel) { cb = h("input", { type: "checkbox", "aria-label": m.nome }); cb.checked = true; checks.set(m.chave, cb); }
      return h("div", { class: "list-row" }, cb, h("div", { class: "grow" },
        h("strong", { text: `[${m.tipo}] ${m.nome}` }), h("div", { class: "muted mono", text: m.local }),
        h("div", { class: "mono", text: `${m.antes ?? t("ext.nonexistent")}  ->  ${m.depois ?? t("ext.removed")}` }),
        m.motivo ? h("div", { class: "muted", text: m.motivo }) : null),
        m.classe === "placebo" ? h("span", { class: "badge b-placebo", text: t("ext.placeboBadge") }) : null);
    };
    const sec = (titulo, lista, selecionavel, vazio) => h("div", { class: "panel", style: "margin-bottom:14px" }, h("h3", { text: `${titulo} (${lista.length})` }),
      lista.length ? lista.map((m) => linha(m, selecionavel)) : h("div", { class: "muted", text: vazio }));
    clear(box);
    box.appendChild(sec(t("ext.secValid"), r.validas, true, t("ext.noneValid")));
    box.appendChild(sec(t("ext.secPlacebo"), r.placebos, false, t("ext.nonePlacebo")));
    if (r.informativas.length) box.appendChild(sec(t("ext.secInfo"), r.informativas, false, ""));
    if (r.validas.length) {
      const saida = h("pre", { class: "out", hidden: true });
      box.appendChild(h("div", { class: "toolbar" },
        h("button", { class: "btn primary", type: "button", onclick: async (ev) => {
          const chaves = [...checks].filter(([, cb]) => cb.checked).map(([k]) => k);
          if (!chaves.length) { toast(t("ext.selectOne"), "warn"); return; }
          const btnExp = ev.currentTarget;
          btnExp.disabled = true;
          try {
            const e = await call("snapshotExportar", { chaves });
            if (!e.ok) { toast(e.erro, "err"); log("err", t("ext.exportErr", { msg: e.erro })); }
            else {
              saida.hidden = false; saida.textContent = t("ext.exportOut", { caminho: e.caminho, add: e.adicionados, ja: e.ja_existentes, ids: (e.ids || []).join(", "), aviso: e.aviso });
              log("ok", t("ext.exportLog", { n: e.adicionados, caminho: e.caminho })); toast(t("ext.exportToast", { n: e.adicionados, aviso: e.aviso }), "ok");
            }
          } catch (x) { toast(x.message, "err"); }
          btnExp.disabled = false;
        } }, t("ext.exportBtn"))), saida);
    }
  }

  // ============================================================ guia de BIOS (somente leitura) + referência
  const BIOS_ST = { ativo: "bios.st.ativo", desativado: "bios.st.desativado", indeterminado: "bios.st.indeterminado", info: "bios.st.info" };
  const BIOS_ST_CLASS = { ativo: "ok", desativado: "atencao", indeterminado: "info", info: "info" };
  const BIOS_CLS = { ganho_comprovado: "bios.cls.ganho", marginal: "bios.cls.marginal", placebo: "bios.cls.placebo", risco: "bios.cls.risco" };
  const BIOS_RISK = { baixo: "bios.risk.baixo", medio: "bios.risk.medio", alto: "bios.risk.alto" };
  const biosClsCss = (c) => "b-cls-" + (c === "risco" ? "risco_seguranca" : c);

  async function renderBios() {
    const c = $("#content");
    clear(c);
    c.appendChild(h("div", { class: "view-head" }, h("h2", { text: vTitle("bios") }), h("p", { text: vDesc("bios") })));
    c.appendChild(h("div", { class: "banner info", text: t("bios.readonly") }));

    const secDet = h("div", { class: "panel" }, h("h3", { text: t("bios.detectTitle") }), h("div", { class: "loading", text: t("bios.reading") }));
    const secRef = h("div", { class: "panel", style: "margin-top:14px" });
    c.appendChild(secDet); c.appendChild(secRef);

    try {
      const rep = await call("biosGuia");
      secDet.replaceChildren(h("h3", { text: t("bios.detectTitle") }), ...rep.itens.map((it) => {
        const det = h("details", null, h("summary", { class: "muted", text: t("bios.lblMeaning") + " / " + t("bios.lblWhere") }),
          h("p", { text: t("bios.lblMeaning") + ": " + it.significado }), h("p", { text: t("bios.lblWhere") + ": " + it.onde }),
          h("p", { text: t("bios.lblGain") + ": " + it.ganho }), h("p", { text: t("bios.lblRisk") + ": " + it.risco }));
        return h("div", { class: "achado " + (BIOS_ST_CLASS[it.status] || "info") },
          h("div", { class: "dot" }),
          h("div", { class: "grow" },
            h("h4", { text: it.titulo + " - " + t(BIOS_ST[it.status] || "bios.st.info") }),
            h("p", { text: it.valor }), h("p", { text: it.resumo }), det));
      }));
    } catch (e) { secDet.replaceChildren(h("h3", { text: t("bios.detectTitle") }), h("div", { class: "banner bad", text: e.message })); }

    // ---- referência (lista pesquisável + PDF) ----
    let data = null;
    try { const r = await fetch("bios/bios_items." + LANG + ".json", { cache: "no-store" }); data = await r.json(); } catch { data = null; }
    const head = h("h3", { text: t("bios.refTitle") });
    if (!data) { secRef.replaceChildren(head, h("div", { class: "banner bad", text: t("bios.loadFail") })); return; }
    const btn = h("button", { class: "btn primary", type: "button" }, t("bios.openPdf"));
    btn.addEventListener("click", async () => {
      btn.disabled = true;
      try {
        const r = await call("biosAbrirPdf");
        if (r.ok) { log("ok", t("bios.logOpen", { caminho: r.caminho })); toast(t("bios.pdfOpened"), "ok"); }
        else { log("warn", r.mensagem); toast(r.mensagem, "warn"); }
      } catch (e) { toast(t("bios.pdfFail", { msg: e.message }), "err"); }
      btn.disabled = false;
    });
    const busca = h("input", { type: "text", placeholder: t("bios.search"), autocomplete: "off", spellcheck: "false", style: "min-width:280px;padding:6px 10px;border-radius:8px;border:1px solid var(--line);background:var(--panel2);color:var(--text)" });
    let fCls = "todos", fCat = "todas";
    const lista = h("div", { style: "margin-top:12px" });
    const info = h("p", { class: "muted" });
    const chips = h("div", { class: "filters" });
    const catSel = h("select", { class: "lang-select", "aria-label": t("bios.catAll") }, h("option", { value: "todas", text: t("bios.catAll") }), ...data.categorias.map((k) => h("option", { value: k.id, text: k.nome + " (" + k.total + ")" })));
    catSel.addEventListener("change", () => { fCat = catSel.value; pintar(); });
    const mkChip = (id, txt, cls) => {
      const b = h("button", { class: "chip" + (cls ? " chip-cls b-cls " + cls : ""), type: "button", text: txt });
      b.addEventListener("click", () => { fCls = id; $$(".chip", chips).forEach((x) => x.classList.toggle("on", x === b)); pintar(); });
      if (id === "todos") b.classList.add("on");
      return b;
    };
    chips.append(mkChip("todos", t("bios.all"), ""), ...Object.keys(BIOS_CLS).map((k) => mkChip(k, t(BIOS_CLS[k]), biosClsCss(k))), catSel);
    const campo = (rot, txt) => h("div", { class: "row-t" }, h("b", { text: rot + ": " }), txt);
    function pintar() {
      const q = norm(busca.value);
      const itens = data.itens.filter((i) => (fCls === "todos" || i.classificacao === fCls) && (fCat === "todas" || i.categoria === fCat)
        && (!q || norm(i.nome + " " + i.aliases.join(" ") + " " + i.faz).includes(q)));
      info.textContent = t("bios.count", { n: itens.length, total: data.total });
      clear(lista);
      if (!itens.length) { lista.appendChild(h("div", { class: "empty", text: t("bios.empty") })); return; }
      for (const i of itens) {
        lista.appendChild(h("details", { class: "card", style: "margin-bottom:8px;padding:8px 12px" },
          h("summary", { style: "cursor:pointer" }, h("b", { text: i.nome }), " ", h("span", { class: "badge b-cls " + biosClsCss(i.classificacao), text: t(BIOS_CLS[i.classificacao]) }), " ",
            h("span", { class: "badge", text: t("bios.lblRisk") + ": " + t(BIOS_RISK[i.risco]) }), i.anticheat ? h("span", { class: "badge b-ac-bad", text: t("bios.fAc") }) : null),
          h("div", { class: "tx" },
            campo(t("bios.fAlias"), i.aliases.join(" / ")), campo(t("bios.fDoes"), i.faz), campo(t("bios.fNot"), i.nao_faz), campo(t("bios.fEffect"), i.efeito),
            campo(t("bios.fRec"), i.recomendado), campo(t("bios.fDef"), i.padrao), campo(t("bios.fWhen"), i.quando))));
      }
    }
    busca.addEventListener("input", pintar);
    secRef.replaceChildren(head, h("p", { class: "muted", text: t("bios.refText", { n: data.total }) }),
      h("div", { class: "toolbar" }, btn), h("div", { class: "filters", style: "margin-top:10px" }, busca), chips, info, lista);
    pintar();
  }

  // ============================================================ diagnóstico do sistema (somente leitura)
  const NIVEL_AN = { ok: "an.lvl.ok", atencao: "an.lvl.atencao", problema: "an.lvl.problema" };
  const VEREDITO = { aplicar: "an.v.aplicar", ja_aplicado: "an.v.ja_aplicado", nao_ajuda: "an.v.nao_ajuda", so_com_sintomas: "an.v.so_com_sintomas", manual_risco: "an.v.manual_risco", nenhuma: "an.v.nenhuma" };
  const VEREDITO_CSS = { aplicar: "b-seguro", ja_aplicado: "b-ac-ok", nao_ajuda: "b-placebo", so_com_sintomas: "b-info", manual_risco: "b-ac-bad", nenhuma: "b-info" };
  const fmtData = (iso) => { try { return new Date(iso).toLocaleString(LOCALE_TAG[LANG]); } catch { return String(iso); } };
  const rotuloMed = (r) => (r === "antes" ? t("me.lblBefore") : r === "depois" ? t("me.lblAfter") : r);

  function buildAcao(a) {
    const links = [];
    if (a.tweakId && findItem(a.tweakId)) links.push(h("button", { class: "btn small ghost", type: "button", onclick: () => goToTweak(a.tweakId) }, t("an.goTweak")));
    if (a.secao && VIEWS[a.secao]) links.push(h("button", { class: "btn small", type: "button", onclick: () => navigate(a.secao) }, t("an.goSection", { secao: vTitle(a.secao) })));
    return h("div", { class: "acao" },
      h("span", { class: "badge " + (VEREDITO_CSS[a.veredito] || "b-info"), text: t(VEREDITO[a.veredito] || "an.v.nenhuma") }),
      a.classificacao ? h("span", { class: "badge b-cls b-cls-" + a.classificacao, text: CLASSE[a.classificacao] ? t(CLASSE[a.classificacao]) : a.classificacao }) : null,
      h("span", { class: "grow" }, a.titulo ? h("b", { text: a.titulo + ": " }) : null, a.texto),
      links);
  }

  function buildAchadoSis(a) {
    return h("div", { class: "achado " + a.nivel },
      h("span", { class: "dot" }),
      h("div", { class: "grow" },
        h("h4", null, a.titulo, " ", h("span", { class: "lvl-" + a.nivel, text: "- " + t(NIVEL_AN[a.nivel] || "an.lvl.ok") })),
        h("p", { class: "valor", text: a.valor }),
        h("p", { text: a.explicacao }),
        (a.detalhes || []).length ? h("ul", { class: "det" }, a.detalhes.map((d) => h("li", { text: d }))) : null,
        (a.acoes || []).length ? h("div", { class: "acoes" }, a.acoes.map(buildAcao)) : null));
  }

  /** Painel "Exportar relatório" (compartilhado): formato, pasta, e quais medições entram. opts.ids() devolve {antes, depois}. */
  function painelExportar(box, opts) {
    if (box.childElementCount) { clear(box); return; }
    let pasta = "";
    const fmt = h("select", { class: "lang-select", "aria-label": t("an.exportFormat") },
      h("option", { value: "ambos", text: t("an.fmtBoth") }), h("option", { value: "html", text: t("an.fmtHtml") }), h("option", { value: "md", text: t("an.fmtMd") }));
    const lblPasta = h("span", { class: "muted mono" });
    const mostrarPasta = () => { lblPasta.textContent = t("an.exportFolder", { pasta: pasta || t("an.exportFolderDefault") }); };
    mostrarPasta();
    const incluir = opts.perguntar ? h("input", { type: "checkbox", "aria-label": t("an.exportInclude") }) : null;
    if (incluir) incluir.checked = true;
    const lista = h("div");
    const escolher = h("button", { class: "btn small", type: "button" }, t("an.exportChoose"));
    escolher.addEventListener("click", async () => {
      try { const r = await call("escolherPasta"); if (r && r.pasta) { pasta = r.pasta; mostrarPasta(); } } catch (e) { toast(e.message, "err"); }
    });
    const gerar = h("button", { class: "btn primary", type: "button" }, t("an.exportDo"));
    gerar.addEventListener("click", async () => {
      gerar.disabled = true;
      try {
        const ids = !incluir || incluir.checked ? await opts.ids() : { antes: "", depois: "" };
        const r = await call("exportarRelatorio", { formato: fmt.value, pasta, antes: ids.antes || "", depois: ids.depois || "" });
        if (!r.ok) { toast(t("an.exportFail", { msg: r.erro }), "err"); }
        else {
          log("ok", t("an.exportLog", { caminho: r.pasta }));
          toast(t("an.exportOk", { n: r.arquivos.length }), "ok");
          lista.replaceChildren(...r.arquivos.map((arq) => h("div", { class: "list-row" }, h("code", { text: arq.split("\\").pop() }), h("span", { class: "grow" }),
            h("button", { class: "btn small", type: "button", onclick: () => call("abrirArquivo", { caminho: arq }).catch(() => {}) }, t("an.openFile")),
            h("button", { class: "btn small ghost", type: "button", onclick: () => call("revelarArquivo", { caminho: arq }).catch(() => {}) }, t("an.revealFile")))));
        }
      } catch (e) { toast(t("an.exportFail", { msg: e.message }), "err"); }
      gerar.disabled = false;
    });
    box.appendChild(h("div", { class: "panel", style: "margin-top:14px" },
      h("h3", { text: t("an.exportTitle") }),
      h("p", { class: "muted", text: t("an.exportDesc") }),
      h("div", { class: "toolbar" }, h("label", { text: t("an.exportFormat") }), fmt, escolher, lblPasta),
      incluir ? h("label", { class: "list-row" }, incluir, h("span", { text: t("an.exportInclude") })) : null,
      h("div", { class: "toolbar" }, gerar), lista));
  }

  async function ultimasMedicoes() {
    const lista = await call("medicoesListar");
    const antes = lista.find((d) => d.medicao.rotulo === "antes");
    const depois = lista.find((d) => d.medicao.rotulo === "depois");
    return { antes: antes ? antes.medicao.id : "", depois: depois ? depois.medicao.id : "" };
  }

  async function aplicarSoGanho(btn) {
    try {
      const ps = await call("perfisListar");
      const p = ps.find((x) => x.chave === "so_ganho");
      if (p) await aplicarPerfil(p, btn);
    } catch (e) { toast(e.message, "err"); }
  }

  async function renderAnalise() {
    const c = $("#content");
    clear(c);
    c.appendChild(h("div", { class: "view-head" }, h("h2", { text: vTitle("analise") }), h("p", { text: vDesc("analise") })));
    c.appendChild(h("div", { class: "banner info", text: t("an.readonly") }));
    const out = h("div", { style: "margin-top:14px" });
    const exp = h("div");
    const btnRun = h("button", { class: "btn primary", type: "button" }, t("an.run"));
    const btnGain = h("button", { class: "btn", type: "button" }, t("an.onlyGain"));
    btnGain.addEventListener("click", async () => { btnGain.disabled = true; await aplicarSoGanho(btnGain); btnGain.disabled = false; });
    c.appendChild(h("div", { class: "toolbar" }, btnRun, btnGain,
      h("button", { class: "btn", type: "button", onclick: () => navigate("medicao") }, t("an.goMeasure")),
      h("button", { class: "btn ghost", type: "button", onclick: () => painelExportar(exp, { perguntar: true, ids: ultimasMedicoes }) }, t("an.export"))));
    c.appendChild(exp);
    c.appendChild(out);

    const pintar = (r) => {
      const a = r.ambiente || {};
      out.replaceChildren(
        h("div", { class: "grid stats" },
          stat(r.resumo.ok, t("an.lvl.ok")), stat(r.resumo.atencao, t("an.lvl.atencao")), stat(r.resumo.problema, t("an.lvl.problema")), stat(r.resumo.pontosDeAtencao, t("an.statPoints"))),
        h("p", { class: "muted mono", style: "margin:10px 0", text: t("an.env", { os: a.windowsNome || t("common.na"), cpu: a.cpu || t("common.na"), ram: num(a.ramGb, 1) }) }),
        ...r.achados.map(buildAchadoSis),
        (r.naoMedidos || []).length ? h("div", { class: "banner warn", text: t("an.notMeasured", { lista: r.naoMedidos.join(", ") }) }) : null,
        h("div", { class: "banner info", text: t("an.honest") }));
    };
    const rodar = async () => {
      btnRun.disabled = true;
      out.replaceChildren(h("div", { class: "loading", text: t("an.running") }));
      try {
        const r = await call("diagnosticoSistema");
        if (S.view !== "analise") return;
        pintar(r);
        log("ok", t("an.logDone", { atencao: r.resumo.atencao, problema: r.resumo.problema }));
      } catch (e) {
        out.replaceChildren(h("div", { class: "banner bad", text: t("an.fail", { msg: e.message }) }));
        log("err", t("an.fail", { msg: e.message }));
      }
      btnRun.disabled = false;
    };
    btnRun.addEventListener("click", rodar);
    await rodar();
  }

  // ============================================================ medição antes/depois (latência do sistema; não é FPS)
  const VER_MED = { melhorou: "me.v.melhorou", piorou: "me.v.piorou", dentro_da_margem: "me.v.dentro", informativo: "me.v.info" };
  const fmtN = (v) => num(v, Math.abs(v) >= 100 ? 1 : 3);

  function tabelaMedicao(det) {
    return h("div", null,
      h("table", { class: "t" },
        h("thead", null, h("tr", null, ["me.colMetric", "me.colValue", "me.colErr", "me.colSamples"].map((k) => h("th", { text: t(k) })))),
        h("tbody", null, det.itens.map((i) => h("tr", null,
          h("td", { title: i.descricao, text: i.nome }),
          h("td", { text: fmtN(i.valor) + " " + i.unidade }),
          h("td", { text: i.erro == null ? "-" : "± " + fmtN(i.erro) }),
          h("td", { text: String(i.n) }))))),
      (det.notas || []).length ? h("div", null, h("h4", { style: "margin-top:10px", text: t("me.noteTitle") }), h("ul", { class: "det" }, det.notas.map((n) => h("li", { text: n })))) : null);
  }

  function tabelaComparacao(cmp) {
    return h("table", { class: "t" },
      h("thead", null, h("tr", null, ["me.colMetric", "me.colBefore", "me.colAfter", "me.colDelta", "me.colMargin", "me.colResult"].map((k) => h("th", { text: t(k) })))),
      h("tbody", null, cmp.itens.map((i) => h("tr", null,
        h("td", { title: i.descricao, text: i.nome + " (" + i.unidade + ")" }),
        h("td", { text: fmtN(i.antes) }), h("td", { text: fmtN(i.depois) }),
        h("td", { text: (i.delta >= 0 ? "+" : "") + fmtN(i.delta) + (i.deltaPct == null ? "" : " (" + (i.deltaPct >= 0 ? "+" : "") + num(i.deltaPct, 1) + "%)") }),
        h("td", { text: "± " + fmtN(i.margem) }),
        h("td", { class: "v-" + i.veredito, text: t(VER_MED[i.veredito] || "me.v.info") })))));
  }

  async function renderMedicao() {
    const c = $("#content");
    clear(c);
    c.appendChild(h("div", { class: "view-head" }, h("h2", { text: vTitle("medicao") }), h("p", { text: vDesc("medicao") })));
    c.appendChild(h("div", { class: "banner warn", text: t("me.notFps") }));
    c.appendChild(h("div", { class: "banner info", text: t("me.readonly") }));

    const fluxo = h("div", { class: "panel" });
    const exec = h("div", { class: "panel", style: "margin-top:14px", hidden: true });
    const hist = h("div", { class: "panel", style: "margin-top:14px" });
    const cmp = h("div", { style: "margin-top:14px" });
    const exp = h("div");
    c.append(fluxo, exec, hist, cmp, exp);

    let lista = [];
    let medindo = false;
    const ultimo = (rot) => lista.find((d) => d.medicao.rotulo === rot);
    const rotulo = h("input", { type: "text", placeholder: t("me.labelPlaceholder"), "aria-label": t("me.labelPlaceholder"), maxlength: "40", style: "min-width:220px" });

    const medir = async (rot) => {
      if (medindo) return;
      medindo = true; pintarTudo();
      let resto = 14;
      const prog = h("div", { class: "loading", text: t("me.running", { s: resto }) });
      exec.hidden = false;
      exec.replaceChildren(h("h3", { text: t("me.resultTitle") }), prog);
      const iv = setInterval(() => { resto = Math.max(0, resto - 1); prog.textContent = t("me.running", { s: resto }); }, 1000);
      try {
        const det = await call("medirLatencia", { rotulo: rot });
        log("ok", t("me.logSaved", { rotulo: rotuloMed(det.medicao.rotulo) }));
        toast(t("me.done", { s: num(det.medicao.duracaoSeg, 1) }), "ok");
        if (S.view === "medicao") exec.replaceChildren(h("h3", { text: t("me.resultTitle") }),
          h("p", { class: "muted", text: t("me.timerNow", { ms: num(det.medicao.timerAtualMs, 3) }) }), tabelaMedicao(det));
      } catch (e) {
        toast(t("me.fail", { msg: e.message }), "err"); log("err", t("me.fail", { msg: e.message }));
        if (S.view === "medicao") exec.replaceChildren(h("div", { class: "banner bad", text: t("me.fail", { msg: e.message }) }));
      }
      clearInterval(iv);
      medindo = false;
      if (S.view !== "medicao") return;
      await recarregar();
    };

    const comparar = async (idA, idD) => {
      if (!idA || !idD || idA === idD) { toast(t("me.compareNeed"), "warn"); return; }
      try {
        const r = await call("medicoesComparar", { antes: idA, depois: idD });
        if (!r.comparacao) { toast(t("me.compareNeed"), "warn"); return; }
        const k = r.comparacao;
        cmp.replaceChildren(h("div", { class: "panel" },
          h("h3", { text: t("me.compareTitle") }),
          h("p", { class: "muted", text: `${rotuloMed(k.rotuloAntes)} (${fmtData(k.dataAntes)})  ->  ${rotuloMed(k.rotuloDepois)} (${fmtData(k.dataDepois)})` }),
          h("div", { class: "banner " + (k.piorou > 0 ? "warn" : "info"), style: "margin-top:10px", text: k.conclusao }),
          h("p", { text: t("me.summary", { melhorou: k.melhorou, piorou: k.piorou, dentro: k.dentroDaMargem }) }),
          tabelaComparacao(k),
          h("ul", { class: "det" }, k.avisos.map((a) => h("li", { text: a }))),
          h("p", { class: "muted", text: t("me.margin") }),
          h("p", { class: "muted", text: t("me.repeat3") }),
          h("div", { class: "toolbar" },
            h("button", { class: "btn", type: "button", onclick: () => painelExportar(exp, { ids: async () => ({ antes: idA, depois: idD }) }) }, t("an.export")))));
        cmp.scrollIntoView({ block: "nearest" });
      } catch (e) { toast(e.message, "err"); }
    };

    const pintarFluxo = () => {
      const a = ultimo("antes"), d = ultimo("depois");
      const feitoAplicar = !!(a && d && a.medicao.tweaksAtivos != null && d.medicao.tweaksAtivos != null && a.medicao.tweaksAtivos !== d.medicao.tweaksAtivos);
      const feitoDepois = !!(a && d && new Date(d.medicao.dataUtc) > new Date(a.medicao.dataUtc));
      const estado = (ok) => h("span", { class: "badge " + (ok ? "b-seguro" : "b-info"), text: ok ? t("me.stepDone") : t("me.stepTodo") });
      const gainBtn = h("button", { class: "btn small", type: "button", disabled: medindo }, t("me.applyGain"));
      gainBtn.addEventListener("click", async () => { gainBtn.disabled = true; await aplicarSoGanho(gainBtn); });
      fluxo.replaceChildren(h("h3", { text: t("me.flowTitle") }),
        h("div", { class: "list-row" }, h("span", { class: "grow", text: t("me.step1") }), estado(!!a),
          h("button", { class: "btn small primary", type: "button", disabled: medindo, onclick: () => medir("antes") }, t("me.measureBefore"))),
        h("div", { class: "list-row" }, h("span", { class: "grow", text: t("me.step2") }), estado(feitoAplicar),
          h("button", { class: "btn small", type: "button", disabled: medindo, onclick: () => navigate("dashboard") }, t("me.goApply")), gainBtn),
        h("div", { class: "list-row" }, h("span", { class: "grow", text: t("me.step3") }), estado(feitoDepois),
          h("button", { class: "btn small primary", type: "button", disabled: medindo, onclick: () => medir("depois") }, t("me.measureAfter"))),
        h("div", { class: "list-row" }, h("span", { class: "grow", text: t("me.step4") }), estado(false),
          h("button", { class: "btn small", type: "button", disabled: medindo || !(a && d), onclick: () => comparar(a.medicao.id, d.medicao.id) }, t("me.showReport"))),
        h("div", { class: "toolbar" }, rotulo,
          h("button", { class: "btn small", type: "button", disabled: medindo, onclick: () => medir(rotulo.value.trim() || "teste") }, t("me.measureCustom"))));
    };

    const pintarHist = () => {
      if (!lista.length) { hist.replaceChildren(h("h3", { text: t("me.historyTitle") }), h("div", { class: "muted", text: t("me.historyEmpty") })); return; }
      const a = ultimo("antes"), d = ultimo("depois");
      const opts = (sel) => lista.map((x) => { const o = h("option", { value: x.medicao.id, text: `${rotuloMed(x.medicao.rotulo)} - ${fmtData(x.medicao.dataUtc)}` }); if (x.medicao.id === sel) o.selected = true; return o; });
      const selA = h("select", { class: "lang-select", "aria-label": t("me.pickBefore") }, opts(a ? a.medicao.id : lista[lista.length - 1].medicao.id));
      const selD = h("select", { class: "lang-select", "aria-label": t("me.pickAfter") }, opts(d ? d.medicao.id : lista[0].medicao.id));
      hist.replaceChildren(h("h3", { text: t("me.historyTitle") }),
        ...lista.map((x) => h("div", { class: "list-row" },
          h("div", { class: "grow" }, h("strong", { text: rotuloMed(x.medicao.rotulo) }),
            h("div", { class: "muted", text: t("me.rowInfo", { data: fmtData(x.medicao.dataUtc), ativos: x.medicao.tweaksAtivos == null ? "-" : x.medicao.tweaksAtivos, timer: num(x.medicao.timerAtualMs, 3) }) })),
          h("button", { class: "btn small ghost", type: "button", onclick: async () => {
            if (!(await confirmar(t("me.deleteTitle"), t("me.deleteText"), t("me.delete")))) return;
            try { await call("medicaoRemover", { id: x.medicao.id }); await recarregar(); } catch (e) { toast(e.message, "err"); }
          } }, t("me.delete")))),
        h("div", { class: "toolbar" }, h("label", { text: t("me.pickBefore") }), selA, h("label", { text: t("me.pickAfter") }), selD,
          h("button", { class: "btn primary", type: "button", onclick: () => comparar(selA.value, selD.value) }, t("me.compare"))));
    };

    const pintarTudo = () => { pintarFluxo(); pintarHist(); };
    const recarregar = async () => {
      try { lista = await call("medicoesListar"); } catch (e) { lista = []; toast(e.message, "err"); }
      if (S.view === "medicao") pintarTudo();
    };
    await recarregar();
  }

  // ============================================================ sobre
  async function renderSobre() {
    const c = $("#content");
    clear(c);
    c.appendChild(h("div", { class: "view-head" }, h("h2", { text: vTitle("sobre") }), h("p", { text: vDesc("sobre") })));
    let versao = "";
    try { versao = (await call("sobre")).versao || ""; } catch { versao = ""; }
    if (S.view !== "sobre") return;
    // o logo do cabeçalho é markup estático do próprio index.html; o clone reaproveita os mesmos gradientes
    const logoSrc = $(".brand .logo");
    const logo = logoSrc ? logoSrc.cloneNode(true) : null;
    if (logo) logo.setAttribute("class", "logo about-logo");
    c.appendChild(h("div", { class: "panel about-hero" }, logo,
      h("div", null,
        h("div", { class: "about-title" }, h("h3", { class: "about-name", text: "Tosco OptmZDebloatW11" }), versao ? h("span", { class: "badge", text: t("about.version", { v: versao }) }) : null),
        h("p", { class: "about-slogan", text: t("brand.slogan") }))));

    const card = (tk, dk) => h("div", { class: "about-card" }, h("h4", { text: t(tk) }), h("p", { text: t(dk) }));
    const abrir = async (chave) => {
      try { const r = await call("abrirLink", { chave }); if (!r.ok) toast(t("about.linkFail"), "warn"); } catch { toast(t("about.linkFail"), "warn"); }
    };
    const linkBtn = (chave, txt) => h("button", { class: "btn small", type: "button", onclick: () => abrir(chave) }, txt);
    const insp = (chave, nome, dk) => h("div", { class: "about-insp" }, h("div", null, h("b", { text: nome }), h("p", { class: "muted", text: t(dk) })), linkBtn(chave, "GitHub"));

    c.appendChild(h("div", { class: "panel" }, h("h3", { text: t("about.purpose.title") }), h("p", { text: t("about.purpose.text") }),
      h("div", { class: "about-grid" }, card("about.p1.t", "about.p1.d"), card("about.p2.t", "about.p2.d"), card("about.p3.t", "about.p3.d"), card("about.p4.t", "about.p4.d"))));
    c.appendChild(h("div", { class: "panel" }, h("h3", { text: t("about.uses.title") }),
      h("div", { class: "about-grid" }, card("about.u1.t", "about.u1.d"), card("about.u2.t", "about.u2.d"), card("about.u3.t", "about.u3.d"),
        card("about.u4.t", "about.u4.d"), card("about.u5.t", "about.u5.d"), card("about.u6.t", "about.u6.d")),
      h("div", { class: "banner info about-local" }, h("b", { text: t("about.local.title") + ". " }), t("about.local.text"))));
    c.appendChild(h("div", { class: "panel" }, h("h3", { text: t("about.insp.title") }), h("p", { class: "muted", text: t("about.insp.text") }),
      insp("win11debloat", "Win11Debloat", "about.insp.win11debloat"), insp("winutil", "winutil", "about.insp.winutil"), insp("atlas", "Atlas", "about.insp.atlas")));
    c.appendChild(h("div", { class: "panel" }, h("h3", { text: t("about.license.title") }), h("p", { text: t("about.license.text") }),
      h("div", { class: "toolbar" }, linkBtn("github", t("about.btn.github")), linkBtn("licenca", t("about.btn.license")))));
    c.appendChild(h("div", { class: "banner warn" }, h("b", { text: t("about.risk.title") + ". " }), t("about.risk.text")));
  }

  // ============================================================ navegação
  function navigate(view) {
    if (!VIEWS[view]) return;
    stopPoll();
    closeDetail();
    S.view = view;
    $$(".nav-item").forEach((b) => {
      const on = b.dataset.view === view;
      b.classList.toggle("active", on);
      if (on) b.setAttribute("aria-current", "page"); else b.removeAttribute("aria-current");
    });
    renderView();
    $("#content").scrollTop = 0;
  }
  function renderView() {
    const v = S.view;
    if (!S.state) return;
    if (v === "dashboard") renderDashboard();
    else if (v === "apps") renderApps();
    else if (VIEWS[v].cat) renderCategory(v);
    else if (v === "booster") renderBooster();
    else if (v === "analise") renderAnalise();
    else if (v === "medicao") renderMedicao();
    else if (v === "diag") renderDiag();
    else if (v === "extrator") renderExtrator();
    else if (v === "bios") renderBios();
    else if (v === "sobre") renderSobre();
    renderSummary();
  }
  function goToTweak(id) {
    const it = findItem(id);
    if (!it) { toast(t("nav.tweakUnavailable"), "warn"); return; }
    S.riskFilter = "todos"; S.classFilter = "todas"; S.catFilter = "todas"; S.stateFilter = "todos"; S.acOnly = false; S.query = "";
    navigate(viewDeCategoria(it.tweak.categoria) || "catalogo");
    requestAnimationFrame(() => {
      const card = $(`.card[data-id="${CSS.escape(id)}"]`);
      if (card) { card.scrollIntoView({ block: "center" }); card.classList.add("flash"); setTimeout(() => card.classList.remove("flash"), 1800); }
      openDetail(id);
    });
  }

  // ============================================================ busca global (Ctrl+K)
  const palette = { sel: 0, itens: [] };
  function abrirPalette() {
    $("#palette").hidden = false;
    const inp = $("#palette-input");
    inp.value = ""; inp.focus();
    filtrarPalette("");
  }
  function fecharPalette() { $("#palette").hidden = true; }
  function filtrarPalette(q) {
    const termos = norm(q).split(/\s+/).filter(Boolean);
    const base = [
      ...Object.keys(VIEWS).map((k) => ({ rot: vTitle(k), sub: t("palette.section"), texto: norm(vTitle(k) + " " + vDesc(k)), run: () => navigate(k) })),
      { rot: t("header.restorePoint"), sub: t("palette.action"), texto: norm(t("header.restorePoint") + " " + t("palette.kwRestore")), run: criarRestauracao },
      { rot: t("palette.toggleLog"), sub: t("palette.action"), texto: norm(t("palette.toggleLog") + " " + t("palette.kwLog")), run: () => window.__toggleDrawer() },
      ...tweaks().map((i) => ({ rot: i.tweak.titulo, sub: catRotulo(i.tweak.categoria),
        texto: norm([i.tweak.titulo, i.tweak.id, i.tweak.categoria, i.tweak.o_que_faz, i.tweak.quando_usar].join(" ")), run: () => goToTweak(i.tweak.id) }))
    ];
    palette.itens = base.filter((b) => termos.every((tm) => b.texto.includes(tm))).slice(0, 40);
    palette.sel = 0;
    pintarPalette();
  }
  function pintarPalette() {
    const l = clear($("#palette-list"));
    if (!palette.itens.length) { l.appendChild(h("div", { class: "pitem muted", text: t("palette.none") })); return; }
    palette.itens.forEach((it, i) => l.appendChild(h("div", { class: "pitem" + (i === palette.sel ? " sel" : ""), onclick: () => { fecharPalette(); it.run(); } }, it.rot, h("small", { text: it.sub }))));
    const sel = $(".pitem.sel", l); if (sel) sel.scrollIntoView({ block: "nearest" });
  }

  // ============================================================ ações do header
  async function criarRestauracao() {
    const b = $("#btn-restore-point");
    b.disabled = true;
    log("info", t("restore.logStart"));
    try {
      const r = await call("criarRestauracao");
      log(r.ok ? "ok" : "err", t("restore.logResult", { msg: r.mensagem }));
      toast(r.ok ? t("restore.toastOk") : t("restore.toastFail"), r.ok ? "ok" : "err", r.mensagem);
    } catch (e) { log("err", e.message); toast(e.message, "err"); }
    b.disabled = false;
  }

  async function trocarModoSeguro(ativo) {
    const inp = $("#ac-mode");
    if (!ativo) {
      const ok = await confirmar(t("ac.offTitle"), t("ac.offText"), t("ac.offConfirm"));
      if (!ok) { inp.checked = true; return; }
    }
    try {
      S.state = await call("setAntiCheat", { ativo });
      renderHardware(); renderCounts();
      log(ativo ? "ok" : "warn", t(ativo ? "ac.logOn" : "ac.logOff"));
      toast(t(ativo ? "ac.toastOn" : "ac.toastOff"), ativo ? "ok" : "warn");
      renderView();
    } catch (e) { inp.checked = !ativo; toast(e.message, "err"); }
  }

  // ============================================================ apps pré-instalados
  const APP_GROUPS = [
    ["seguro", { tk: "apps.group.seguro.title", dk: "apps.group.seguro.desc", cls: "b-seguro" }],
    ["opcional", { tk: "apps.group.opcional.title", dk: "apps.group.opcional.desc", cls: "b-moderado" }],
    ["nao_recomendado", { tk: "apps.group.nao_recomendado.title", dk: "apps.group.nao_recomendado.desc", cls: "b-avancado" }]
  ];

  async function renderApps() {
    const c = $("#content");
    clear(c);
    c.appendChild(h("div", { class: "view-head" }, h("h2", { text: vTitle("apps") }), h("p", { text: vDesc("apps") })));
    c.appendChild(h("div", { class: "banner warn" }, h("b", { text: t("apps.warnTitle") }), h("div", { text: t("apps.warnPartial") })));
    c.appendChild(h("div", { class: "banner info", text: t("apps.userOnly") }));
    const box = h("div", null, h("div", { class: "skeleton" }), h("div", { class: "skeleton", style: "margin-top:10px" }));
    c.appendChild(box);
    const vista = S.view;
    try {
      const r = await call("appsListar");
      if (S.view !== vista) return;
      S.apps = r;
      // Remove da seleção o que não está mais instalado ou não é removível.
      const ok = new Set(r.apps.filter((a) => a.removivel).map((a) => a.pacote));
      S.appSel = new Set(Array.from(S.appSel).filter((p) => ok.has(p)));
      pintarApps(box);
      renderSummary();
    } catch (e) {
      clear(box).appendChild(h("div", { class: "banner bad", text: t("apps.loadFail", { msg: e.message }) }));
      log("err", t("apps.loadFail", { msg: e.message }));
    }
  }

  function appRow(a) {
    const cb = h("input", { type: "checkbox", "aria-label": t("apps.selectApp", { nome: a.nome }) });
    cb.checked = S.appSel.has(a.pacote);
    cb.disabled = !a.removivel;
    const row = h("div", { class: "app-row" + (cb.checked ? " selected" : "") + (a.removivel ? "" : " locked") },
      cb,
      h("div", { class: "grow" }, h("b", { text: a.nome }), h("small", { text: a.descricao }), h("span", { class: "pkg mono", text: a.pacote })),
      a.removivel ? null : h("span", { class: "badge b-info", title: t("apps.lockedHint") }, ico("lock"), " " + t("apps.locked")));
    const alterna = (on) => { if (on) S.appSel.add(a.pacote); else S.appSel.delete(a.pacote); cb.checked = on; row.classList.toggle("selected", on); renderSummary(); };
    cb.addEventListener("change", () => alterna(cb.checked));
    if (a.removivel) row.addEventListener("click", (ev) => { if (ev.target !== cb && ev.target.tagName !== "BUTTON") alterna(!cb.checked); });
    return row;
  }

  function pintarApps(box) {
    const r = S.apps;
    clear(box);
    const barra = h("div", { class: "toolbar" },
      h("button", { class: "btn small", type: "button", onclick: () => { r.apps.filter((a) => a.grupo === "seguro" && a.removivel).forEach((a) => S.appSel.add(a.pacote)); pintarApps(box); renderSummary(); } }, t("apps.selectSafe")),
      h("button", { class: "btn small ghost", type: "button", onclick: () => { S.appSel.clear(); pintarApps(box); renderSummary(); } }, t("summary.clear")),
      h("button", { class: "btn small ghost", type: "button", onclick: renderApps }, t("common.refresh")),
      h("span", { class: "muted", text: t("apps.detected", { n: r.apps.length }) }));
    box.appendChild(barra);
    if (r.erro) box.appendChild(h("div", { class: "banner bad", text: t("apps.loadFail", { msg: r.erro }) }));
    if (!r.apps.length && !r.erro) box.appendChild(h("div", { class: "empty" }, ico("box"), h("div", { text: t("apps.none") })));
    APP_GROUPS.forEach(([g, meta]) => {
      const itens = r.apps.filter((a) => a.grupo === g);
      if (!itens.length) return;
      box.appendChild(h("div", { class: "app-group" },
        h("h3", null, h("span", { class: "badge " + meta.cls, text: t(meta.tk) }), " ", String(itens.length)),
        h("p", { text: t(meta.dk) }),
        itens.map(appRow)));
    });
    if (len(r.protegidos)) {
      box.appendChild(h("details", { class: "panel", style: "margin-top:20px" },
        h("summary", { text: t("apps.protectedTitle", { n: r.protegidos.length }) }),
        h("p", { class: "muted", style: "margin:8px 0", text: t("apps.protectedDesc") }),
        r.protegidos.map((a) => h("div", { class: "list-row" }, ico("lock"), h("div", { class: "grow" }, h("b", { text: a.nome }), h("div", { class: "muted", text: a.descricao }))))));
    }
    if (len(r.removidos)) {
      box.appendChild(h("div", { class: "app-group" },
        h("h3", { text: t("apps.removedTitle") }),
        h("p", { text: t("apps.removedDesc") }),
        r.removidos.map((x) => h("div", { class: "app-row locked" },
          h("div", { class: "grow" }, h("b", { text: x.nome }), h("span", { class: "pkg mono", text: x.pacote }),
            h("small", { text: t("apps.removedOn", { data: new Date(x.removido_em).toLocaleString(LOCALE_TAG[LANG]) }) })),
          h("button", { class: "btn small", type: "button", onclick: () => reinstalarApp(x) }, t("apps.reinstall")),
          h("button", { class: "btn small ghost", type: "button", onclick: () => abrirLojaApp(x) }, t("apps.openStore"))))));
    }
  }

  async function reinstalarApp(x) {
    log("info", t("apps.reinstallLog", { nome: x.nome }));
    try {
      const r = await call("appsReinstalar", { pacote: x.pacote });
      if (r.ok) { log("ok", t("apps.reinstallOk", { nome: x.nome })); toast(t("apps.reinstallOk", { nome: x.nome }), "ok"); }
      else { log("warn", t("apps.reinstallFail", { nome: x.nome, msg: r.erro })); toast(t("apps.reinstallFail", { nome: x.nome, msg: r.erro }), "warn", t("apps.reinstallHint")); }
    } catch (e) { log("err", e.message); toast(e.message, "err"); }
    renderApps();
  }
  async function abrirLojaApp(x) {
    try {
      const r = await call("appsLoja", { pacote: x.pacote });
      if (!r.ok) toast(t("apps.storeFail"), "warn");
    } catch (e) { toast(e.message, "err"); }
  }

  async function previsualizarApps() {
    const pacotes = Array.from(S.appSel);
    if (!pacotes.length) { toast(t("preview.nothing"), "warn"); return; }
    try {
      const r = await call("appsPrevisualizar", { pacotes });
      const corpo = h("div", null,
        h("div", { class: "banner info", text: t("preview.dryRunNote") }),
        h("h4", { text: t("apps.wouldRemove", { n: r.removidos.length }) }),
        r.removidos.length ? h("ul", { class: "det" }, r.removidos.map((n) => h("li", { text: n }))) : h("p", { class: "muted", text: t("apps.nothingToRemove") }),
        len(r.ignorados) ? h("div", { style: "margin-top:12px" }, h("h4", { text: t("apps.ignored", { n: r.ignorados.length }) }), h("ul", { class: "det" }, r.ignorados.map((n) => h("li", { text: n })))) : null,
        h("div", { class: "banner warn", style: "margin-top:12px", text: t("apps.warnPartial") }));
      openSheet(t("apps.previewTitle"), corpo, r.removidos.length ? [h("button", { class: "btn danger", type: "button", onclick: () => { closeSheet(); removerApps(); } }, t("apps.removeBtn"))] : []);
    } catch (e) { toast(e.message, "err"); }
  }

  async function removerApps() {
    const pacotes = Array.from(S.appSel);
    if (!pacotes.length || S.busy) return;
    let pv;
    try { pv = await call("appsPrevisualizar", { pacotes }); } catch (e) { toast(e.message, "err"); return; }
    if (!pv.removidos.length) { toast(t("apps.nothingToRemove"), "warn", (pv.ignorados || []).join("\n")); return; }
    const texto = [t("apps.confirmText", { n: pv.removidos.length }), pv.removidos.slice(0, 15).map((n) => "• " + n).join("\n") + (pv.removidos.length > 15 ? "\n" + t("batch.more", { n: pv.removidos.length - 15 }) : ""), t("apps.warnPartial")].join("\n\n");
    const ok = await confirmar(t("apps.confirmTitle"), texto, t("apps.removeBtn"));
    if (!ok) return;
    S.busy = true; renderSummary();
    log("info", t("apps.removeLog", { n: pv.removidos.length }));
    try {
      const r = await call("appsRemover", { pacotes });
      (r.removidos || []).forEach((n) => log("ok", t("apps.removedLog", { nome: n })));
      (r.ignorados || []).forEach((n) => log("warn", n));
      (r.erros || []).forEach((n) => log("err", n));
      toast(t(r.ok ? "apps.removeToastOk" : "apps.removeToastErr", { n: len(r.removidos) }), r.ok ? "ok" : "warn", (r.erros || []).join("\n"));
      S.appSel.clear();
    } catch (e) { log("err", e.message); toast(e.message, "err"); }
    S.busy = false;
    renderApps();
  }

  // ============================================================ tema (escuro/claro)
  const THEME_KEY = "tosco.theme";
  function temaInicial() {
    let s = null;
    try { s = localStorage.getItem(THEME_KEY); } catch { /* sem armazenamento */ }
    if (s === "light" || s === "dark") return s;
    return window.matchMedia && window.matchMedia("(prefers-color-scheme: light)").matches ? "light" : "dark";
  }
  function setTema(m) {
    document.documentElement.dataset.theme = m;
    try { localStorage.setItem(THEME_KEY, m); } catch { /* vale só nesta sessão */ }
  }

  // ============================================================ onboarding (primeira execução)
  const ONB_KEY = "tosco.onboarded";
  const ONB_PASSOS = [
    { tk: "onb.s1.title", bk: "onb.s1.body" },
    { tk: "onb.s2.title", bk: "onb.s2.body" },
    { tk: "onb.s3.title", bk: "onb.s3.body" }
  ];
  const ONB_CLASSES = {
    ganho_comprovado: "onb.cls.ganho_comprovado",
    marginal: "onb.cls.marginal",
    placebo: "onb.cls.placebo",
    risco_seguranca: "onb.cls.risco_seguranca"
  };
  let onbPasso = 0;
  function abrirOnboarding() { onbPasso = 0; $("#onboarding").hidden = false; pintarOnboarding(); }
  function fecharOnboarding() {
    $("#onboarding").hidden = true;
    try { localStorage.setItem(ONB_KEY, "1"); } catch { /* vale só nesta sessão */ }
  }
  function pintarOnboarding() {
    const p = ONB_PASSOS[onbPasso];
    $("#onb-title").textContent = t(p.tk);
    const dots = clear($("#onb-dots"));
    ONB_PASSOS.forEach((_, i) => dots.appendChild(h("i", { class: i <= onbPasso ? "on" : "" })));
    const body = clear($("#onb-body"));
    body.appendChild(h("p", { text: t(p.bk) }));
    if (onbPasso === 0) {
      body.appendChild(h("div", null, h("button", { class: "btn primary", type: "button", onclick: criarRestauracao }, t("header.restorePoint"))));
    } else if (onbPasso === 1) {
      Object.entries(CLASSE).forEach(([k, rot]) =>
        body.appendChild(h("div", { class: "legend-row" }, h("span", { class: "badge b-cls b-cls-" + k, text: t(rot) }), h("span", { text: t(ONB_CLASSES[k]) }))));
    } else {
      body.appendChild(h("div", { class: "toolbar" },
        h("button", { class: "btn primary", type: "button", onclick: () => { fecharOnboarding(); navigate("dashboard"); } }, t("onb.openProfiles")),
        h("button", { class: "btn", type: "button", onclick: () => { fecharOnboarding(); navigate("catalogo"); } }, t("onb.openCatalog"))));
    }
    $("#onb-back").disabled = onbPasso === 0;
    $("#onb-next").textContent = onbPasso === ONB_PASSOS.length - 1 ? t("onb.done") : t("onb.next");
  }

  // ============================================================ idioma
  /** Troca o idioma sem reiniciar: carrega o locale, avisa o Core, relê o estado (catálogo traduzido) e redesenha. */
  async function setLang(l, inicial) {
    const alvo = normLang(l);
    await Promise.all([loadLocale("pt-BR"), loadLocale(alvo)]);
    LANG = alvo;
    try { localStorage.setItem(LANG_STORAGE, alvo); } catch { /* armazenamento indisponível: vale só nesta sessão */ }
    $$("#lang-seg button").forEach((b) => b.setAttribute("aria-pressed", String(b.dataset.lang === alvo)));
    applyStatic();
    if (host) {
      try { await call("setIdioma", { idioma: alvo }); } catch { /* host antigo sem o comando */ }
      if (S.state) { try { await loadState(); } catch (e) { log("err", t("tweak.rereadFail", { msg: e.message })); } }
    }
    if (!inicial) {
      log("info", t("lang.changed", { nome: t(LANG_NAME[alvo]) }));
      const id = S.detailId;
      renderView();
      if (id && findItem(id)) { S.detailId = null; document.body.classList.remove("detail-open"); openDetail(id); }
    }
  }

  // ============================================================ inicialização
  async function init() {
    setTema(temaInicial());
    setupDrawer();
    $$(".nav-item").forEach((b) => b.addEventListener("click", () => navigate(b.dataset.view)));
    $("#btn-restore-point").addEventListener("click", criarRestauracao);
    $("#ac-mode").addEventListener("change", (e) => trocarModoSeguro(e.target.checked));
    $("#btn-search").addEventListener("click", abrirPalette);
    $("#btn-theme").addEventListener("click", () => setTema(document.documentElement.dataset.theme === "light" ? "dark" : "light"));
    $$("#lang-seg button").forEach((b) => b.addEventListener("click", () => setLang(b.dataset.lang, false)));
    $("#palette").addEventListener("mousedown", (e) => { if (e.target.id === "palette") fecharPalette(); });
    $("#palette-input").addEventListener("input", (e) => filtrarPalette(e.target.value));
    $("#palette-input").addEventListener("keydown", (e) => {
      if (e.key === "ArrowDown") { e.preventDefault(); palette.sel = Math.min(palette.sel + 1, palette.itens.length - 1); pintarPalette(); }
      else if (e.key === "ArrowUp") { e.preventDefault(); palette.sel = Math.max(palette.sel - 1, 0); pintarPalette(); }
      else if (e.key === "Enter") { const it = palette.itens[palette.sel]; if (it) { fecharPalette(); it.run(); } }
    });
    // barra de resumo
    $("#sum-preview").addEventListener("click", () => (S.view === "apps" ? previsualizarApps() : previsualizar(Array.from(S.sel), "aplicar")));
    $("#sum-apply").addEventListener("click", () => (S.view === "apps" ? removerApps() : executarLote(Array.from(S.sel), "aplicar")));
    $("#sum-revert").addEventListener("click", () => executarLote(Array.from(S.sel), "reverter"));
    $("#sum-export").addEventListener("click", exportarPerfil);
    $("#sum-clear").addEventListener("click", limparSelecao);
    // janelas
    $("#sheet-close").addEventListener("click", closeSheet);
    $("#sheet").addEventListener("mousedown", (e) => { if (e.target.id === "sheet") closeSheet(); });
    $("#onb-skip").addEventListener("click", fecharOnboarding);
    $("#onb-back").addEventListener("click", () => { if (onbPasso > 0) { onbPasso--; pintarOnboarding(); } });
    $("#onb-next").addEventListener("click", () => { if (onbPasso < ONB_PASSOS.length - 1) { onbPasso++; pintarOnboarding(); } else fecharOnboarding(); });
    document.addEventListener("keydown", (e) => {
      if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === "k") { e.preventDefault(); $("#palette").hidden ? abrirPalette() : fecharPalette(); }
      else if (e.key === "Escape") {
        if (!$("#palette").hidden) fecharPalette();
        else if (!$("#sheet").hidden) closeSheet();
        else if (!$("#onboarding").hidden) fecharOnboarding();
        else if (S.detailId) closeDetail();
      }
    });

    await setLang(detectLang(), true);
    log("info", t("init.started"));
    $("#content").appendChild(h("div", { class: "loading", text: t("init.detecting") }));
    if (!host) {
      clear($("#content"));
      $("#content").appendChild(h("div", { class: "banner bad", text: t("init.needHost") }));
      log("err", t("init.noBridge"));
      return;
    }
    try {
      await loadState();
      const s = S.state;
      log("ok", t("init.stateLoaded", { n: s.tweaks.length, hw: s.ocultos_hardware, ac: s.ocultos_anticheat }));
      navigate("dashboard");
      let visto = false;
      try { visto = localStorage.getItem(ONB_KEY) === "1"; } catch { /* sem armazenamento: mostra */ }
      if (!visto) abrirOnboarding();
    } catch (e) {
      clear($("#content"));
      $("#content").appendChild(h("div", { class: "banner bad", text: t("init.loadFail", { msg: e.message }) }));
      log("err", "getState: " + e.message);
    }
  }

  init();
})();
