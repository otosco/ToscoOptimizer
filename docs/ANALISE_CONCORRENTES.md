# Análise de ferramentas similares

Resumo de quatro análises estáticas (somente leitura, nada executado) feitas em 2026-11-28 sobre ferramentas públicas de otimização do Windows. Os textos são nossos; dos projetos de terceiros usamos apenas fatos (chave, valor, efeito, contagem). Onde um número é estimativa, está marcado. Este documento não faz julgamento de segurança, de reputação ou de intenção sobre nenhum produto: avalie qualquer ferramenta por conta própria, de preferência em uma máquina virtual.

## 1. Quantos ajustes distintos cada uma aplica

| Ferramenta | Anúncio / tamanho | Ajustes distintos que de fato mudam o Windows | Observação |
|---|---|---|---|
| EXM Tweaks | "+1000"; manifesto com 695 itens | Estimativa de 215 a 230 | Dos 695 itens: 243 são configurações de BIOS, 53 removem apps AppX, 64 são reversões/correções, 22 são manutenção e 17 são links. Dos ~287 itens de configuração restantes, vários são duplicados (nome repetido) ou aliases. O conteúdo aplicado por cada item não foi auditado por nós. |
| Atlas (projeto aberto) | Playbook + aplicativo | Cerca de 15 relevantes a desempenho (estimativa; o resto é privacidade e interface) | Removeu a maioria dos ajustes "clássicos" (Nagle, NetworkThrottlingIndex, MSI mode, dynamic tick, TSC, HAGS, filas de mouse/teclado) e documenta a política de cada um. |
| winutil (projeto aberto) | 69 entradas em `config/tweaks.json` | Poucos relevantes para jogos | Foco em debloat, privacidade e interface; não inclui MMCSS, rede, timer nem MSI. |
| Exoptimizer (projeto aberto) | Aplicativo C# focado em VALORANT | Dezenas de chaves; parte delas regrava o valor padrão ou tem efeito não comprovado | Ver seção 3. |
| Pacote EXM 9.1 e 10.1 (script .cmd) | Cerca de 8.300 e 8.950 linhas | Cerca de 1.100 operações somando as duas versões (estimativa): ≈780 chaves de Registro, 42 comandos netsh, 36 tarefas agendadas, 25 powercfg, 24 serviços, 13 fsutil, 10 bcdedit e 56 remoções de app; agrupam-se em ≈230 ajustes lógicos (estimativa) | 25 candidatos executáveis pelo nosso engine, dos quais 19 adotados e 6 deixados de fora (validação pendente, risco ou duplicata de um ajuste que já existia); 41 itens foram rejeitados. |
| Pacote NINFRAGG FKS | 19 arquivos relevantes (scripts, .reg, plano de energia, perfil de driver, instaladores) | 4 ajustes novos para nós; o plano de energia tem um único valor (desligar disco), igual a um ajuste que já existia; o perfil global de driver NVIDIA tem 36 configurações | Os 4 foram adotados (o de HPET foi fundido com o candidato equivalente do pacote anterior); o perfil de driver exige NvAPI e não cabe no catálogo declarativo. |
| Adamx | Utilitário .NET | Não apurado | Não foi possível extrair o conteúdo do pacote na nossa análise; sem dados para comparar. |
| Win11Debloat (projeto aberto, MIT) | Script PowerShell com menu, linha de comando e exportação/importação de configuração | Maioria é remoção de apps, privacidade, IA e interface; poucos itens relevantes a desempenho | Fatos de sua descrição pública: remoção de apps pré-instalados, desligar telemetria, sugestões e anúncios, recursos de IA (Copilot, Recall, Edge, Paint, Bloco de Notas), menu de contexto clássico, aceleração do mouse, e outros. Serviu de inspiração para as abas Apps, Privacidade & IA e Interface do Tosco (v1.4.0); nenhum código ou texto foi copiado e nenhum script foi executado. |

O nosso catálogo tem 154 ajustes, todos com texto de ganho real, reversão pelo valor original capturado e classificação de ganho. O número é menor do que o anunciado por outras ferramentas de propósito: não contamos placebos duplicados, remoções de app nem itens de BIOS como "ajustes".

## 2. O que foi adotado

23 ajustes novos entraram no catálogo (10 marginais e 13 placebos declarados como debloat/privacidade). Nenhum é `ganho_comprovado`: não existe benchmark independente nem documentação do fornecedor que prometa ganho de FPS em nenhum deles.

- Energia e periféricos (marginais): EPP em desempenho, estados T desligados, suspensão seletiva USB e economia do link USB 3 no plano de energia, disco que nunca desliga (só aparece em PCs com HDD).
- Rede e kernel (marginais): economia de energia extra da placa de rede (Intel/Realtek), Teredo por política, nomes 8.3 do NTFS, svchost sem divisão por RAM, Pesquisa do Windows (WSearch) desativada.
- Debloat e privacidade (placebos para FPS, com texto dizendo isso): relatório de erros por política, histórico de atividades, recursos de consumidor, localização por política, tarefas de diagnóstico, PerfTrack, efeitos extras da interface, Iluminação Dinâmica, Recall, Click to Do, ícone de Chat, Assistência Remota, extensões de arquivo no Explorer.
- Funcionalidades: classificação obrigatória de ganho (`classificacao` + `justificativa_classificacao`), selo e filtro na interface, e pré-checagem antes de aplicar (anti-cheat detectado, notebook, ajuste que reduz segurança).

Três itens de confiança média (propriedades de NIC, `SvcHostSplitThresholdInKB`, `Teredo_State`) entraram porque o engine captura o valor original de cada alvo (inclusive "não existia") e o restaura na reversão; os valores de reversão declarados no catálogo só são usados se não houver backup. Não foram verificados em VM.

### Segunda rodada (análises 3 e 4)

22 ajustes novos entraram, elevando o catálogo de 92 para 114: 10 marginais e 12 placebos declarados. Nenhum é `ganho_comprovado`. Os placebos entram como debloat/privacidade ou como "só sinalizar placebo": ficam visíveis com o selo, desmarcados e fora dos perfis Competitivo e Equilibrado. O preset `cpu_prio_sep_foreground` (0x28) passou de marginal para placebo depois de decodificarmos os bits do `Win32PrioritySeparation`: 0x28 é quantum curto e fixo com boost 1:1, sem favorecer o primeiro plano.

- Marginais: volume do jogo sem ducking, atalho das Teclas do Mouse, RSC da placa de rede, Chrome/Edge sem modo em segundo plano, spooler de impressão desativado (só manual), D3Cold da GPU (só manual), reparo de HPET forçado, link AHCI ativo, espera de 5 s por apps ao desligar (só manual) e `TdrDelay`.
- Placebos (privacidade, limpeza ou apenas sinalizados): tarefas de telemetria da NVIDIA, segmento dedicado da GPU Intel, sem reinício automático do Windows Update, entrega de conteúdo e sugestões, pedidos de feedback, inventário de compatibilidade, autologgers de telemetria, memória do cache do NTFS, política de resfriamento, MSI na placa de rede, `MaxPreRenderedFrames` legado e MMCSS `Latency Sensitive`.
- Funcionalidades: caches de shaders AMD e Intel e FontCache opcional na limpeza, timer de 0,5 ms opcional durante a sessão do Game Booster e lembrete de uptime (acima de 7 dias) no Dashboard e na pré-checagem do Game Booster.

## 3. O que foi rejeitado e por quê

| Item | Motivo |
|---|---|
| Desligar a proteção em tempo real e criar exclusões do Defender para pastas de jogos | Remove a proteção principal ou cria pontos cegos, sem ganho mensurável. |
| Prioridade Tempo real e prioridade Alta por handle externo | Anti-cheats podem restringir handles externos; Tempo real pode congelar entrada e áudio. |
| Lista "extreme" de serviços (MMCSS, wuauserv, WaaSMedicSvc, wscsvc, Themes, BITS, DoSvc...) | Pode quebrar atualizações de segurança, Central de Segurança, interface e downloads; economiza alguns MB de RAM. |
| Lista "non-essential" (RDP, biometria, defragsvc/TRIM, entrada por caneta...) | Desativa funções sem necessidade; ganho de memória desprezível. |
| ASLR, SEHOP, CFG, EAF/IAF, DEP, mitigações do kernel | Reduz proteção contra exploits; anti-cheats de kernel podem depender delas. O catálogo já tem `kernel_disable_spectre_meltdown`, `sec_disable_hvci` e `sec_disable_vbs` marcados como risco de segurança e fora do Modo Seguro. |
| Fault Tolerant Heap desligado | A documentação pública que consultamos é conflitante sobre o efeito com anti-cheats; com evidência conflitante, não entra como `anticheat_safe`. |
| NIC em modo MSI como ajuste recomendado | Entrou só como placebo declarado, de risco moderado e fora dos perfis (`net_nic_enable_msi_mode`): ganho raro (só hardware antigo com IRQ compartilhada) e, se a placa não suporta MSI, a rede pode falhar; a reversão restaura o valor original. |
| Encurtar timeouts de encerramento de apps | Só reduz o tempo de desligamento e pode perder dados de apps lentos. Entrou apenas a espera por aplicativos (5 s), como marginal, de risco moderado e fora dos perfis. |
| IoPageLockLimit, ContigFileAllocSize, EnablePrefetcher/EnableSuperfetch=0, AlwaysUnloadDLL, IRQ8Priority | Ajustes herdados de versões antigas do Windows, sem ganho em jogos atuais; desligar o prefetch pode piorar HDD. |
| LargeSystemCache=0, ClearPageFileAtShutdown=0, autotuning=normal, RSS=enabled, Win32PrioritySeparation=38 como "otimização" | São os valores padrão do Windows; gravar o padrão não muda nada. |
| `DisableNTFSLastAccessUpdate` | O nome de valor documentado é `NtfsDisableLastAccessUpdate`, que já existe no nosso catálogo. |
| Desativar IPv6, BBR, janela TCP fixa de 64 KB, forçar HPET, DSCP/QoS por jogo | Sem ganho de ping em jogos UDP, com efeitos colaterais (Xbox, downloads) ou dependente do roteador. |
| BitLocker off, Windows Update off, UAC/SmartScreen off, SMB signing off, remover Edge, hosts, icacls em pastas de terceiros | Segurança ou estabilidade sem relação com desempenho de jogos. |
| Remoção de apps AppX (53 itens no manifesto do EXM) | Irreversível pelo nosso modelo de backup e fora do escopo desta versão. Ver ideias futuras. |
| Escrita de BIOS (243 itens no manifesto do EXM) | Escrita de firmware via driver de kernel temporário: risco de configuração inválida e superfície de ataque. Não será implementada; no máximo um guia textual. |

Também ficaram de fora, por regra nossa: download ou execução de binários, desligar VBS, HVCI, SEHOP, CFG ou SmartScreen como "boost", bloqueio do Windows Update, mudanças de política de auditoria, apagar logs de eventos, mudar a prioridade de processos do sistema em tempo real e criar tarefas agendadas como SYSTEM.

## 4. Transparência: o que fazemos de forma diferente

Esta seção descreve apenas o nosso próprio comportamento, que pode ser conferido no código-fonte.

- Todos os alvos de cada ajuste (chave, valor, serviço, comando) ficam visíveis no card, em "Detalhe técnico", antes de aplicar. Nada é baixado nem executado a partir de um servidor.
- Cada ajuste mostra "o que faz", "o que NÃO faz", "ganho real", "quando usar" e métricas, mais a classificação de ganho com justificativa.
- O valor original de cada alvo é capturado antes da primeira alteração, em backup atômico, e a reversão o restaura.
- Nada é aplicado sem um clique do usuário; ajustes que reduzem segurança ou conflitam com anti-cheat pedem confirmação extra.
- Pelo que o código mostra, o único tráfego de rede é o teste opcional de ping/TCP da aba Diagnóstico, iniciado por você. Não há telemetria, anúncios nem contas.

## 5. Ideias futuras, em ordem de prioridade

Já implementadas nesta versão: pré-checagem antes de aplicar (anti-cheat, notebook, risco de segurança) e filtro por classificação. O "desfazer tudo" já existia (Restaurar padrão de fábrica, no Dashboard).

1. Detecção de desvio (drift): tela que lê o estado real dos ajustes aplicados e mostra quando o Windows Update ou outra ferramenta os reverteu, com botão "reaplicar".
2. Texto de consequência (uma linha, "o que você perde") exibido na confirmação, a partir de um campo novo `consequencia_curta`.
3. Ponto de restauração verificado: criar, listar e confirmar antes de aplicar em lote.
4. Journal de desfazer com lista de permissões e lista de serviços protegidos também para `custom_tweaks.json` (RpcSs, Dhcp, Dnscache, mpssvc, BFE, EventLog, CryptSvc, WinDefend, SamSs, Winmgmt, VSS e MMCSS não podem ser desativados).
5. Gating por hardware com "não aplicável neste PC" visível, em vez de esconder (SMT/HT, SSD/NVMe, fabricante da placa de rede).
6. Perfis (Mínimo, Padrão, Competitivo) como listas de IDs, sem placebos nos perfis de desempenho; importar/exportar seleção e relatório do ambiente.
7. Medição antes/depois dentro do app para preencher `metricas` com dados do próprio usuário.
8. Aba "Placebos conhecidos" e página de catálogo gerada a partir do `tweaks.json`, com link da documentação por ajuste (`fonte_docs`).
9. Valor `auto_delayed` em `service`.
10. Novos tipos de ação: `netsh_tcp_global`, `powercfg /h off`, valor sob o Class GUID da GPU (`DisableDynamicPstate`), `qos_policy` por jogo.
11. Game Mode por detecção de processo com reversão ao fechar e teto por anti-cheat.
12. Remoção de apps AppX com lista fechada e reinstalação guiada (só depois de resolver a reversibilidade).
13. Ações de reparo ("Restaurar padrões de rede", "Reparar serviços críticos") e limpezas somente leitura (caches de shader, análise de arquivos grandes).

## 6. Limitações

- Os scripts do EXM não estão em disco; as chaves citadas nos candidatos vêm de conhecimento técnico público cruzado com as descrições do manifesto.
- Os 22 ajustes da segunda rodada e os 23 da primeira passaram na validação automatizada do catálogo (schema, anti-cheat, coerência da classificação) e o engine é testado com captura e reversão do valor original. Nenhum foi aplicado em um Windows real nem em VM. Os itens com chave de política (Teredo, PerfTrack, Click to Do, Iluminação Dinâmica) merecem teste em VM antes de serem tratados como confirmados.
- Contagens de produtos de terceiros refletem as versões analisadas em 2026-11-28 e podem ter mudado.

## Driver NVIDIA (DRS)

5 ajustes marginais do perfil global do driver NVIDIA entraram depois (114 para 119; o catálogo chegou a 154 na v1.4.0 com os ajustes de privacidade e interface), aplicados pela API do próprio driver, com backup e reversão. Ver [NVIDIA_DRS.md](NVIDIA_DRS.md).
