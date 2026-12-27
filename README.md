# Audio Pipeline by W0lffoX

![Audio Pipeline banner](https://raw.githubusercontent.com/W0lffoX/Audio-Pipeline/75e26955dad36e485f70de7111b20326cd303b98/assets/github-banner.svg)

![BETA](https://img.shields.io/badge/version-1.0.0--beta-orange)
![Platform](https://img.shields.io/badge/platform-Windows-blue)
![License](https://img.shields.io/badge/license-MIT-green)

> **BETA 1.0.0-beta** — тестовая версия WinForms-приложения для работы с метаданными, обложками и конвертацией аудио.

Приложение построено на .NET 8 и `TagLibSharp2` 0.7.0. Конвертация аудиопотока выполняется через внешний **FFmpeg**.

## Возможности

- Импорт и предпросмотр тегов: исполнитель, название, альбом, номер композиции, номер диска, жанр и композитор.
- Просмотр, замена и удаление обложки (`JPG`, `PNG`).
- Drag & Drop для аудиофайлов и обложек.
- Чтение и запись метаданных и обложек для поддерживаемых контейнеров.
- Безопасное сохранение через временный файл, чтобы исходник не портился при ошибке.
- Конвертация между форматами, например **MP3 → MP4** и **MP4 → MP3**.
- После сохранения новый файл становится текущим источником, поэтому повторная запись не теряет обложку.

## Поддерживаемые форматы

| Формат | Расширения | Метаданные и обложки | Конвертация |
| --- | --- | --- | --- |
| MP3 | `.mp3` | Да | Да, через FFmpeg |
| MP4 / M4A | `.mp4`, `.m4a` | Да | Да, через FFmpeg |
| FLAC | `.flac` | Да | Да, через FFmpeg |
| OGG / Opus | `.ogg`, `.oga`, `.opus` | Да | Да, через FFmpeg |
| WAV | `.wav` | Да | Да, через FFmpeg |
| AIFF | `.aiff`, `.aif` | Да | Да, через FFmpeg |

Для конвертации выберите другой формат в диалоге **«Сохранить как»**. Если расширение назначения отличается от исходного, приложение перекодирует аудио через FFmpeg, а затем запишет метаданные и обложку в новый файл.

## Требование для конвертации

FFmpeg не входит в репозиторий. Для конвертации нужен `ffmpeg.exe`:

- в `PATH`;
- рядом с исполняемым файлом программы;
- или по пути, указанному в переменной окружения `W0lffoX_FFMPEG`.

Без FFmpeg чтение и запись метаданных продолжают работать, а конвертация покажет понятную ошибку.

## Тесты

```powershell
dotnet test tests/W0lffoXAudioPipeline.Tests/W0lffoXAudioPipeline.Tests.csproj -c Release
```

Тесты покрывают запись метаданных и обложки в WAV, повторное сохранение и цикл **MP3 → MP4 → MP3**. Конвертационный тест пропускается, если FFmpeg недоступен. Перед релизом также рекомендуется проверить остальные контейнеры на реальных файлах.

## Сборка и публикация

```powershell
dotnet build -c Release
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:DebugType=None -p:DebugSymbols=false -o publish
```

GitHub Actions выполняет те же шаги сборки и тестирования: `.github/workflows/build.yml`. CI использует .NET SDK 8.0.428.

### Официальный релиз

Для публикации официального релиза в GitHub Secrets необходимо добавить:

- `CODE_SIGNING_PFX_BASE64` — Base64 PFX-файла с CA-сертификатом подписи кода и закрытым ключом;
- `CODE_SIGNING_PFX_PASSWORD` — пароль от этого PFX.

CI не будет публиковать официальный релиз без этих секретов. После подписи workflow вычисляет `W0lffoXAudioPipeline.exe.sha256` и добавляет хеш в примечания релиза. PFX и пароль нельзя добавлять в репозиторий.

Пользователи могут проверить подпись и целостность файла по инструкции в [RELEASE_NOTES.md](RELEASE_NOTES.md).

## Скачать

- Исходный код: https://github.com/W0lffoX/Audio-Pipeline
- BETA Release и .exe: https://github.com/W0lffoX/Audio-Pipeline/releases

## Лицензии и зависимости

См. [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md). FFmpeg используется как внешний инструмент и не распространяется вместе с проектом.
