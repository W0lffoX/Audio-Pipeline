![Audio Pipeline banner](https://raw.githubusercontent.com/W0lffoX/Audio-Pipeline/75e26955dad36e485f70de7111b20326cd303b98/assets/github-banner.svg)

## Audio Pipeline — BETA 1.0.0-beta

**Теги, обложки и конвертация аудио — всё в одном окне.**

- Редактируйте метаданные и обложки JPG/PNG.
- Конвертируйте **MP3 ↔ MP4**, **MP4 ↔ MP3**, FLAC, OGG, Opus, WAV и AIFF.
- Сохраняйте файлы безопасно, без риска для исходника.
- Скачайте **W0lffoXAudioPipeline.exe** из прикреплённых файлов этого Release.

### Как попробовать

1. Установите **FFmpeg** для конвертации.
2. Откройте аудио через **«Открыть»**.
3. Нажмите **«Сохранить как» → выберите формат → «Сохранить»**.

### Проверка официального файла

Официальная сборка релиза подписывается Authenticode-сертификатом разработчика. Перед запуском проверьте подпись в PowerShell:

```powershell
$signature = Get-AuthenticodeSignature -LiteralPath .\W0lffoXAudioPipeline.exe
if ($signature.Status -ne 'Valid') { throw 'Authenticode signature is not valid. Do not run this file.' }
$signature.SignerCertificate.Subject
```

Ожидаемый статус — `Valid`. SmartScreen не заменяет эту проверку: скачивайте файл только с этой страницы релиза.

### Проверка SHA-256

Рядом с `.exe` прикреплён файл `W0lffoXAudioPipeline.exe.sha256`. Хеш вычисляется после Authenticode-подписи. Проверьте скачанный файл в PowerShell:

```powershell
$expected = (Get-Content -LiteralPath .\W0lffoXAudioPipeline.exe.sha256 -Raw).Trim().Split(' ')[0]
$actual = (Get-FileHash -Algorithm SHA256 -LiteralPath .\W0lffoXAudioPipeline.exe).Hash
if ($actual.ToUpperInvariant() -ne $expected.ToUpperInvariant()) { throw 'SHA-256 mismatch. Do not run this file.' }
'SHA-256 OK'
```

### Повторная сборка из исходников

Проверенная среда: **Windows 10/11 x64, .NET SDK 8.0.428**. FFmpeg нужен для конвертации и полного прогона тестов.

```powershell
git clone https://github.com/W0lffoX/Audio-Pipeline.git
cd Audio-Pipeline
git checkout v1.0.0-beta

winget install --id Gyan.FFmpeg --exact --accept-package-agreements --accept-source-agreements --disable-interactivity

dotnet restore tests/W0lffoXAudioPipeline.Tests/W0lffoXAudioPipeline.Tests.csproj --nologo
dotnet test tests/W0lffoXAudioPipeline.Tests/W0lffoXAudioPipeline.Tests.csproj -c Release --no-restore --nologo
dotnet publish W0lffoXAudioPipeline.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:DebugType=None -p:DebugSymbols=false -o publish --nologo

Get-FileHash -Algorithm SHA256 -LiteralPath .\publish\W0lffoXAudioPipeline.exe
```

Локальная сборка без закрытого ключа сертификата будет неподписанной. Официальный бинарник нужно брать из этого релиза; не подменяйте им файл, собранный локально.

**Windows 10/11 · .NET 8 · FFmpeg для конвертации · MIT**
