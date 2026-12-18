# ESPECIFICAÇÃO TÉCNICA — TOSCO OPTIMIZER (CONTINUAÇÃO: FASES 2 A 5)

A Fase 1 (solução `Tosco.sln`, `Tosco.Core`, `Tosco.App`, `Tosco.Tests`, detector de hardware, backup atômico e schema de transparência) já está implementada e passando nos testes. Execute agora as Fases 2, 3, 4 e 5 mantendo 100% de compatibilidade com o código existente.

## REGRAS OBRIGATÓRIAS DE TRANSPARÊNCIA E QUALIDADE
1. Todo tweak em `Data/tweaks.json` DEVE conter obrigatoriamente os campos preenchidos e sem texto genérico:
   - `o_que_faz`: mecanismo técnico exato alterado no Windows/driver/hardware.
   - `o_que_nao_faz`: o que o ajuste não resolve (desmistificação explícita).
   - `ganho_real`: avaliação realista do impacto e em qual cenário faz diferença.
   - `quando_usar`: recomendação prática objetiva.
   - `metricas`: objeto com `fps_medio`, `fps_1_low`, `input_lag` e `rede_ping`.
   - `anticheat_safe`: booleano (`true` ou `false`).
2. Ao fechar a janela do Tosco, o processo encerra totalmente (zero serviços ocultos em segundo plano).
3. Ao final de cada fase, rodar `dotnet build -v q --nologo` e `dotnet test -v q --nologo` até 100% de aprovação.

---

## FASE 2 — CATÁLOGO TÉCNICO DE TWEAKS (55+ AJUSTES REAIS COM EXPLICAÇÃO HONESTA)

Expandir `src/Tosco.App/Data/tweaks.json` para conter pelo menos **55 tweaks reais e verificados para Windows 10/11**, cobrindo as 6 categorias abaixo:

1. **CPU & Escalonamento (`cpu`):**
   - Presets de `Win32PrioritySeparation` (`0x02` Padrão Windows, `0x26` Competitivo Curto/Variável, `0x28` Curto/Fixo Uniforme) — explicar que ajusta apenas o quantum de threads em primeiro plano, sem overclock.
   - Desativar Core Parking (`0cc5b647-c1df-4637-891a-dec35c318583` -> `ValueMax = 100`, `ValueMin = 100`) — evita latência ao despertar núcleos ociosos; não aumenta FPS sustentado sob carga máxima.
   - Desativar Power Throttling (`PowerThrottlingOff = 1`).
   - Plano de Energia **Tosco Competitive** (PCIe Link State Power Management = Off, Processor Boost otimizado).
   - `SystemResponsiveness = 10` (hex) e prioridade de jogos em `Multimedia\SystemProfile\Tasks\Games` (`GPU Priority = 8`, `Priority = 6`, `Scheduling Category = High`).

2. **GPU & Frame Pacing (`gpu`):**
   - **MSI Mode & Interrupt Priority (`High`)** na chave PCIe da GPU detectada (`MSISupported = 1`, `DevicePriority = 3`) — reduz latência de interrupção DPC; não altera clock nem VRAM.
   - Hardware-Accelerated GPU Scheduling (`HwSchMode = 2`).
   - Desativar MPO (Multi-Plane Overlay — `OverlayTestMode = 5` em `DWM`) — elimina micro-stuttering e telas pretas em Alt+Tab no Windows 11.
   - Desativar GameDVR, gravação em segundo plano e Game Bar presence writer.
   - Desativar telemetria NVIDIA (`NvTelemetryContainer`) com filtro de hardware NVIDIA.
   - Desativar transparências (`EnableTransparency = 0`) e animações desnecessárias mantendo fontes nítidas.

3. **Rede & Baixa Latência (`network`):**
   - Na chave de classe do adaptador físico ativo (`{ACTIVE_NIC_CLASS_PATH}`):
     - Desativar Energy-Efficient Ethernet (`*EEE = 0`, `EEELinkAdvertisement = 0`).
     - Desativar Green Ethernet (`EnableGreenEthernet = 0`).
     - Desativar Interrupt Moderation (`*InterruptModeration = 0`) — explicar que reduz microssegundos de jitter local aumentando levemente o uso de CPU em downloads pesados, e não corrige ping alto causado por rota do provedor.
     - Desativar economia de energia (`PnPCapabilities = 24`, `*WakeOnPattern = 0`, `*WakeOnMagicPacket = 0`).
     - Desativar Flow Control (`*FlowControl = 0`).
   - TCP/IP Stack: desativar Algoritmo de Nagle (`TCPNoDelay = 1`, `TcpAckFrequency = 1` na interface ativa), `NetworkThrottlingIndex = 0xffffffff`, desativar Delivery Optimization P2P (`DODownloadMode = 0`).

4. **Periféricos & Zero Input Delay (`input`):**
   - Desativar USB Selective Suspend (`DisableSelectiveSuspend = 1`).
   - Desativar economia de energia nos controladores USB (`EnhancedPowerManagementEnabled = 0`).
   - Curva linear 1:1 do mouse (`MouseSpeed = 0`, `MouseThreshold1 = 0`, `MouseThreshold2 = 0`).
   - Ajuste de `MouseDataQueueSize` e `KeyboardDataQueueSize` (`0x14` / `20`, revertendo para `0x64` / `100`) — explicar que reduz o buffer de entrada mas exige cabo/dongle sem interferência.
   - Habilitar `GlobalTimerResolutionRequests = 1` em `Session Manager\kernel` (Windows 11 22H2+).

5. **Debloat & Serviços (`debloat`):**
   - Desativar telemetria e serviços desnecessários (`DiagTrack`, `dmwappushservice`, `WerSvc`, `MapsBroker`, `RetailDemo`, `XblAuthManager`, `XblGameSave`, `XboxNetApiSvc`).
   - Desativar tarefas agendadas de telemetria (`Compatibility Appraiser`, `ProgramDataUpdater`, `Consolidator`, `UsbCeip`).
   - Desativar Bing Search no Menu Iniciar (`DisableSearchBoxSuggestions = 1`), Widgets, Copilot e dicas do Windows.
   - Restaurar Menu de Contexto Clássico do Windows 11.

6. **Kernel & Anti-Cheat (`kernel`):**
   - Controles explícitos com aviso de compatibilidade: `disabledynamictick`, `tscsyncpolicy` (`Enhanced`), Mitigações Spectre/Meltdown (`FeatureSettingsOverride` — `anticheat_safe: false`, explicando ganho potencial em CPUs antigas vs. perda de proteção e bloqueio em anti-cheats) e status/toggle de HVCI (`anticheat_safe: false`).

- Atualizar o teste unitário em `Tosco.Tests` para validar que todos os 55+ tweaks possuem todos os campos obrigatórios de transparência e ações reversíveis válidas.

---

## FASE 3 — RECURSOS AVANÇADOS E DETECTOR DE PLACEBOS

Implementar em `Tosco.Core` e testar em `Tosco.Tests`:

1. **Engenharia Reversa / Extrator de Tweaks com Detector de Placebos (`SnapshotDiffService.cs`):**
   - Captura estado inicial das árvores principais do Registro (`HKLM\SYSTEM\CurrentControlSet`, `HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia`, `HKLM\SOFTWARE\Policies`, `HKCU\Control Panel`, `HKCU\SOFTWARE\Microsoft\Windows\CurrentVersion`), Serviços e `bcdedit`.
   - Compara estado inicial vs. atual após rodar qualquer ferramenta externa, filtra ruídos internos do Windows (timestamps, MRUs, caches) e classifica cada chave extraída:
     - Sinaliza com alerta **"Possível Placebo / Obsoleto"** chaves conhecidas sem efeito real no Windows 10/11 (`useplatformclock`, `AlwaysUnloadDLL`, `IRQ8Priority`, `IoPageLockLimit`).
     - Exporta chaves válidas para `%APPDATA%\ToscoOptimizer\custom_tweaks.json` como novos toggles no Tosco.

2. **Game Booster em Tempo Real (`GameBoosterService.cs`):**
   - Lista editável de executáveis (`cs2.exe`, `VALORANT-Win64-Shipping.exe`, `FortniteClient-Win64-Shipping.exe`, `r5apex.exe`).
   - Quando ativado na sessão, detecta abertura do jogo e aplica Prioridade `High`, afinidade nos P-Cores / CCD0 (isolando apps pesados em segundo plano nos E-Cores / CCD1) e limpa a Standby Memory List (`NtSetSystemInformation`). Reverte automaticamente ao fechar o jogo.

3. **Diagnóstico & Limpeza Rápida (`DiagnosticsService.cs`):**
   - Leitura em tempo real da Timer Resolution atual (`NtQueryTimerResolution`), uso de RAM Ativa vs. Standby com botão **"Limpar Standby List"**, limpeza de caches temporários (`%TEMP%`, `DirectX Shader Cache`, `NVIDIA DXCache`) com cálculo de espaço liberado em MB e teste de ping/jitter para servidores brasileiros.

4. **Perfis & Modo CLI (`ProfileService.cs`):**
   - Perfis prontos: **"Competitivo Máximo"**, **"Equilibrado (Anti-Cheat Safe)"** e **"Padrão Windows (Reverter Tudo)"**.
   - Suporte CLI no `Program.cs`: `ToscoOptmZDebloatW11.exe --apply <arquivo.json> --silent` e `ToscoOptmZDebloatW11.exe --revert-all`.

---

## FASE 4 — INTERFACE UI/UX TRANSPARENTE E COMPETITIVA (WEBVIEW2)

Construir a SPA completa em `src/Tosco.App/wwwroot/` (`index.html`, `styles.css`, `app.js`) conectada ao host WebView2 via ponte IPC:
- **Header fixo:** Marca **TOSCO**, resumo do hardware detectado (CPU, GPU, RAM MHz, NIC), botão **"Criar Ponto de Restauração"** e interruptor mestre **"Modo Seguro Anti-Cheat (Vanguard / FACEIT)"**.
- **Dashboard (Visão Geral com Análise Honesta do Hardware):** Diagnóstico automático da máquina atual destacando onde está o maior ganho real (ex.: alerta se RAM estiver sem XMP, se MPO ou VBS estiverem ativos, ou se o plano de energia estiver em Equilibrado).
- **Sidebar:** Dashboard, CPU & Energia, GPU & Display, Rede & Ping, Periféricos, Debloat, Kernel, Game Booster, Diagnóstico/Limpeza e Extrator (Snapshot).
- **Cards de Tweak com Transparência Total:**
  - Título, badges de Risco (`Seguro`, `Moderado`, `Avançado`), Compatibilidade (`Anti-Cheat Safe` ou `Conflito Anti-Cheat`) e Impacto Real (`Alto em 1% Low`, `Latência Local`, `Debloat / 0 FPS`).
  - Corpo claro exibindo: **O que faz**, **O que NÃO faz**, **Potencial de ganho** (FPS Médio, 1% Low, Input Lag, Ping) e **Quando usar**.
  - Detalhe técnico expansível com valor atual lido do Windows, valor alvo e caminho exato do Registro/comando.
  - Toggle animado com Toast notification e aviso quando exigir reinicialização.
- **Busca global (`Ctrl+K`)** e gaveta inferior de **Log de Auditoria** em tempo real.

---

## FASE 5 — EMPACOTAMENTO E VERIFICAÇÃO FINAL

1. Configurar e executar publicação `Release` self-contained single-file (`win-x64`) gerando `publish/ToscoOptmZDebloatW11.exe` com manifesto de Administrador (`requireAdministrator`).
2. Executar `dotnet test -v q --nologo` e garantir 100% de aprovação em todos os testes.
3. Gerar `README.md` técnico documentando os perfis, linha de comando (CLI), adição de tweaks customizados e uso do Extrator de Snapshots.