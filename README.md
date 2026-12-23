# TempTray

Лёгкий нативный виджет температуры **CPU** и **GPU** для панели задач **Windows 10 / 11** в стиле Fluent Design.

![TempTray в панели задач (две строки)](docs/widget_stacked.png)

![TempTray в панели задач (в одну строку)](docs/widget_horizontal.png)

![Панель подробностей TempTray](docs/popup_dark.png)

## Возможности

- **Точные аппаратные датчики** (без «фейковых» ACPI-значений):
  - **Процессоры Intel Core:** температура `Package` и каждого физического ядра через **PawnIO** + встроенный `IntelMSR.bin` (Intel DTS), плюс загрузка, мощность (RAPL, Вт) и частота.
  - **Процессоры AMD Ryzen (Zen 1–5):** температура `Tdie` (с корректным `Tctl`-офсетом) и чиплетов `CCD` через **PawnIO** + встроенный `AMDFamily17.bin` (SMN/MSR), плюс загрузка, мощность (RAPL, Вт) и частота.
  - **Старые процессоры AMD (FX / Phenom / Athlon / A-series, Family 10h–16h):** через **PawnIO** + встроенный `AMDFamily10.bin`.
  - **Видеокарты NVIDIA:** напрямую через `nvml.dll` — температура, загрузка, VRAM, мощность, обороты кулера и частота GPU.
  - **Видеокарты AMD Radeon (RX 400–9000, Vega, R9, HD 7000, APU):** напрямую через `atiadlxx.dll` (ADL2 PMLog + fallback Overdrive5).
  - **Видеокарты Intel Arc / Iris Xe / UHD:** напрямую через `ControlLib.dll` (Intel IGCL).
  - На системах с двумя GPU (iGPU + дискретная) автоматически выбирается дискретная видеокарта.
- **3 режима отображения** (переключаются по ЛКМ или ПКМ):
  - *Две строки* — компактная капсула высотой со штатные часы Windows 11.
  - *В одну строку* — векторные иконки CPU и GPU рядом (с подписями или без).
  - *Компактный* — только цветовые индикаторы и градусы.
- **Умное поведение:**
  - Автоматически прижимается к левому краю системного трея (`^`) и подстраивается при появлении/исчезновении значков, смене темы Windows (тёмная/светлая), масштаба DPI и перезапуске `explorer.exe`.
  - Динамический расчёт ширины — ничего не обрезается ни в одном режиме (даже при `100°` и скрытых подписях).
  - Автоматически скрывается в полноэкранных играх и видео.
  - Всплывающая карточка по **ЛКМ** с графиками (sparkline), мин/макс за сессию, температурами всех ядер и быстрыми настройками.
  - Тёмное контекстное меню по **ПКМ**, мгновенно закрывается при клике мимо, `Alt+Tab` или `Esc`.
  - **Автозапуск без окна UAC** через Планировщик заданий (`RunLevel: Highest`), чтобы сразу получать реальную температуру CPU при входе в систему.
- **Миниатюрный размер:** ~175 КБ один `.exe`, работает на встроенном в Windows `.NET Framework 4.8`, без сторонних SDK и NuGet-пакетов.

## Требования

- Windows 10 / 11 (64-bit)
- **Любой современный процессор Intel или AMD** + драйвер [PawnIO](https://pawnio.eu/) (установщик предложит поставить его через `winget` или официальный релиз)
- **Видеокарта NVIDIA, AMD Radeon или Intel Arc / Iris Xe / UHD** (работает через стандартный драйвер видеокарты)

## Установка (1 файл)

1. Скачайте **`TempTray.exe`** из раздела [Releases](https://github.com/MagInIimo/TempTray/releases/latest).
2. Запустите **`TempTray.exe`**, подтвердите окно **UAC** и нажмите **«Установить»** (программа установится в `C:\Program Files\TempTray\`, добавит ярлык в меню **«Пуск»** и запись в **«Установленные приложения»**, настроит автозапуск и при необходимости официальный драйвер **PawnIO**).
3. Готово — файл из **«Загрузок»** можно смело удалить, виджет останется в системе и будет запускаться сам.

## Если Windows Defender / SmartScreen предупредил

Сборка бесплатная и не подписана дорогим коммерческим сертификатом (Authenticode), а при установке программа добавляет задачу автозапуска с правами администратора и работает с драйвером чтения температур **PawnIO** — поэтому Защитник Windows иногда выдаёт ложное срабатывание *«Подозрительное поведение»*.

Как убедиться в безопасности:
- Весь исходный код полностью открыт в папке [`src/`](src/).
- Можно сверить контрольную сумму `SHA-256` из релиза.
- Можно собрать **`TempTray.exe`** самостоятельно одной командой из исходников (см. ниже).
- Если доверяете файлу — в *Безопасность Windows → Защита от вирусов и угроз → Журнал защиты* можно восстановить его из карантина или добавить `C:\Program Files\TempTray` в исключения.

## Удаление

Нажмите **ПКМ по виджету → «Удалить TempTray…»**, либо через **Параметры Windows → Приложения → Установленные приложения → TempTray** (или `Uninstall.ps1`).

## Сборка из исходников

Нужен только встроенный в Windows `csc.exe` (`.NET Framework 4.x`, 64-bit):

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

Готовый `TempTray.exe` появится в папке `dist\`.

## Настройки

Сохраняются в `%APPDATA%\TempTray\config.json` (вид, интервал `1/2/5 с`, отступ от трея, скрытие в fullscreen, подписи `CPU/GPU`, капсула, пороги цветов).

## Поддержать проект

Если **TempTray** оказался полезным — поддержать разработку можно на любой из кошельков:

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

*(Также доступно внутри самого виджета: ЛКМ → кнопка **♥** в заголовке карточки.)*

## Лицензия, подпись кода и благодарности

- Код **TempTray** — лицензия [MIT](LICENSE).
- Политика подписи кода и конфиденциальности: [`CODE_SIGNING_POLICY.md`](CODE_SIGNING_POLICY.md) (репозиторий подготовлен для SignPath Foundation; сборка воспроизводится в [GitHub Actions](.github/workflows/build.yml)).
- Включённый модуль [`assets/IntelMSR.bin`](assets/IntelMSR.bin) создан **namazso** в рамках проекта [PawnIO.Modules](https://github.com/namazso/PawnIO.Modules) и распространяется по лицензии **LGPL-2.1** (текст в [`assets/COPYING`](assets/COPYING)).
