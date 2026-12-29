<p align="center">
  <a href="README.md">English</a> | <b>Русский</b> | <a href="README.es.md">Español</a> | <a href="README.pt-BR.md">Português (Brasil)</a>
</p>

<h1 align="center">TempTray</h1>
<p align="center"><b>Температуры компьютера всегда на виду.</b></p>
<p align="center"><b>v2.0.5</b> · Windows 10 / 11 (x64) · 7 languages · MIT</p>
<p align="center"><a href="https://github.com/MagInIimo/TempTray/releases/tag/v2.0.5"><b>Скачать релиз</b></a> · <a href="CHANGELOG.md">Changelog</a></p>

Лёгкий нативный виджет температуры **CPU** и **GPU** для панели задач **Windows 10 / 11** в стиле Fluent Design.

<p align="center">
  <img src="docs/popup_dark.png" alt="Overview" width="350" />
  <img src="docs/popup_graphs_ru.png" alt="Graphs" width="350" />
</p>
<p align="center"><sub>Обзор и графики — демонстрационные данные</sub></p>

![TempTray в панели задач (две строки)](docs/widget_stacked.png)

![TempTray в панели задач (в одну строку)](docs/widget_horizontal.png)

![TempTray в панели задач (две строки с иконками)](docs/widget_stacked_nolabels.png)


<p align="center">
  <img src="docs/color_dialog.png" alt="Настройка цвета и прозрачности фона TempTray" width="320" />
</p>

<p align="center"><img src="docs/support_dialog.png" alt="Окно поддержки" width="430" /></p>

## Возможности

- **Точные аппаратные датчики** (без «фейковых» ACPI-значений):
  - **Процессоры Intel Core:** температура `Package` и каждого физического ядра через **PawnIO** + встроенный `IntelMSR.bin` (Intel DTS), плюс загрузка, мощность (RAPL, Вт) и частота.
  - **Процессоры AMD Ryzen (Zen 1–5, Family 17h–1Ah):** температура `Tdie` (с корректным `Tctl`-офсетом) и чиплетов `CCD` через **PawnIO** + встроенный `AMDFamily17.bin` (SMN/MSR), плюс загрузка, мощность (RAPL, Вт) и частота.
  - **Старые процессоры AMD (FX / Phenom / Athlon / A-series, Family 10h–16h):** через **PawnIO** + встроенный `AMDFamily10.bin`.
  - **Видеокарты NVIDIA:** напрямую через `nvml.dll` — температура, загрузка, VRAM, мощность (с fallback `% TDP` через NVAPI или скрытием пустых `— Вт` на картах вроде GTX 1050 Ti), обороты кулера и частота GPU.
  - **Видеокарты AMD Radeon (RX 400–9000, Vega, R9, HD 7000, APU):** напрямую через `atiadlxx.dll` (ADL2 PMLog + fallback Overdrive5).
  - **Видеокарты Intel Arc / Iris Xe / UHD:** напрямую через `ControlLib.dll` (Intel IGCL).
  - На системах с двумя GPU (iGPU + дискретная) автоматически выбирается дискретная видеокарта.
- **3 режима отображения** (переключаются по ЛКМ или ПКМ):
  - *Две строки* — с подписями (`CPU`/`GPU`) или с иконками CPU и RTX-видеокарты при скрытых подписях.
  - *В одну строку* — векторные иконки CPU и GPU рядом (с подписями или без).
  - *Компактный* — только цветные полоски и градусы.
- **Умное поведение:**
  - Автоматически прижимается к левому краю системного трея (`^`), синхронно стыкуется рядом с **CodexTray** (ровный зазор `4 px`, без наложений) и подстраивается при изменении трея, темы Windows, DPI и перезапуске `explorer.exe`.
  - Округлая всплывающая подсказка при наведении (`TempTray`, CPU, GPU) в стиле CodexTray.
  - Динамический расчёт ширины — ничего не обрезается даже при `100°`.
  - Мгновенное (`0 мс`) скрытие и возврат в полноэкранных играх и видео (Firefox/Chrome YouTube, кнопка `Win` / меню «Пуск», физическая проверка видимости панели задач и `DWMWA_TRANSITIONS_FORCEDISABLED` без анимационного дёрганья).
  - Настраиваемый фон и Fluent-выбор цвета капсулы (ПКМ → *Фон виджета*: прозрачный, полупрозрачный, тёмный, светлый или свой `#HEX` + прозрачность + рамка).
  - Панель подробностей по ЛКМ с двумя вкладками: «Обзор» — текущие показания, мин/макс и ядра/CCD; «Графики» — история температур и нагрузки. Недоступные данные не заменяются вымышленным нулём. Плавное изменение высоты, одинаковые кнопки «Фон», «Автозапуск» и «Выход».
  - Своя локальная картинка панели: ПКМ → «Картинка панели» → «Выбрать» / «Сбросить». PNG, JPEG и поддерживаемый статический WebP сохраняются локально. Проверка обновлений фоновая, запуск неподписанного обновления с правами администратора требует явного согласия.
  - Контекстное меню по **ПКМ**, мгновенно закрывается при клике мимо, `Alt+Tab` или `Esc`.
  - **Автозапуск без окна UAC** с двусторонней синхронизацией с **Диспетчером задач → Автозагрузка приложений**.
- **Семь языков:** русский, английский, украинский, испанский, бразильский португальский, немецкий и французский. ПКМ → Язык; автоматическое определение по Windows.
- **Компактный EXE:** .NET Framework 4.8 или новее. Для датчиков CPU может потребоваться официальный драйвер PawnIO.

## Требования

- Windows 10 / 11 (64-bit)
- **Любой современный процессор Intel или AMD** + драйвер [PawnIO](https://pawnio.eu/)
- **Видеокарта NVIDIA, AMD Radeon или Intel Arc / Iris Xe / UHD** (работает через штатный драйвер)

## Установка (1 файл)

1. Скачайте **`TempTray.exe`** из раздела [Releases](https://github.com/MagInIimo/TempTray/releases/latest) (что нового — в [`CHANGELOG.md`](CHANGELOG.md)).
2. Запустите **`TempTray.exe`**, подтвердите **UAC** и нажмите **«Установить»**.
   - Программа установится в `C:\Program Files\TempTray\`.
   - Добавит ярлык в меню **«Пуск»** и запись в **«Установленные приложения»**.
   - Настроит автозапуск и при необходимости предложит поставить драйвер **PawnIO**.
3. Готово — файл из **«Загрузок»** можно смело удалить.

## Если Windows Defender / SmartScreen предупредил

Сборка бесплатная и пока не подписана коммерческим сертификатом Authenticode, а для чтения датчиков использует драйвер **PawnIO** с правами администратора — поэтому Defender иногда выдаёт ложное срабатывание. Весь исходный код открыт в [`src/`](src/), воспроизводимая сборка работает в [GitHub Actions](.github/workflows/build.yml) с публикацией `SHA-256`.

## Удаление

Через **Параметры Windows → Приложения → Установленные приложения → TempTray** или **Панель управления → Программы и компоненты → TempTray** (также `Uninstall.ps1`).

## Сборка из исходников

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

## Поддержать проект

Если **TempTray** оказался полезным — поддержать разработку можно на [странице с кошельками (`DONATE.md`)](DONATE.md) или через кнопку **♥ Sponsor** в шапке репозитория:

<details>
<summary><b>Показать адреса кошельков (BTC, ETH, GRAM/TON, SOL, TRC-20)</b></summary>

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

*(Также доступно внутри самого виджета: ЛКМ → кнопка **♥** в заголовке карточки или ПКМ → **Поддержать проект**. Нашлась ошибка? [Напишите о ней в Issues](https://github.com/MagInIimo/TempTray/issues).)*

## Другие мои виджеты

- **[CodexTray](https://github.com/MagInIimo/CodexTray)** — лёгкий нативный виджет мониторинга лимитов и скрытого автопродолжения для OpenAI Codex Desktop (аккуратно встаёт рядом с TempTray!).

## Лицензия и благодарности

- Код **TempTray** — лицензия [MIT](LICENSE).
- Политика подписи кода и конфиденциальности: [`CODE_SIGNING_POLICY.md`](CODE_SIGNING_POLICY.md).
- Встроенные модули `IntelMSR.bin`, `AMDFamily17.bin` и `AMDFamily10.bin` созданы **namazso** ([PawnIO.Modules](https://github.com/namazso/PawnIO.Modules)), лицензия **LGPL-2.1** (см. [`assets/COPYING`](assets/COPYING)).
