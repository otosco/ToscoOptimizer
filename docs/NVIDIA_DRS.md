# Driver NVIDIA (DRS / Base Profile)

O Tosco lê e grava o **perfil global (Base Profile)** do driver NVIDIA, o mesmo que o Painel de Controle NVIDIA edita em "Gerenciar configurações 3D > Configurações globais". Isso é feito pela API do próprio driver instalado (`nvapi64.dll`, carregada de `System32`), sem baixar, embutir ou executar binários de terceiros (nem `.nip`, nem NVIDIA Profile Inspector).

Como é equivalente ao Painel de Controle, os ajustes são marcados `anticheat_safe: true` (não tocam kernel, memória de processo, HVCI/VBS/TPM, nem o jogo).

## Como funciona

- Tipo de ação do catálogo: `nvapi_drs` (`nome` = id do setting em hex, `valor` = DWORD decimal; reversão com `ausente: true`).
- Código: `src/Tosco.Core/Nvidia/NvApiDrs.cs`. A interface `INvApiDrs` isola a API; os testes usam `FakeNvApi` e nunca chamam o driver real.
- Chamadas (via `nvapi_QueryInterface`, ponteiros de função): `NvAPI_Initialize`, `DRS_CreateSession`, `DRS_LoadSettings`, `DRS_GetBaseProfile`, `DRS_GetSetting`, `DRS_SetSetting`, `DRS_SaveSettings`, `DRS_RestoreProfileDefaultSetting` (com `DRS_DeleteProfileSetting` como alternativa), `DRS_GetSettingNameFromId`, `DRS_DestroySession`. Cada operação abre e fecha uma sessão curta.
- Antes de gravar, o Tosco confirma que o **próprio driver reconhece** o id (`DRS_GetSettingNameFromId`); id desconhecido nunca é gravado.
- Gravar exige executar o Tosco como administrador (o driver devolve `INVALID_USER_PRIVILEGE` caso contrário, e o erro aparece na UI).

### Backup e reversão

Mesmo mecanismo do restante do catálogo (`factory_backup.json`, gravação atômica, captura única):

1. Antes de gravar, lê o setting no Base Profile. Se havia **override do usuário**, o valor é salvo; se estava no **padrão do driver** (ou ausente), salva "não existia".
2. O backup é persistido em disco **antes** da primeira escrita. Se uma escrita falhar, as já feitas são revertidas.
3. Reverter restaura o valor salvo, ou, quando "não existia", chama `RestoreProfileDefaultSetting` (e `DeleteProfileSetting` se não houver valor predefinido), removendo o override.
4. "Restaurar padrão de fábrica" inclui estas entradas. Se o driver/GPU NVIDIA tiver sumido, as entradas NVIDIA são descartadas com aviso (não há como restaurá-las) para não travar o backup.

### Status "já aplicado"

A verificação lê o valor **efetivo**: se o padrão do driver já vale o alvo (ou o usuário já configurou igual no Painel de Controle), o ajuste aparece como ativo, sem regravar. Somente o backup considera apenas overrides.

### Quando a seção fica desativada

Sem GPU NVIDIA detectada (WMI), sem `nvapi64.dll`, sem GPU ativa para o driver (`NvAPI_Initialize` = device not found) ou falha ao iniciar: a seção "Driver NVIDIA" na tela GPU mostra o motivo, os ajustes ficam não aplicáveis e nenhum erro é lançado. Quando disponível, a tela mostra o nome da GPU e a versão do driver (formato do Painel de Controle, ex.: 551.23, derivada do `DriverVersion` do WMI).

## Settings incluídos (confirmados)

Cada id e valor foi conferido de duas formas: conhecimento dos wrappers/headers abertos (`NvApiDriverSettings.h`) e **leitura de metadados no driver real** (RTX 3070, driver 621.40): `DRS_GetSettingNameFromId` devolveu o nome oficial e `DRS_EnumAvailableSettingValues` listou os valores aceitos.

| Ajuste | Setting ID | Nome no driver | Valor aplicado | Observação |
| --- | --- | --- | --- | --- |
| `nvidia_drs_power_max_performance` | `0x1057EB71` | Power management mode | `1` (Prefer maximum performance) | driver aceita 0..5; padrão 5 |
| `nvidia_drs_vsync_off` | `0x00A879CF` | Vertical Sync | `0x08416747` (Force off) | padrão `0x60925292` (app decide) |
| `nvidia_drs_prerender_limit_1` | `0x007BA09E` | Maximum pre-rendered frames | `1` | faixa 0..255; só DX9/DX11 |
| `nvidia_drs_refresh_rate_max` | `0x0064B541` | Preferred refresh rate | `1` (Highest available) | valores aceitos 0, 1, 0xFF0 |
| `nvidia_drs_shader_cache_unlimited` | `0x00AC8497` | Shader disk cache maximum size | `0xFFFFFFFF` (máximo do campo) | faixa 0..0xFFFFFFFF |

Classificação: todos `marginal`. O efeito é de **consistência de frametime e latência**, não de FPS médio; o texto de cada ajuste diz isso e cita o custo (calor/consumo, tearing, disco) e quando o ganho é zero (jogos DX12/Vulkan, VSync já desligado no jogo, taxa já escolhida no jogo).

### Perfis

- **Competitivo Máximo** inclui só os de baixo risco e reversíveis sem custo contínuo: VSync desligado, pré-renderizados = 1 e taxa de atualização máxima.
- Ficam **fora de todos os perfis** (só manual): energia em desempenho máximo (calor/consumo constantes) e cache de shaders ilimitado (uso de disco).
- **Equilibrado** não inclui nenhum (mudam o comportamento global do driver, inclusive tearing).

## Ficaram de fora por incerteza

- **Low Latency Mode / Ultra (CPL State)** `0x0005F543`: o driver instalado **não reconhece** esse id (`GetSettingNameFromId` falhou). Não sabemos o id/valores corretos nesta versão do driver. Não incluído. O `PRERENDERLIMIT` acima cobre o efeito documentado para DX9/DX11.
- `0x00AEF3B2` (palpite de "shader cache"): driver também não reconhece. Descartado; o id correto é `0x00AC8497`.
- G-SYNC, DLSS, frame cap do driver, texture filtering e demais itens de `.nip` de terceiros: sem confirmação de id/valor e/ou sem ganho defensável; fora do escopo.

## IDs de função do `nvapi_QueryInterface`

Initialize `0x0150E828`, GetErrorMessage `0x6C2D048C`, DRS_CreateSession `0x0694D52E`, DRS_DestroySession `0xDAD9CFF8`, DRS_LoadSettings `0x375DBD6B`, DRS_SaveSettings `0xFCBC7E14`, DRS_GetBaseProfile `0xDA8466A0`, DRS_GetSetting `0x73BF8338`, DRS_SetSetting `0x577DD202`, DRS_RestoreProfileDefaultSetting `0x53F0381E`, DRS_DeleteProfileSetting `0xE4A26362`, DRS_GetSettingNameFromId `0xD61CBE6E`. Todos devolveram ponteiro não nulo no driver de teste; Initialize, CreateSession, LoadSettings, GetBaseProfile, GetSetting, GetSettingNameFromId e EnumAvailableSettingValues (`0x2EC39F90`, usado só na verificação offline) foram executados com sucesso em modo **somente leitura**.

## O que NÃO foi verificado

- `DRS_SetSetting`, `DRS_SaveSettings`, `DRS_RestoreProfileDefaultSetting` e `DRS_DeleteProfileSetting` **nunca foram executados contra o driver real** (apenas resolvidos por `QueryInterface`). O layout da estrutura `NVDRS_SETTING_V1` é validado pelo próprio driver nas leituras (versão incompatível seria rejeitada), mas o caminho de escrita só foi exercitado com o fake.
- O ganho real não foi medido em jogos; as classificações seguem a documentação do fornecedor e o mecanismo técnico de cada setting.
