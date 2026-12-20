# VodSlicer

Стильный и быстрый нарезчик записей Twitch (VOD) для Windows.

Проект вырос из идеи [TwitchDownloader](https://github.com/lay295/TwitchDownloader) (© lay295, MIT): берём его ядро загрузки, а интерфейс пишем заново — лёгкий, быстрый и приятный.

## Что планируется

- Вставка ссылки на запись/стрим Twitch и выбор качества
- Выбор отрезка записи по времени (начало / конец) и скачивание только этого куска
- Автонумерация файлов: `Название_1.mp4`, `Название_2.mp4`, … — если файл уже существует, номер увеличивается сам, чтобы сохранять несколько отрезков одного стрима без ручного переименования
- Очередь загрузок
- Тёмный интерфейс, языки: русский и английский
- Только Windows

## Стек

- [Avalonia UI](https://avaloniaui.net/) (C#, .NET 10)
- TwitchDownloaderCore — загрузка VOD

## Структура

- `src/VodSlicer/` — приложение (WinUI 3, .NET 10, Windows App SDK)
- `src/TwitchDownloaderCore/` — ядро загрузки, вендоренная копия [TwitchDownloaderCore](https://github.com/lay295/TwitchDownloader) v1.56.7 (MIT)

## Сборка

Нужен .NET 10 SDK и Windows 10/11 x64:

```powershell
dotnet build src/VodSlicer/VodSlicer.csproj -c Debug -p:Platform=x64
```

## Статус

В разработке: каркас приложения собирается и запускается, интерфейс ещё не готов.

## Лицензия

[MIT](LICENSE). Проект основан на [TwitchDownloader](https://github.com/lay295/TwitchDownloader) © lay295.
