# Политика подписи кода (Code Signing Policy) — TempTray

## Статус
Подготовка к участию в программе бесплатной подписи кода для open-source проектов:
- Запланированная подпись: **Free code signing provided by [SignPath.io](https://signpath.io/), certificate by [SignPath Foundation](https://signpath.org/).**
- *Примечание: до одобрения заявки SignPath Foundation релизы собираются в GitHub Actions без цифровой подписи Authenticode.*

## Команда и роли
- **Committers and Reviewers:** [@MagInIimo](https://github.com/MagInIimo)
- **Approvers (утверждают выпуск и подпись релизов):** [@MagInIimo](https://github.com/MagInIimo)

Все релизы собираются исключительно из открытого кода этого репозитория на облачных раннерах **GitHub-hosted (`windows-latest`)** через workflow [`.github/workflows/build.yml`](.github/workflows/build.yml) с публикацией контрольной суммы `SHA-256`.

## Метаданные бинарных файлов
В `TempTray.exe` встроены метаданные сборки (`src/AssemblyInfo.cs`):
- **ProductName:** `TempTray`
- **CompanyName:** `MagInIimo`
- **Version:** совпадает с тегом релиза (`vX.Y.Z`)

## Политика конфиденциальности (Privacy Policy)
**TempTray** не собирает телеметрию, аналитику, личные данные и не отправляет информацию на сторонние серверы.

Единственные возможные сетевые обращения происходят **только** в момент первичной установки и **только** при явно включённой пользователем галочке *«Установить официальный драйвер PawnIO»*:
- вызов `winget install namazso.PawnIO` или
- скачивание официального установщика с `https://github.com/namazso/PawnIO.Setup/releases/latest/download/PawnIO_setup.exe`.

Во время обычной работы виджет работает полностью офлайн.

## Сторонние компоненты
- `assets/IntelMSR.bin`, `assets/AMDFamily17.bin` и `assets/AMDFamily10.bin` — подписанные модули **namazso** из проекта [PawnIO.Modules](https://github.com/namazso/PawnIO.Modules), лицензия **LGPL-2.1** (см. `assets/COPYING`).
