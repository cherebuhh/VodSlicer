# VodSlicer

Стильный и быстрый нарезчик записей Twitch (VOD) для Windows 11 в нативном Fluent-стиле WinUI 3.

Проект вырос из идеи [TwitchDownloader](https://github.com/lay295/TwitchDownloader) (© lay295, MIT): берём его ядро загрузки, а интерфейс пишем заново — лёгкий, быстрый и приятный.

## Возможности

- Вставка ссылки на запись Twitch (`twitch.tv/videos/…`): карточка с обложкой, названием, стримером, категорией, просмотрами и длительностью
- Выбор качества (1080p60, 720p60, …, «Только звук») с оценкой размера выбранного отрезка
- Выбор отрезка по времени: поля начала/конца и перетаскиваемая полоса с двумя маркерами; поддержка `?t=…` в ссылке
- Скачивается только нужный отрезок (FFmpeg для точной сборки)
- **Автонумерация файлов**: `Название_1.mp4`, `Название_2.mp4`, … — если имя занято, номер увеличивается сам. Учитываются файлы `.mp4` и `.m4a` (для «Только звук»), так что несколько отрезков одного стрима сохраняются подряд без ручного переименования. Под полем имени видно, какой номер получит файл, а после сохранения — следующий
- Папка сохранения на выбор (по умолчанию `Видео\VodSlicer`), в том числе в настройках; выбор запоминается между запусками
- Прогресс загрузки: проценты, этап, скорость, оставшееся время и объём; отмена в любой момент
- Акцентный цвет интерфейса следует за системным (включая светлую/тёмную тему); в Windows 11 — фон Mica
- Языки: русский и английский (переключаются на лету), тема: как в системе / светлая / тёмная
- Настройки: язык, тема, число потоков загрузки, точность обрезки (точная / безопасная), папка сохранения, путь к FFmpeg

## Готовые сборки

В разделе [Releases](https://github.com/cherebuhh/VodSlicer/releases) публикуются:

- `VodSlicer-Setup-x.y.z.exe` — установщик (Inno Setup): ставит приложение в `Program Files`, создаёт ярлыки в меню «Пуск» и на рабочем столе;
- `VodSlicer-x.y.z-win-x64-portable.zip` — портативная сборка: распакуйте в любую папку и запустите `VodSlicer.exe`.

FFmpeg в комплект не входит — при первой нарезке приложение само предложит его скачать.

## FFmpeg

Для сборки отрезка нужен `ffmpeg.exe`. Приложение ищет его так:

1. путь, указанный в настройках;
2. рядом с `VodSlicer.exe` или в папке `ffmpeg\` рядом с ним;
3. `%LOCALAPPDATA%\VodSlicer\ffmpeg\ffmpeg.exe`;
4. `PATH`.

Если FFmpeg не найден, при первой нарезке приложение предложит один раз скачать его (≈ 120 МБ, [gyan.dev](https://www.gyan.dev/ffmpeg/builds/)) в `%LOCALAPPDATA%\VodSlicer\ffmpeg\`.

## Стек

- [WinUI 3](https://learn.microsoft.com/windows/apps/winui/winui3/) (Windows App SDK 2.7, .NET 10, C#)
- [TwitchDownloaderCore](https://github.com/lay295/TwitchDownloader) v1.56.7 — загрузка VOD (вендоренная копия, MIT)

## Структура

- `src/VodSlicer/` — приложение
  - `MainWindow.xaml(.cs)` — единственное окно: карточка записи, выбор качества и отрезка, автонумерация, прогресс, итог, настройки
  - `Controls/TrimBar.xaml(.cs)` — полоса выбора отрезка с двумя маркерами
  - `Services/` — настройки (`AppSettings`), локализация (`Loc`), именование файлов (`OutputNaming`), загрузка сведений о записи (`VodService`), менеджер FFmpeg (`FfmpegManager`), прогресс загрузки (`DownloadTaskProgress`)
  - `App.xaml(.cs)` — ресурсы Fluent и палитра системного акцента
- `src/TwitchDownloaderCore/` — вендоренная копия ядра TwitchDownloaderCore (MIT)
- `prototype/` — исходный HTML-прототип интерфейса (для истории)

Настройки и FFmpeg хранятся в `%LOCALAPPDATA%\VodSlicer\`.

## Сборка и запуск

Нужен .NET 10 SDK и Windows 10 19041+ / Windows 11 x64:

```powershell
dotnet build src/VodSlicer/VodSlicer.csproj -c Debug -p:Platform=x64
```

Готовое приложение — self-contained, без установщика:

```powershell
src\VodSlicer\bin\x64\Debug\net10.0-windows10.0.19041.0\VodSlicer.exe
```

Релизная сборка: `-c Release` (путь `bin\x64\Release\...`).

## Релизы

Релиз собирается GitHub Actions при пуше тега `v*` (`.github/workflows/release.yml`): публикует self-contained `win-x64` сборку, упаковывает её в portable zip, собирает установщик из `installer/VodSlicer.iss` через Inno Setup и прикрепляет оба файла к GitHub Release. Вручную workflow можно запустить через `workflow_dispatch` — тогда он только сохранит артефакты сборки.

Локально установщик собирается так:

```powershell
dotnet publish src/VodSlicer/VodSlicer.csproj -c Release -r win-x64 --self-contained true -p:Platform=x64 -p:DebugType=none -p:DebugSymbols=false -o publish
ISCC.exe /DMyAppVersion=0.1.4 installer/VodSlicer.iss
```

## Лицензия

[MIT](LICENSE). Проект основан на [TwitchDownloader](https://github.com/lay295/TwitchDownloader) © lay295.
