# Changelog

## 2.0.6 - 2027-01-01

- Keep sensor initialization, polling and min/max reset off the WPF UI thread; a busy driver no longer blocks the reset or the shutdown path.
- Coalesce sampling to the newest snapshot at background priority rather than replaying obsolete UI work under load.
- Limit frequent shell location notifications to one timed position refresh and avoid repainting unchanged settings controls. Preserve foreground settle, input-selector and fullscreen handling.

## 2.0.5 - 2026-12-29

- Center button text and icons without the previous one-DIP upward offset; button dimensions and existing hover actions remain unchanged.

## 2.0.4 - 2026-12-29

- Match CodexTray's saturated red Exit-button hover in light and dark themes, without changing other buttons or their actions.

## 2.0.3 — 2026-12-29

- Preserve widget visibility during the opening transition of the Windows input selector, including Explorer's top-level input switch surface followed by its dismissal overlay.

## 2.0.2 — 2026-12-29

- Recognize Explorer's transparent input-switch dismissal overlay even when another application remains foreground; preserve the widget during language selection while retaining fullscreen and auto-hide rules.

## 2.0.1 — 2026-12-29

- Keep the taskbar widget visible while opening the Windows input language selector, without revealing it over fullscreen apps.

## 2.0.0 — 2026-12-28

- Redesigned 408-DIP panel with aligned footer controls, an Overview tab for live CPU/GPU readings and a Graphs tab for meaningful temperature/load history. Anchored native resizing keeps the panel in place as content changes.
- Stabilized the first visible frame and scrollbar visibility: Overview opens without a transient scrollbar, while smaller work areas retain real scrolling.
- Optional locally stored custom panel picture, with a default icon and reset option. PNG, JPEG and supported static WebP inputs are bounded and normalized; the original picture is never distributed.
- Support dialog now shares CodexTray's heart, typography, wallet cards and copy controls; all existing TempTray donation addresses are unchanged.
- Seven UI languages: English, Russian, Ukrainian, Spanish, Brazilian Portuguese, German and French. The selected language is remembered.
- Improved sensor validity, availability, stale data and backend recovery handling. Unavailable readings are not represented as invented zero or max values.
- Periodic update checks with explicit user-controlled installation and verified release metadata. Unsigned elevated updates require explicit confirmation; driver installation remains a separate user action.
- Added offline fixture checks and visual/native geometry validation while retaining the existing CodexTray-compatible docking protocol.

## 1.0.8 — earlier local build (not a public release)
- Background update check now runs every **30 minutes** (previously hourly).
- True silent **in-place auto-update** instead of redirecting to GitHub: verifies PE header, product/company metadata, and newer `FileVersion`, preserves your autostart preference, updates `C:\Program Files\TempTray\`, cleans up the temp file, and restarts seamlessly (zero UAC prompt when installed & elevated).
- Clicking **`↑ Update`** also runs the in-place updater directly (shows `↓ …` while downloading).

## 1.0.7
- Live real-time pill background preview in **Widget background** dialog (switching presets, swatches, `#HEX`, opacity, or border updates the actual taskbar widget immediately; Cancel / `×` / `Esc` reverts).
- Added the 5 preset tabs (`Clear | Glass | Dark | Light | Custom`) inside the background dialog.
- Replaced footer left button with **`Фон` / `Style`** (matching CodexTray, crisp monochrome vector palette icon), moving the compact `↻` min/max reset button into the header.

## 1.0.6
- Applied softer `TextFormattingMode.Ideal` rendering to the **Autostart** button label (matching CodexTray), while keeping crisp `TextFormattingMode.Display` across the rest of the popup.

## 1.0.5
- Reverted cross-process `GWLP_HWNDPARENT` ownership (Windows 11 isolates `Shell_TrayWnd` in its own Z-band, which caused pills to appear over fullscreen Firefox video).
- Restored instant `0 ms` `SWP_HIDEWINDOW` hiding in fullscreen apps and games with clean `HWND_TOPMOST`.
- Removed the artificial `100 ms` fullscreen-exit delay: shows immediately (`0 ms`) once all 3 taskbar sample points hit `Shell_TrayWnd` above the foreground window.
- Added lightweight `EVENT_OBJECT_SHOW / HIDE / REORDER / LOCATIONCHANGE` hooks scoped strictly to `Shell_TrayWnd`'s thread.
- Added height filtering (`<= 60 px`) when posting `TempTray_DockUpdated_v1` to CodexTray.

## 1.0.4
- Tested native `GWLP_HWNDPARENT = Shell_TrayWnd` ownership with explorer-restart widget recreation (replaced by `1.0.5`).

## 1.0.3
- Added synchronized docking protocol with **CodexTray** (`TempTray_DockLeftPx`, `TempTray_DockTrayLeftPx`, `TempTray_DockUpdated_v1`) so widgets never overlap even when the tray shifts or on startup in fullscreen.
- Enabled `DWMWA_TRANSITIONS_FORCEDISABLED = 1` to eliminate hide/show animation wobble.
- Filtered `CLOAK/UNCLOAK` hooks strictly to Start/Search shell hosts and the tracked fullscreen window.
- Positioned initial startup HWND offscreen (`-32000, -32000`).

## 1.0.2
- Smoothed fullscreen video exit positioning to reduce jitter.

## 1.0.1
- Accelerated reaction to the `Win` key and Start Menu via `CLOAK/UNCLOAK` hooks and shell-host detection.

## 1.0.0
- Base release: single self-installing `.exe` (~289 KB) for Windows 10/11.
- Intel Core / AMD Ryzen / AMD Family 10h–16h CPU sensors via PawnIO; NVIDIA, AMD Radeon, and Intel Arc/Iris Xe/UHD GPU sensors (with NVAPI `% TDP` fallback and auto-hide on unsupported cards).
- 3 taskbar layouts, dynamic width, custom Fluent background & `#HEX` color picker, dual live sparklines (Temp °C + Load %), rounded hover tooltip matching CodexTray, PawnIO health check & repair button, `↑ Update` header badge, silent UAC-free autostart synced with Task Manager, English & Russian UI.

---

# Список изменений (по-русски)

## 1.0.8
- Фоновая перепроверка обновлений теперь выполняется каждые **30 минут** (раньше — раз в час).
- Полноценное **автообновление на месте** вместо перенаправления на GitHub: скачивает свежий `TempTray.exe`, проверяет PE-заголовок, метаданные `TempTray`/`MagInIimo` и более новую версию, сохраняет настройку автозапуска, обновляет `C:\Program Files\TempTray\`, удаляет временный файл и перезапускается без окна UAC.
- Нажатие на кнопку **`↑ Update`** также запускает автообновление напрямую (показывает `↓ …` во время загрузки).

## 1.0.7
- Живое изменение фона виджета в реальном времени прямо в окне **«Фон виджета»** (переключение пресетов, цветов, `#HEX`, прозрачности и рамки сразу обновляет плашку на панели задач; при нажатии «Отмена», `×` или `Esc` всё откатывается обратно).
- Добавлены 5 пресетов (`Прозр. | Стекло | Тёмн. | Светл. | Свой`) прямо в окне выбора фона.
- В нижний ряд добавлена кнопка **«Фон» / `Style`** как в CodexTray (с векторной монохромной иконкой палитры), а компактная кнопка сброса мин/макс `↻` перенесена в заголовок.

## 1.0.6
- На тексте кнопки **«Автозапуск»** включён мягкий рендеринг `TextFormattingMode.Ideal` (как в CodexTray), во всём остальном интерфейсе сохранён чёткий `TextFormattingMode.Display`.

## 1.0.5
- Откат кросс-процессного `GWLP_HWNDPARENT` (в Windows 11 `Shell_TrayWnd` находится в отдельном Z-band, из-за чего плашки оставались видны поверх полноэкранного Firefox).
- Возвращено мгновенное (`0 мс`) скрытие через `SWP_HIDEWINDOW` в полноэкранных видео и играх и чистый `HWND_TOPMOST`.
- Убрана пауза `100 мс` при выходе из fullscreen: виджет возвращается сразу (`0 мс`), как только все 3 точки попадают в `Shell_TrayWnd` выше активного окна.
- Добавлены точечные хуки `EVENT_OBJECT_SHOW / HIDE / REORDER / LOCATIONCHANGE` строго на поток `Shell_TrayWnd`.
- В `TempTray_DockUpdated_v1` добавлен фильтр высоты окна `CodexTray` (`<= 60 px`).

## 1.0.4
- Эксперимент с нативной привязкой владельца `GWLP_HWNDPARENT = Shell_TrayWnd` и пересозданием окна при рестарте `explorer.exe` (заменён на `1.0.5`).

## 1.0.3
- Добавлен общий протокол стыковки с **CodexTray** (`TempTray_DockLeftPx`, `TempTray_DockTrayLeftPx`, `TempTray_DockUpdated_v1`) — без наложений при сдвиге трея и старте в полноэкранном режиме.
- Включён `DWMWA_TRANSITIONS_FORCEDISABLED = 1` (убрана системная анимация переходов DWM).
- Хуки `CLOAK/UNCLOAK` отфильтрованы только по Пуск/Поиску и отслеживаемому fullscreen-окну.
- Стартовый HWND создаётся за пределами экрана (`-32000, -32000`).

## 1.0.2
- Уменьшено дёрганье виджета при выходе из полноэкранного видео.

## 1.0.1
- Ускорена реакция на клавишу `Win` и меню «Пуск» через хуки `CLOAK/UNCLOAK`.

## 1.0.0
- Базовый релиз: один самораспаковывающийся `.exe` (~289 КБ) для Windows 10/11.
- Датчики CPU (Intel Core, AMD Ryzen, AMD Family 10h–16h) через PawnIO и GPU (NVIDIA, AMD Radeon, Intel Arc/Iris Xe/UHD, с fallback `% TDP` через NVAPI и скрытием пустых Вт).
- 3 режима пилюли, динамическая ширина, Fluent-настройка фона и `#HEX`-цвета, двойные графики (температура °C + загрузка %), округлый тултип в стиле CodexTray, проверка и ремонт PawnIO, кнопка `↑ Update`, автозапуск без UAC с синхронизацией с Диспетчером задач, языки RU/EN.
