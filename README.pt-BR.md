<p align="center">
  <a href="README.md">English</a> | <a href="README.ru.md">Русский</a> | <a href="README.es.md">Español</a> | <b>Português (Brasil)</b>
</p>

<h1 align="center">TempTray</h1>
<p align="center"><b>Mantenha seu hardware à vista.</b></p>
<p align="center"><b>v2.0.4</b> · Windows 10 / 11 (x64) · 7 languages · MIT</p>
<p align="center"><a href="https://github.com/MagInIimo/TempTray/releases/tag/v2.0.4"><b>Baixar a versão</b></a> · <a href="CHANGELOG.md">Changelog</a></p>

Widget leve e nativo de temperatura de **CPU** e **GPU** para a barra de tarefas do **Windows 10 / 11**, no estilo Fluent Design.

<p align="center">
  <img src="docs/popup_en.png" alt="Overview" width="350" />
  <img src="docs/popup_graphs_en.png" alt="Graphs" width="350" />
</p>
<p align="center"><sub>Visão geral e gráficos — dados de demonstração</sub></p>

![TempTray na barra de tarefas (duas linhas)](docs/widget_stacked.png)

![TempTray na barra de tarefas (uma linha)](docs/widget_horizontal.png)

![TempTray na barra de tarefas (duas linhas com ícones)](docs/widget_stacked_nolabels.png)


<p align="center">
  <img src="docs/color_dialog.png" alt="Seletor de cor e fundo do TempTray" width="320" />
</p>

<p align="center"><img src="docs/support_dialog_en.png" alt="Painel de apoio" width="430" /></p>

## Recursos

- **Sensores de hardware reais** (sem leituras ACPI falsas):
  - **Intel Core:** temperatura do pacote e de cada núcleo via **PawnIO** + `IntelMSR.bin` embutido (Intel DTS), além de uso, consumo (RAPL, W) e clock.
  - **AMD Ryzen (Zen 1–5, Family 17h–1Ah):** temperatura `Tdie` (com offset `Tctl` correto) e chiplets `CCD` via **PawnIO** + `AMDFamily17.bin` embutido, além de uso, consumo e clock.
  - **AMD antigos (FX / Phenom / Athlon / série A, Family 10h–16h):** via **PawnIO** + `AMDFamily10.bin` embutido.
  - **NVIDIA:** via `nvml.dll` — temperatura, uso, VRAM, potência (com fallback `% TDP` via NVAPI ou ocultação automática em placas como GTX 1050 Ti), ventoinha e clock.
  - **AMD Radeon (RX 400–9000, Vega, R9, HD 7000, APUs):** via `atiadlxx.dll` (ADL2 PMLog + Overdrive5).
  - **Intel Arc / Iris Xe / UHD:** via `ControlLib.dll` (Intel IGCL).
  - Em PCs com duas GPUs (integrada + dedicada), seleciona automaticamente a GPU dedicada.
- **3 layouts** (alterne com botão esquerdo ou direito):
  - *Duas linhas* — com rótulos (`CPU`/`GPU`) ou com ícones de CPU e GPU estilo RTX quando os rótulos estão ocultos.
  - *Uma linha* — ícones vetoriais com ou sem rótulos.
  - *Compacto (Mini)* — apenas barras coloridas e temperaturas.
- **Comportamento inteligente no Windows 11:**
  - Fica alinhado à esquerda da seta da bandeja do sistema (`^`), sincroniza o encaixe ao lado do **CodexTray** (espaço exato de `4 px`, sem sobreposição) e se ajusta a mudanças de tema (claro/escuro), escala DPI e reinício do `explorer.exe`.
  - Dica flutuante arredondada ao passar o mouse (`TempTray`, CPU, GPU) no estilo do CodexTray.
  - Largura calculada dinamicamente: nada é cortado, nem em `100°`.
  - Ocultação e retorno instantâneos (`0 ms`) em jogos e vídeos em tela cheia (YouTube no Firefox/Chrome, tecla `Win` / Menu Iniciar, verificação física da barra de tarefas e `DWMWA_TRANSITIONS_FORCEDISABLED` sem travadinhas).
  - Fundo personalizável com seletor de cor Fluent (clique direito → *Background*: transparente, sutil, escuro, claro ou `#HEX` próprio + opacidade + borda).
  - Painel de detalhes (clique esquerdo) com duas abas: Visão geral para valores atuais, mín./máx. e núcleos/CCD; Gráficos para temperatura e uso. Dados indisponíveis não são exibidos como zeros inventados. Redimensionamento suave e botões inferiores de tamanho igual.
  - Imagem local opcional: clique direito → Imagem do painel → Escolher / Redefinir. PNG, JPEG e WebP estático compatível são mantidos localmente. As atualizações são verificadas em segundo plano; executar uma atualização sem assinatura com privilégios requer autorização explícita.
  - Menu contextual (clique direito) que fecha instantaneamente ao clicar fora, `Alt+Tab` ou `Esc`.
  - **Inicialização automática sem prompt de UAC**, sincronizada nos dois sentidos com o **Gerenciador de Tarefas → Inicializar**.
- **Sete idiomas:** inglês, russo, ucraniano, espanhol, português brasileiro, alemão e francês. Clique direito → Idioma; detecção automática do Windows.
- **Executável compacto:** um `.exe` com .NET Framework 4.8 ou mais recente. Os sensores da CPU podem precisar do driver oficial PawnIO.

## Requisitos

- Windows 10 / 11 (64-bit)
- **CPU Intel ou AMD** + driver [PawnIO](https://pawnio.eu/)
- **GPU NVIDIA, AMD Radeon ou Intel Arc / Iris Xe / UHD** (usa o driver padrão do fabricante)

## Instalação (1 arquivo)

1. Baixe o **`TempTray.exe`** em [Releases](https://github.com/MagInIimo/TempTray/releases/latest) (novidades em [`CHANGELOG.md`](CHANGELOG.md)).
2. Execute o **`TempTray.exe`**, confirme o **UAC** e clique em **Install**.
   - Instala em `C:\Program Files\TempTray\`.
   - Cria atalho no **Menu Iniciar** e entrada em **Configurações → Aplicativos**.
   - Configura a inicialização automática e, se necessário, instala o driver oficial **PawnIO**.
3. Pronto — você pode apagar o arquivo da pasta `Downloads`.

## Aviso do Windows Defender / SmartScreen

Por ser gratuito, open-source e ainda sem certificado comercial Authenticode, usando o driver **PawnIO** com privilégios de administrador, o Defender pode exibir um falso positivo. Todo o código-fonte está aberto em [`src/`](src/) e as compilações rodam no [GitHub Actions](.github/workflows/build.yml) com hash `SHA-256`.

## Desinstalação

Em **Configurações do Windows → Aplicativos → TempTray** ou **Painel de Controle → Programas e Recursos → TempTray** (também `Uninstall.ps1`).

## Compilar do código-fonte

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

## Apoiar o projeto

Se o **TempTray** foi útil para você, apoie o desenvolvimento na [página de doações (`DONATE.md`)](DONATE.md) ou pelo botão **♥ Sponsor** no topo do repositório:

<details>
<summary><b>Mostrar endereços das carteiras (BTC, ETH, GRAM/TON, SOL, TRC-20)</b></summary>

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

*(Também disponível dentro do app: clique esquerdo → botão **♥** ou clique direito → **Support project**. Encontrou um bug? [Abra uma Issue](https://github.com/MagInIimo/TempTray/issues).)*

## Projetos relacionados

- **[CodexTray](https://github.com/MagInIimo/CodexTray)** — monitor de limites e continuação automática para OpenAI Codex Desktop na barra de tarefas do Windows 10/11.

## Licença e créditos

- Código-fonte do **TempTray**: [Licença MIT](LICENSE).
- Política de assinatura e privacidade: [`CODE_SIGNING_POLICY.md`](CODE_SIGNING_POLICY.md).
- Os módulos embutidos `IntelMSR.bin`, `AMDFamily17.bin` e `AMDFamily10.bin` são de **namazso** ([PawnIO.Modules](https://github.com/namazso/PawnIO.Modules)), sob licença **LGPL-2.1** (veja [`assets/COPYING`](assets/COPYING)).
