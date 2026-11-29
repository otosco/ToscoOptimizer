// Mescla as traduções en/es das chaves Loc.T do Guia de BIOS em src/Tosco.Core/i18n/core.{en,es}.json.
// Uso: node tools/bios/core_i18n.js  (idempotente; falha se faltar tradução de alguma chave do código)
const fs = require("fs"), path = require("path");
const root = path.join(__dirname, "..", "..");
const src = fs.readFileSync(path.join(root, "src/Tosco.Core/Bios/BiosGuide.cs"), "utf8");
const keys = new Set();
const src2 = fs.readFileSync(path.join(root, "src/Tosco.App/Bridge.cs"), "utf8");
for (const m of src2.matchAll(/Loc\.T\(\s*"((?:[^"\\]|\\.)*)"/g)) if (/BIOS|visualizador/.test(m[1])) keys.add(JSON.parse('"' + m[1] + '"'));
for (const m of src.matchAll(/Loc\.T\(\s*"((?:[^"\\]|\\.)*)"/g)) keys.add(JSON.parse('"' + m[1] + '"'));

const T = {
"Referência de BIOS indisponível neste idioma.": ["BIOS reference unavailable in this language.", "Referencia de BIOS no disponible en este idioma."],
"Nenhum visualizador de PDF abriu o arquivo. Abra manualmente: {0}": ["No PDF viewer opened the file. Open it manually: {0}", "Ningún visor de PDF abrió el archivo. Ábralo manualmente: {0}"],
"{0} MHz configurado / {1} MHz nominal (SPD)": ["{0} MHz configured / {1} MHz rated (SPD)", "{0} MHz configurado / {1} MHz nominal (SPD)"],
"sem dados": ["no data", "sin datos"],
"Provavelmente ATIVO: a RAM roda acima do máximo padrão JEDEC.": ["Probably ACTIVE: the RAM runs above the JEDEC standard maximum.", "Probablemente ACTIVO: la RAM funciona por encima del máximo estándar JEDEC."],
"Provavelmente DESATIVADO: a RAM roda abaixo da velocidade que o módulo declara.": ["Probably DISABLED: the RAM runs below the speed the module declares.", "Probablemente DESACTIVADO: la RAM funciona por debajo de la velocidad que declara el módulo."],
"Não foi possível determinar: o Windows não distingue um perfil JEDEC de um XMP/EXPO ativo neste caso.": ["Could not determine: Windows cannot tell a JEDEC profile from an active XMP/EXPO in this case.", "No se pudo determinar: Windows no distingue un perfil JEDEC de un XMP/EXPO activo en este caso."],
"XMP / EXPO / DOCP (perfil de memória)": ["XMP / EXPO / DOCP (memory profile)", "XMP / EXPO / DOCP (perfil de memoria)"],
"Sem o perfil, a BIOS sobe a RAM na velocidade segura de fábrica (JEDEC), bem abaixo da anunciada na caixa.": ["Without the profile, the BIOS runs the RAM at the safe factory speed (JEDEC), well below the advertised one.", "Sin el perfil, la BIOS inicia la RAM a la velocidad segura de fábrica (JEDEC), muy por debajo de la anunciada."],
"Costuma ficar em Ai Tweaker/Extreme Tweaker (ASUS), OC/Settings (MSI), Tweaker (Gigabyte) ou OC Tweaker (ASRock): escolha o perfil XMP, DOCP ou EXPO.": ["Usually under Ai Tweaker/Extreme Tweaker (ASUS), OC/Settings (MSI), Tweaker (Gigabyte) or OC Tweaker (ASRock): pick the XMP, DOCP or EXPO profile.", "Suele estar en Ai Tweaker/Extreme Tweaker (ASUS), OC/Settings (MSI), Tweaker (Gigabyte) u OC Tweaker (ASRock): elija el perfil XMP, DOCP o EXPO."],
"Ganho real e comprovado, principalmente em 1% lows e em CPUs AMD Ryzen; é a mudança de BIOS com melhor custo-benefício.": ["Real, proven gain, mainly in 1% lows and on AMD Ryzen CPUs; it is the BIOS change with the best cost-benefit.", "Ganancia real y comprobada, sobre todo en 1% lows y en CPUs AMD Ryzen; es el cambio de BIOS con mejor relación costo-beneficio."],
"Baixo: o perfil é certificado pelo fabricante do kit, mas a combinação RAM/placa pode exigir atualização de BIOS ou não dar boot (a placa volta ao padrão sozinha).": ["Low: the profile is certified by the kit maker, but the RAM/board combination may need a BIOS update or fail to boot (the board falls back to defaults by itself).", "Bajo: el perfil está certificado por el fabricante del kit, pero la combinación RAM/placa puede requerir actualizar la BIOS o no arrancar (la placa vuelve sola al valor por defecto)."],
"BAR1 {0} MB / VRAM {1} MB": ["BAR1 {0} MB / VRAM {1} MB", "BAR1 {0} MB / VRAM {1} MB"],
"Provavelmente ATIVO: a janela BAR1 da GPU NVIDIA cobre a VRAM inteira.": ["Probably ACTIVE: the NVIDIA GPU BAR1 window covers the whole VRAM.", "Probablemente ACTIVO: la ventana BAR1 de la GPU NVIDIA cubre toda la VRAM."],
"Provavelmente DESATIVADO: a janela BAR1 está no tamanho clássico de 256 MB (a GPU ou o driver também podem não suportar).": ["Probably DISABLED: the BAR1 window is at the classic 256 MB size (the GPU or driver may also lack support).", "Probablemente DESACTIVADO: la ventana BAR1 tiene el tamaño clásico de 256 MB (la GPU o el driver también pueden no soportarlo)."],
"Não foi possível determinar: a janela BAR1 tem um tamanho intermediário.": ["Could not determine: the BAR1 window has an intermediate size.", "No se pudo determinar: la ventana BAR1 tiene un tamaño intermedio."],
"Não detectável pelo Windows neste equipamento: confira na BIOS (Above 4G Decoding e Resizable BAR) e em Informações do Sistema do Painel NVIDIA ou no AMD Software.": ["Not detectable by Windows on this machine: check the BIOS (Above 4G Decoding and Resizable BAR) and System Information in the NVIDIA Control Panel or AMD Software.", "No detectable por Windows en este equipo: revise la BIOS (Above 4G Decoding y Resizable BAR) y la Información del sistema del Panel NVIDIA o AMD Software."],
"Resizable BAR / Above 4G Decoding": ["Resizable BAR / Above 4G Decoding", "Resizable BAR / Above 4G Decoding"],
"Deixa a CPU acessar toda a VRAM da GPU de uma vez, em vez de blocos de 256 MB.": ["Lets the CPU access the whole GPU VRAM at once instead of 256 MB blocks.", "Permite a la CPU acceder a toda la VRAM de la GPU a la vez, en lugar de bloques de 256 MB."],
"Em Advanced > PCI Subsystem Settings (ou Boot/PCIe): ative Above 4G Decoding e depois Re-Size BAR Support; no AMD aparece também como Smart Access Memory.": ["Under Advanced > PCI Subsystem Settings (or Boot/PCIe): enable Above 4G Decoding and then Re-Size BAR Support; on AMD it is also called Smart Access Memory.", "En Advanced > PCI Subsystem Settings (o Boot/PCIe): active Above 4G Decoding y luego Re-Size BAR Support; en AMD también se llama Smart Access Memory."],
"Varia por jogo: de nenhum até alguns por cento de FPS; raramente piora. Requer GPU, driver e BIOS compatíveis.": ["Varies by game: from none up to a few percent of FPS; rarely hurts. Requires a compatible GPU, driver and BIOS.", "Varía según el juego: de ninguna hasta unos pocos por ciento de FPS; rara vez empeora. Requiere GPU, driver y BIOS compatibles."],
"Baixo, mas exige boot em UEFI com CSM desligado; em placas antigas, atualize a BIOS antes.": ["Low, but requires UEFI boot with CSM off; on older boards update the BIOS first.", "Bajo, pero exige arranque en UEFI con CSM desactivado; en placas antiguas actualice la BIOS antes."],
"Versão da BIOS": ["BIOS version", "Versión de la BIOS"],
"A BIOS tem mais de 2 anos: veja no site do fabricante da placa se há atualização relevante.": ["The BIOS is more than 2 years old: check the board maker's site for a relevant update.", "La BIOS tiene más de 2 años: revise en el sitio del fabricante de la placa si hay una actualización relevante."],
"Não foi possível ler a BIOS.": ["Could not read the BIOS.", "No se pudo leer la BIOS."],
"Versão e data lidas do firmware (serial não é lido).": ["Version and date read from the firmware (serial number is not read).", "Versión y fecha leídas del firmware (el número de serie no se lee)."],
"Atualizações trazem microcódigo, compatibilidade de memória e correções de estabilidade.": ["Updates bring microcode, memory compatibility and stability fixes.", "Las actualizaciones traen microcódigo, compatibilidad de memoria y correcciones de estabilidad."],
"Pelo utilitário do próprio fabricante na BIOS (EZ Flash, M-Flash, Q-Flash, Instant Flash) ou Flashback pelo pendrive.": ["With the maker's own utility inside the BIOS (EZ Flash, M-Flash, Q-Flash, Instant Flash) or USB Flashback.", "Con la utilidad del propio fabricante en la BIOS (EZ Flash, M-Flash, Q-Flash, Instant Flash) o Flashback por USB."],
"Só vale a pena para corrigir problema conhecido ou habilitar suporte (memória, CPU nova, Resizable BAR); não aumenta FPS por si.": ["Only worth it to fix a known problem or enable support (memory, new CPU, Resizable BAR); it does not raise FPS by itself.", "Solo vale la pena para corregir un problema conocido o habilitar soporte (memoria, CPU nueva, Resizable BAR); no aumenta los FPS por sí misma."],
"Médio a alto: falta de energia durante a gravação pode inutilizar a placa. Use no-break ou energia estável e anote seus valores antes.": ["Medium to high: a power loss during flashing can brick the board. Use a UPS or stable power and write down your values first.", "Medio a alto: un corte de energía durante la grabación puede inutilizar la placa. Use UPS o energía estable y anote sus valores antes."],
"Placa-mãe": ["Motherboard", "Placa base"],
"Fabricante e modelo lidos do SMBIOS (sem número de série).": ["Manufacturer and model read from SMBIOS (no serial number).", "Fabricante y modelo leídos del SMBIOS (sin número de serie)."],
"O fabricante define os nomes e os menus da BIOS, por isso os nomes das opções variam.": ["The manufacturer defines the BIOS names and menus, so option names vary.", "El fabricante define los nombres y menús de la BIOS, por eso los nombres de las opciones varían."],
"Aperte Del ou F2 ao ligar o PC; o modo avançado costuma abrir com F7.": ["Press Del or F2 at power-on; advanced mode usually opens with F7.", "Pulse Del o F2 al encender el PC; el modo avanzado suele abrirse con F7."],
"Informativo: não há ganho em si.": ["Informational: no gain by itself.", "Informativo: no hay ganancia en sí."],
"Nenhum.": ["None.", "Ninguno."],
"Modo de boot (UEFI x Legacy)": ["Boot mode (UEFI vs Legacy)", "Modo de arranque (UEFI vs Legacy)"],
"Legacy/CSM": ["Legacy/CSM", "Legacy/CSM"],
"Windows iniciado em UEFI: correto para Windows 11, Secure Boot e Resizable BAR.": ["Windows started in UEFI: correct for Windows 11, Secure Boot and Resizable BAR.", "Windows iniciado en UEFI: correcto para Windows 11, Secure Boot y Resizable BAR."],
"Windows iniciado em Legacy/CSM: Secure Boot e Resizable BAR não funcionam assim.": ["Windows started in Legacy/CSM: Secure Boot and Resizable BAR do not work this way.", "Windows iniciado en Legacy/CSM: Secure Boot y Resizable BAR no funcionan así."],
"Não foi possível determinar o modo de boot.": ["Could not determine the boot mode.", "No se pudo determinar el modo de arranque."],
"UEFI é o firmware moderno; Legacy (CSM) emula a BIOS antiga e usa disco MBR.": ["UEFI is the modern firmware; Legacy (CSM) emulates the old BIOS and uses MBR disks.", "UEFI es el firmware moderno; Legacy (CSM) emula la BIOS antigua y usa discos MBR."],
"Em Boot: CSM / Launch CSM e Boot Mode.": ["Under Boot: CSM / Launch CSM and Boot Mode.", "En Boot: CSM / Launch CSM y Boot Mode."],
"Não muda FPS, mas é pré-requisito de Secure Boot, TPM do Windows 11 e Resizable BAR.": ["It does not change FPS, but it is a prerequisite for Secure Boot, the Windows 11 TPM and Resizable BAR.", "No cambia los FPS, pero es requisito de Secure Boot, el TPM de Windows 11 y Resizable BAR."],
"Alto se mexer sem converter o disco (MBR para GPT): o Windows pode deixar de iniciar.": ["High if changed without converting the disk (MBR to GPT): Windows may stop booting.", "Alto si se cambia sin convertir el disco (MBR a GPT): Windows puede dejar de iniciar."],
"Secure Boot (informativo)": ["Secure Boot (informational)", "Secure Boot (informativo)"],
"ligado": ["on", "activado"], "desligado": ["off", "desactivado"],
"Secure Boot ligado.": ["Secure Boot is on.", "Secure Boot activado."],
"Secure Boot desligado ou indisponível: o Vanguard (Valorant) no Windows 11 exige ligado.": ["Secure Boot is off or unavailable: Vanguard (Valorant) on Windows 11 requires it on.", "Secure Boot desactivado o no disponible: Vanguard (Valorant) en Windows 11 lo exige activado."],
"Não foi possível ler o Secure Boot.": ["Could not read Secure Boot.", "No se pudo leer Secure Boot."],
"Só permite iniciar sistemas com assinatura confiável.": ["Only lets systems with a trusted signature start.", "Solo permite iniciar sistemas con firma de confianza."],
"Em Boot ou Security > Secure Boot; exige UEFI com CSM desligado.": ["Under Boot or Security > Secure Boot; requires UEFI with CSM off.", "En Boot o Security > Secure Boot; exige UEFI con CSM desactivado."],
"Nenhum em FPS. Serve para segurança e para anti-cheats como o Vanguard.": ["None on FPS. It is for security and for anti-cheats such as Vanguard.", "Ninguna en FPS. Sirve para seguridad y para anti-cheats como Vanguard."],
"Baixo ao ligar; desligar pode impedir de jogar títulos com anti-cheat.": ["Low when turning on; turning off can stop you from playing anti-cheat titles.", "Bajo al activar; desactivarlo puede impedir jugar títulos con anti-cheat."],
"TPM (informativo)": ["TPM (informational)", "TPM (informativo)"],
"ausente": ["absent", "ausente"],
"Não foi possível ler o TPM (pode exigir administrador).": ["Could not read the TPM (may require administrator).", "No se pudo leer el TPM (puede requerir administrador)."],
"TPM presente.": ["TPM present.", "TPM presente."],
"TPM ausente ou desligado: no Windows 11 e no Vanguard ligue Intel PTT ou AMD fTPM.": ["TPM absent or off: for Windows 11 and Vanguard turn on Intel PTT or AMD fTPM.", "TPM ausente o desactivado: para Windows 11 y Vanguard active Intel PTT o AMD fTPM."],
"Chip (ou firmware) que guarda chaves de segurança; o Windows 11 exige a versão 2.0.": ["Chip (or firmware) that stores security keys; Windows 11 requires version 2.0.", "Chip (o firmware) que guarda claves de seguridad; Windows 11 exige la versión 2.0."],
"Em Security/Advanced: Intel PTT, AMD fTPM ou Security Device Support.": ["Under Security/Advanced: Intel PTT, AMD fTPM or Security Device Support.", "En Security/Advanced: Intel PTT, AMD fTPM o Security Device Support."],
"Nenhum em FPS. Alguns anti-cheats exigem.": ["None on FPS. Some anti-cheats require it.", "Ninguna en FPS. Algunos anti-cheats lo exigen."],
"Baixo ao ligar; limpar o TPM apaga chaves (BitLocker): nunca limpe sem a chave de recuperação.": ["Low when turning on; clearing the TPM erases keys (BitLocker): never clear it without the recovery key.", "Bajo al activar; borrar el TPM elimina claves (BitLocker): nunca lo borre sin la clave de recuperación."],
"Virtualização (VT-x / AMD-V)": ["Virtualization (VT-x / AMD-V)", "Virtualización (VT-x / AMD-V)"],
"ligada": ["on", "activada"], "desligada": ["off", "desactivada"],
"Um hipervisor está em execução, então a virtualização está ligada.": ["A hypervisor is running, so virtualization is on.", "Hay un hipervisor en ejecución, por lo tanto la virtualización está activada."],
"Virtualização habilitada no firmware.": ["Virtualization enabled in the firmware.", "Virtualización habilitada en el firmware."],
"Virtualização desabilitada no firmware (ou a CPU não suporta).": ["Virtualization disabled in the firmware (or the CPU lacks support).", "Virtualización deshabilitada en el firmware (o la CPU no la soporta)."],
"Não foi possível ler a virtualização.": ["Could not read virtualization.", "No se pudo leer la virtualización."],
"Necessária para WSL, Hyper-V, emuladores Android e o isolamento de núcleo do Windows.": ["Needed for WSL, Hyper-V, Android emulators and Windows Core isolation.", "Necesaria para WSL, Hyper-V, emuladores Android y el aislamiento del núcleo de Windows."],
"Em Advanced > CPU Configuration: Intel Virtualization Technology ou SVM Mode (AMD).": ["Under Advanced > CPU Configuration: Intel Virtualization Technology or SVM Mode (AMD).", "En Advanced > CPU Configuration: Intel Virtualization Technology o SVM Mode (AMD)."],
"Nenhum em FPS; só habilita recursos.": ["None on FPS; it only enables features.", "Ninguna en FPS; solo habilita funciones."],
"Baixo. Com isolamento de núcleo (VBS) ativo no Windows alguns jogos perdem poucos por cento de FPS.": ["Low. With Core isolation (VBS) on in Windows some games lose a few percent of FPS.", "Bajo. Con el aislamiento del núcleo (VBS) activo en Windows algunos juegos pierden unos pocos por ciento de FPS."],
"Processador": ["Processor", "Procesador"],
"Modelo lido do Windows.": ["Model read from Windows.", "Modelo leído de Windows."],
"Define quais opções existem (PBO e Curve Optimizer no AMD, Turbo e limites de potência no Intel).": ["Defines which options exist (PBO and Curve Optimizer on AMD, Turbo and power limits on Intel).", "Define qué opciones existen (PBO y Curve Optimizer en AMD, Turbo y límites de potencia en Intel)."],
"Em Advanced > CPU Configuration e em AI Tweaker/OC.": ["Under Advanced > CPU Configuration and AI Tweaker/OC.", "En Advanced > CPU Configuration y en AI Tweaker/OC."],
"Informativo.": ["Informational.", "Informativo."],
"Placa de vídeo": ["Graphics card", "Tarjeta de video"],
"Modelos lidos do Windows; a VRAM só é lida em GPUs NVIDIA.": ["Models read from Windows; VRAM is only read on NVIDIA GPUs.", "Modelos leídos de Windows; la VRAM solo se lee en GPUs NVIDIA."],
"Relevante para Resizable BAR e para a saída de vídeo principal.": ["Relevant to Resizable BAR and to the primary video output.", "Relevante para Resizable BAR y para la salida de video principal."],
"Em Advanced > PCI Subsystem e em Initial Display Output.": ["Under Advanced > PCI Subsystem and Initial Display Output.", "En Advanced > PCI Subsystem e Initial Display Output."]
};
const miss = [...keys].filter((k) => !T[k]);
if (miss.length) { console.error("faltam traduções:\n" + miss.join("\n")); process.exit(1); }
for (const [i, lang] of [[0, "en"], [1, "es"]]) {
  const f = path.join(root, `src/Tosco.Core/i18n/core.${lang}.json`);
  const d = JSON.parse(fs.readFileSync(f, "utf8"));
  for (const k of keys) d[k] = T[k][i];
  fs.writeFileSync(f, JSON.stringify(d, null, 1) + "\n");
}
console.log("ok", keys.size);
