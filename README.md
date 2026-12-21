# Antigravity patch

Небольшое WPF-приложение (.NET 10, Windows x64) для обратимого патча `language_server.exe` из Antigravity:
замена ASCII-строки `ineligible` на `inexigible` (обе длиной 10 байт) и обратная замена.

---

## Скачать готовую программу

[![Скачать последний релиз](https://img.shields.io/badge/GitHub%20Releases-Скачать%20AntigravityPatch.exe-10B981?style=for-the-badge&logo=github)](https://github.com/Cr0ssbow/Antigravity-patch/releases/latest)

- **Прямая ссылка на последний `AntigravityPatch.exe`:** [Скачать AntigravityPatch.exe](https://github.com/Cr0ssbow/Antigravity-patch/releases/latest/download/AntigravityPatch.exe)
- **Все версии и список изменений:** [GitHub Releases](https://github.com/Cr0ssbow/Antigravity-patch/releases/latest) · [CHANGELOG.md](CHANGELOG.md)

> Файл полностью автономный (для Windows 10 / 11, 64-бит) — устанавливать ничего дополнительно не нужно, просто скачайте и запустите `AntigravityPatch.exe`. Права администратора не требуются.

---

## Возможности

- **Читаемый журнал и статусы** — цвета журнала, бейджей статуса и баннеров автоматически адаптируются к тёмному и светлому режимам (включая уже записанные строки журнала).
- **Быстрый выбор цели** — две кнопки-цели: `language_server.exe` (Antigravity) и `agy.exe` (Antigravity IDE).
  Точка на кнопке показывает состояние файла (жёлтая — оригинал, зелёная — пропатчен, красная — файл не найден),
  выбранная цель подсвечена цветом активной темы.
- **Автопроверка при запуске** — приложение само находит оба файла и проверяет их состояние; для выбранного файла
  показывается бейдж: `Оригинал`, `Пропатчен`, `Неизвестно`, `Смешанное состояние`, `Файл не найден`, `Ошибка доступа`.
- **Три кнопки**: `Проверить`, `Патчить`, `Убрать патч`.
- **Защита от повторного патча и снятия патча** — неподходящие действия блокируются, кнопки становятся неактивными.
- **Автоматический бэкап** `<файл>.bak` перед любым изменением файла.
  - При патче: если корректный `.bak` уже есть — он сохраняется; если отсутствует или повреждён — создаётся заново из оригинала.
  - При снятии патча: если есть корректный `.bak` — файл восстанавливается из него; иначе выполняется обратная замена
    `inexigible → ineligible`, а восстановленный оригинал сохраняется как `.bak`.
- **Проверка запущенного языкового сервера и блокировки файла** — патч не применяется, пока работают `language_server.exe`
  или `agy.exe`, либо файл занят другим процессом / доступен только для чтения.
- **Ручной выбор файла** и кнопка **«Открыть папку»** (проводник с выделением файла).
- **Журнал** внизу окна с цветными сообщениями.
- **Не требует прав администратора**: стандартная установка Antigravity находится в `%LOCALAPPDATA%\Programs`.

## Поиск файла

Проверяются папки:

- `%LOCALAPPDATA%\Programs\antigravity\resources\bin\`
- `%LOCALAPPDATA%\Programs\Antigravity\resources\bin\`
- `%LOCALAPPDATA%\Programs\Antigravity IDE\resources\bin\`
- другие папки в `%LOCALAPPDATA%\Programs`, в имени которых есть `antigravity`
- `%ProgramFiles%\Antigravity\resources\bin\` и `%ProgramFiles(x86)%\Antigravity\resources\bin\`

В каждой папке ищутся файлы `language_server.exe` и `language_server_windows_x64.exe`.
Отдельно проверяется `agy.exe` по пути `%USERPROFILE%\.gemini\bin\agy.exe`.
Если ничего не найдено — используйте кнопку «Выбрать файл…».

## Сборка

Требуется [.NET SDK 10](https://dotnet.microsoft.com/download/dotnet/10.0) (Windows x64).

```powershell
git clone https://github.com/Cr0ssbow/Antigravity-patch.git
cd Antigravity-patch
.\publish.cmd
```

или вручную:

```bat
dotnet publish AntigravityPatch.csproj -c Release -o dist
```

На выходе — один self-contained файл `dist\AntigravityPatch.exe` (~59 МБ, .NET и WPF-библиотеки внутри).
Устанавливать .NET на машине, где запускается готовый exe, не нужно.

Для обычной отладочной сборки: `dotnet build AntigravityPatch.csproj -c Release`.

## Использование

1. Закройте Antigravity (чтобы не работал `language_server.exe`).
2. Запустите `AntigravityPatch.exe` — приложение само определит файлы и их состояние.
3. Кнопкой-целью вверху выберите нужный файл: `language_server.exe` (Antigravity) или `agy.exe` (Antigravity IDE).
4. Нажмите **«Патчить»**. Появится зелёное сообщение, статус сменится на «Пропатчен».
5. Чтобы вернуть всё как было — **«Убрать патч»**.
6. Чтобы пропатчить второй файл — переключитесь на другую кнопку-цель и повторите.

## Antigravity IDE

У Antigravity IDE (редактор на базе VS Code) отдельный бэкенд — `agy.exe`, который расширение запускает как hub-процесс:

```
%USERPROFILE%\.gemini\bin\agy.exe
```

Он не связан с `language_server.exe` из `%LOCALAPPDATA%\Programs\antigravity\resources\bin\`.
Чтобы пропатчить IDE:

1. Полностью закройте Antigravity IDE (процесс `agy.exe` должен завершиться).
2. В приложении нажмите кнопку-цель **`agy.exe`** (Antigravity IDE).
3. Нажмите «Патчить».

Если `language_server.exe` не найден, приложение автоматически выберет `agy.exe`.
В VPN-правила (split tunneling) путь к `agy.exe` нужно добавить отдельно — так же, как для `language_server.exe`.
Учтите, что IDE обновляет `agy.exe` самостоятельно; после обновления патч может понадобиться применить заново.

## Что именно делает патч

- Ищет в файле все вхождения байтов `ineligible` (25 штук в протестированной версии `language_server.exe`)
  и заменяет их на `inexigible` без изменения размера файла.
- «Убрать патч» возвращает файл к побайтово оригинальному состоянию (из `.bak` или обратной заменой).
- После обновления Antigravity файл может перезаписаться — просто пропатчьте его заново.

> **Важно.** Инструмент меняет только указанные байты в локальном бинарнике и создаёт резервную копию.
> Он не гарантирует обход серверных проверок: в `language_server.exe` строка `ineligible` встречается в именах
> protobuf-полей и Go-символах, а не в коде проверки подписки. Используйте на свой риск; бэкап позволит
> вернуть исходное состояние.

## Структура проекта

```
AntigravityPatch.csproj        — проект WPF, настройки single-file публикации
app.manifest                   — манифест (asInvoker, без прав администратора)
App.xaml / App.xaml.cs         — точка входа и обработчик необработанных исключений
Assets/logo.png / app.ico      — логотип (512×512) и многоразмерная иконка Windows
MainWindow.xaml                — разметка Liquid Glass, навигация, Патч, Темы
MainWindow.xaml.cs             — логика окна, навигация, патч/проверка, DWM и журнал
MainWindow.Themes.cs           — применение тем, анимация сфер/частиц, карточки тем
Services/AppSettings.cs        — сохранение темы, режима и настроек анимаций
Services/PatchService.cs       — поиск файла, сканирование, патч/снятие патча, бэкапы, проверки
Themes/LiquidGlass.xaml        — словарь стилей Liquid Glass (кнопки, чекбоксы, подсказки, скроллбары)
Themes/ThemeCatalog.cs         — каталог из 13 тем (тёмная и светлая палитры)
Themes/ThemeVectorIcons.cs     — векторные иконки 24×24
Themes/WeatherParticleEngine.cs — движок фоновых погодных и атмосферных частиц
.github/workflows/release.yml  — автоматическая сборка и публикация GitHub Release
CHANGELOG.md                   — история изменений
publish.cmd                    — сборка одного exe в dist\
```

## Примечания

- Приложение собирается под `win-x64`.
- Сканирование файла (~240 МБ) выполняется в фоне, окно не зависает.
- Для проверки блокировки файл кратковременно открывается монопольно; для чтения используется
  разделяемый доступ, поэтому состояние можно проверить, даже когда Antigravity запущена.
