# Audio Pipeline by W0lffoX

> **BETA 1.0.0-beta** — редактор метаданных, обложек и конвертации аудио для Windows.

![BETA](https://img.shields.io/badge/version-1.0.0--beta-orange)
![Platform](https://img.shields.io/badge/platform-Windows-blue)
![License](https://img.shields.io/badge/license-MIT-green)

## Возможности

- Чтение и редактирование тегов: исполнитель, название, альбом, жанр, композитор, номер трека и диска.
- Просмотр, замена и удаление обложек JPG и PNG.
- Drag & Drop для аудио и изображений.
- Конвертация между MP3, MP4/M4A, FLAC, OGG, Opus, WAV и AIFF.
- Безопасное сохранение через временный файл и перенос метаданных с обложкой.

## Быстрый старт

1. Установите FFmpeg и добавьте ffmpeg.exe в PATH или укажите путь через W0lffoX_FFMPEG.
2. Откройте аудио через кнопку «Открыть».
3. Нажмите «Сохранить как», выберите нужный формат и нажмите «Сохранить».

Например: MP3 → «Сохранить как» → MP4 → «Сохранить».

## Поддерживаемые форматы

MP3, MP4/M4A, FLAC, OGG/OGA, Opus, WAV, AIFF/AIF.

## Разработка

Проект использует .NET 8, WinForms и TagLibSharp2. Тесты и сборка настроены через GitHub Actions.

## Лицензия

MIT. FFmpeg устанавливается отдельно и не входит в репозиторий.