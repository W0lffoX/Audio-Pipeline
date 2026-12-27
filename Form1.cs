using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace W0lffoXAudioPipeline
{
    public partial class Form1 : Form
    {
        private readonly DashboardUi ui = new();

        private Dictionary<string, TextBox> fields => ui.Fields;
        private TextBox sourcePath => ui.SourcePath;
        private TextBox outputPath => ui.OutputPath;
        private PictureBox coverPreview => ui.CoverPreview;

        private byte[]? coverBytes;
        private string? coverMimeType;
        private bool coverModified;
        private bool currentSupportsWrite;
        private string? currentCompatibilityNote;
        private bool isBusy;

        public Form1()
        {
            Text = "W0lffoX Audio Pipeline";
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.Dpi;
            DoubleBuffered = true;

            AllowDrop = true;
            DragEnter += OnFormDragEnter;
            DragDrop += OnFormDragDrop;

            ui.Build(this);
            WireEvents();
            SetStatus("Готово к работе — перетащите аудиофайл или нажмите Ctrl+O", StatusKind.Idle);
            SyncControls();
        }

        private void WireEvents()
        {
            ui.SelectAudioButton.Click += SelectAudio;
            ui.SaveAsButton.Click += SelectOutput;
            ui.CoverButton.Click += SelectCover;
            ui.RemoveCoverButton.Click += (_, _) => ClearCover(markModified: true);
            ui.WriteButton.Click += SaveAudioAsync;
            coverPreview.DoubleClick += SelectCover;
            fields["Исполнитель"].TextChanged += (_, _) => UpdateBannerMeta();
            fields["Название"].TextChanged += (_, _) =>
                ui.TrackTitleLabel.Text = fields["Название"].Text;
        }

        private void SetStatus(string text, StatusKind kind) => ui.SetStatus(text, kind);
        private void UpdateBannerMeta()
        {
            if (string.IsNullOrWhiteSpace(sourcePath.Text)) return;

            string artist = fields["Исполнитель"].Text.Trim();
            string mode = currentSupportsWrite ? "запись доступна" : "только импорт";
            ui.TrackMetaLabel.Text = !string.IsNullOrWhiteSpace(artist)
                ? $"{artist} • {mode}"
                : (currentCompatibilityNote ?? Path.GetFileName(sourcePath.Text));
        }

        private void SyncControls(bool busy = false)
        {
            isBusy = busy;
            bool hasFile = !string.IsNullOrWhiteSpace(sourcePath.Text) && File.Exists(sourcePath.Text);
            ui.SelectAudioButton.Enabled = !busy;
            ui.CoverButton.Enabled = !busy && hasFile;
            ui.RemoveCoverButton.Enabled = !busy && hasFile && coverPreview.Image != null;
            ui.SaveAsButton.Enabled = !busy && hasFile && currentSupportsWrite;
            ui.WriteButton.Enabled = !busy && hasFile && currentSupportsWrite;
            foreach (var box in fields.Values) box.ReadOnly = busy;
            UseWaitCursor = busy;
            coverPreview.Invalidate();
        }

        private void OnFormDragEnter(object? sender, DragEventArgs e)
        {
            if (!isBusy && e.Data?.GetDataPresent(DataFormats.FileDrop) == true)
                e.Effect = DragDropEffects.Copy;
        }

        private void OnFormDragDrop(object? sender, DragEventArgs e)
        {
            if (isBusy) return;
            if (e.Data?.GetData(DataFormats.FileDrop) is not string[] files || files.Length == 0) return;
            string path = files[0];
            string ext = Path.GetExtension(path).ToLowerInvariant();

            if (AudioMetadataService.IsSupportedAudio(path)) LoadAudioFile(path);
            else if (ext is ".jpg" or ".jpeg" or ".png")
            {
                if (string.IsNullOrWhiteSpace(sourcePath.Text))
                    SetStatus("Сначала откройте аудиофайл, затем перетащите обложку", StatusKind.Warning);
                else TryLoadCoverFromFile(path);
            }
            else SetStatus($"Формат {ext} не поддерживается", StatusKind.Warning);
        }

        private void SelectAudio(object? sender, EventArgs e)
        {
            using var dialog = new OpenFileDialog
            {
                Title = "Выберите аудиофайл",
                Filter = AudioMetadataService.FileDialogFilter
            };
            if (dialog.ShowDialog(this) == DialogResult.OK) LoadAudioFile(dialog.FileName);
        }

        private void LoadAudioFile(string path)
        {
            try
            {
                var meta = AudioMetadataService.Read(path);
                sourcePath.Text = path;

                string ext = Path.GetExtension(path).ToLowerInvariant();
                string name = Path.GetFileNameWithoutExtension(path);
                outputPath.Text = AudioMetadataService.GetDefaultOutputPath(path);

                fields["Исполнитель"].Text = meta.Artist ?? string.Empty;
                fields["Название"].Text = !string.IsNullOrWhiteSpace(meta.Title) ? meta.Title : name;
                fields["Альбом"].Text = meta.Album ?? string.Empty;
                fields["Номер композиции"].Text = meta.Track?.ToString() ?? string.Empty;
                fields["Номер диска"].Text = meta.DiscNumber?.ToString() ?? string.Empty;
                fields["Жанр"].Text = meta.Genre ?? string.Empty;
                fields["Композитор"].Text = meta.Composer ?? string.Empty;

                ClearCover(markModified: false);
                if (meta.CoverBytes is { Length: > 0 })
                    SetCoverFromBytes(meta.CoverBytes, meta.CoverMimeType ?? "image/jpeg", markModified: false);

                currentSupportsWrite = meta.SupportsWrite;
                currentCompatibilityNote = meta.CompatibilityNote;
                ui.TrackTitleLabel.Text = fields["Название"].Text;
                UpdateBannerMeta();
                ui.FormatBadge.Text = ext.TrimStart('.').ToUpperInvariant();

                if (currentSupportsWrite)
                    SetStatus($"Загружен: {Path.GetFileName(path)} — метаданные доступны для записи", StatusKind.Success);
                else
                    SetStatus($"{Path.GetFileName(path)} — только просмотр", StatusKind.Warning);

                ui.ShowToast(
                    currentSupportsWrite ? "Импорт выполнен" : "Импортировано (только чтение)",
                    Path.GetFileName(path),
                    currentSupportsWrite ? StatusKind.Success : StatusKind.Warning);

                ui.SelectTab("track");
                SyncControls();
                fields["Исполнитель"].Focus();
            }
            catch (Exception ex)
            {
                SetStatus("Не удалось прочитать файл", StatusKind.Error);
                ui.ShowToast("Ошибка импорта", Path.GetFileName(path), StatusKind.Error);
                MessageBox.Show(this, ex.Message, "Ошибка чтения", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void SelectCover(object? sender, EventArgs e)
        {
            if (!ui.CoverButton.Enabled) return;
            using var dialog = new OpenFileDialog
            {
                Title = "Выберите обложку",
                Filter = "Изображения (*.jpg;*.jpeg;*.png)|*.jpg;*.jpeg;*.png"
            };
            if (dialog.ShowDialog(this) == DialogResult.OK) TryLoadCoverFromFile(dialog.FileName);
        }

        private void TryLoadCoverFromFile(string filePath)
        {
            try
            {
                string ext = Path.GetExtension(filePath).ToLowerInvariant();
                string mime = ext switch
                {
                    ".jpg" or ".jpeg" => "image/jpeg",
                    ".png" => "image/png",
                    _ => throw new InvalidOperationException("Поддерживаются только JPG или PNG.")
                };
                SetCoverFromBytes(File.ReadAllBytes(filePath), mime, markModified: true);
                var img = coverPreview.Image;
                SetStatus(img is null
                    ? "Обложка обновлена"
                    : $"Обложка обновлена • {img.Width}×{img.Height}", StatusKind.Success);
                SyncControls();
            }
            catch (Exception ex)
            {
                SetStatus("Не удалось загрузить изображение", StatusKind.Error);
                MessageBox.Show(this, ex.Message, "Ошибка изображения", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void SetCoverFromBytes(byte[] bytes, string mimeType, bool markModified)
        {
            using var ms = new MemoryStream(bytes);
            using var img = Image.FromStream(ms);
            coverPreview.Image?.Dispose();
            coverPreview.Image = new Bitmap(img);
            coverBytes = bytes;
            coverMimeType = mimeType;
            coverModified = markModified;
        }

        private void ClearCover(bool markModified)
        {
            coverPreview.Image?.Dispose();
            coverPreview.Image = null;
            coverBytes = null;
            coverMimeType = null;
            coverModified = markModified;
            if (markModified) SetStatus("Обложка будет удалена при записи", StatusKind.Warning);
            SyncControls();
        }

        private void SelectOutput(object? sender, EventArgs e)
        {
            string ext = !string.IsNullOrWhiteSpace(sourcePath.Text)
                ? Path.GetExtension(sourcePath.Text).ToLowerInvariant()
                : ".mp3";
            string baseName = !string.IsNullOrWhiteSpace(outputPath.Text)
                ? Path.GetFileNameWithoutExtension(outputPath.Text)
                : "audio_tagged";
            string? initialDir = !string.IsNullOrWhiteSpace(outputPath.Text)
                ? Path.GetDirectoryName(outputPath.Text)
                : null;

            using var dialog = new SaveFileDialog
            {
                Title = "Сохранить метаданные или выбрать формат для конвертации",
                Filter = AudioMetadataService.FileDialogFilter,
                DefaultExt = string.Empty,
                AddExtension = true,
                OverwritePrompt = true,
                FileName = baseName,
                InitialDirectory = !string.IsNullOrEmpty(initialDir) && Directory.Exists(initialDir) ? initialDir : string.Empty
            };
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                string fileName = dialog.FileName;
                if (string.IsNullOrWhiteSpace(Path.GetExtension(fileName)))
                {
                    string selectedExt = dialog.FilterIndex switch
                    {
                        2 => ".mp3",
                        3 => ".flac",
                        4 => ".ogg",
                        5 => ".opus",
                        6 => ".m4a",
                        7 => ".mp4",
                        8 => ".wav",
                        9 => ".aiff",
                        _ => ext
                    };
                    fileName += selectedExt;
                }

                outputPath.Text = fileName;
                string targetExt = Path.GetExtension(fileName).ToLowerInvariant();
                bool converting = !string.Equals(targetExt, ext, StringComparison.OrdinalIgnoreCase);
                SetStatus(
                    converting
                        ? $"Конвертация в {targetExt.TrimStart('.').ToUpperInvariant()}: {Path.GetFileName(fileName)}"
                        : $"Будет сохранено в: {Path.GetFileName(fileName)}",
                    StatusKind.Idle);
            }
        }

        private bool TryGetNumber(string fieldName, out uint? number)
        {
            number = null;
            string value = fields[fieldName].Text.Trim();
            if (string.IsNullOrWhiteSpace(value)) return true;

            int slash = value.IndexOf('/');
            if (slash >= 0) value = value[..slash].Trim();

            if (!uint.TryParse(value, out uint parsed) || parsed == 0)
            {
                SetStatus($"Поле «{fieldName}» должно быть положительным числом", StatusKind.Warning);
                fields[fieldName].Focus();
                fields[fieldName].SelectAll();
                return false;
            }
            number = parsed;
            return true;
        }

        private string? GetField(string name)
        {
            string v = fields[name].Text.Trim();
            return string.IsNullOrWhiteSpace(v) ? null : v;
        }

        private async void SaveAudioAsync(object? sender, EventArgs e)
        {
            if (isBusy) return;
            if (string.IsNullOrWhiteSpace(sourcePath.Text) || !File.Exists(sourcePath.Text))
            {
                SetStatus("Исходный файл не найден", StatusKind.Error);
                return;
            }
            if (string.IsNullOrWhiteSpace(outputPath.Text)) SelectOutput(sender, e);
            if (string.IsNullOrWhiteSpace(outputPath.Text)) return;
            if (!AudioMetadataService.IsSupportedAudio(outputPath.Text))
            {
                SetStatus("Выбран неподдерживаемый формат назначения", StatusKind.Warning);
                return;
            }

            if (string.Equals(Path.GetFullPath(sourcePath.Text), Path.GetFullPath(outputPath.Text), StringComparison.OrdinalIgnoreCase))
            {
                SetStatus("Путь сохранения совпадает с исходным — выберите другой", StatusKind.Warning);
                return;
            }

            if (!TryGetNumber("Номер композиции", out uint? track) || !TryGetNumber("Номер диска", out uint? disc)) return;

            bool converting = !string.Equals(
                Path.GetExtension(sourcePath.Text),
                Path.GetExtension(outputPath.Text),
                StringComparison.OrdinalIgnoreCase);

            var req = new AudioSaveRequest(
                sourcePath.Text, outputPath.Text, GetField("Название"), GetField("Исполнитель"),
                GetField("Альбом"), GetField("Жанр"), GetField("Композитор"), track, disc,
                coverModified, coverBytes, coverMimeType);

            try
            {
                SetStatus(converting ? "Конвертация и запись метаданных…" : "Запись метаданных…", StatusKind.Busy);
                SyncControls(busy: true);
                await Task.Run(() => AudioMetadataService.Write(req));

                string savedPath = outputPath.Text;
                string savedExt = Path.GetExtension(savedPath).ToLowerInvariant();
                sourcePath.Text = savedPath;
                outputPath.Text = AudioMetadataService.GetDefaultOutputPath(savedPath);
                currentSupportsWrite = true;
                currentCompatibilityNote = AudioMetadataService.GetCompatibilityNote(savedExt);
                ui.FormatBadge.Text = savedExt.TrimStart('.').ToUpperInvariant();
                coverModified = false;
                ui.TrackTitleLabel.Text = GetField("Название") ?? Path.GetFileNameWithoutExtension(savedPath);
                UpdateBannerMeta();
                SetStatus(
                    converting
                        ? $"Конвертация завершена: {Path.GetFileName(savedPath)}"
                        : $"Метаданные сохранены: {Path.GetFileName(savedPath)}",
                    StatusKind.Success);
                ui.ShowToast(
                    converting ? "Формат изменён" : "Метаданные сохранены",
                    Path.GetFileName(savedPath),
                    StatusKind.Success);
            }
            catch (Exception ex)
            {
                SetStatus("Ошибка сохранения", StatusKind.Error);
                MessageBox.Show(this, ex.Message, "Ошибка", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                SyncControls(busy: false);
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            coverPreview.Image?.Dispose();
            base.OnFormClosed(e);
        }
    }

    internal enum StatusKind { Idle, Busy, Success, Warning, Error }

    internal sealed class DashboardUi
    {
        public static readonly Color BgApp = Color.FromArgb(12, 13, 19);
        public static readonly Color BgRail = Color.FromArgb(17, 18, 26);
        public static readonly Color BgCard = Color.FromArgb(22, 24, 34);
        public static readonly Color BgField = Color.FromArgb(31, 34, 47);
        public static readonly Color Stroke = Color.FromArgb(42, 46, 63);
        public static readonly Color AccentViolet = Color.FromArgb(124, 92, 255);
        public static readonly Color AccentPink = Color.FromArgb(212, 106, 206);
        public static readonly Color AccentCyan = Color.FromArgb(86, 206, 232);
        public static readonly Color AccentGreen = Color.FromArgb(46, 174, 126);
        public static readonly Color AccentRed = Color.FromArgb(236, 96, 116);
        public static readonly Color AccentAmber = Color.FromArgb(240, 180, 84);
        public static readonly Color InkPrimary = Color.FromArgb(244, 246, 252);
        public static readonly Color InkMuted = Color.FromArgb(148, 154, 176);

        private readonly ToolTip _tips = CreateTips();
        private readonly CoverBox _cover = new();
        private readonly PillLabel _badge = new();
        private readonly StatusIndicatorLabel _status = new();
        private TrackBanner _banner = null!;
        private ToastBanner? _toast;
        private Panel? _workspaceHost;
        private NavButton _navTrack = null!;
        private NavButton _navFormats = null!;

        public Dictionary<string, TextBox> Fields { get; } = new();
        public TextBox SourcePath { get; } = new();
        public TextBox OutputPath { get; } = new();
        public PictureBox CoverPreview => _cover;
        public Label TrackTitleLabel { get; } = new();
        public Label TrackMetaLabel { get; } = new();
        public Label FormatBadge => _badge;
        public Label StatusLabel => _status;
        public Panel TrackView { get; private set; } = null!;
        public Panel FormatsView { get; private set; } = null!;
        public Button NavTrackButton { get; private set; } = null!;
        public Button NavFormatsButton { get; private set; } = null!;
        public Button SelectAudioButton { get; private set; } = null!;
        public Button CoverButton { get; private set; } = null!;
        public Button RemoveCoverButton { get; private set; } = null!;
        public Button SaveAsButton { get; private set; } = null!;
        public Button WriteButton { get; private set; } = null!;

        public void Build(Form owner)
        {
            Dpi.Factor = owner.DeviceDpi / 96f;
            owner.SuspendLayout();

            owner.BackColor = BgApp;
            owner.ForeColor = InkPrimary;
            owner.Font = UiFonts.Body;
            Gfx.EnableDoubleBuffer(owner);

            var work = Screen.FromControl(owner).WorkingArea;
            owner.MinimumSize = new Size(Math.Min(Dpi.S(1060), work.Width), Math.Min(Dpi.S(760), work.Height));
            owner.ClientSize = new Size(
                Math.Min(Dpi.S(1408), work.Width - Dpi.S(40)),
                Math.Min(Dpi.S(820), work.Height - Dpi.S(60)));

            var shell = new BufferedTable { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = BgApp };
            shell.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Dpi.S(232)));
            shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            shell.Controls.Add(BuildRail(), 0, 0);
            shell.Controls.Add(BuildWorkspace(), 1, 0);
            owner.Controls.Add(shell);

            owner.KeyPreview = true;
            owner.KeyDown += OnOwnerKeyDown;
            owner.DragEnter += (_, e) => _banner.DropActive = e.Data?.GetDataPresent(DataFormats.FileDrop) == true;
            owner.DragLeave += (_, _) => _banner.DropActive = false;
            owner.DragDrop += (_, _) => _banner.DropActive = false;

            if (owner.IsHandleCreated) WindowChrome.Apply(owner);
            else owner.HandleCreated += (_, _) => WindowChrome.Apply(owner);

            SelectTab("track");
            owner.ResumeLayout(true);
        }

        public void SelectTab(string tab)
        {
            TrackView.Visible = tab == "track";
            FormatsView.Visible = tab == "formats";
            _navTrack.Active = tab == "track";
            _navFormats.Active = tab == "formats";
        }

        public void SetStatus(string text, StatusKind kind) => _status.SetStatus(text, kind);

        public void ShowToast(string title, string detail, StatusKind kind = StatusKind.Success, int durationMs = 3200)
        {
            if (_workspaceHost is null) return;

            _toast?.Dispose();
            var toast = new ToastBanner(title, detail, kind)
            {
                Size = new Size(Dpi.S(340), Dpi.S(68)),
                Anchor = AnchorStyles.Bottom | AnchorStyles.Right
            };
            toast.Location = new Point(
                Math.Max(Dpi.S(20), _workspaceHost.ClientSize.Width - toast.Width - Dpi.S(24)),
                Math.Max(Dpi.S(20), _workspaceHost.ClientSize.Height - toast.Height - Dpi.S(84)));

            _toast = toast;
            _workspaceHost.Controls.Add(toast);
            toast.BringToFront();

            var timer = new System.Windows.Forms.Timer { Interval = durationMs };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                timer.Dispose();
                if (!ReferenceEquals(_toast, toast)) return;
                _toast = null;
                _workspaceHost?.Controls.Remove(toast);
                toast.Dispose();
            };
            toast.Disposed += (_, _) => { timer.Stop(); timer.Dispose(); };
            timer.Start();
        }

        private void OnOwnerKeyDown(object? sender, KeyEventArgs e)
        {
            if (!e.Control) return;

            if (e.KeyCode is Keys.D1 or Keys.NumPad1) { SelectTab("track"); Consume(e); return; }
            if (e.KeyCode is Keys.D2 or Keys.NumPad2) { SelectTab("formats"); Consume(e); return; }

            Button? target = e.KeyCode switch
            {
                Keys.O => SelectAudioButton,
                Keys.S when e.Shift => SaveAsButton,
                Keys.S or Keys.Enter => WriteButton,
                _ => null
            };
            if (target is null || !target.Enabled) return;

            SelectTab("track");
            target.PerformClick();
            Consume(e);
        }

        private static void Consume(KeyEventArgs e)
        {
            e.Handled = true;
            e.SuppressKeyPress = true;
        }

        private Control BuildRail()
        {
            var rail = new RailPanel
            {
                Dock = DockStyle.Fill,
                BackColor = BgRail,
                Margin = Padding.Empty,
                Padding = new Padding(Dpi.S(16), Dpi.S(20), Dpi.S(16), Dpi.S(16))
            };

            var logo = new LogoHeader { Dock = DockStyle.Top, Height = Dpi.S(56) };
            var section = new Label
            {
                Text = "РАБОЧЕЕ ПРОСТРАНСТВО",
                Dock = DockStyle.Top,
                Height = Dpi.S(44),
                Font = UiFonts.Caption,
                ForeColor = InkMuted,
                TextAlign = ContentAlignment.BottomLeft,
                Padding = new Padding(Dpi.S(6), 0, 0, Dpi.S(8))
            };

            _navTrack = new NavButton(Glyphs.Audio, "Трек") { Dock = DockStyle.Top, Height = Dpi.S(46) };
            _navFormats = new NavButton(Glyphs.Grid, "Форматы") { Dock = DockStyle.Top, Height = Dpi.S(46) };
            _navTrack.Click += (_, _) => SelectTab("track");
            _navFormats.Click += (_, _) => SelectTab("formats");
            _tips.SetToolTip(_navTrack, "Редактор тегов  (Ctrl+1)");
            _tips.SetToolTip(_navFormats, "Поддерживаемые форматы  (Ctrl+2)");
            NavTrackButton = _navTrack;
            NavFormatsButton = _navFormats;

            var shortcuts = new ShortcutCard { Dock = DockStyle.Bottom, Height = Dpi.S(134) };
            var ver = new Label
            {
                Text = "v1.0.0-beta",
                Dock = DockStyle.Bottom,
                Height = Dpi.S(34),
                Font = UiFonts.Small,
                ForeColor = InkMuted,
                TextAlign = ContentAlignment.BottomLeft,
                Padding = new Padding(Dpi.S(6), 0, 0, 0)
            };

            rail.Controls.Add(shortcuts);
            rail.Controls.Add(ver);
            rail.Controls.Add(_navFormats);
            rail.Controls.Add(_navTrack);
            rail.Controls.Add(section);
            rail.Controls.Add(logo);
            return rail;
        }

        private Control BuildWorkspace()
        {
            var workspace = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = BgApp,
                Margin = Padding.Empty,
                Padding = new Padding(Dpi.S(28), Dpi.S(24), Dpi.S(28), Dpi.S(20))
            };
            _workspaceHost = workspace;

            TrackView = BuildTrackView();
            FormatsView = BuildFormatsView();
            workspace.Controls.Add(TrackView);
            workspace.Controls.Add(FormatsView);
            return workspace;
        }

        private Panel BuildTrackView()
        {
            var root = new BufferedTable { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4 };
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, Dpi.S(142)));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, Dpi.S(140)));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, Dpi.S(70)));

            root.Controls.Add(BuildBanner(), 0, 0);
            root.Controls.Add(BuildIoCard(), 0, 1);
            root.Controls.Add(BuildContentGrid(), 0, 2);
            root.Controls.Add(BuildFooter(), 0, 3);
            return root;
        }

        private Control BuildBanner()
        {
            TrackTitleLabel.Text = "Перетащите аудиофайл";
            TrackMetaLabel.Text = "Метаданные и обложки • конвертация через FFmpeg";
            FormatBadge.Text = "AUDIO";

            _banner = new TrackBanner(TrackTitleLabel, TrackMetaLabel, _badge)
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 0, 0, Dpi.S(14))
            };
            _cover.ImageChanged += (_, _) => _banner.Thumbnail = _cover.Image;
            return _banner;
        }

        private Control BuildIoCard()
        {
            var card = CreateCard(new Padding(Dpi.S(18), Dpi.S(14), Dpi.S(18), Dpi.S(14)));
            card.Margin = new Padding(0, 0, 0, Dpi.S(14));

            var table = new BufferedTable { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 2 };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Dpi.S(124)));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Dpi.S(188)));
            table.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
            table.RowStyles.Add(new RowStyle(SizeType.Percent, 50));

            SelectAudioButton = CreateButton("Открыть", ButtonKind.Primary, Glyphs.Open);
            SaveAsButton = CreateButton("Сохранить как", ButtonKind.Secondary, Glyphs.SaveAs);
            _tips.SetToolTip(SelectAudioButton, "Открыть аудиофайл  (Ctrl+O)");
            _tips.SetToolTip(SaveAsButton, "Выбрать путь для результата  (Ctrl+Shift+S)");

            AddIoRow(table, 0, Glyphs.Audio, "Источник", SourcePath, SelectAudioButton,
                "Перетащите файл в окно или нажмите «Открыть»", muted: false);
            AddIoRow(table, 1, Glyphs.Folder, "Назначение", OutputPath, SaveAsButton,
                "Выходной файл или формат для конвертации…", muted: true);

            card.Controls.Add(table);
            return card;
        }

        private void AddIoRow(TableLayoutPanel table, int row, string glyph, string caption,
            TextBox box, Button button, string placeholder, bool muted)
        {
            StyleField(box);
            box.ReadOnly = true;
            box.PlaceholderText = placeholder;
            box.AccessibleName = caption;
            box.ForeColor = muted ? InkMuted : InkPrimary;
            box.TextChanged += (_, _) =>
            {
                _tips.SetToolTip(box, box.Text);
                if (box.TextLength == 0) return;
                box.SelectionStart = box.TextLength;
                box.ScrollToCaret();
            };

            var label = new GlyphLabel(glyph, caption) { Dock = DockStyle.Fill, Margin = Padding.Empty };
            var host = new FieldHost(box)
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, Dpi.S(4), Dpi.S(12), Dpi.S(4)),
                Cursor = Cursors.Default
            };
            button.Dock = DockStyle.Fill;
            button.Margin = new Padding(0, Dpi.S(4), 0, Dpi.S(4));

            table.Controls.Add(label, 0, row);
            table.Controls.Add(host, 1, row);
            table.Controls.Add(button, 2, row);
        }

        private Control BuildContentGrid()
        {
            var grid = new BufferedTable { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 62));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38));
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            grid.Controls.Add(BuildTagsCard(), 0, 0);
            grid.Controls.Add(BuildCoverCard(), 1, 0);
            return grid;
        }

        private Control BuildTagsCard()
        {
            var card = CreateCard(new Padding(Dpi.S(20), Dpi.S(18), Dpi.S(20), Dpi.S(12)));
            card.Margin = new Padding(0, 0, Dpi.S(8), 0);

            var header = new CardHeader(Glyphs.Tag, "Метаданные", "Метаданные · теги трека");
            var table = new BufferedTable
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 5,
                AutoScroll = false,
                GrowStyle = TableLayoutPanelGrowStyle.FixedSize,
                Padding = new Padding(0, Dpi.S(4), 0, 0)
            };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

            (string Name, int Column, bool Span, bool Numeric, string Hint)[] layout =
            [
                ("Исполнитель", 0, true, false, "Имя артиста"),
                ("Название", 0, true, false, "Название трека"),
                ("Альбом", 0, true, false, "Название альбома"),
                ("Номер композиции", 0, false, true, "1 или 1/12"),
                ("Номер диска", 1, false, true, "1 или 1/2"),
                ("Жанр", 0, false, false, "Например, Electronic"),
                ("Композитор", 1, false, false, "Автор музыки")
            ];

            int row = -1;
            foreach (var field in layout)
            {
                if (field.Column == 0)
                {
                    row++;
                    table.RowStyles.Add(new RowStyle(SizeType.Percent, 20));
                }

                var box = new TextBox { PlaceholderText = field.Hint, AccessibleName = field.Name };
                StyleField(box);
                if (field.Numeric)
                {
                    box.MaxLength = 9;
                    box.KeyPress += (_, e) =>
                    {
                        if (!char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar) && e.KeyChar != '/')
                            e.Handled = true;
                    };
                }

                var block = CreateFieldBlock(field.Name, box);
                block.Margin = field.Span ? Padding.Empty
                    : field.Column == 0 ? new Padding(0, 0, Dpi.S(7), 0)
                    : new Padding(Dpi.S(7), 0, 0, 0);

                table.Controls.Add(block, field.Column, row);
                if (field.Span) table.SetColumnSpan(block, 2);
                Fields[field.Name] = box;
            }

            card.Controls.Add(table);
            card.Controls.Add(header);
            return card;
        }

        private Control BuildCoverCard()
        {
            var card = CreateCard(new Padding(Dpi.S(20), Dpi.S(18), Dpi.S(20), Dpi.S(18)));
            card.Margin = new Padding(Dpi.S(8), 0, 0, 0);

            var header = new CardHeader(Glyphs.Picture, "Обложка", "Встраивается в файл");
            _cover.Dock = DockStyle.Fill;
            _cover.AccessibleName = "Превью обложки";

            CoverButton = CreateButton("Выбрать обложку", ButtonKind.Secondary, Glyphs.Picture);
            CoverButton.Dock = DockStyle.Bottom;
            CoverButton.Height = Dpi.S(42);
            RemoveCoverButton = CreateButton("Убрать обложку", ButtonKind.DangerGhost, Glyphs.Delete);
            RemoveCoverButton.Dock = DockStyle.Bottom;
            RemoveCoverButton.Height = Dpi.S(38);
            _tips.SetToolTip(CoverButton, "JPG или PNG");

            var actions = new Panel { Dock = DockStyle.Bottom, Height = Dpi.S(102), Padding = new Padding(0, Dpi.S(14), 0, 0) };
            actions.Controls.Add(CoverButton);
            actions.Controls.Add(new Panel { Dock = DockStyle.Bottom, Height = Dpi.S(8) });
            actions.Controls.Add(RemoveCoverButton);

            card.Controls.Add(_cover);
            card.Controls.Add(actions);
            card.Controls.Add(header);
            return card;
        }

        private Control BuildFooter()
        {
            var bar = new BufferedTable
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                Padding = new Padding(0, Dpi.S(16), 0, 0)
            };
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Dpi.S(240)));
            bar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            _status.Text = "Готово";
            _status.Dock = DockStyle.Fill;
            _status.Margin = Padding.Empty;

            WriteButton = CreateButton("Сохранить", ButtonKind.Success, Glyphs.Save);
            WriteButton.Font = UiFonts.ButtonLarge;
            WriteButton.Dock = DockStyle.Fill;
            WriteButton.Margin = Padding.Empty;
            _tips.SetToolTip(WriteButton, "Сохранить метаданные или конвертировать  (Ctrl+Enter)");

            bar.Controls.Add(_status, 0, 0);
            bar.Controls.Add(WriteButton, 1, 0);
            return bar;
        }

        private Panel BuildFormatsView()
        {
            var root = new Panel { Dock = DockStyle.Fill, BackColor = BgApp };
            var header = new PageHeader("Поддерживаемые форматы",
                "Метаданные и обложки читаются и записываются через TagLibSharp2. Конвертация между форматами выполняется через FFmpeg (ffmpeg.exe в PATH или рядом с программой).")
            { Dock = DockStyle.Top, Height = Dpi.S(100) };

            var grid = new BufferedTable { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 2 };
            for (int i = 0; i < 4; i++) grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 50));

            var mp3 = new FormatTile("MP3", "ID3v2",
                "Чтение и запись метаданных. Конвертация в MP4, FLAC, OGG, OPUS, WAV, AIFF и обратно.",
                canWrite: true, featured: true,
                [("Расширение", ".mp3"), ("Метаданные", "Чтение / запись"), ("Конвертация", "FFmpeg")]);
            grid.Controls.Add(mp3, 0, 0);
            grid.SetColumnSpan(mp3, 2);

            (string Name, string Container, string Extensions, string Cover)[] formats =
            [
                ("MP4 / M4A", "MP4 · AAC / ALAC", ".mp4 · .m4a", "covr"),
                ("FLAC", "FLAC · Vorbis Comment", ".flac", "PICTURE"),
                ("OGG / OPUS", "Ogg Vorbis / Opus", ".ogg · .oga · .opus", "PICTURE"),
                ("WAV", "RIFF · ID3v2", ".wav", "ID3 APIC"),
                ("AIFF", "AIFF · ID3", ".aiff · .aif", "ID3 APIC"),
                ("Конвертация", "FFmpeg", "MP3 ↔ MP4 ↔ другие", "По поддержке формата")
            ];
            int slot = 2;
            foreach (var (name, container, extensions, cover) in formats)
            {
                bool isConversion = name == "Конвертация";
                var tile = new FormatTile(name, container,
                    isConversion
                        ? "Выберите другой формат в поле «Назначение» и нажмите «Сохранить»."
                        : "Чтение и запись метаданных и обложек.",
                    canWrite: true, featured: false,
                    [("Расширения", extensions), ("Обложка", cover),
                     ("Режим", isConversion ? "Конвертация" : "Метаданные")]);
                grid.Controls.Add(tile, slot % 4, slot / 4);
                slot++;
            }

            root.Controls.Add(grid);
            root.Controls.Add(header);
            return root;
        }

        private static Control CreateFieldBlock(string caption, TextBox box)
        {
            var block = new Panel { Dock = DockStyle.Fill };
            var host = new FieldHost(box) { Dock = DockStyle.Top, Height = Dpi.S(40) };
            var label = new Label
            {
                Text = caption,
                Dock = DockStyle.Top,
                Height = Dpi.S(22),
                Font = UiFonts.FieldCaption,
                ForeColor = InkMuted,
                TextAlign = ContentAlignment.TopLeft,
                Padding = new Padding(Dpi.S(2), 0, 0, 0),
                UseMnemonic = false
            };
            label.Click += (_, _) => box.Focus();
            block.Controls.Add(host);
            block.Controls.Add(label);
            return block;
        }

        private static RoundedPanel CreateCard(Padding padding) => new()
        {
            Dock = DockStyle.Fill,
            BackColor = BgCard,
            BorderColor = Stroke,
            Radius = Dpi.S(18),
            Padding = padding
        };

        private static ModernButton CreateButton(string text, ButtonKind kind, string? glyph) =>
            new() { Text = text, Kind = kind, Glyph = glyph };

        private static void StyleField(TextBox box)
        {
            box.BackColor = BgField;
            box.ForeColor = InkPrimary;
            box.BorderStyle = BorderStyle.None;
            box.Font = UiFonts.Body;
        }

        private static ToolTip CreateTips()
        {
            var tips = new ToolTip { OwnerDraw = true, InitialDelay = 450, ReshowDelay = 120, AutoPopDelay = 10000 };
            tips.Popup += (_, e) =>
            {
                string? raw = e.AssociatedControl is { } c ? tips.GetToolTip(c) : null;
                string text = raw ?? string.Empty;
                var size = TextRenderer.MeasureText(text, UiFonts.Small);
                e.ToolTipSize = new Size(size.Width + Dpi.S(20), size.Height + Dpi.S(12));
            };
            tips.Draw += (_, e) =>
            {
                using var bg = new SolidBrush(BgField);
                using var pen = new Pen(Stroke);
                e.Graphics.FillRectangle(bg, e.Bounds);
                e.Graphics.DrawRectangle(pen, e.Bounds.X, e.Bounds.Y, e.Bounds.Width - 1, e.Bounds.Height - 1);
                TextRenderer.DrawText(e.Graphics, e.ToolTipText, UiFonts.Small, e.Bounds, InkPrimary,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            };
            return tips;
        }
    }

    internal static class Dpi
    {
        public static float Factor { get; set; } = 1f;
        public static int S(int value) => (int)Math.Round(value * Factor);
        public static float S(float value) => value * Factor;
    }

    internal static class Glyphs
    {
        public const string Audio = "\uE8D6";
        public const string Grid = "\uE8A9";
        public const string Open = "\uE8E5";
        public const string SaveAs = "\uE792";
        public const string Save = "\uE74E";
        public const string Picture = "\uE8B9";
        public const string Delete = "\uE74D";
        public const string Check = "\uE73E";
        public const string Lock = "\uE72E";
        public const string Tag = "\uE8EC";
        public const string Folder = "\uE8B7";
    }

    internal static class UiFonts
    {
        private static readonly HashSet<string> Installed = LoadInstalled();

        public static readonly Font Body = new("Segoe UI", 10f);
        public static readonly Font Small = new("Segoe UI", 9f);
        public static readonly Font FieldCaption = new("Segoe UI", 9f);
        public static readonly Font Caption = new("Segoe UI Semibold", 7.5f);
        public static readonly Font Key = new("Segoe UI Semibold", 7.5f);
        public static readonly Font Button = new("Segoe UI Semibold", 9.5f);
        public static readonly Font ButtonLarge = new("Segoe UI Semibold", 10.5f);
        public static readonly Font H2 = new("Segoe UI Semibold", 11.5f);
        public static readonly Font Logo = new("Segoe UI Semibold", 15f);
        public static readonly Font Title = new("Segoe UI Semibold", 20f);
        public static readonly Font Display = new("Segoe UI Semibold", 24f);
        public static readonly Font Mono = new(Pick("Cascadia Mono", "Consolas"), 9.5f, FontStyle.Bold);
        public static readonly Font Icon = new(Pick("Segoe Fluent Icons", "Segoe MDL2 Assets"), 11f);
        public static readonly Font IconSmall = new(Pick("Segoe Fluent Icons", "Segoe MDL2 Assets"), 9f);
        public static readonly Font IconLarge = new(Pick("Segoe Fluent Icons", "Segoe MDL2 Assets"), 26f);

        private static HashSet<string> LoadInstalled()
        {
            using var collection = new InstalledFontCollection();
            return new HashSet<string>(collection.Families.Select(f => f.Name), StringComparer.OrdinalIgnoreCase);
        }

        private static string Pick(params string[] names) =>
            names.FirstOrDefault(Installed.Contains) ?? names[^1];
    }

    internal static class Gfx
    {
        public const TextFormatFlags Line =
            TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis;

        public static GraphicsPath Round(RectangleF r, float radius)
        {
            var path = new GraphicsPath();
            float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            if (d <= 0.5f)
            {
                path.AddRectangle(r);
                return path;
            }
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static Color Mix(Color a, Color b, float t)
        {
            t = Math.Clamp(t, 0f, 1f);
            return Color.FromArgb(
                (int)(a.A + (b.A - a.A) * t),
                (int)(a.R + (b.R - a.R) * t),
                (int)(a.G + (b.G - a.G) * t),
                (int)(a.B + (b.B - a.B) * t));
        }

        public static Color Alpha(Color c, int alpha) => Color.FromArgb(Math.Clamp(alpha, 0, 255), c);

        public static Color SurfaceBehind(Control control)
        {
            Control? p = control.Parent;
            while (p != null && p.BackColor.A < 255) p = p.Parent;
            return p?.BackColor ?? DashboardUi.BgApp;
        }

        public static void HighQuality(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.CompositingQuality = CompositingQuality.HighQuality;
        }

        public static void EnableDoubleBuffer(Control control) =>
            typeof(Control).GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic)
                ?.SetValue(control, true);

        public static void DrawKeys(Graphics g, int right, int centerY, IReadOnlyList<string> keys)
        {
            int h = Dpi.S(20), gap = Dpi.S(4), padX = Dpi.S(6);
            var widths = new int[keys.Count];
            int total = 0;
            for (int i = 0; i < keys.Count; i++)
            {
                widths[i] = Math.Max(h, TextRenderer.MeasureText(g, keys[i], UiFonts.Key, Size.Empty, TextFormatFlags.NoPadding).Width + padX * 2);
                total += widths[i] + (i > 0 ? gap : 0);
            }

            int x = right - total;
            using var fill = new SolidBrush(DashboardUi.BgField);
            using var pen = new Pen(DashboardUi.Stroke);
            for (int i = 0; i < keys.Count; i++)
            {
                var r = new Rectangle(x, centerY - h / 2, widths[i], h);
                using var path = Round(new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1), Dpi.S(5));
                g.FillPath(fill, path);
                g.DrawPath(pen, path);
                TextRenderer.DrawText(g, keys[i], UiFonts.Key, r, DashboardUi.InkPrimary,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                x += widths[i] + gap;
            }
        }

        public static int MeasureChip(Graphics g, string? glyph, string text)
        {
            int padX = Dpi.S(10);
            int gw = glyph is null ? 0 : TextRenderer.MeasureText(g, glyph, UiFonts.IconSmall, Size.Empty, TextFormatFlags.NoPadding).Width;
            int gap = glyph is null ? 0 : Dpi.S(6);
            int tw = TextRenderer.MeasureText(g, text, UiFonts.Small, Size.Empty, TextFormatFlags.NoPadding).Width;
            return padX * 2 + gw + gap + tw;
        }

        public static int DrawChip(Graphics g, int x, int y, string? glyph, string text, Color ink, Color fill)
        {
            int h = Dpi.S(24), padX = Dpi.S(10);
            int gw = glyph is null ? 0 : TextRenderer.MeasureText(g, glyph, UiFonts.IconSmall, Size.Empty, TextFormatFlags.NoPadding).Width;
            int gap = glyph is null ? 0 : Dpi.S(6);
            int tw = TextRenderer.MeasureText(g, text, UiFonts.Small, Size.Empty, TextFormatFlags.NoPadding).Width;
            int w = padX * 2 + gw + gap + tw;

            using (var path = Round(new RectangleF(x, y, w, h), h / 2f))
            using (var brush = new SolidBrush(fill))
                g.FillPath(brush, path);

            if (glyph is not null)
                TextRenderer.DrawText(g, glyph, UiFonts.IconSmall, new Rectangle(x + padX, y, gw + 1, h), ink, Line);
            TextRenderer.DrawText(g, text, UiFonts.Small, new Rectangle(x + padX + gw + gap, y, tw + 2, h), ink, Line);
            return w;
        }
    }

    internal static class WindowChrome
    {
        private const int DwmwaUseImmersiveDarkMode = 20;
        private const int DwmwaWindowCornerPreference = 33;
        private const int DwmwaBorderColor = 34;
        private const int DwmwaCaptionColor = 35;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        public static void Apply(Form form)
        {
            try
            {
                Set(form.Handle, DwmwaUseImmersiveDarkMode, 1);
                Set(form.Handle, DwmwaWindowCornerPreference, 2);
                Set(form.Handle, DwmwaCaptionColor, ToColorRef(DashboardUi.BgRail));
                Set(form.Handle, DwmwaBorderColor, ToColorRef(DashboardUi.Stroke));
            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
        }

        private static void Set(IntPtr hwnd, int attribute, int value) =>
            DwmSetWindowAttribute(hwnd, attribute, ref value, sizeof(int));

        private static int ToColorRef(Color c) => c.R | (c.G << 8) | (c.B << 16);
    }

    internal sealed class HoverAnimator : IDisposable
    {
        private readonly System.Windows.Forms.Timer _timer = new() { Interval = 15 };
        private readonly Control _owner;
        private float _target;

        public float Value { get; private set; }

        public HoverAnimator(Control owner)
        {
            _owner = owner;
            _timer.Tick += (_, _) =>
            {
                const float step = 0.14f;
                Value = _target > Value ? Math.Min(_target, Value + step) : Math.Max(_target, Value - step);
                _owner.Invalidate();
                if (Math.Abs(Value - _target) < 0.001f) _timer.Stop();
            };
            owner.MouseEnter += (_, _) => To(1f);
            owner.MouseLeave += (_, _) => To(0f);
        }

        public void To(float target)
        {
            _target = target;
            if (!SystemInformation.UIEffectsEnabled)
            {
                Value = target;
                _owner.Invalidate();
                return;
            }
            if (Math.Abs(Value - target) > 0.001f) _timer.Start();
        }

        public void Dispose() => _timer.Dispose();
    }

    internal sealed class BufferedTable : TableLayoutPanel
    {
        public BufferedTable()
        {
            DoubleBuffered = true;
            Margin = Padding.Empty;
            Padding = Padding.Empty;
        }
    }

    internal class RoundedPanel : Panel
    {
        public int Radius { get; set; } = Dpi.S(16);
        public Color BorderColor { get; set; } = Color.Empty;

        public RoundedPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor, true);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Gfx.SurfaceBehind(this));
            if (Width < 2 || Height < 2) return;

            Gfx.HighQuality(g);
            var r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using var path = Gfx.Round(r, Radius);
            PaintSurface(g, path, r);

            if (BorderColor.IsEmpty) return;
            using var pen = new Pen(BorderColor, 1f);
            g.DrawPath(pen, path);
        }

        protected virtual void PaintSurface(Graphics g, GraphicsPath path, RectangleF r)
        {
            using var brush = new SolidBrush(BackColor);
            g.FillPath(brush, path);
        }
    }

    internal sealed class RailPanel : Panel
    {
        public RailPanel() => DoubleBuffered = true;

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using var pen = new Pen(DashboardUi.Stroke);
            e.Graphics.DrawLine(pen, Width - 1, 0, Width - 1, Height);
        }
    }

    internal sealed class FieldHost : RoundedPanel
    {
        private readonly TextBox _box;
        private bool _hover;

        public FieldHost(TextBox box)
        {
            _box = box;
            Radius = Dpi.S(10);
            BackColor = DashboardUi.BgField;
            Cursor = Cursors.IBeam;
            box.BorderStyle = BorderStyle.None;
            box.BackColor = BackColor;
            Controls.Add(box);

            box.GotFocus += (_, _) => Invalidate();
            box.LostFocus += (_, _) => Invalidate();
            box.MouseEnter += (_, _) => SetHover(true);
            box.MouseLeave += (_, _) => SetHover(IsPointerInside());
            MouseEnter += (_, _) => SetHover(true);
            MouseLeave += (_, _) => SetHover(IsPointerInside());
            Click += (_, _) => box.Focus();
        }

        private bool IsPointerInside() => ClientRectangle.Contains(PointToClient(Cursor.Position));

        private void SetHover(bool value)
        {
            if (_hover == value) return;
            _hover = value;
            Invalidate();
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            int pad = Dpi.S(12);
            int h = _box.PreferredHeight;
            _box.SetBounds(pad, Math.Max(0, (Height - h) / 2), Math.Max(0, Width - pad * 2), h);
        }

        protected override void PaintSurface(Graphics g, GraphicsPath path, RectangleF r)
        {
            base.PaintSurface(g, path, r);
            bool focused = _box.Focused && !_box.ReadOnly;
            Color stroke = focused ? DashboardUi.AccentViolet
                : _hover ? Gfx.Mix(DashboardUi.Stroke, DashboardUi.InkMuted, 0.35f)
                : DashboardUi.Stroke;

            using var pen = new Pen(stroke, focused ? Dpi.S(1.5f) : 1f);
            g.DrawPath(pen, path);
            if (!focused) return;

            var inner = RectangleF.Inflate(r, -Dpi.S(2f), -Dpi.S(2f));
            using var innerPath = Gfx.Round(inner, Radius - Dpi.S(2));
            using var glow = new Pen(Gfx.Alpha(DashboardUi.AccentViolet, 60), Dpi.S(2f));
            g.DrawPath(glow, innerPath);
        }
    }

    internal enum ButtonKind { Primary, Secondary, Success, DangerGhost }

    internal sealed class ModernButton : Button
    {
        private readonly HoverAnimator _hover;
        private bool _pressed;

        public ButtonKind Kind { get; set; } = ButtonKind.Secondary;
        public string? Glyph { get; set; }
        public int Radius { get; set; } = Dpi.S(10);

        public ModernButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Cursor = Cursors.Hand;
            Font = UiFonts.Button;
            ForeColor = DashboardUi.InkPrimary;
            UseMnemonic = false;
            _hover = new HoverAnimator(this);
        }

        protected override void OnMouseDown(MouseEventArgs mevent)
        {
            base.OnMouseDown(mevent);
            if (mevent.Button != MouseButtons.Left) return;
            _pressed = true;
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs mevent)
        {
            base.OnMouseUp(mevent);
            _pressed = false;
            Invalidate();
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            Cursor = Enabled ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            var g = pevent.Graphics;
            g.Clear(Gfx.SurfaceBehind(this));
            if (Width < 4 || Height < 4) return;
            Gfx.HighQuality(g);

            var r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            if (_pressed) r.Inflate(-1f, -1f);
            using var path = Gfx.Round(r, Radius);

            var (fill, stroke, ink) = ResolveColors();
            if (Kind == ButtonKind.DangerGhost)
            {
                using var brush = new SolidBrush(fill);
                g.FillPath(brush, path);
            }
            else
            {
                using var brush = new LinearGradientBrush(r, Gfx.Mix(fill, Color.White, 0.07f), Gfx.Mix(fill, Color.Black, 0.07f), 90f);
                g.FillPath(brush, path);
            }
            using (var pen = new Pen(stroke)) g.DrawPath(pen, path);

            if (Focused && ShowFocusCues)
            {
                using var ringPath = Gfx.Round(RectangleF.Inflate(r, -Dpi.S(2f), -Dpi.S(2f)), Radius - Dpi.S(2));
                using var ring = new Pen(Gfx.Alpha(DashboardUi.AccentCyan, 210), Dpi.S(1.5f));
                g.DrawPath(ring, ringPath);
            }

            DrawContent(g, ink);
        }

        private (Color Fill, Color Stroke, Color Ink) ResolveColors()
        {
            float h = _hover.Value;
            Color baseColor = Kind switch
            {
                ButtonKind.Primary => DashboardUi.AccentViolet,
                ButtonKind.Success => DashboardUi.AccentGreen,
                ButtonKind.DangerGhost => DashboardUi.AccentRed,
                _ => DashboardUi.BgField
            };

            if (!Enabled)
            {
                return Kind == ButtonKind.DangerGhost
                    ? (Color.Transparent, DashboardUi.Stroke, Gfx.Mix(DashboardUi.InkMuted, DashboardUi.BgCard, 0.35f))
                    : (Gfx.Mix(baseColor, DashboardUi.BgCard, 0.65f), DashboardUi.Stroke, Gfx.Mix(DashboardUi.InkMuted, DashboardUi.BgCard, 0.25f));
            }

            if (Kind == ButtonKind.DangerGhost)
            {
                int a = (int)(14 + 34 * h) + (_pressed ? 30 : 0);
                return (Gfx.Alpha(baseColor, a), Gfx.Alpha(baseColor, (int)(80 + 100 * h)), Gfx.Mix(baseColor, DashboardUi.InkPrimary, 0.3f));
            }

            Color fill = Gfx.Mix(baseColor, Color.White, (Kind == ButtonKind.Secondary ? 0.07f : 0.12f) * h);
            if (_pressed) fill = Gfx.Mix(fill, Color.Black, 0.18f);
            Color stroke = Kind == ButtonKind.Secondary
                ? Gfx.Mix(DashboardUi.Stroke, DashboardUi.InkMuted, 0.35f * h)
                : Gfx.Mix(baseColor, Color.White, 0.18f);
            return (fill, stroke, ForeColor);
        }

        private void DrawContent(Graphics g, Color ink)
        {
            Size glyphSize = string.IsNullOrEmpty(Glyph)
                ? Size.Empty
                : TextRenderer.MeasureText(g, Glyph, UiFonts.Icon, Size.Empty, TextFormatFlags.NoPadding);
            Size textSize = TextRenderer.MeasureText(g, Text, Font, Size.Empty, TextFormatFlags.NoPadding);
            int gap = glyphSize.IsEmpty ? 0 : Dpi.S(8);
            int total = glyphSize.Width + gap + textSize.Width;
            int x = Math.Max(Dpi.S(12), (Width - total) / 2);
            int y = _pressed ? 1 : 0;

            if (!glyphSize.IsEmpty)
                TextRenderer.DrawText(g, Glyph, UiFonts.Icon, new Rectangle(x, y, glyphSize.Width + 1, Height), ink, Gfx.Line);

            int textX = x + glyphSize.Width + gap;
            TextRenderer.DrawText(g, Text, Font, new Rectangle(textX, y, Math.Max(0, Width - textX - Dpi.S(10)), Height), ink, Gfx.Line);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _hover.Dispose();
            base.Dispose(disposing);
        }
    }

    internal sealed class NavButton : Button
    {
        private readonly HoverAnimator _hover;
        private readonly string _glyph;
        private bool _active;

        public bool Active
        {
            get => _active;
            set
            {
                if (_active == value) return;
                _active = value;
                AccessibleDescription = value ? "Текущий раздел" : null;
                Invalidate();
            }
        }

        public NavButton(string glyph, string text)
        {
            _glyph = glyph;
            Text = text;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Cursor = Cursors.Hand;
            Font = UiFonts.Button;
            _hover = new HoverAnimator(this);
        }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            var g = pevent.Graphics;
            g.Clear(Gfx.SurfaceBehind(this));
            Gfx.HighQuality(g);

            var r = new RectangleF(0.5f, Dpi.S(3) + 0.5f, Width - 1f, Height - Dpi.S(6) - 1f);
            float t = _active ? 1f : _hover.Value * 0.6f;
            if (t > 0)
            {
                using var path = Gfx.Round(r, Dpi.S(10));
                using var brush = new SolidBrush(Gfx.Mix(DashboardUi.BgRail, DashboardUi.BgField, t));
                g.FillPath(brush, path);
            }

            if (_active)
            {
                float barH = r.Height * 0.5f;
                var bar = new RectangleF(r.X + Dpi.S(4), r.Y + (r.Height - barH) / 2, Dpi.S(3), barH);
                using var barPath = Gfx.Round(bar, Dpi.S(1.5f));
                using var barBrush = new LinearGradientBrush(bar, DashboardUi.AccentViolet, DashboardUi.AccentCyan, 90f);
                g.FillPath(barBrush, barPath);
            }

            if (Focused && ShowFocusCues)
            {
                using var ringPath = Gfx.Round(r, Dpi.S(10));
                using var ring = new Pen(Gfx.Alpha(DashboardUi.AccentCyan, 200), Dpi.S(1.5f));
                g.DrawPath(ring, ringPath);
            }

            Color glyphInk = _active ? DashboardUi.AccentCyan : Gfx.Mix(DashboardUi.InkMuted, DashboardUi.InkPrimary, _hover.Value * 0.5f);
            Color textInk = _active ? DashboardUi.InkPrimary : Gfx.Mix(DashboardUi.InkMuted, DashboardUi.InkPrimary, _hover.Value);
            TextRenderer.DrawText(g, _glyph, UiFonts.Icon, new Rectangle(Dpi.S(18), 0, Dpi.S(22), Height), glyphInk, Gfx.Line);
            TextRenderer.DrawText(g, Text, Font, new Rectangle(Dpi.S(48), 0, Width - Dpi.S(56), Height), textInk, Gfx.Line);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _hover.Dispose();
            base.Dispose(disposing);
        }
    }

    internal sealed class PillLabel : Label
    {
        public PillLabel()
        {
            SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Color.Transparent;
            AutoSize = false;
            UseMnemonic = false;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Gfx.HighQuality(g);
            var r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using var path = Gfx.Round(r, r.Height / 2f);
            using var fill = new SolidBrush(Color.FromArgb(80, 8, 8, 20));
            using var pen = new Pen(Color.FromArgb(90, 255, 255, 255));
            g.FillPath(fill, path);
            g.DrawPath(pen, path);
            TextRenderer.DrawText(g, Text, Font, ClientRectangle, ForeColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        }
    }

    internal sealed class StatusIndicatorLabel : Label
    {
        private readonly System.Windows.Forms.Timer _pulse = new() { Interval = 40 };
        private StatusKind _kind = StatusKind.Idle;
        private bool _explicit;
        private float _phase;

        public StatusKind Kind
        {
            get => _kind;
            set
            {
                _kind = value;
                if (value == StatusKind.Busy && SystemInformation.UIEffectsEnabled) _pulse.Start();
                else _pulse.Stop();
                Invalidate();
            }
        }

        public StatusIndicatorLabel()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            AutoSize = false;
            UseMnemonic = false;
            Font = UiFonts.Body;
            ForeColor = DashboardUi.InkMuted;
            _pulse.Tick += (_, _) =>
            {
                _phase = (_phase + 0.08f) % 1f;
                Invalidate();
            };
        }

        public void SetStatus(string text, StatusKind kind)
        {
            _explicit = true;
            Text = text;
            _explicit = false;
            Kind = kind;
        }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            if (!_explicit) Kind = Infer(Text);
            AccessibleName = $"Статус: {Text}";
            Invalidate();
        }

        private static StatusKind Infer(string text)
        {
            string t = text.Trim().ToLowerInvariant();
            static bool Has(string s, params string[] parts) => parts.Any(s.Contains);

            if (Has(t, "ошиб", "error", "не удалось", "fail", "невозмож")) return StatusKind.Error;
            if (Has(t, "предупр", "внимани", "warn", "не поддерж", "отключ")) return StatusKind.Warning;
            if (t.EndsWith("...") || t.EndsWith("…")) return StatusKind.Busy;
            if (Has(t, "успеш", "записан", "сохран", "загружен", "заверш", "done", "saved")) return StatusKind.Success;
            if (Has(t, "загрузка", "обработ", "чтение", "запись")) return StatusKind.Busy;
            return StatusKind.Idle;
        }

        private Color DotColor => _kind switch
        {
            StatusKind.Busy => DashboardUi.AccentViolet,
            StatusKind.Success => DashboardUi.AccentGreen,
            StatusKind.Warning => DashboardUi.AccentAmber,
            StatusKind.Error => DashboardUi.AccentRed,
            _ => DashboardUi.AccentCyan
        };

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            Gfx.HighQuality(g);

            float cx = Dpi.S(9f), cy = Height / 2f, dot = Dpi.S(4f);
            float glow = _kind == StatusKind.Busy ? dot + Dpi.S(6f) * _phase : dot + Dpi.S(4f);
            int glowAlpha = _kind == StatusKind.Busy ? (int)(110 * (1 - _phase)) : 50;

            using (var g1 = new SolidBrush(Gfx.Alpha(DotColor, glowAlpha)))
                g.FillEllipse(g1, cx - glow, cy - glow, glow * 2, glow * 2);
            using (var g2 = new SolidBrush(DotColor))
                g.FillEllipse(g2, cx - dot, cy - dot, dot * 2, dot * 2);

            Color ink = _kind is StatusKind.Error or StatusKind.Warning
                ? Gfx.Mix(DotColor, DashboardUi.InkPrimary, 0.35f)
                : ForeColor;
            TextRenderer.DrawText(g, Text, Font, new Rectangle(Dpi.S(26), 0, Width - Dpi.S(30), Height), ink, Gfx.Line);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _pulse.Dispose();
            base.Dispose(disposing);
        }
    }

    internal sealed class CoverBox : PictureBox
    {
        private Image? _lastImage;

        public event EventHandler? ImageChanged;

        public CoverBox()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            SizeMode = PictureBoxSizeMode.Zoom;
            BackColor = DashboardUi.BgField;
        }

        protected override void OnPaint(PaintEventArgs pe)
        {
            if (!ReferenceEquals(Image, _lastImage))
            {
                _lastImage = Image;
                ImageChanged?.Invoke(this, EventArgs.Empty);
            }

            var g = pe.Graphics;
            g.Clear(Gfx.SurfaceBehind(this));
            int side = Math.Min(Width, Height) - 1;
            if (side < 8) return;
            Gfx.HighQuality(g);

            var square = new RectangleF((Width - side) / 2f, (Height - side) / 2f, side, side);
            using var path = Gfx.Round(square, Dpi.S(14));
            using (var bg = new SolidBrush(BackColor)) g.FillPath(bg, path);

            if (Image is null) DrawPlaceholder(g, path, square);
            else DrawImage(g, path, square, Image);
        }

        private static void DrawPlaceholder(Graphics g, GraphicsPath path, RectangleF square)
        {
            using (var dashed = new Pen(Gfx.Alpha(DashboardUi.InkMuted, 80), Dpi.S(1.5f)) { DashPattern = [4f, 4f] })
                g.DrawPath(dashed, path);

            int cy = (int)(square.Y + square.Height / 2);
            var area = Rectangle.Round(square);
            TextRenderer.DrawText(g, Glyphs.Picture, UiFonts.IconLarge,
                new Rectangle(area.X, cy - Dpi.S(56), area.Width, Dpi.S(48)), DashboardUi.InkMuted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, "Нет обложки", UiFonts.Button,
                new Rectangle(area.X, cy + Dpi.S(2), area.Width, Dpi.S(22)), DashboardUi.InkPrimary,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            TextRenderer.DrawText(g, "JPG или PNG", UiFonts.Small,
                new Rectangle(area.X, cy + Dpi.S(24), area.Width, Dpi.S(20)), DashboardUi.InkMuted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        private static void DrawImage(Graphics g, GraphicsPath path, RectangleF square, Image image)
        {
            int w, h;
            try
            {
                w = image.Width;
                h = image.Height;
            }
            catch (ArgumentException)
            {
                return;
            }

            float scale = Math.Min(square.Width / w, square.Height / h);
            var dest = new RectangleF(
                square.X + (square.Width - w * scale) / 2,
                square.Y + (square.Height - h * scale) / 2,
                w * scale, h * scale);

            var state = g.Save();
            g.SetClip(path);
            g.DrawImage(image, dest);
            g.Restore(state);

            using (var pen = new Pen(Color.FromArgb(40, 255, 255, 255))) g.DrawPath(pen, path);

            int pad = Dpi.S(10);
            Gfx.DrawChip(g, (int)square.X + pad, (int)square.Bottom - pad - Dpi.S(24), null,
                $"{w}×{h}", DashboardUi.InkPrimary, Color.FromArgb(170, 12, 13, 19));
        }
    }

    internal sealed class TrackBanner : RoundedPanel
    {
        private readonly Label _title;
        private readonly Label _meta;
        private readonly Label _badge;
        private Rectangle _thumbRect;
        private Image? _thumbnail;
        private bool _dropActive;

        public Image? Thumbnail
        {
            get => _thumbnail;
            set
            {
                _thumbnail = value;
                Invalidate(true);
            }
        }

        public bool DropActive
        {
            get => _dropActive;
            set
            {
                if (_dropActive == value) return;
                _dropActive = value;
                Invalidate(true);
            }
        }

        public TrackBanner(Label title, Label meta, Label badge)
        {
            _title = title;
            _meta = meta;
            _badge = badge;
            Radius = Dpi.S(20);
            BackColor = DashboardUi.AccentViolet;

            foreach (var label in new[] { title, meta })
            {
                label.BackColor = Color.Transparent;
                label.AutoSize = false;
                label.AutoEllipsis = true;
                label.UseMnemonic = false;
                label.TextAlign = ContentAlignment.MiddleLeft;
            }
            title.Font = UiFonts.Title;
            title.ForeColor = Color.White;
            meta.Font = UiFonts.Small;
            meta.ForeColor = Color.FromArgb(236, 232, 255);
            badge.Font = UiFonts.Mono;
            badge.ForeColor = Color.White;

            Controls.AddRange(new Control[] { title, meta, badge });
            badge.TextChanged += (_, _) => { PerformLayout(); Invalidate(true); };
            title.TextChanged += (_, _) => Invalidate(true);
            meta.TextChanged += (_, _) => Invalidate(true);
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            int pad = Dpi.S(22);
            int side = Math.Max(0, Height - pad * 2);
            _thumbRect = new Rectangle(pad, pad, side, side);

            int badgeW = TextRenderer.MeasureText(_badge.Text, _badge.Font).Width + Dpi.S(28);
            int badgeH = Dpi.S(30);
            _badge.SetBounds(Width - pad - badgeW, (Height - badgeH) / 2, badgeW, badgeH);

            int textLeft = _thumbRect.Right + Dpi.S(20);
            int textWidth = Math.Max(0, _badge.Left - Dpi.S(16) - textLeft);
            int titleH = TextRenderer.MeasureText("Ag", _title.Font).Height;
            int metaH = TextRenderer.MeasureText("Ag", _meta.Font).Height;
            int top = (Height - (titleH + Dpi.S(4) + metaH)) / 2;
            _title.SetBounds(textLeft, top, textWidth, titleH);
            _meta.SetBounds(textLeft, top + titleH + Dpi.S(4), textWidth, metaH);
        }

        protected override void PaintSurface(Graphics g, GraphicsPath path, RectangleF r)
        {
            using (var brush = new LinearGradientBrush(r, DashboardUi.AccentViolet, DashboardUi.AccentCyan, 12f)
            {
                InterpolationColors = new ColorBlend
                {
                    Colors = [DashboardUi.AccentViolet, DashboardUi.AccentPink, DashboardUi.AccentCyan],
                    Positions = [0f, 0.55f, 1f]
                }
            })
            {
                g.FillPath(brush, path);
            }

            using (var shade = new SolidBrush(Color.FromArgb(_dropActive ? 30 : 70, 8, 8, 20)))
                g.FillPath(shade, path);

            var state = g.Save();
            g.SetClip(path);
            DrawWaveform(g, r);
            g.Restore(state);

            DrawThumbnail(g);

            if (!_dropActive) return;
            var inset = RectangleF.Inflate(r, -Dpi.S(6f), -Dpi.S(6f));
            using var dropPath = Gfx.Round(inset, Radius - Dpi.S(6));
            using var dashed = new Pen(Color.FromArgb(220, 255, 255, 255), Dpi.S(2f)) { DashPattern = [3f, 3f] };
            g.DrawPath(dashed, dropPath);
        }

        private void DrawWaveform(Graphics g, RectangleF r)
        {
            int titleW = TextRenderer.MeasureText(_title.Text, _title.Font).Width;
            int metaW = TextRenderer.MeasureText(_meta.Text, _meta.Font).Width;
            int textEnd = _title.Left + Math.Min(_title.Width, Math.Max(titleW, metaW));
            float left = Math.Max(r.X + r.Width * 0.4f, textEnd + Dpi.S(32f));
            float right = _badge.Left - Dpi.S(20f);
            float width = right - left;
            if (width < Dpi.S(90f)) return;

            int bars = Math.Clamp((int)(width / Dpi.S(9f)), 10, 72);
            float barW = width / bars;
            float cy = r.Y + r.Height / 2f;

            for (int i = 0; i < bars; i++)
            {
                float t = bars == 1 ? 1f : i / (float)(bars - 1);
                float fadeIn = Math.Min(1f, t * 5f);
                float fadeOut = Math.Min(1f, (1f - t) * 8f);
                int alpha = (int)(10 + 38 * fadeIn * fadeOut);

                double envelope = Math.Abs(Math.Sin(i * 0.55) * Math.Cos(i * 0.17 + 1.0));
                float h = (float)(0.16 + 0.84 * envelope) * r.Height * 0.58f;
                var bar = new RectangleF(left + i * barW + barW * 0.22f, cy - h / 2, barW * 0.56f, h);
                using var brush = new SolidBrush(Color.FromArgb(alpha, 255, 255, 255));
                using var p = Gfx.Round(bar, barW * 0.28f);
                g.FillPath(brush, p);
            }
        }

        private void DrawThumbnail(Graphics g)
        {
            if (_thumbRect.Width < 8) return;
            using var path = Gfx.Round(_thumbRect, Dpi.S(14));

            bool drawn = false;
            if (_thumbnail is not null)
            {
                try
                {
                    int w = _thumbnail.Width, h = _thumbnail.Height, s = Math.Min(w, h);
                    var src = new RectangleF((w - s) / 2f, (h - s) / 2f, s, s);
                    var state = g.Save();
                    g.SetClip(path);
                    g.DrawImage(_thumbnail, _thumbRect, src, GraphicsUnit.Pixel);
                    g.Restore(state);
                    drawn = true;
                }
                catch (ArgumentException) { }
            }

            if (!drawn)
            {
                using var fill = new SolidBrush(Color.FromArgb(70, 8, 8, 20));
                g.FillPath(fill, path);
                TextRenderer.DrawText(g, Glyphs.Audio, UiFonts.IconLarge, _thumbRect, Color.FromArgb(230, 226, 255),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }

            using var pen = new Pen(Color.FromArgb(70, 255, 255, 255));
            g.DrawPath(pen, path);
        }
    }

    internal sealed class ToastBanner : RoundedPanel
    {
        private readonly string _title;
        private readonly string _detail;
        private readonly Color _accent;

        public ToastBanner(string title, string detail, StatusKind kind)
        {
            _title = title;
            _detail = detail;
            _accent = kind switch
            {
                StatusKind.Success => DashboardUi.AccentGreen,
                StatusKind.Warning => DashboardUi.AccentAmber,
                StatusKind.Error => DashboardUi.AccentRed,
                StatusKind.Busy => DashboardUi.AccentViolet,
                _ => DashboardUi.AccentCyan
            };

            Radius = Dpi.S(14);
            BackColor = DashboardUi.BgCard;
            BorderColor = Gfx.Mix(DashboardUi.Stroke, _accent, 0.55f);
            Cursor = Cursors.Hand;
            Click += (_, _) => Dispose();
        }

        protected override void PaintSurface(Graphics g, GraphicsPath path, RectangleF r)
        {
            base.PaintSurface(g, path, r);

            var bar = new RectangleF(r.X + Dpi.S(10), r.Y + Dpi.S(14), Dpi.S(4), r.Height - Dpi.S(28));
            using var barPath = Gfx.Round(bar, Dpi.S(2));
            using var barBrush = new SolidBrush(_accent);
            g.FillPath(barBrush, barPath);

            int textX = Dpi.S(24);
            int textW = Math.Max(0, Width - textX - Dpi.S(14));
            TextRenderer.DrawText(g, _title, UiFonts.Button, new Rectangle(textX, Dpi.S(12), textW, Dpi.S(22)),
                DashboardUi.InkPrimary, Gfx.Line);
            TextRenderer.DrawText(g, _detail, UiFonts.Small, new Rectangle(textX, Dpi.S(34), textW, Dpi.S(22)),
                DashboardUi.InkMuted, Gfx.Line);
        }
    }

    internal sealed class GlyphLabel : Control
    {
        private readonly string _glyph;

        public GlyphLabel(string glyph, string text)
        {
            _glyph = glyph;
            Text = text;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            ForeColor = DashboardUi.InkMuted;
            Font = UiFonts.FieldCaption;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
            TextRenderer.DrawText(e.Graphics, _glyph, UiFonts.IconSmall, new Rectangle(Dpi.S(2), 0, Dpi.S(20), Height), ForeColor, Gfx.Line);
            TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(Dpi.S(26), 0, Width - Dpi.S(26), Height), ForeColor, Gfx.Line);
        }
    }

    internal sealed class CardHeader : Control
    {
        private readonly string _glyph;
        private readonly string _title;
        private readonly string _subtitle;

        public CardHeader(string glyph, string title, string subtitle)
        {
            _glyph = glyph;
            _title = title;
            _subtitle = subtitle;
            Text = title;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Dock = DockStyle.Top;
            Height = Dpi.S(58);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            Gfx.HighQuality(g);

            int icon = Dpi.S(36);
            var iconRect = new Rectangle(0, 0, icon, icon);
            using (var path = Gfx.Round(new RectangleF(0.5f, 0.5f, icon - 1, icon - 1), Dpi.S(10)))
            using (var fill = new SolidBrush(DashboardUi.BgField))
                g.FillPath(fill, path);
            TextRenderer.DrawText(g, _glyph, UiFonts.Icon, iconRect, DashboardUi.AccentViolet,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

            int x = icon + Dpi.S(12);
            TextRenderer.DrawText(g, _title, UiFonts.H2, new Rectangle(x, -Dpi.S(1), Width - x, Dpi.S(20)), DashboardUi.InkPrimary, Gfx.Line);
            TextRenderer.DrawText(g, _subtitle, UiFonts.Small, new Rectangle(x, Dpi.S(19), Width - x, Dpi.S(18)), DashboardUi.InkMuted, Gfx.Line);
        }
    }

    internal sealed class PageHeader : Control
    {
        private readonly string _title;
        private readonly string _subtitle;

        public PageHeader(string title, string subtitle)
        {
            _title = title;
            _subtitle = subtitle;
            Text = title;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            TextRenderer.DrawText(g, _title, UiFonts.Display, new Rectangle(0, 0, Width, Dpi.S(42)), DashboardUi.InkPrimary, Gfx.Line);
            TextRenderer.DrawText(g, _subtitle, UiFonts.Body, new Rectangle(0, Dpi.S(44), Math.Min(Width, Dpi.S(760)), Dpi.S(40)),
                DashboardUi.InkMuted, TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
        }
    }

    internal sealed class LogoHeader : Control
    {
        public LogoHeader()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Text = "W0lffoX";
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            Gfx.HighQuality(g);

            int mark = Dpi.S(38);
            var markRect = new RectangleF(0.5f, (Height - mark) / 2f, mark - 1, mark - 1);
            using (var path = Gfx.Round(markRect, Dpi.S(11)))
            using (var brush = new LinearGradientBrush(markRect, DashboardUi.AccentViolet, DashboardUi.AccentCyan, 45f)
            {
                InterpolationColors = new ColorBlend
                {
                    Colors = [DashboardUi.AccentViolet, DashboardUi.AccentPink, DashboardUi.AccentCyan],
                    Positions = [0f, 0.55f, 1f]
                }
            })
            {
                g.FillPath(brush, path);
            }
            TextRenderer.DrawText(g, Glyphs.Audio, UiFonts.Icon, Rectangle.Round(markRect), Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

            int x = mark + Dpi.S(12);
            int cy = Height / 2;
            TextRenderer.DrawText(g, "W0lffoX", UiFonts.Logo, new Rectangle(x, cy - Dpi.S(22), Width - x, Dpi.S(26)), DashboardUi.InkPrimary, Gfx.Line);
            TextRenderer.DrawText(g, "Audio Pipeline", UiFonts.Small, new Rectangle(x, cy + Dpi.S(3), Width - x, Dpi.S(18)), DashboardUi.InkMuted, Gfx.Line);
        }
    }

    internal sealed class ShortcutCard : RoundedPanel
    {
        private static readonly (string Label, string[] Keys)[] Rows =
        [
            ("Открыть", new[] { "Ctrl", "O" }),
            ("Записать", new[] { "Ctrl", "Enter" }),
            ("Разделы", new[] { "Ctrl", "1", "2" })
        ];

        public ShortcutCard()
        {
            BackColor = DashboardUi.BgCard;
            BorderColor = DashboardUi.Stroke;
            Radius = Dpi.S(14);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            int pad = Dpi.S(14);
            int y = pad;
            TextRenderer.DrawText(g, "ГОРЯЧИЕ КЛАВИШИ", UiFonts.Caption, new Rectangle(pad, y, Width - pad * 2, Dpi.S(16)), DashboardUi.InkMuted, Gfx.Line);
            y += Dpi.S(24);

            foreach (var (label, keys) in Rows)
            {
                int rowH = Dpi.S(28);
                TextRenderer.DrawText(g, label, UiFonts.Small, new Rectangle(pad, y, Width / 2, rowH), DashboardUi.InkPrimary, Gfx.Line);
                Gfx.DrawKeys(g, Width - pad, y + rowH / 2, keys);
                y += rowH;
            }
        }
    }

    internal sealed class FormatTile : RoundedPanel
    {
        private readonly string _formatName;
        private readonly string _container;
        private readonly string _description;
        private readonly bool _canWrite;
        private readonly bool _featured;
        private readonly (string Label, string Value)[] _specs;
        private bool _hover;

        public FormatTile(string formatName, string container, string description, bool canWrite, bool featured,
            (string Label, string Value)[] specs)
        {
            _formatName = formatName;
            _container = container;
            _description = description;
            _canWrite = canWrite;
            _featured = featured;
            _specs = specs;
            SetStyle(ControlStyles.ResizeRedraw, true);
            Dock = DockStyle.Fill;
            Margin = new Padding(Dpi.S(6));
            Radius = Dpi.S(18);
            BackColor = DashboardUi.BgCard;
            BorderColor = DashboardUi.Stroke;
            AccessibleName = $"{formatName}: {(canWrite ? "чтение и запись" : "только импорт")}";
            MouseEnter += (_, _) => { _hover = true; BorderColor = Gfx.Mix(DashboardUi.Stroke, DashboardUi.InkMuted, 0.4f); Invalidate(); };
            MouseLeave += (_, _) => { _hover = false; BorderColor = DashboardUi.Stroke; Invalidate(); };
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            Gfx.HighQuality(g);
            int pad = Dpi.S(20);

            int icon = Dpi.S(42);
            var iconRect = new RectangleF(pad, pad, icon, icon);
            using (var path = Gfx.Round(iconRect, Dpi.S(12)))
            {
                if (_featured)
                {
                    using var brush = new LinearGradientBrush(iconRect, DashboardUi.AccentViolet, DashboardUi.AccentPink, 45f);
                    g.FillPath(brush, path);
                }
                else
                {
                    using var brush = new SolidBrush(_hover ? Gfx.Mix(DashboardUi.BgField, DashboardUi.Stroke, 0.5f) : DashboardUi.BgField);
                    g.FillPath(brush, path);
                }
            }
            TextRenderer.DrawText(g, Glyphs.Audio, UiFonts.Icon, Rectangle.Round(iconRect),
                _featured ? Color.White : DashboardUi.InkMuted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

            int containerW = TextRenderer.MeasureText(g, _container, UiFonts.Small, Size.Empty, TextFormatFlags.NoPadding).Width + Dpi.S(20);
            Gfx.DrawChip(g, Width - pad - containerW, pad + Dpi.S(9), null, _container, DashboardUi.InkMuted, DashboardUi.BgField);

            int y = pad + icon + Dpi.S(16);
            var nameFont = _featured ? UiFonts.Display : UiFonts.Title;
            int nameH = TextRenderer.MeasureText(g, "Ag", nameFont).Height;
            TextRenderer.DrawText(g, _formatName, nameFont, new Rectangle(pad - Dpi.S(2), y, Width - pad * 2, nameH), DashboardUi.InkPrimary, Gfx.Line);
            y += nameH + Dpi.S(4);

            int contentW = Width - pad * 2;
            int chipsTop = Height - pad - Dpi.S(24);

            int rowH = Dpi.S(26);
            int specsH = _specs.Length * rowH + Dpi.S(8);
            int specsTop = chipsTop - Dpi.S(16) - specsH;
            bool showSpecs = _specs.Length > 0 && specsTop - y >= Dpi.S(40);
            int descBottom = showSpecs ? specsTop - Dpi.S(8) : chipsTop - Dpi.S(10);

            TextRenderer.DrawText(g, _description, UiFonts.Small, new Rectangle(pad, y, contentW, Math.Max(0, descBottom - y)), DashboardUi.InkMuted,
                TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);

            if (showSpecs) DrawSpecs(g, pad, specsTop, contentW, rowH);

            DrawCapabilityChips(g, pad, chipsTop, contentW);
        }

        private void DrawSpecs(Graphics g, int x, int top, int width, int rowH)
        {
            using (var pen = new Pen(DashboardUi.Stroke))
                g.DrawLine(pen, x, top, x + width, top);

            int y = top + Dpi.S(8);
            int labelW = width * 2 / 5;
            foreach (var (label, value) in _specs)
            {
                TextRenderer.DrawText(g, label, UiFonts.Small, new Rectangle(x, y, labelW, rowH), DashboardUi.InkMuted, Gfx.Line);
                TextRenderer.DrawText(g, value, UiFonts.Small, new Rectangle(x + labelW, y, width - labelW, rowH),
                    DashboardUi.InkPrimary, Gfx.Line | TextFormatFlags.Right);
                y += rowH;
            }
        }

        private void DrawCapabilityChips(Graphics g, int left, int top, int width)
        {
            int right = left + width;
            int gap = Dpi.S(8);
            var green = DashboardUi.AccentGreen;
            var greenFill = Gfx.Alpha(green, 34);

            int x = left;
            if (x + Gfx.MeasureChip(g, Glyphs.Check, "Чтение") > right) return;
            x += Gfx.DrawChip(g, x, top, Glyphs.Check, "Чтение", green, greenFill) + gap;

            if (_canWrite)
            {
                if (x + Gfx.MeasureChip(g, Glyphs.Check, "Запись") <= right)
                    Gfx.DrawChip(g, x, top, Glyphs.Check, "Запись", green, greenFill);
                return;
            }

            string lockText = x + Gfx.MeasureChip(g, Glyphs.Lock, "Запись — позже") <= right ? "Запись — позже" : "Запись";
            if (x + Gfx.MeasureChip(g, Glyphs.Lock, lockText) <= right)
                Gfx.DrawChip(g, x, top, Glyphs.Lock, lockText, DashboardUi.InkMuted, DashboardUi.BgField);
        }
    }
}

