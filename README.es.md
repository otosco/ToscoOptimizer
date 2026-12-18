[Português](README.md) | [English](README.en.md) | **Español**

<p align="center">
  <img src="docs/assets/logo.png" alt="Logo de Tosco OptmZDebloatW11" width="128">
</p>

<h1 align="center">Tosco OptmZDebloatW11</h1>

<p align="center"><b>Tosco — optimizador transparente para Windows gamer: solo aplica lo que la medición comprueba</b><br>
Cada ajuste dice qué hace, qué NO hace y cuánta ganancia real esperar. Código abierto (MIT).</p>

<p align="center">
  <a href="https://github.com/otosco/ToscoOptmZDebloatW11/releases/latest"><b>Descargar ToscoOptmZDebloatW11.exe</b></a> ·
  <a href="docs/ANALISE_CONCORRENTES.md">Análisis de herramientas similares (portugués)</a> ·
  <a href="CONTRIBUTING.md">Contribuir</a>
</p>

![Panel de Tosco OptmZDebloatW11](docs/screenshots/dashboard.en.png)

> Las capturas usan datos de demostración ficticios (hardware, rutas, snapshot) mediante un puente falso en `docs/screenshots/mock-bridge.js`. El catálogo de ajustes mostrado es el real. Las capturas están en inglés o portugués.

## Qué usa

Todo es local y sin telemetría: sin cuentas, sin actualización automática, sin scripts remotos y sin dependencias descargadas en tiempo de ejecución.

- **C# / .NET 8** (ejecutable único, autocontenido): motor de ajustes, copia de seguridad, reversión y medición.
- **WinForms + WebView2**: la ventana aloja la interfaz web incrustada en el ejecutable (HTML, CSS y JavaScript puros, sin CDN).
- **WMI**: lectura de hardware, Windows y firmware (solo lectura).
- **NVAPI DRS**: perfil global del controlador NVIDIA mediante la API del propio controlador instalado.
- **Registro, servicios y tareas de Windows**: donde escriben los ajustes declarativos, siempre con copia del valor original.
- **PowerShell**: solo para listar/quitar/reinstalar apps Appx y crear el punto de restauración.
- **Red**: la única actividad es la prueba opcional de ping/jitter de la pestaña Diagnóstico / Limpieza, que inicias tú (ICMP o TCP 443 a servidores públicos); no se envía nada.

La interfaz tiene una pantalla **Acerca de** con estos mismos detalles, la versión y los enlaces.

## La idea

La mayoría de los "optimizadores" vende cantidad: cientos de ajustes, sin decir cuáles importan. Tosco hace lo contrario: **transparencia total por ajuste**.

- **Qué hace / qué NO hace / ganancia real / cuándo usarlo / métricas**: cada tarjeta responde esto con texto específico (el validador rechaza texto genérico).
- **Clasificación honesta de la ganancia**: `ganho_comprovado` (ganancia comprobada), `marginal`, `placebo` o `risco_seguranca` (riesgo de seguridad), con justificación. En el catálogo de 154 ajustes: **3 ganancia comprobada, 62 marginal, 86 placebo, 3 riesgo de seguridad**. Se lo decimos al usuario sin rodeos, y la interfaz filtra por clasificación.
- **Copia de seguridad atómica y reversión total**: el valor original de cada objetivo (incluso "no existía") se captura antes del primer cambio y se restaura al revertir. Hay un botón "Restaurar valores de fábrica" en el Panel.
- **Modo Seguro Anti-Cheat** (Vanguard, FACEIT, Easy Anti-Cheat, BattlEye): oculta y bloquea ajustes que tocan HVCI, VBS, mitigaciones de CPU, TPM, DEP, CFG o test-signing, y pide confirmación extra en los demás cuando se detecta un anti-cheat.
- **Extractor de Snapshot**: captura el estado de Windows, ejecuta otra herramienta y compara. Tosco muestra lo que realmente cambió, filtra el ruido, señala placebos conocidos y exporta las claves válidas como nuevos ajustes.
- **Game Booster**: al detectar el juego, sube la prioridad, ajusta la afinidad, limpia la Standby List y revierte todo al cerrar el juego. Nunca toca procesos de anti-cheat. Opcional: mantiene el timer de Windows en 0,5 ms solo mientras el juego está abierto (sin tarea programada y sin instalar nada; la ganancia real varía según la versión de Windows y la CPU, y en Windows 11 reciente suele ser pequeña).
- **Recordatorio de reinicio**: en el Dashboard y antes de activar el Game Booster, Tosco avisa cuando el PC lleva más de 7 días encendido. Reiniciar es una de las causas reales de la mejora percibida tras "optimizar".
- **Limpieza de cachés**: temporales, cachés de shaders de NVIDIA, AMD e Intel (marcadas por defecto) y, opcional y desmarcada, la caché de fuentes de Windows (Tosco detiene el servicio FontCache, limpia y lo reinicia; si no se detiene, el elemento se omite). Borrar shaders puede causar un stutter único en el primer inicio de los juegos.
- **Perfiles**: Competitivo Máximo, Equilibrado (Anti-Cheat Safe), **Solo lo que tiene ganancia** (solo ganancia comprobada y marginales seguros, sin placebo, sin riesgo de seguridad, anti-cheat safe) y Estándar de Windows (revertir todo); los perfiles de rendimiento no aplican placebos.
- **Driver NVIDIA (perfil global)**: 5 ajustes leídos y escritos mediante la API del propio driver instalado (`nvapi64.dll`, el mismo perfil global del Panel de control de NVIDIA): energía en máximo rendimiento, VSync desactivado, cuadros prerenderizados = 1, frecuencia de actualización máxima y caché de shaders sin límite. No se descarga ni se incluye nada; el valor original (o "sin override") va a la copia de seguridad antes de escribir y la reversión devuelve exactamente eso. La ganancia es de consistencia y latencia, no de FPS medio. Sin GPU NVIDIA o sin `nvapi64.dll`, la sección queda desactivada con el motivo. Detalles e IDs en [docs/NVIDIA_DRS.md](docs/NVIDIA_DRS.md).
- **Línea de comandos** para automatización (`--apply`, `--revert-all`, `--list-profiles`).
- **Multilingüe**: portugués (Brasil), inglés y español, con cambio inmediato.
- **Nada se aplica sin tu clic.** Al cerrar la ventana el proceso termina por completo; no hay servicio residente.

## Diagnóstico y Medición antes/después

- **Diagnóstico del sistema** (solo lectura): plan de energía, Modo Juego, Game DVR, MPO, HAGS, aceleración del mouse, resolución del timer, VBS/HVCI, uptime, RAM, procesos que más consumen (solo nombres), programas de inicio, servicios, antigüedad del driver de video, espacio en disco y temperatura/reloj cuando están disponibles sin driver. Cada hallazgo trae estado (ok, atención, problema), explicación y la acción sugerida ligada a un ajuste del catálogo, indicando si es ganancia comprobada, marginal o placebo. El placebo nunca se recomienda como ganancia; si el ajuste ya está aplicado o no ayuda en tu hardware, el diagnóstico lo dice.
- **Prueba rápida de latencia** (unos 10 s, solo lectura): jitter del planificador (Sleep 1 ms: media, p95, p99, máximo), resolución efectiva del timer, latencia de llamada al sistema, variación del tiempo de CPU y copia de memoria para detectar throttling. Cada medición se guarda localmente (fecha y etiqueta antes/después, sin datos personales) y dos mediciones se pueden comparar con diferencia, porcentaje y margen de error; la variación dentro del ruido aparece como "dentro del margen de error". Flujo guiado: medir antes, aplicar, medir después, ver el informe (repite 3 veces para más confianza).
- **Esto NO mide FPS ni frametime.** Para FPS usa CapFrameX o PresentMon.
- **Exportar informe**: HTML autocontenido y/o Markdown (en 3 idiomas), sin usuario, nombre del equipo, serial ni rutas personales.
- Línea de comandos: `ToscoOptmZDebloatW11.exe --diagnose` y `ToscoOptmZDebloatW11.exe --measure [--label antes|despues] [--no-save]`.

## Novedades de la v1.4.1

- **Nuevo icono e identidad**: un medidor con visto (medido y comprobado), en cian y verde lima, legible de 16 a 256 px. La interfaz sigue la nueva paleta.
- **Eslogan** en 3 idiomas: "optimizador transparente para Windows gamer: solo aplica lo que la medición comprueba".
- **Pantalla Acerca de**: versión, propósito, tecnologías usadas, inspiraciones (Win11Debloat, winutil, Atlas), licencia y aviso de uso.
- El título de la ventana sigue el idioma elegido.

## Novedades de la v1.4.0

- **Pestaña Apps**: detecta (con `Get-AppxPackage`) y quita las apps preinstaladas de Windows solo para tu usuario. Tres grupos (Seguras, Opcionales, No recomendadas), casilla por app, apps esenciales protegidas (Store, runtimes, Xbox Identity, interfaz del sistema, Seguridad de Windows) y lista de lo que Tosco quitó, con **Reinstalar** y **Abrir en la Store**. La eliminación es **solo parcialmente reversible** (los datos de la app pueden perderse) y la interfaz lo avisa antes de confirmar.
- **Privacidad e IA** (19 ajustes) e **Interfaz e Inicio** (16 ajustes): anuncios y sugerencias, búsqueda en la nube, Copilot/Edge/Paint/Bloc de notas, Explorador, menú Inicio y barra de tareas. Se clasifican como `placebo` para el rendimiento a propósito: el valor es privacidad y comodidad, no FPS. Los que tocan el Explorador avisan que piden reiniciarlo o cerrar sesión.
- **Previsualizar (dry-run)**: antes de aplicar o revertir, ve valor actual -> valor objetivo de cada elemento, sin escribir nada.
- **Exportar e importar perfil** en JSON: lleva tu selección a otro PC (los ids desconocidos o incompatibles se omiten).
- **Interfaz nueva**: iconos SVG, tema oscuro y claro, búsqueda global (Ctrl+K), filtros (categoría, clasificación, riesgo, anti-cheat, aplicado o no), panel lateral de detalles (qué hace, qué NO hace, ganancia real, cuándo usar, cómo revertir), barra de resumen de la selección y tour de primera ejecución.
- **3 idiomas** (Português, English, Español) con selector visible; todo el catálogo y la interfaz están traducidos.
- Total: **154 ajustes** (3 `ganho_comprovado`, 62 `marginal`, 86 `placebo`, 3 `risco_seguranca`) en 8 categorías: debloat 41, GPU 23, privacidad 19, interfaz 16, CPU 15, red 15, kernel 13, periféricos 12.

## Capturas

| | |
|---|---|
| ![Catálogo con insignias de clasificación](docs/screenshots/catalog.png) **Catálogo con insignias de clasificación** | ![Filtro por clasificación: placebos](docs/screenshots/filter.en.png) **Filtro por clasificación** |
| ![Tarjeta expandida: qué hace, qué no hace, ganancia real](docs/screenshots/card.en.png) **Tarjeta: qué hace / qué NO hace / ganancia real** | ![Limpieza de cachés temporales](docs/screenshots/cache.png) **Limpieza de cachés con tamaños medidos** |
| ![Extractor de snapshot](docs/screenshots/extractor.en.png) **Extractor de Snapshot** | ![Perfiles listos](docs/screenshots/profiles.png) **Perfiles listos y reversión total** |

| | |
|---|---|
| ![Pestaña Apps](docs/screenshots/apps.es.png) **Apps: eliminación con grupos y protección** | ![Panel de detalles](docs/screenshots/detail.png) **Panel de detalles del ajuste** |
| ![Diagnóstico del sistema](docs/screenshots/analise.png) **Diagnóstico** | ![Medición antes/después](docs/screenshots/medicao.png) **Medición antes/después** |
| ![Tema claro con barra de selección](docs/screenshots/light.png) **Tema claro y barra de selección** | ![Dashboard en español](docs/screenshots/dashboard.es.png) **Español** |
| ![Pantalla Acerca de](docs/screenshots/about.es.png) **Acerca de: propósito, qué usa y referencias** | ![Dashboard en portugués](docs/screenshots/dashboard.png) **Portugués** |

## Instalación

1. Abre la pestaña [**Releases**](https://github.com/otosco/ToscoOptmZDebloatW11/releases/latest) y descarga `ToscoOptmZDebloatW11.exe` (versión v1.4.1).
2. Comprueba el hash (opcional, recomendado):
   ```
   certutil -hashfile ToscoOptmZDebloatW11.exe SHA256
   ```
   SHA256 de v1.4.1: `404e17c7b629f78506fde368b7f7fb821b3fc55b67ba2ed45c52ff5ff7ee159c`
3. Haz clic derecho en `ToscoOptmZDebloatW11.exe` y elige **Ejecutar como administrador**. El manifiesto ya solicita privilegios de administrador.
4. Windows puede mostrar el aviso de **SmartScreen** ("Windows protegió su PC"): el ejecutable **no está firmado digitalmente** (un certificado de firma es de pago) y es un archivo nuevo, sin reputación. Si confías en el origen y comprobaste el hash, usa "Más información" y "Ejecutar de todas formas". Si prefieres no hacerlo, compílalo tú mismo (abajo).

Requisitos: Windows 10/11 x64 con el runtime WebView2 (incluido en Windows 11 y en la mayoría de Windows 10). No hace falta instalar .NET: el ejecutable es autocontenido.

## Por qué otras herramientas son poco interesantes (o llenas de placebo)

No se trata de ningún producto en particular ni se hace un juicio de seguridad sobre nadie; son patrones del género que puedes verificar por tu cuenta. Los datos de nuestro análisis están en [docs/ANALISE_CONCORRENTES.md](docs/ANALISE_CONCORRENTES.md) (portugués).

1. **Conteo inflado.** Cada valor del Registro o variación cuenta como un "ajuste", así que "+1000 ajustes" se convierte en unas pocas decenas de cambios distintos con efecto medible. En nuestro análisis, el manifiesto de EXM Tweaks lista 695 elementos, de los cuales unos 215 a 230 son ajustes distintos tras quitar duplicados y alias; el resto son elementos de BIOS, correcciones, limpiezas y enlaces.
2. **Placebos heredados de Windows XP/7 que aún se venden.** Nagle/`TcpNoDelay`, `NetworkThrottlingIndex`, `IRQ8Priority`, `IoPageLockLimit` y similares no tienen ganancia medida en juegos actuales (los juegos en línea usan UDP; el Windows moderno gestiona esto solo). El Atlas actual, por ejemplo, ya no aplica varios de ellos.
3. **La ganancia real se concentra en pocos elementos.** En nuestro catálogo de 154 ajustes: 3 `ganho_comprovado`, 62 `marginal`, 86 `placebo`, 3 `risco_seguranca`. Una herramienta honesta lo diría; la nuestra lo dice.
4. **Opacidad.** En algunas herramientas del género, los scripts se descargan de un servidor, sin diff de lo que se aplicará, sin reversión fiable y, a veces, con telemetría o anuncios. En Tosco todo es local, visible en la tarjeta ("Detalle técnico") y reversible.
5. **Ajustes que rompen el anti-cheat vendidos como "boost".** Desactivar VBS/HVCI y las mitigaciones del kernel puede entrar en conflicto con anti-cheats que las exigen activadas (el juego puede negarse a abrir), a cambio de una ganancia dudosa. Aquí se marcan como `risco_seguranca` y el Modo Seguro Anti-Cheat los oculta.

### Proyectos abiertos que vale la pena conocer

Los usamos como referencia de investigación (solo hechos: clave, valor, efecto; no se copió código ni texto): [winutil](https://github.com/ChrisTitusTech/winutil), [Atlas](https://github.com/Atlas-OS/Atlas) y Exoptimizer. Gracias a sus autores por el trabajo abierto.

## Inspiraciones

Parte de las ideas de la v1.4.0 (eliminación de apps preinstaladas, ajustes de privacidad/IA y de interfaz, exportar e importar configuración) se inspiró en las funciones descritas públicamente por [Win11Debloat](https://github.com/Raphire/Win11Debloat) (MIT). Solo leímos la descripción pública; no se ejecutó ningún script ni se copió código o texto. Todo se reimplementó desde cero sobre el motor declarativo de Tosco, con copia de seguridad, reversión y clasificación honesta. Gracias al autor.

## Cómo compilar

Requisitos: Windows 10/11, [SDK de .NET 8](https://dotnet.microsoft.com/download/dotnet/8.0).

```
dotnet build -v q --nologo
dotnet test  -v q --nologo
dotnet publish src/Tosco.App/Tosco.App.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```

El ejecutable queda en `publish/ToscoOptmZDebloatW11.exe`. Las pruebas usan un runner falso para `bcdedit`/`powercfg` y claves temporales en `HKCU\Software\ToscoOptimizerTest_{guid}`, eliminadas al final.

Estructura: `src/Tosco.Core` (motor, catálogo, copia de seguridad, perfiles, diagnóstico), `src/Tosco.App` (WinForms + WebView2, SPA en `wwwroot`), `tests/Tosco.Tests`. La especificación está en [SPEC_TOSCO.md](SPEC_TOSCO.md) (portugués).

Para regenerar las capturas (requiere Node y Microsoft Edge): `node docs/screenshots/serve-and-shoot.mjs`.

## Cómo contribuir

Consulta [CONTRIBUTING.md](CONTRIBUTING.md). En resumen: abre un issue describiendo el ajuste, la clave exacta y la fuente (documentación del fabricante o medición reproducible); todo ajuste nuevo necesita `o_que_faz`, `o_que_nao_faz`, `ganho_real`, `quando_usar`, una `classificacao` justificada y reversión.

## Documentación técnica

### Clasificación de la ganancia

| Valor | Significado |
|---|---|
| `ganho_comprovado` | Efecto confirmado por documentación del fabricante o medición reproducible, en el escenario descrito. Raro a propósito. |
| `marginal` | Mejora real, pero pequeña o condicional. |
| `placebo` | No mejora el rendimiento en juegos de forma medible; el beneficio, si lo hay, es privacidad, limpieza o comodidad. |
| `risco_seguranca` | Reduce una protección del sistema (HVCI, VBS, mitigaciones de CPU) a cambio de una posible ganancia; exige riesgo `avancado` y no es seguro para anti-cheat. |

El validador del catálogo rechaza clasificaciones incoherentes (por ejemplo, un `placebo` no puede prometer más de +1% de FPS medio).

### Línea de comandos

```
ToscoOptmZDebloatW11.exe --list-profiles
ToscoOptmZDebloatW11.exe --apply competitivo_maximo
ToscoOptmZDebloatW11.exe --apply mi_perfil.json --silent
ToscoOptmZDebloatW11.exe --revert-all
ToscoOptmZDebloatW11.exe --help
```

`--lang pt|en|es` fuerza el idioma. Códigos de salida: `0` éxito; `1` errores al aplicar/revertir; `2` argumentos, perfil o ids no válidos. Registro en `%APPDATA%\ToscoOptimizer\cli.log`.

### Ajustes personalizados y archivos de datos

| Ruta | Contenido |
|---|---|
| `%APPDATA%\ToscoOptimizer\backups\factory_backup.json` | Valores originales capturados en el primer cambio (escritura atómica, nunca sobrescrito) |
| `%APPDATA%\ToscoOptimizer\custom_tweaks.json` | Ajustes exportados por el Extractor o escritos a mano (mismo esquema que `tweaks.json`) |
| `%APPDATA%\ToscoOptimizer\cli.log` | Registro del modo CLI |

### Guía de BIOS y referencia de BIOS (PDF)

La sección **Guía de BIOS** es de **solo lectura**: Tosco nunca escribe en la BIOS/UEFI, no usa SCEWIN ni instala drivers. Muestra lo que Windows puede ver y qué revisar en la BIOS:

- **XMP/EXPO/DOCP**: compara la velocidad configurada con la nominal de los módulos y dice "probablemente activo", "probablemente desactivado" o "no se pudo determinar" (Windows no siempre distingue un perfil JEDEC de un XMP).
- **Resizable BAR**: lee la ventana BAR1 frente a la VRAM en GPUs NVIDIA (con `nvidia-smi -q`, solo lectura); en otras GPUs indica que Windows no puede detectarlo y dónde revisarlo.
- Versión/fecha/fabricante de la BIOS y modelo de la placa (sin número de serie), UEFI vs Legacy, Secure Boot, TPM, virtualización, CPU y GPU.

La **referencia de BIOS** tiene 251 opciones (qué hacen, qué no hacen, ganancia honesta en juegos, riesgo, valor recomendado y por defecto), escritas por el proyecto, en PDF en tres idiomas (`docs/bios/BIOS_Reference.pt-BR.pdf`, `.en.pdf`, `.es.pdf`) y también con búsqueda dentro de la sección. El botón **Abrir referencia de BIOS (PDF)** extrae el PDF del idioma actual a `%TEMP%\ToscoOptimizer\bios` y lo abre en el visor predeterminado (con alternativa en Edge y, si nada abre, muestra la ruta). Para regenerar: `node tools/bios/build_bios.js` (usa Edge headless).

### Límites honestos

Los ajustes de latencia mejoran sobre todo el 1% Low y el retardo de entrada en escenarios concretos; ninguno sustituye al hardware, a los controladores actualizados ni a una buena ruta de red.

## Aviso

**Úsalo bajo tu propio riesgo.** Este software modifica la configuración de Windows (Registro, servicios, BCD, plan de energía). **Crea un punto de restauración** antes de aplicar ajustes (hay un botón para ello en la cabecera). Nada se aplica sin tu clic y todo ajuste tiene reversión, pero no hay garantía de ningún tipo. Los ajustes clasificados como `risco_seguranca` reducen protecciones del sistema. No está afiliado a Microsoft, NVIDIA, AMD, Riot Games, FACEIT ni a ninguna otra empresa mencionada; las marcas pertenecen a sus dueños.

## Licencia

[MIT](LICENSE).
