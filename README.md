**Português** | [English](README.en.md) | [Español](README.es.md)

<p align="center">
  <img src="docs/assets/logo.png" alt="Logo do Tosco OptmZDebloatW11" width="128">
</p>

<h1 align="center">Tosco OptmZDebloatW11</h1>

<p align="center"><b>Tosco — otimizador transparente para Windows gamer: só aplica o que a medição prova</b><br>
Cada ajuste diz o que faz, o que NÃO faz e quanto ganho real você deve esperar. Código aberto (MIT).</p>

<p align="center">
  <a href="https://github.com/otosco/ToscoOptmZDebloatW11/releases/latest"><b>Baixar ToscoOptmZDebloatW11.exe</b></a> ·
  <a href="docs/ANALISE_CONCORRENTES.md">Análise de ferramentas similares</a> ·
  <a href="CONTRIBUTING.md">Contribuir</a>
</p>

![Dashboard do Tosco OptmZDebloatW11](docs/screenshots/dashboard.png)

> Os prints foram gerados com dados de demonstração fictícios (hardware, caminhos e snapshot), usando uma ponte falsa em `docs/screenshots/mock-bridge.js`. O catálogo de ajustes mostrado é o real.

## O que usa

Tudo local e sem telemetria: sem contas, sem atualização automática, sem scripts remotos e sem dependências baixadas em tempo de execução.

- **C# / .NET 8** (executável único, self-contained): motor de ajustes, backup, reversão e medição.
- **WinForms + WebView2**: a janela hospeda a interface web embutida no executável (HTML, CSS e JavaScript puros, sem CDN).
- **WMI**: leitura de hardware, Windows e firmware (somente leitura).
- **NVAPI DRS**: perfil global do driver NVIDIA pela API do próprio driver instalado.
- **Registro, serviços e tarefas do Windows**: onde os ajustes declarativos escrevem, sempre com backup do valor original.
- **PowerShell**: só para listar/remover/reinstalar apps Appx e criar o ponto de restauração.
- **Rede**: a única atividade é o teste opcional de ping/jitter da aba Diagnóstico / Limpeza, disparado por você (ICMP ou TCP 443 para servidores públicos); nada é enviado.

A interface tem uma tela **Sobre** com estes mesmos detalhes, a versão e os links.

## A ideia

A maioria dos "otimizadores" vende quantidade: centenas de ajustes, sem dizer quais fazem diferença. O Tosco faz o contrário: **transparência total por ajuste**.

- **O que faz / o que NÃO faz / ganho real / quando usar / métricas**: todo card responde isso em texto específico (o validador recusa texto genérico).
- **Classificação honesta do ganho**: `ganho_comprovado`, `marginal`, `placebo` ou `risco_seguranca`, com justificativa. No catálogo de 154 ajustes: **3 ganho_comprovado, 62 marginal, 86 placebo, 3 risco_seguranca**. Dizemos isso na cara do usuário, e a interface filtra por classificação.
- **Backup atômico e reversão de tudo**: o valor original de cada alvo (inclusive "não existia") é capturado antes da primeira alteração e restaurado na reversão. Há "Restaurar padrão de fábrica" no Dashboard.
- **Modo Seguro Anti-Cheat** (Vanguard, FACEIT, Easy Anti-Cheat, BattlEye): esconde e bloqueia ajustes que mexem em HVCI, VBS, mitigações de CPU, TPM, DEP, CFG ou test-signing, e pede confirmação extra nos demais quando um anti-cheat é detectado.
- **Extrator de Snapshot**: capture o estado do Windows, rode outra ferramenta, compare. O Tosco mostra o que ela realmente mudou, filtra ruído, sinaliza placebos conhecidos e exporta as chaves válidas como novos ajustes.
- **Game Booster**: ao detectar o jogo, sobe a prioridade, ajusta afinidade, limpa a Standby List e reverte tudo ao fechar. Nunca toca em processos de anti-cheat. Opcional: mantém o timer do Windows em 0,5 ms só enquanto o jogo está aberto (sem tarefa agendada e sem instalar nada; o ganho real varia por versão do Windows e CPU, e no Windows 11 recente costuma ser pequeno).
- **Lembrete de reinício**: no Dashboard e antes de ativar o Game Booster, o Tosco avisa quando o PC está ligado há mais de 7 dias. Reiniciar é uma das causas reais de melhora percebida depois de "otimizar".
- **Limpeza de caches**: temporários, caches de shaders de NVIDIA, AMD e Intel (marcados por padrão) e, opcional e desmarcado, o cache de fontes do Windows (o Tosco para o serviço FontCache, limpa e o reinicia; se ele não parar, o item é pulado). Apagar shaders pode causar um stutter único no primeiro launch dos jogos.
- **Perfis**: Competitivo Máximo, Equilibrado (Anti-Cheat Safe), **Só o que tem ganho** (apenas ganho comprovado e marginais seguros, sem placebo, sem risco de segurança, anti-cheat safe) e Padrão Windows (reverter tudo); os perfis de desempenho não aplicam placebos.
- **Driver NVIDIA (perfil global)**: 5 ajustes lidos e gravados pela API do próprio driver instalado (`nvapi64.dll`, o mesmo perfil global do Painel de Controle NVIDIA): energia em desempenho máximo, VSync desligado, quadros pré-renderizados = 1, taxa de atualização máxima e cache de shaders sem limite. Nada é baixado nem embutido; o valor original (ou "sem override") vai para o backup antes de gravar e a reversão devolve exatamente isso. O ganho é de consistência e latência, não de FPS médio. Sem GPU NVIDIA ou sem `nvapi64.dll`, a seção fica desativada com o motivo. Detalhes e IDs em [docs/NVIDIA_DRS.md](docs/NVIDIA_DRS.md).
- **Linha de comando** para automação (`--apply`, `--revert-all`, `--list-profiles`).
- **Multilíngue**: português (Brasil), inglês e espanhol, com troca imediata.
- **Nada é aplicado sem o seu clique.** Ao fechar a janela o processo encerra por completo; não há serviço residente.

## Diagnóstico e Medição antes/depois

- **Diagnóstico do sistema** (somente leitura): plano de energia, Modo de Jogo, Game DVR, MPO, HAGS, aceleração do mouse, resolução do timer, VBS/HVCI, uptime, RAM, processos que mais consomem (só nomes), programas de inicialização, serviços, idade do driver de vídeo, espaço em disco e temperatura/clock quando disponíveis sem driver. Cada achado vem com status (ok, atenção, problema), explicação e a ação sugerida ligada a um ajuste do catálogo, dizendo se é ganho comprovado, marginal ou placebo. Placebo nunca é recomendado como ganho; quando o ajuste já está aplicado ou não ajuda no seu hardware, o diagnóstico diz isso.
- **Teste rápido de latência** (cerca de 10 s, somente leitura): jitter do agendador (Sleep 1 ms: média, p95, p99, máximo), resolução efetiva do timer, latência de chamada de sistema, variação de tempo de CPU e cópia de memória para detectar throttling. Cada medição é salva localmente (data e rótulo antes/depois, sem dados pessoais) e duas medições podem ser comparadas com diferença, percentual e margem de erro; variação dentro do ruído aparece como "dentro da margem de erro". Fluxo guiado: medir antes, aplicar, medir depois, ver o relatório (repita 3 vezes para mais confiança).
- **Isto NÃO mede FPS nem frametime.** Para FPS use CapFrameX ou PresentMon.
- **Exportar relatório**: HTML autocontido e/ou Markdown (nos 3 idiomas), sem usuário, nome da máquina, serial ou caminhos pessoais.
- Linha de comando: `ToscoOptmZDebloatW11.exe --diagnose` e `ToscoOptmZDebloatW11.exe --measure [--label antes|depois] [--no-save]`.

## Novidades da v1.4.1

- **Novo ícone e identidade**: medidor com visto (medido e comprovado), em ciano e verde-limão, legível de 16 a 256 px. A interface acompanha a nova paleta.
- **Slogan** nas 3 línguas: "otimizador transparente para Windows gamer: só aplica o que a medição prova".
- **Tela Sobre**: versão, intuito, tecnologias usadas, inspirações (Win11Debloat, winutil, Atlas), licença e aviso de uso.
- O título da janela acompanha o idioma escolhido.

## Novidades da v1.4.0

- **Aba Apps**: detecta (via `Get-AppxPackage`) e remove apps pré-instalados do Windows só para o seu usuário. Três grupos (Seguros, Opcionais, Não recomendados), caixa de seleção por app, apps essenciais protegidos (Store, runtimes, Xbox Identity, interface do sistema, Segurança do Windows) e lista do que o Tosco removeu, com **Reinstalar** e **Abrir na Store**. A remoção é **só parcialmente reversível** (dados do app podem se perder) e a interface avisa isso antes de confirmar.
- **Privacidade & IA** (19 ajustes) e **Interface & Iniciar** (16 ajustes): anúncios e sugestões, busca na nuvem, Copilot/Edge/Paint/Bloco de Notas, Explorer, menu Iniciar e barra de tarefas. São classificados como `placebo` para desempenho, de propósito: o valor é privacidade e conforto, não FPS. Os que mexem no Explorer avisam que pedem logoff/reinício do Explorer.
- **Pré-visualizar (dry-run)**: antes de aplicar ou reverter, veja valor atual -> valor alvo de cada item, sem escrever nada.
- **Exportar e importar perfil** em JSON: leve a sua seleção para outro PC (ids desconhecidos ou incompatíveis são ignorados).
- **Interface nova**: ícones SVG, tema escuro e claro, busca global (Ctrl+K), filtros (categoria, classificação, risco, anti-cheat, aplicado ou não), painel lateral de detalhes (o que faz, o que NÃO faz, ganho real, quando usar, como reverter), barra de resumo da seleção e tour de primeira execução.
- **3 idiomas** (Português, English, Español) com seletor visível; todo o catálogo e a interface estão traduzidos.
- Total: **154 ajustes** (3 `ganho_comprovado`, 62 `marginal`, 86 `placebo`, 3 `risco_seguranca`) em 8 categorias: debloat 41, GPU 23, 19 privacidade, 16 interface, CPU 15, rede 15, kernel 13, periféricos 12.

## Prints

| | |
|---|---|
| ![Catálogo de ajustes com selos de classificação](docs/screenshots/catalog.png) **Catálogo com selos de classificação** | ![Filtro por classificação: placebos](docs/screenshots/filter.png) **Filtro por classificação** |
| ![Card expandido: o que faz, o que não faz, ganho real](docs/screenshots/card.png) **Card: o que faz / o que NÃO faz / ganho real** | ![Limpeza de caches temporários](docs/screenshots/cache.png) **Limpeza de caches com tamanhos medidos** |
| ![Extrator de snapshot](docs/screenshots/extractor.png) **Extrator de Snapshot** | ![Perfis prontos](docs/screenshots/profiles.png) **Perfis prontos e reversão total** |

| | |
|---|---|
| ![Aba Apps](docs/screenshots/apps.png) **Apps: remoção com grupos e proteção** | ![Painel de detalhes](docs/screenshots/detail.png) **Painel de detalhes do ajuste** |
| ![Diagnóstico do sistema](docs/screenshots/analise.png) **Diagnóstico** | ![Medição antes/depois](docs/screenshots/medicao.png) **Medição antes/depois** |
| ![Tema claro com barra de seleção](docs/screenshots/light.png) **Tema claro e barra de seleção** | ![Dashboard em espanhol](docs/screenshots/dashboard.es.png) **Espanhol** |
| ![Tela Sobre](docs/screenshots/about.png) **Tela Sobre: intuito, o que usa e referências** | ![Dashboard em inglês](docs/screenshots/dashboard.en.png) **Inglês** |


Em inglês: [dashboard](docs/screenshots/dashboard.en.png), [card de ajuste](docs/screenshots/card.en.png), [filtro](docs/screenshots/filter.en.png), [extrator](docs/screenshots/extractor.en.png).

## Instalação

1. Abra a aba [**Releases**](https://github.com/otosco/ToscoOptmZDebloatW11/releases/latest) e baixe `ToscoOptmZDebloatW11.exe` (versão v1.4.1).
2. Confira o hash (opcional, recomendado):
   ```
   certutil -hashfile ToscoOptmZDebloatW11.exe SHA256
   ```
   SHA256 da v1.4.1: `404e17c7b629f78506fde368b7f7fb821b3fc55b67ba2ed45c52ff5ff7ee159c`
3. Clique com o botão direito em `ToscoOptmZDebloatW11.exe` e escolha **Executar como administrador**. O manifesto já pede privilégios de administrador.
4. O Windows pode mostrar o aviso do **SmartScreen** ("O Windows protegeu o computador"): o executável **não é assinado digitalmente** (certificado de assinatura é pago) e é um arquivo novo, sem reputação. Se você confia na origem e conferiu o hash, use "Mais informações" e "Executar assim mesmo". Se preferir não confiar, compile você mesmo (abaixo).

Requisitos: Windows 10/11 x64 com o runtime WebView2 (já vem no Windows 11 e na maioria dos Windows 10). O .NET não precisa estar instalado: o executável é self-contained.

## Por que as outras ferramentas são pouco interessantes (ou cheias de placebo)

Isto não é sobre nenhum produto em particular e não faz julgamento de segurança de ninguém; são padrões do gênero que você pode verificar por conta própria. Os dados da nossa análise estão em [docs/ANALISE_CONCORRENTES.md](docs/ANALISE_CONCORRENTES.md).

1. **Contagem inflada.** Cada valor de Registro ou variação conta como um "ajuste", então "+1000 ajustes" vira poucas dezenas de mudanças distintas com efeito mensurável. Na nossa análise, o manifesto do EXM Tweaks lista 695 itens, dos quais cerca de 215 a 230 são ajustes distintos depois de remover duplicatas e aliases; o resto são itens de BIOS, correções, limpezas e links.
2. **Placebos herdados do Windows XP/7 ainda vendidos.** Nagle/`TcpNoDelay`, `NetworkThrottlingIndex`, `IRQ8Priority`, `IoPageLockLimit` e similares não têm ganho medido em jogos atuais (jogos online usam UDP; o Windows moderno gerencia essas coisas sozinho). O Atlas atual, por exemplo, já não aplica vários deles.
3. **O ganho real está concentrado em poucos itens.** No nosso catálogo de 154 ajustes: 3 `ganho_comprovado`, 62 `marginal`, 86 `placebo`, 3 `risco_seguranca`. Uma ferramenta honesta diria isso; a nossa diz.
4. **Opacidade.** Em algumas ferramentas do gênero, os scripts são baixados de um servidor, sem diff do que será aplicado, sem reversão confiável e, às vezes, com telemetria ou anúncios. No Tosco tudo é local, visível no card ("Detalhe técnico") e reversível.
5. **Ajustes que derrubam anti-cheat vendidos como "boost".** Desligar VBS/HVCI e mitigações do kernel pode conflitar com anti-cheats que exigem esses recursos ligados (o jogo pode se recusar a abrir), em troca de ganho duvidoso. Aqui eles ficam marcados como `risco_seguranca` e escondidos pelo Modo Seguro Anti-Cheat.

### Projetos abertos que valem a pena conhecer

Usamos como referência de pesquisa (somente fatos: chave, valor, efeito; nenhum código nem texto foi copiado): [winutil](https://github.com/ChrisTitusTech/winutil), [Atlas](https://github.com/Atlas-OS/Atlas) e Exoptimizer. Obrigado aos autores pelo trabalho aberto.

## Inspirações

Parte das ideias da v1.4.0 (remoção de apps pré-instalados, ajustes de privacidade/IA e de interface, exportar e importar configuração) foi inspirada pelas funcionalidades descritas publicamente do projeto [Win11Debloat](https://github.com/Raphire/Win11Debloat) (MIT). Analisamos só a descrição pública; nenhum script foi executado e nenhum código ou texto foi copiado. Tudo foi reimplementado do zero no motor declarativo do Tosco, com backup, reversão e classificação honesta. Obrigado ao autor.

## Como compilar

Pré-requisitos: Windows 10/11, [SDK do .NET 8](https://dotnet.microsoft.com/download/dotnet/8.0).

```
dotnet build -v q --nologo
dotnet test  -v q --nologo
dotnet publish src/Tosco.App/Tosco.App.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```

O executável sai em `publish/ToscoOptmZDebloatW11.exe`. Os testes usam um runner falso para `bcdedit`/`powercfg` e chaves temporárias em `HKCU\Software\ToscoOptimizerTest_{guid}`, removidas no fim.

Estrutura: `src/Tosco.Core` (motor, catálogo, backup, perfis, diagnóstico), `src/Tosco.App` (WinForms + WebView2, SPA em `wwwroot`), `tests/Tosco.Tests`. Detalhes de especificação em [SPEC_TOSCO.md](SPEC_TOSCO.md).

Para regenerar os prints (precisa de Node e Microsoft Edge): `node docs/screenshots/serve-and-shoot.mjs`.

## Como contribuir

Veja [CONTRIBUTING.md](CONTRIBUTING.md). Em resumo: abra uma issue descrevendo o ajuste, a chave exata e a fonte (documentação do fornecedor ou medição reproduzível); todo ajuste novo precisa de `o_que_faz`, `o_que_nao_faz`, `ganho_real`, `quando_usar`, `classificacao` justificada e reversão.

## Documentação técnica

### Classificação do ganho

| Valor | Significado |
|---|---|
| `ganho_comprovado` | Efeito confirmado por documentação do fornecedor ou medição reproduzível, no cenário descrito. É raro de propósito. |
| `marginal` | Melhora real, porém pequena ou condicional. |
| `placebo` | Não melhora o desempenho de jogos de forma mensurável; o benefício, se houver, é privacidade, limpeza ou conveniência. |
| `risco_seguranca` | Reduz uma proteção do sistema (HVCI, VBS, mitigações da CPU) em troca de um ganho eventual; exige risco `avancado` e não é seguro para anti-cheat. |

O validador do catálogo recusa classificações incoerentes (por exemplo, `placebo` não pode prometer mais de +1% de FPS médio).

### Linha de comando

```
ToscoOptmZDebloatW11.exe --list-profiles
ToscoOptmZDebloatW11.exe --apply competitivo_maximo
ToscoOptmZDebloatW11.exe --apply meu_perfil.json --silent
ToscoOptmZDebloatW11.exe --revert-all
ToscoOptmZDebloatW11.exe --help
```

`--lang pt|en|es` força o idioma. Códigos de saída: `0` sucesso; `1` erros ao aplicar/reverter; `2` argumentos, perfil ou ids inválidos. Log em `%APPDATA%\ToscoOptimizer\cli.log`.

### Ajustes personalizados e arquivos de dados

| Caminho | Conteúdo |
|---|---|
| `%APPDATA%\ToscoOptimizer\backups\factory_backup.json` | Valores originais capturados na primeira alteração (gravação atômica, nunca sobrescrito) |
| `%APPDATA%\ToscoOptimizer\custom_tweaks.json` | Ajustes exportados pelo Extrator ou escritos à mão (mesmo schema do `tweaks.json`) |
| `%APPDATA%\ToscoOptimizer\cli.log` | Log do modo CLI |

### Guia de BIOS e referência de BIOS (PDF)

A seção **Guia de BIOS** é **somente leitura**: o Tosco nunca escreve na BIOS/UEFI, não usa SCEWIN nem instala drivers. Ela mostra o que o Windows consegue ver e o que conferir na BIOS:

- **XMP/EXPO/DOCP**: compara a velocidade configurada com a nominal dos módulos e diz "provavelmente ativo", "provavelmente desativado" ou "não foi possível determinar" (o Windows não distingue um perfil JEDEC de um XMP em todos os casos).
- **Resizable BAR**: lê a janela BAR1 contra a VRAM em GPUs NVIDIA (via `nvidia-smi -q`, só leitura); em outras GPUs diz que não é detectável pelo Windows e onde conferir.
- Versão/data/fabricante da BIOS e modelo da placa (sem número de série), UEFI x Legacy, Secure Boot, TPM, virtualização, CPU e GPU.

A **referência de BIOS** tem 251 opções (o que fazem, o que não fazem, ganho honesto em jogos, risco, valor recomendado e padrão), escritas pelo projeto, em PDF nos três idiomas (`docs/bios/BIOS_Reference.pt-BR.pdf`, `.en.pdf`, `.es.pdf`) e também pesquisáveis na própria seção. O botão **Abrir referência de BIOS (PDF)** extrai o PDF do idioma atual para `%TEMP%\ToscoOptimizer\bios` e abre no visualizador padrão (com fallback para o Edge e, se nada abrir, mostra o caminho). Para regenerar: `node tools/bios/build_bios.js` (usa o Edge em modo headless).

### Limites honestos

Ajustes de latência melhoram principalmente 1% Low e atraso de entrada em cenários específicos; nenhum substitui hardware, drivers atualizados ou uma boa rota de rede.

## Aviso

**Use por sua conta e risco.** Este software altera configurações do Windows (Registro, serviços, BCD, plano de energia). **Crie um ponto de restauração** antes de aplicar ajustes (há um botão para isso no cabeçalho). Nada é aplicado sem um clique seu, e todo ajuste tem reversão, mas não há garantia de qualquer tipo. Ajustes classificados como `risco_seguranca` reduzem proteções do sistema. Não afiliado à Microsoft, NVIDIA, AMD, Riot Games, FACEIT ou a qualquer outra empresa citada; marcas pertencem aos seus donos.

## Licença

[MIT](LICENSE).
