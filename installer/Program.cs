using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Win32;

namespace SubnauticaTogetherSetup;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new SetupForm());
    }
}

internal sealed class SetupForm : Form
{
    private const string ModZipUrl = "https://github.com/StepanMalikov/SubnauticaTogether/releases/download/setup-latest/SubnauticaTogether-Mod.zip";
    private const string BepInExReleaseApi = "https://api.github.com/repos/toebeann/BepInEx.Subnautica/releases/latest";

    private readonly TextBox _gamePath = new() { Dock = DockStyle.Fill };
    private readonly TextBox _log = new() { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical };
    private readonly Button _findButton = new() { Text = "Найти игру", AutoSize = true };
    private readonly Button _browseButton = new() { Text = "Выбрать папку…", AutoSize = true };
    private readonly Button _installButton = new() { Text = "Установить Subnautica Together", AutoSize = true, Height = 38, Enabled = false };
    private readonly ProgressBar _progress = new() { Dock = DockStyle.Fill, Style = ProgressBarStyle.Marquee, Visible = false };
    private readonly HttpClient _http = new();

    public SetupForm()
    {
        Text = "Subnautica Together Setup";
        Width = 720;
        Height = 520;
        MinimumSize = new Size(620, 420);
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 9F);
        _http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("SubnauticaTogetherSetup", "1.0"));

        var title = new Label
        {
            Text = "SUBNAUTICA TOGETHER",
            Font = new Font("Segoe UI", 18F, FontStyle.Bold),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        };
        var subtitle = new Label
        {
            Text = "Автоматическая установка модификации и необходимых компонентов",
            Dock = DockStyle.Fill,
            ForeColor = Color.DimGray
        };

        var pathButtons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false };
        pathButtons.Controls.Add(_findButton);
        pathButtons.Controls.Add(_browseButton);

        var pathPanel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, AutoSize = true };
        pathPanel.Controls.Add(new Label { Text = "Папка игры (там, где находится Subnautica.exe):", AutoSize = true }, 0, 0);
        pathPanel.Controls.Add(_gamePath, 0, 1);
        pathPanel.Controls.Add(pathButtons, 0, 2);

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(18), ColumnCount = 1, RowCount = 6 };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 105));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 8));
        layout.Controls.Add(title, 0, 0);
        layout.Controls.Add(subtitle, 0, 1);
        layout.Controls.Add(pathPanel, 0, 2);
        layout.Controls.Add(_installButton, 0, 3);
        layout.Controls.Add(_log, 0, 4);
        layout.Controls.Add(_progress, 0, 5);
        Controls.Add(layout);

        _findButton.Click += async (_, _) => await FindGameAsync();
        _browseButton.Click += (_, _) => BrowseGame();
        _gamePath.TextChanged += (_, _) => ValidateGamePath();
        _installButton.Click += async (_, _) => await InstallAsync();

        Log("Добро пожаловать. Сначала найдём папку Subnautica.");
        _ = FindGameAsync();
    }

    private async Task FindGameAsync()
    {
        _findButton.Enabled = false;
        try
        {
            string? found = await Task.Run(FindInstalledGame);
            if (found != null)
            {
                _gamePath.Text = found;
                Log("Игра найдена: " + found);
            }
            else
            {
                Log("Автоматически найти игру не получилось. Нажми «Выбрать папку…» и укажи папку с Subnautica.exe.");
            }
        }
        catch (Exception ex)
        {
            Log("Поиск завершился с предупреждением: " + ex.Message);
        }
        finally
        {
            _findButton.Enabled = true;
            ValidateGamePath();
        }
    }

    private void BrowseGame()
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "Выбери папку, в которой находится Subnautica.exe",
            UseDescriptionForTitle = true,
            ShowNewFolderButton = false
        };
        if (dialog.ShowDialog(this) == DialogResult.OK)
            _gamePath.Text = dialog.SelectedPath;
    }

    private void ValidateGamePath()
    {
        string path = _gamePath.Text.Trim().Trim('"');
        _installButton.Enabled = IsGameFolder(path) && !_progress.Visible;
    }

    private async Task InstallAsync()
    {
        string gameRoot = Path.GetFullPath(_gamePath.Text.Trim().Trim('"'));
        if (!IsGameFolder(gameRoot))
        {
            MessageBox.Show(this, "В выбранной папке не найден Subnautica.exe или Subnautica_Data\\Managed. Выбери именно корневую папку игры.", "Папка не подходит", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        if (Process.GetProcessesByName("Subnautica").Length > 0)
        {
            MessageBox.Show(this, "Сначала полностью закрой Subnautica, затем повтори установку.", "Игра запущена", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        SetBusy(true);
        string work = Path.Combine(Path.GetTempPath(), "SubnauticaTogetherSetup", Guid.NewGuid().ToString("N"));
        string backupRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SubnauticaTogether", "Backups", DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        Directory.CreateDirectory(work);
        try
        {
            Log("Проверяю BepInEx...");
            string bepInExDll = Path.Combine(gameRoot, "BepInEx", "core", "BepInEx.dll");
            if (!File.Exists(bepInExDll))
            {
                Log("BepInEx не найден. Загружаю сборку, предназначенную для Subnautica...");
                string packZip = Path.Combine(work, "BepInEx-Subnautica.zip");
                await DownloadSubnauticaBepInExAsync(packZip);
                Log("Проверяю архив BepInEx...");
                ValidateZip(packZip);
                ExtractWithBackup(packZip, gameRoot, backupRoot);
                if (!File.Exists(bepInExDll))
                    throw new InvalidOperationException("Архив BepInEx распакован, но BepInEx\\core\\BepInEx.dll не появился. Возможно, скачан несовместимый пакет.");
                Log("BepInEx установлен.");
            }
            else
            {
                Log("BepInEx уже установлен. Существующую установку не трогаю.");
            }

            Log("Загружаю файлы Subnautica Together...");
            string modZip = Path.Combine(work, "SubnauticaTogether-Mod.zip");
            await DownloadWithRetryAsync(ModZipUrl, modZip);
            ValidateModZip(modZip);

            string pluginRoot = Path.Combine(gameRoot, "BepInEx", "plugins", "SubnauticaTogether");
            string backupPlugin = Path.Combine(backupRoot, "Previous-SubnauticaTogether");
            if (Directory.Exists(pluginRoot))
            {
                Directory.CreateDirectory(backupRoot);
                Directory.Move(pluginRoot, backupPlugin);
                Log("Предыдущая версия мода сохранена в резервную копию.");
            }

            try
            {
                Directory.CreateDirectory(pluginRoot);
                ExtractModFiles(modZip, pluginRoot);
                VerifyInstalledMod(pluginRoot);
            }
            catch
            {
                if (Directory.Exists(pluginRoot))
                    Directory.Delete(pluginRoot, true);
                if (Directory.Exists(backupPlugin))
                    Directory.Move(backupPlugin, pluginRoot);
                throw;
            }

            Log("Проверка завершена. Мод установлен.");
            MessageBox.Show(this,
                "Subnautica Together установлен. Запусти Subnautica и проверь, что окно мода появилось в игре.",
                "Установка завершена", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            Log("ОШИБКА: " + ex.Message);
            Log("Ничего не буду удалять автоматически. Если заменялись файлы, резервная копия находится здесь: " + backupRoot);
            MessageBox.Show(this,
                "Установка не завершилась. Ошибка записана в журнал ниже. Проверь интернет и выбранную папку, затем повтори попытку. Существующие файлы не удалялись без резервной копии.",
                "Не удалось установить мод", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            try { if (Directory.Exists(work)) Directory.Delete(work, true); } catch { }
            SetBusy(false);
        }
    }

    private async Task DownloadSubnauticaBepInExAsync(string destination)
    {
        using var response = await _http.GetAsync(BepInExReleaseApi, HttpCompletionOption.ResponseHeadersRead);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync();
        using var json = await JsonDocument.ParseAsync(stream);
        if (!json.RootElement.TryGetProperty("assets", out JsonElement assets))
            throw new InvalidOperationException("GitHub не вернул список файлов релиза BepInEx.");

        string? downloadUrl = null;
        foreach (JsonElement asset in assets.EnumerateArray())
        {
            string name = asset.GetProperty("name").GetString() ?? "";
            if (name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) &&
                name.Contains("pack", StringComparison.OrdinalIgnoreCase) &&
                asset.TryGetProperty("browser_download_url", out JsonElement url))
            {
                downloadUrl = url.GetString();
                break;
            }
        }

        if (string.IsNullOrWhiteSpace(downloadUrl))
            throw new InvalidOperationException("Не удалось найти ZIP-архив BepInEx для Subnautica в официальном релизе.");
        await DownloadWithRetryAsync(downloadUrl, destination);
    }

    private async Task DownloadWithRetryAsync(string url, string destination)
    {
        Exception? lastError = null;
        for (int attempt = 1; attempt <= 3; attempt++)
        {
            try
            {
                Log($"Скачивание (попытка {attempt}/3)...");
                using var response = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
                response.EnsureSuccessStatusCode();
                await using var input = await response.Content.ReadAsStreamAsync();
                await using var output = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None);
                await input.CopyToAsync(output);
                if (new FileInfo(destination).Length < 1024)
                    throw new InvalidDataException("Скачанный файл слишком маленький.");
                return;
            }
            catch (Exception ex)
            {
                lastError = ex;
                try { if (File.Exists(destination)) File.Delete(destination); } catch { }
                if (attempt < 3)
                    await Task.Delay(TimeSpan.FromSeconds(attempt * 2));
            }
        }
        throw new IOException("Не удалось скачать файл после трёх попыток.", lastError);
    }

    private static void ValidateZip(string path)
    {
        using var archive = ZipFile.OpenRead(path);
        if (archive.Entries.Count == 0)
            throw new InvalidDataException("Архив пустой.");
        foreach (var entry in archive.Entries)
            EnsureSafeZipPath(entry.FullName);
    }

    private static void ExtractWithBackup(string zipPath, string destination, string backupRoot)
    {
        var changedFiles = new List<(string Target, string? Backup)>();
        try
        {
            using var archive = ZipFile.OpenRead(zipPath);
            foreach (var entry in archive.Entries)
            {
                string relative = EnsureSafeZipPath(entry.FullName);
                if (string.IsNullOrWhiteSpace(relative))
                    continue;

                string destinationRoot = Path.GetFullPath(destination) + Path.DirectorySeparatorChar;
                string target = Path.GetFullPath(Path.Combine(destination, relative));
                if (!target.StartsWith(destinationRoot, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Архив содержит недопустимый путь.");

                if (entry.FullName.EndsWith("/", StringComparison.Ordinal) || entry.FullName.EndsWith("\\", StringComparison.Ordinal))
                {
                    Directory.CreateDirectory(target);
                    continue;
                }

                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                string? backup = null;
                if (File.Exists(target))
                {
                    backup = Path.Combine(backupRoot, "BepInExFiles", relative);
                    Directory.CreateDirectory(Path.GetDirectoryName(backup)!);
                    File.Copy(target, backup, true);
                }

                changedFiles.Add((target, backup));
                using var input = entry.Open();
                using var output = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None);
                input.CopyTo(output);
            }
        }
        catch
        {
            for (int i = changedFiles.Count - 1; i >= 0; i--)
            {
                var item = changedFiles[i];
                try
                {
                    if (item.Backup != null && File.Exists(item.Backup))
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(item.Target)!);
                        File.Copy(item.Backup, item.Target, true);
                    }
                    else if (File.Exists(item.Target))
                    {
                        File.Delete(item.Target);
                    }
                }
                catch { }
            }
            throw;
        }
    }

    private static void ValidateModZip(string path)
    {
        using var archive = ZipFile.OpenRead(path);
        var names = archive.Entries.Select(e => e.FullName.Replace('\\', '/')).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string[] required = { "SubnauticaTogether.dll", "SubnauticaTogether.Network.dll", "LiteNetLib.dll" };
        foreach (string file in required)
        {
            if (!names.Contains(file) && !names.Any(n => n.EndsWith("/" + file, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("В архиве мода отсутствует " + file + ". Скачанный пакет не будет установлен.");
        }
    }

    private static void ExtractModFiles(string zipPath, string pluginRoot)
    {
        using var archive = ZipFile.OpenRead(zipPath);
        foreach (var entry in archive.Entries)
        {
            string normalized = entry.FullName.Replace('\\', '/');
            string fileName = Path.GetFileName(normalized);
            if (string.IsNullOrWhiteSpace(fileName) || !fileName.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                continue;
            if (fileName is not ("SubnauticaTogether.dll" or "SubnauticaTogether.Network.dll" or "LiteNetLib.dll"))
                continue;

            string target = Path.Combine(pluginRoot, fileName);
            using var input = entry.Open();
            using var output = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None);
            input.CopyTo(output);
        }
    }

    private static void VerifyInstalledMod(string pluginRoot)
    {
        foreach (string file in new[] { "SubnauticaTogether.dll", "SubnauticaTogether.Network.dll", "LiteNetLib.dll" })
        {
            string path = Path.Combine(pluginRoot, file);
            if (!File.Exists(path) || new FileInfo(path).Length < 1024)
                throw new InvalidDataException("После распаковки не прошла проверка файла " + file + ".");
        }
    }

    private static string EnsureSafeZipPath(string entryName)
    {
        string normalized = entryName.Replace('\\', '/');
        if (normalized.StartsWith("/", StringComparison.Ordinal) || normalized.Contains(':'))
            throw new InvalidDataException("Архив содержит абсолютный путь.");
        string[] parts = normalized.Split('/');
        if (parts.Any(p => p == ".."))
            throw new InvalidDataException("Архив пытается выйти за пределы папки установки.");
        return Path.Combine(parts);
    }

    private static bool IsGameFolder(string path) =>
        Directory.Exists(path) &&
        File.Exists(Path.Combine(path, "Subnautica.exe")) &&
        Directory.Exists(Path.Combine(path, "Subnautica_Data", "Managed"));

    private static string? FindInstalledGame()
    {
        var candidates = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Add(string? value)
        {
            if (!string.IsNullOrWhiteSpace(value))
                candidates.Add(Environment.ExpandEnvironmentVariables(value.Trim().Trim('"')));
        }

        foreach (string key in new[] { @"HKEY_CURRENT_USER\Software\Valve\Steam", @"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", @"HKEY_LOCAL_MACHINE\SOFTWARE\Valve\Steam" })
        {
            try
            {
                string? steamPath = Registry.GetValue(key, "SteamPath", null) as string
                    ?? Registry.GetValue(key, "InstallPath", null) as string;
                if (string.IsNullOrWhiteSpace(steamPath)) continue;
                Add(Path.Combine(steamPath, "steamapps", "common", "Subnautica"));
                string libraries = Path.Combine(steamPath, "steamapps", "libraryfolders.vdf");
                if (File.Exists(libraries))
                {
                    foreach (string line in File.ReadLines(libraries))
                    {
                        if (line.Contains("\"path\"", StringComparison.OrdinalIgnoreCase))
                        {
                            int first = line.IndexOf('"', line.IndexOf('"') + 1);
                            int last = line.LastIndexOf('"');
                            if (first >= 0 && last > first)
                                Add(Path.Combine(line.Substring(first + 1, last - first - 1), "steamapps", "common", "Subnautica"));
                        }
                    }
                }
            }
            catch { }
        }

        foreach (string root in new[]
        {
            @"C:\Program Files (x86)\Steam\steamapps\common\Subnautica",
            @"C:\Program Files\Steam\steamapps\common\Subnautica",
            @"D:\SteamLibrary\steamapps\common\Subnautica",
            @"D:\Games\Subnautica",
            @"C:\Games\Subnautica",
            @"C:\Program Files\Epic Games\Subnautica"
        }) Add(root);

        try
        {
            string manifests = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Epic", "EpicGamesLauncher", "Data", "Manifests");
            if (Directory.Exists(manifests))
            {
                foreach (string file in Directory.EnumerateFiles(manifests, "*.item"))
                {
                    try
                    {
                        using var doc = JsonDocument.Parse(File.ReadAllText(file));
                        string display = doc.RootElement.TryGetProperty("DisplayName", out var d) ? d.GetString() ?? "" : "";
                        if (display.Contains("Subnautica", StringComparison.OrdinalIgnoreCase) &&
                            doc.RootElement.TryGetProperty("InstallLocation", out var location))
                            Add(location.GetString());
                    }
                    catch { }
                }
            }
        }
        catch { }

        return candidates.FirstOrDefault(IsGameFolder);
    }

    private void SetBusy(bool busy)
    {
        _progress.Visible = busy;
        _installButton.Enabled = !busy && IsGameFolder(_gamePath.Text.Trim().Trim('"'));
        _browseButton.Enabled = !busy;
        _findButton.Enabled = !busy;
        UseWaitCursor = busy;
    }

    private void Log(string message)
    {
        if (InvokeRequired)
        {
            BeginInvoke(new Action(() => Log(message)));
            return;
        }
        _log.AppendText($"[{DateTime.Now:HH:mm:ss}] {message}{Environment.NewLine}");
    }
}
