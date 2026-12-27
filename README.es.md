<p align="center">
  <a href="README.md">English</a> | <a href="README.ru.md">Русский</a> | <b>Español</b> | <a href="README.pt-BR.md">Português (Brasil)</a>
</p>

# TempTray

Widget ligero y nativo de temperatura de **CPU** y **GPU** para la barra de tareas de **Windows 10 / 11**, con estilo Fluent Design.

<p align="center">
  <img src="docs/demo.gif" alt="TempTray demo" width="480" />
</p>

![TempTray en la barra de tareas (dos filas)](docs/widget_stacked.png)

![TempTray en la barra de tareas (una fila)](docs/widget_horizontal.png)

![TempTray en la barra de tareas (dos filas con iconos)](docs/widget_stacked_nolabels.png)

![Panel de detalles de TempTray](docs/popup_en.png)

<p align="center">
  <img src="docs/color_dialog.png" alt="Selector de color y fondo de TempTray" width="320" />
</p>

## Características

- **Sensores de hardware reales** (sin lecturas ACPI falsas):
  - **Intel Core:** temperatura del paquete y de cada núcleo mediante **PawnIO** + `IntelMSR.bin` integrado (Intel DTS), además de uso, consumo (RAPL, W) y frecuencia.
  - **AMD Ryzen (Zen 1–5, Family 17h–1Ah):** temperatura `Tdie` (con ajuste `Tctl` correcto) y chiplets `CCD` mediante **PawnIO** + `AMDFamily17.bin` integrado, además de uso, consumo y frecuencia.
  - **AMD anteriores (FX / Phenom / Athlon / serie A, Family 10h–16h):** mediante **PawnIO** + `AMDFamily10.bin` integrado.
  - **NVIDIA:** mediante `nvml.dll` — temperatura, uso, VRAM, potencia (con respaldo `% TDP` vía NVAPI o auto-ocultación limpia en tarjetas como GTX 1050 Ti), ventilador y frecuencia.
  - **AMD Radeon (RX 400–9000, Vega, R9, HD 7000, APU):** mediante `atiadlxx.dll` (ADL2 PMLog + Overdrive5).
  - **Intel Arc / Iris Xe / UHD:** mediante `ControlLib.dll` (Intel IGCL).
  - En equipos con dos GPU (integrada + dedicada), selecciona automáticamente la GPU dedicada.
- **3 diseños de widget** (cambiables con clic izquierdo o derecho):
  - *Dos filas* — con etiquetas (`CPU`/`GPU`) o con iconos de CPU y GPU estilo RTX cuando se ocultan las etiquetas.
  - *Una fila* — iconos vectoriales con o sin etiquetas.
  - *Compacto (Mini)* — solo barras de color y temperaturas.
- **Comportamiento inteligente:**
  - Se alinea a la izquierda de la flecha de la bandeja del sistema (`^`), se acopla sincronizadamente junto a **CodexTray** (espacio exacto de `4 px`, sin solapamientos) y se adapta a cambios de tema (oscuro/claro), escala DPI y reinicios de `explorer.exe`.
  - Información emergente redondeada al pasar el cursor (`TempTray`, CPU, GPU) al estilo de CodexTray.
  - Cálculo dinámico de ancho: nunca se recorta, ni siquiera a `100°`.
  - Ocultación y retorno instantáneos (`0 ms`) en juegos y vídeos a pantalla completa (YouTube en Firefox/Chrome, tecla `Win` / menú Inicio, comprobación física de la barra de tareas y `DWMWA_TRANSITIONS_FORCEDISABLED` sin parpadeos).
  - Fondo personalizable con selector de color Fluent (clic derecho → *Background*: transparente, sutil, oscuro, claro o `#HEX` propio + opacidad + borde).
  - Panel desplegable (clic izquierdo) con doble gráfico en vivo (Temperatura °C + Uso %), mín./máx., núcleos / CCD, detección de PawnIO roto con botón de instalación en la tarjeta de CPU, controles segmentados, fuente `Display` nítida (`Ideal` en *Autostart*) y botón compacto `↑ Update` cuando hay una nueva versión en GitHub.
  - Menú contextual (clic derecho) que se cierra al instante al hacer clic fuera, `Alt+Tab` o `Esc`.
  - **Inicio automático sin aviso de UAC**, sincronizado en ambos sentidos con el **Administrador de tareas → Aplicaciones de arranque**.
- **Idiomas de la aplicación:** **English** y **Русский** (detección automática según Windows; se cambia desde clic derecho → *Language*).
- **Un solo archivo:** ~289 KB `.exe`, funciona con `.NET Framework 4.8` incluido en Windows.

## Requisitos

- Windows 10 / 11 (64 bits)
- **CPU Intel o AMD** + controlador [PawnIO](https://pawnio.eu/)
- **GPU NVIDIA, AMD Radeon o Intel Arc / Iris Xe / UHD** (usa el controlador oficial del fabricante)

## Instalación (1 archivo)

1. Descarga **`TempTray.exe`** desde [Releases](https://github.com/MagInIimo/TempTray/releases/latest) (novedades en [`CHANGELOG.md`](CHANGELOG.md)).
2. Ejecuta **`TempTray.exe`**, acepta el aviso de **UAC** y pulsa **Install**.
   - Se instala en `C:\Program Files\TempTray\`.
   - Crea acceso directo en el **menú Inicio** y entrada en **Configuración → Aplicaciones**.
   - Configura el inicio automático y, si hace falta, instala **PawnIO**.
3. Listo: puedes borrar el archivo descargado de `Descargas`.

## Aviso de Windows Defender / SmartScreen

Al ser una aplicación gratuita de código abierto sin certificado comercial Authenticode que usa el controlador **PawnIO** con permisos de administrador, Defender puede mostrar un falso positivo. Todo el código está abierto en [`src/`](src/) y las compilaciones se generan en [GitHub Actions](.github/workflows/build.yml) con suma `SHA-256`.

## Desinstalación

Desde **Configuración de Windows → Aplicaciones → TempTray** o **Panel de control → Programas y características → TempTray** (también `Uninstall.ps1`).

## Compilar desde el código fuente

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

## Apoyar el proyecto

Si **TempTray** te resulta útil, puedes apoyar el desarrollo en la [página de donaciones (`DONATE.md`)](DONATE.md) o con el botón **♥ Sponsor** en la parte superior del repositorio:

<details>
<summary><b>Ver direcciones de billeteras (BTC, ETH, GRAM/TON, SOL, TRC-20)</b></summary>

### Bitcoin (BTC)
```text
bc1qmgm8kumzesyp3uvzs00x2l7dkx37gxncxg6aeq
```
```text
bc1quz3akscxttvq22u3kg60hqcq4d6up99j3r2s2j
```

### Ethereum (ETH)
```text
0xD944B27A340786b107B3190E6A5C6232fE4fdF1D
```
```text
0xfE0A8163Eb49a7d173b3C9C5bC46e28B3A95aF58
```

### GRAM (TON)
```text
UQDz4pObm1jmI5KPgOYDckno1jt5KH4X50wHNiEKCtPIB8iW
```
```text
UQDTC2KAZc65Nm2P_50RQ7AYHvhWAYZ6tjaFlkzUyJ0YIFW-
```
```text
UQCGVX9IpbBsunHZoy0jlcliB4MZd9_8XCiLGa70vJIsxxRk
```

### Solana (SOL)
```text
7ng6DzVquxZdhx4zDfDAM17EwQbH6FEYV8YopbLHUuEz
```
```text
CZvKBoecfKfULZP3Bi7s8B7hdTtxUyQ77qWkBhhJJhHh
```

### Tron (TRC-20)
```text
TDuMsoWon25xuW3RCWiJfFkGNfSap4nHaZ
```
```text
TTcnfCQeyjVe27YAEVwDWAVAtaYjSAssbw
```

</details>

*(También disponible dentro de la app: clic izquierdo → botón **♥** o clic derecho → **Support project**. ¿Encontraste un error? [Abre un Issue](https://github.com/MagInIimo/TempTray/issues).)*

## Proyectos relacionados

- **[CodexTray](https://github.com/MagInIimo/CodexTray)** — monitor de límites y continuación automática para OpenAI Codex Desktop en la barra de tareas de Windows 10/11.

## Licencia y créditos

- Código de **TempTray**: [Licencia MIT](LICENSE).
- Política de firma y privacidad: [`CODE_SIGNING_POLICY.md`](CODE_SIGNING_POLICY.md).
- Los módulos integrados `IntelMSR.bin`, `AMDFamily17.bin` y `AMDFamily10.bin` son de **namazso** ([PawnIO.Modules](https://github.com/namazso/PawnIO.Modules)), bajo licencia **LGPL-2.1** (ver [`assets/COPYING`](assets/COPYING)).
