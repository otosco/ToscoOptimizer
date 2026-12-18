/* Ponte IPC FALSA, usada somente para gerar os prints do README (docs/screenshots).
   NAO faz parte do app: e injetada em tempo de execucao pelo serve-and-shoot.mjs.
   Todos os dados de hardware, caches e snapshot abaixo sao FICTICIOS (demonstracao).
   O catalogo de tweaks e o REAL (src/Tosco.App/Data/tweaks.json + traducoes).
   Parametros da URL: ?lang=pt-BR|en|es  &shot=dashboard|catalog|filter|card|detail|apps|analise|medicao|privacy|light|cache|extractor|profiles|about */
(() => {
  const qs = new URLSearchParams(location.search);
  const lang = qs.get("lang") || "pt-BR";
  const shot = qs.get("shot") || "dashboard";
  try { localStorage.setItem("tosco.lang", lang); localStorage.setItem("tosco.onboarded", "1"); localStorage.setItem("tosco.theme", qs.get("shot") === "light" ? "light" : "dark"); } catch { /* ignore */ }
  const EN = lang.toLowerCase().startsWith("en");
  const ES = lang.toLowerCase().startsWith("es");
  // pt-BR, en, es; sem traducao para es cai no ingles.
  const T = (pt, en, es) => (ES ? (es || en) : EN ? en : pt);

  const listeners = [];
  const wait = (ms) => new Promise((r) => setTimeout(r, ms));
  let CAT = null;
  async function catalogo() {
    if (CAT) return CAT;
    const base = (await (await fetch("/__data/tweaks.json")).json()).tweaks;
    let over = {};
    if (EN || ES) { try { over = (await (await fetch("/__data/i18n/tweaks." + (ES ? "es" : "en") + ".json")).json()).tweaks || {}; } catch { /* sem traducao */ } }
    CAT = base.map((b) => Object.assign({}, b, over[b.id] || {}));
    return CAT;
  }

  // Estado fictício: alguns ajustes "ativos", o resto inativo.
  const ATIVOS = new Set(["gpu_disable_mpo", "input_disable_mouse_acceleration", "gpu_enable_windowed_optimizations"]);
  function condicoes(tw, ativo) {
    const a = (tw.aplicar || [])[0];
    if (!a) return [];
    const alvo = a.ausente ? T("(removido)", "(removed)") : String(a.valor);
    return [{ confere: ativo, descricao: a.nome || a.configuracao || a.tipo, atual: ativo ? alvo : T("padrão do Windows", "Windows default"), esperado: alvo }];
  }

  const HANDLERS = {
    async getState() {
      const cat = await catalogo();
      const tweaks = cat.map((tw, i) => {
        const ativo = ATIVOS.has(tw.id) || (i % 9 === 4 && tw.classificacao === "marginal");
        return { tweak: tw, estado: ativo ? "Ativo" : "Inativo", condicoes: condicoes(tw, ativo), avisos: [] };
      });
      return {
        hardware: { cpu_nome: "AMD Ryzen 5 5600X", cpu_nucleos: 6, gpus: ["NVIDIA GeForce RTX 3070"], ram_gb: 32, ram_tipo: "DDR4", ram_mhz_configurado: 3600,
          redes: ["Realtek PCIe 2.5GbE Family Controller"], windows_nome: "Windows 11 Pro", windows_build: 26100 },
        tweaks, modo_seguro_anticheat: true, ocultos_hardware: 7, ocultos_anticheat: 6, backup_entradas: 14,
        backup_caminho: "C:\\Users\\Usuario\\AppData\\Local\\Tosco\\backup", anticheats_detectados: ["Vanguard"]
      };
    },
    async setIdioma() { return true; },
    async dashboard() {
      return { achados: [
        { nivel: "atencao", titulo: T("Plano de energia equilibrado", "Balanced power plan"), detalhe: T("O plano ativo limita o boost da CPU em cargas curtas.", "The active plan limits CPU boost on short loads."), ganho: T("marginal; depende do jogo", "marginal; depends on the game"), categoria: "cpu", tweakIds: [] },
        { nivel: "info", titulo: T("Anti-cheat detectado: Vanguard", "Anti-cheat detected: Vanguard"), detalhe: T("O Modo Seguro esconde ajustes que podem causar bloqueio.", "Safe Mode hides tweaks that could trigger a block."), categoria: "kernel", tweakIds: [] },
        { nivel: "ok", titulo: T("Aceleração do mouse já desligada", "Mouse acceleration already off"), detalhe: T("Nada a fazer aqui.", "Nothing to do here."), categoria: "input", tweakIds: ["input_disable_mouse_acceleration"] }
      ] };
    },
    async perfisListar() {
      return [
        { chave: "competitivo_maximo", nome: T("Competitivo Máximo", "Maximum Competitive"), descricao: T("Todos os ajustes compatíveis com este hardware e seguros para anti-cheat. Sem placebos.", "Every tweak compatible with this hardware and anti-cheat safe. No placebos."), aplicar: new Array(31).fill(0), modo_seguro_anticheat: true },
        { chave: "equilibrado", nome: T("Equilibrado (Anti-Cheat Safe)", "Balanced (Anti-Cheat Safe)"), descricao: T("Somente ajustes de risco seguro e compatíveis com anti-cheat; bom para o dia a dia.", "Only low-risk, anti-cheat-compatible tweaks; a good everyday choice."), aplicar: new Array(14).fill(0), modo_seguro_anticheat: true },
        { chave: "padrao_windows", nome: T("Padrão Windows (Reverter Tudo)", "Windows Default (Revert Everything)"), descricao: T("Restaura o backup criado antes da primeira alteração e reverte qualquer ajuste ainda ativo.", "Restores the backup made before the first change and reverts any tweak still active."), aplicar: [], reverter_tudo: true, modo_seguro_anticheat: true }
      ];
    },
    async criarRestauracao() { return { ok: true }; },
    async setAntiCheat(a) { const s = await HANDLERS.getState(); s.modo_seguro_anticheat = !!a.ativo; return s; },
    async diagTimer() { return { atualMs: 1.0, melhorMs: 0.5, padraoMs: 15.625 }; },
    async diagMemoria() { return { totalMb: 32768, ativaMb: 9210, standbyMb: 11530, modificadaMb: 310, livreMb: 11718, standbyPercentual: 35.2 }; },
    async diagLimparStandby() { return { ok: true, mensagem: "ok", standbyAntesMb: 11530, standbyDepoisMb: 420, liberadoMb: 11110 }; },
    async diagMedirCaches() {
      const U = "C:\\Users\\Usuario\\AppData\\Local";
      return [
        { id: "tmp_user", nome: T("Temporários do usuário", "User temp files"), caminho: U + "\\Temp", existe: true, mb: 842.6, arquivos: 3120, marcadoPadrao: true },
        { id: "shader_nv", nome: T("Cache de shaders NVIDIA (DX/GL)", "NVIDIA shader cache (DX/GL)"), caminho: U + "\\NVIDIA\\DXCache", existe: true, mb: 1380.2, arquivos: 904, marcadoPadrao: true,
          aviso: T("Os jogos recompilam os shaders na próxima execução; a primeira abertura pode engasgar.", "Games recompile shaders on the next launch; the first run may stutter.") },
        { id: "shader_d3d", nome: T("Cache de shaders do Direct3D", "Direct3D shader cache"), caminho: U + "\\D3DSCache", existe: true, mb: 215.4, arquivos: 311, marcadoPadrao: true },
        { id: "wu_dl", nome: T("Downloads do Windows Update", "Windows Update downloads"), caminho: "C:\\Windows\\SoftwareDistribution\\Download", existe: true, mb: 2310.9, arquivos: 187, marcadoPadrao: false,
          aviso: T("Exige parar o serviço wuauserv por alguns instantes.", "Briefly stops the wuauserv service.") },
        { id: "inet", nome: T("Cache da internet (Edge/WebView)", "Web cache (Edge/WebView)"), caminho: U + "\\Microsoft\\Edge\\User Data\\Default\\Cache", existe: true, mb: 512.0, arquivos: 2240, marcadoPadrao: true },
        { id: "wer", nome: T("Relatórios de erro do Windows", "Windows error reports"), caminho: "C:\\ProgramData\\Microsoft\\Windows\\WER", existe: false, mb: 0, arquivos: 0 }
      ];
    },
    async diagLimparCaches() { return { liberadoMb: 2950.4, arquivosRemovidos: 4512, arquivosEmUso: 12, falhas: [] }; },
    async diagTestarRede() {
      return [
        { nome: "Cloudflare", host: "1.1.1.1", metodo: "ICMP", mediaMs: 11.4, minMs: 9.8, maxMs: 16.1, jitterMs: 1.3, perdaPercentual: 0 },
        { nome: "Google DNS", host: "8.8.8.8", metodo: "ICMP", mediaMs: 14.9, minMs: 12.7, maxMs: 21.0, jitterMs: 2.0, perdaPercentual: 0 },
        { nome: T("Servidor de jogo (exemplo)", "Game server (example)"), host: "example.invalid", metodo: "TCP", mediaMs: null, minMs: null, maxMs: null, jitterMs: null, perdaPercentual: 100 }
      ];
    },
    async diagnosticos() {
      return [
        { titulo: T("Modo de jogo do Windows", "Windows Game Mode"), nivel: "ok", valor: T("Ligado", "On"), explicacao: T("Recomendado manter ligado.", "Recommended to keep on.") },
        { titulo: "HAGS", nivel: "info", valor: T("Desligado", "Off"), explicacao: T("Efeito depende de GPU e driver; sem consenso.", "Effect depends on GPU and driver; no consensus.") }
      ];
    },
    async snapshotIniciar() { return { valores: 48213, raizes: 6, bcd: 31, ignoradas: 0 }; },
    async snapshotDiff() {
      return { ok: true, total_bruto: 112, ruido_descartado: 104, ignoradas: 0,
        validas: [
          { chave: "k1", tipo: "REG_DWORD", nome: "AllowAutoGameMode", local: "HKCU\\Software\\Microsoft\\GameBar", antes: "0", depois: "1", motivo: T("Documentado pela Microsoft; muda o comportamento do Modo de Jogo.", "Documented by Microsoft; changes Game Mode behavior.") },
          { chave: "k2", tipo: "REG_DWORD", nome: "GameDVR_Enabled", local: "HKCU\\System\\GameConfigStore", antes: "1", depois: "0", motivo: T("Desliga a captura em segundo plano.", "Turns off background capture.") }
        ],
        placebos: [
          { chave: "k3", tipo: "REG_DWORD", nome: "NetworkThrottlingIndex", local: "HKLM\\SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion\\Multimedia\\SystemProfile", antes: "10", depois: "4294967295", classe: "placebo", motivo: T("Herdado do Windows XP/7; sem ganho medido em jogos atuais.", "Inherited from Windows XP/7; no measured gain in current games.") },
          { chave: "k4", tipo: "REG_DWORD", nome: "TcpNoDelay", local: "HKLM\\SYSTEM\\CurrentControlSet\\Services\\Tcpip\\Parameters\\Interfaces", antes: null, depois: "1", classe: "placebo", motivo: T("Nagle não afeta jogos UDP.", "Nagle does not affect UDP games.") }
        ],
        informativas: [ { chave: "k5", tipo: "BCD", nome: "useplatformtick", local: "{current}", antes: null, depois: "yes", motivo: T("Só informativo.", "Informational only.") } ] };
    },
    async snapshotExportar() { return { ok: true, caminho: "C:\\Users\\Usuario\\Documents\\tosco_custom_tweaks.json", adicionados: 2, ja_existentes: 0, ids: ["custom_gamemode", "custom_gamedvr"], aviso: "" }; },
    async previsualizar(a) {
      const cat = await catalogo();
      const tws = (a.ids || []).map((id) => cat.find((x) => x.id === id)).filter(Boolean).map((tw, i) => ({
        id: tw.id, titulo: tw.titulo, bloqueado: false, motivo: "", muda: i % 3 !== 2, requer_reinicio: !!tw.requer_reinicio, requer_logoff: !!tw.requer_logoff,
        itens: (tw.aplicar || []).slice(0, 2).map((x) => ({ descricao: x.nome || x.tipo, atual: i % 3 !== 2 ? "1" : "0", alvo: "0", muda: i % 3 !== 2, erro: null })) }));
      return { modo: a.modo, tweaks: tws, com_mudanca: tws.filter((x) => x.muda).length, sem_mudanca: tws.filter((x) => !x.muda).length, bloqueados: 0, requer_reinicio: false, requer_logoff: tws.some((x) => x.requer_logoff) };
    },
    async perfilExportar() { return { ok: true, caminho: "C:\\Users\\Usuario\\Documents\\meu_perfil.json", total: 6 }; },
    async perfilImportar() { return { cancelado: true }; },
    async appsListar() {
      const ap = (g, pacote, nome, descricao, removivel = true) => ({ grupo: g, pacote, nome, descricao, removivel });
      return { erro: null,
        apps: [
          ap("seguro", "Microsoft.BingNews", T("Notícias", "News", "Noticias"), T("Feed de notícias da Microsoft.", "Microsoft news feed.", "Feed de noticias de Microsoft.")),
          ap("seguro", "Microsoft.BingWeather", T("Clima", "Weather", "El tiempo"), T("Previsão do tempo.", "Weather forecast.", "Previsión del tiempo.")),
          ap("seguro", "Microsoft.GetHelp", T("Obter Ajuda", "Get Help", "Obtener ayuda"), T("Atalho para o suporte da Microsoft.", "Shortcut to Microsoft support.", "Acceso al soporte de Microsoft.")),
          ap("seguro", "Microsoft.MicrosoftSolitaireCollection", "Solitaire Collection", T("Jogos de cartas com anúncios.", "Card games with ads.", "Juegos de cartas con anuncios.")),
          ap("seguro", "Clipchamp.Clipchamp", "Clipchamp", T("Editor de vídeo da Microsoft.", "Microsoft video editor.", "Editor de vídeo de Microsoft.")),
          ap("opcional", "Microsoft.Todos", "Microsoft To Do", T("Lista de tarefas sincronizada.", "Synced to-do list.", "Lista de tareas sincronizada.")),
          ap("opcional", "Microsoft.WindowsMaps", T("Mapas", "Maps", "Mapas"), T("Mapas offline e rotas.", "Offline maps and routes.", "Mapas sin conexión y rutas.")),
          ap("opcional", "Microsoft.YourPhone", "Phone Link", T("Integra o celular ao PC.", "Links your phone to the PC.", "Conecta el móvil al PC.")),
          ap("nao_recomendado", "Microsoft.WindowsCalculator", T("Calculadora", "Calculator", "Calculadora"), T("Usada por muita gente no dia a dia.", "Used by many people daily.", "Usada a diario por mucha gente.")),
          ap("nao_recomendado", "NVIDIACorp.NVIDIAControlPanel", T("Painel de Controle NVIDIA", "NVIDIA Control Panel", "Panel de control NVIDIA"), T("Necessário para configurar a placa de vídeo.", "Needed to configure the graphics card.", "Necesario para configurar la tarjeta gráfica."))
        ],
        protegidos: [
          { pacote: "Microsoft.WindowsStore", nome: "Microsoft Store", descricao: T("Loja de apps; necessária para reinstalar.", "App store; needed to reinstall.", "Tienda de apps; necesaria para reinstalar.") },
          { pacote: "Microsoft.SecHealthUI", nome: T("Segurança do Windows", "Windows Security", "Seguridad de Windows"), descricao: T("Antivírus e firewall.", "Antivirus and firewall.", "Antivirus y firewall.") }
        ],
        removidos: [ { pacote: "Microsoft.ZuneMusic", nome: "Media Player", familia: "Microsoft.ZuneMusic_8wekyb3d8bbwe", removido_em: "2026-12-01T10:00:00Z" } ] };
    },
    async appsPrevisualizar(a) { return { removidos: (a.pacotes || []).map((p) => p.split(".").pop()), ignorados: [] }; },
    async appsRemover() { return { ok: true, removidos: [], ignorados: [], erros: [] }; },
    async diagnosticoSistema() {
      return { ambiente: { windowsNome: "Windows 11 Pro", cpu: "AMD Ryzen 5 5600X", ramGb: 32 },
        resumo: { ok: 6, atencao: 2, problema: 0, pontosDeAtencao: 2 },
        achados: [
          { nivel: "atencao", titulo: T("Plano de energia equilibrado", "Balanced power plan", "Plan de energía equilibrado"), valor: T("Equilibrado", "Balanced", "Equilibrado"), explicacao: T("O plano ativo pode limitar o boost em cargas curtas. Efeito marginal e depende do jogo.", "The active plan may limit boost on short loads. Marginal effect, depends on the game.", "El plan activo puede limitar el boost en cargas cortas. Efecto marginal y depende del juego."),
            detalhes: [T("Plano ativo: Equilibrado", "Active plan: Balanced", "Plan activo: Equilibrado")], acoes: [] },
          { nivel: "atencao", titulo: T("Tempo ligado do PC", "PC uptime", "Tiempo encendido del PC"), valor: "18 d", explicacao: T("Muito tempo sem reiniciar acumula memória em cache. Reinicie antes de sessões longas.", "A long time without a restart builds up cached memory. Restart before long sessions.", "Mucho tiempo sin reiniciar acumula memoria en caché. Reinicia antes de sesiones largas."), detalhes: [], acoes: [] },
          { nivel: "ok", titulo: T("Modo de jogo do Windows", "Windows Game Mode", "Modo de juego de Windows"), valor: T("Ligado", "On", "Activado"), explicacao: T("Nada a fazer aqui.", "Nothing to do here.", "Nada que hacer aquí."), detalhes: [], acoes: [] },
          { nivel: "ok", titulo: T("Resolução do timer", "Timer resolution", "Resolución del temporizador"), valor: "0,5 ms", explicacao: T("Já está no valor mais fino.", "Already at the finest value.", "Ya está en el valor más fino."), detalhes: [], acoes: [] }
        ], naoMedidos: [] };
    },
    async medicoesListar() {
      const mk = (id, rot, dia, v) => ({ medicao: { id, rotulo: rot, dataUtc: "2026-12-" + dia + "T20:00:00Z", duracaoSeg: 14, timerAtualMs: 0.5, tweaksAtivos: [] },
        itens: [ { nome: T("Latência do agendador", "Scheduler latency", "Latencia del planificador"), descricao: "", valor: v, unidade: "us", erro: 0.8, n: 120 }, { nome: T("Atraso de DPC", "DPC delay", "Retraso de DPC"), descricao: "", valor: v / 4, unidade: "us", erro: 0.3, n: 120 } ], notas: [] });
      return [ mk("m2", "depois", "12", 61.2), mk("m1", "antes", "11", 74.9) ];
    },
    async medicoesComparar() {
      return { comparacao: { rotuloAntes: "antes", rotuloDepois: "depois", dataAntes: "2026-12-11T20:00:00Z", dataDepois: "2026-12-12T20:00:00Z",
        conclusao: T("Houve melhora acima da margem de erro em 2 métricas.", "There was an improvement beyond the margin of error in 2 metrics.", "Hubo mejora por encima del margen de error en 2 métricas."),
        melhorou: 2, piorou: 0, dentroDaMargem: 0, avisos: [T("Meça de novo em condições idênticas para confirmar.", "Measure again under identical conditions to confirm.", "Mide de nuevo en condiciones idénticas para confirmar.")],
        itens: [ { nome: T("Latência do agendador", "Scheduler latency", "Latencia del planificador"), descricao: "", unidade: "us", antes: 74.9, depois: 61.2, delta: -13.7, deltaPct: -18.3, margem: 1.6, veredito: "melhorou" },
                 { nome: T("Atraso de DPC", "DPC delay", "Retraso de DPC"), descricao: "", unidade: "us", antes: 18.7, depois: 15.3, delta: -3.4, deltaPct: -18.2, margem: 0.6, veredito: "melhorou" } ] } };
    },
    async sobre() { return { versao: "1.4.1" }; },
    async abrirLink() { return { ok: true }; },
    async boosterJogos() { return []; },
    async boosterSessaoStatus() { return { ativa: false }; }
  };

  // Ponte fake: window.chrome.webview
  window.chrome = window.chrome || {};
  window.chrome.webview = {
    addEventListener(_t, fn) { listeners.push(fn); },
    postMessage(raw) {
      const m = JSON.parse(raw);
      const f = HANDLERS[m.cmd];
      Promise.resolve(f ? f(m.args || {}) : Promise.reject(new Error("cmd " + m.cmd)))
        .then((data) => listeners.forEach((l) => l({ data: JSON.stringify({ id: m.id, ok: true, data }) })))
        .catch((e) => listeners.forEach((l) => l({ data: JSON.stringify({ id: m.id, ok: false, erro: String(e.message || e) }) })));
    }
  };

  // Roteiro de cada print: cliques reais na SPA.
  const $ = (s, r = document) => r.querySelector(s);
  const click = (s) => { const e = typeof s === "string" ? $(s) : s; if (e) e.click(); };
  async function roteiro() {
    await wait(3500);
    const nav = (v) => click(`.nav-item[data-view="${v}"]`);
    if (shot === "dashboard") { await wait(800); }
    else if (shot === "profiles") {
      await wait(800);
      const h3 = [...document.querySelectorAll("#content h3")].find((e) => /Perfis prontos|Ready-made profiles/i.test(e.textContent));
      if (h3) h3.scrollIntoView({ block: "start" }); /* sem efeito se a janela e alta o bastante */
    } else if (shot === "catalog") { nav("network"); await wait(600); }
    else if (shot === "filter") { nav("network"); await wait(500); click(".chip-cls.b-cls-placebo"); await wait(500); }
    else if (shot === "card") {
      nav("gpu"); await wait(500); click(".chip-cls.b-cls-ganho_comprovado"); await wait(500);
      const d = $(".card details.tech"); if (d) d.open = true;
    } else if (shot === "detail") {
      nav("privacidade"); await wait(500); const b = $(".card-head h3 button"); if (b) b.click(); await wait(600);
    } else if (shot === "apps") {
      nav("apps"); await wait(1200); [...document.querySelectorAll(".app-row input:not(:disabled)")].slice(0, 3).forEach((i) => i.click()); await wait(400);
    } else if (shot === "analise") {
      nav("analise"); await wait(400); click($("#content .toolbar .btn.primary")); await wait(1200);
    } else if (shot === "medicao") {
      nav("medicao"); await wait(1200); const bs = [...document.querySelectorAll("#content .btn")].filter((e) => /Comparar|Compare/i.test(e.textContent)); click(bs[0]); await wait(800);
    } else if (shot === "privacy") {
      nav("privacidade"); await wait(600);
    } else if (shot === "light") {
      nav("gpu"); await wait(600); click(".chip-cls.b-cls-ganho_comprovado"); await wait(400);
      const c = $(".card input.sel"); if (c) c.click(); await wait(300);
    } else if (shot === "cache") {
      nav("diag"); await wait(1200);
      const h3 = [...document.querySelectorAll("#content h3")].find((e) => /Limpeza de caches|cache cleanup/i.test(e.textContent));
      if (h3) h3.scrollIntoView({ block: "start" }); /* sem efeito se a janela e alta o bastante */
    } else if (shot === "about") {
      nav("sobre"); await wait(900);
    } else if (shot === "extractor") {
      nav("extrator"); await wait(500);
      const bs = document.querySelectorAll("#content .toolbar .btn"); click(bs[0]); await wait(600); click(bs[1]); await wait(800);
    }
    document.title = "READY";
  }
  window.addEventListener("load", () => { roteiro(); });
})();
