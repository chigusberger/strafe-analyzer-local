using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace StrafeAnalyzer.Launcher;

internal sealed class MainForm : Form
{
    private const int SteamAppId = 240;
    private readonly TextBox gamePath = new() { ReadOnly = true, Dock = DockStyle.Fill };
    private readonly TextBox dllPath = new() { ReadOnly = true, Dock = DockStyle.Fill };
    private readonly Label status = new() { AutoSize = true, Text = "Выберите hl2.exe и DLL анализатора." };
    private readonly Button launchButton = new() { Text = "Запустить CS:S (-insecure)", AutoSize = true };
    private readonly Button injectButton = new() { Text = "Загрузить Analyzer DLL", AutoSize = true, Enabled = false };
    private readonly Button browseGameButton = new() { Text = "Обзор…", AutoSize = true };
    private readonly Button browseDllButton = new() { Text = "Обзор…", AutoSize = true };
    private readonly TextBox log = new() { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill };
    private Process? launchedGame;
    private readonly System.Windows.Forms.Timer monitor = new() { Interval = 1000 };

    public MainForm()
    {
        Text = "Strafe Analyzer Local";
        MinimumSize = new Size(700, 470);
        Size = new Size(820, 560);
        StartPosition = FormStartPosition.CenterScreen;

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(14), ColumnCount = 3, RowCount = 8 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        layout.Controls.Add(new Label { Text = "Путь к игре:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        layout.Controls.Add(gamePath, 1, 0);
        layout.Controls.Add(browseGameButton, 2, 0);
        layout.Controls.Add(new Label { Text = "Analyzer DLL:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 1);
        layout.Controls.Add(dllPath, 1, 1);
        layout.Controls.Add(browseDllButton, 2, 1);

        var warning = new Label
        {
            Text = "ВНИМАНИЕ: запускайте игру только в режиме -insecure и используйте локальную тренировочную сессию. " +
                   "Загрузка DLL доступна только для процесса CS:S, запущенного этой программой.",
            AutoSize = true,
            MaximumSize = new Size(740, 0),
            ForeColor = Color.DarkRed,
            Padding = new Padding(0, 10, 0, 10)
        };
        layout.Controls.Add(warning, 0, 2);
        layout.SetColumnSpan(warning, 3);

        var actions = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        actions.Controls.Add(launchButton);
        actions.Controls.Add(injectButton);
        layout.Controls.Add(actions, 0, 3);
        layout.SetColumnSpan(actions, 3);

        layout.Controls.Add(new Label { Text = "Состояние:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 4);
        layout.Controls.Add(status, 1, 4);
        layout.SetColumnSpan(status, 2);

        var logLabel = new Label { Text = "Журнал", AutoSize = true, Padding = new Padding(0, 10, 0, 4) };
        layout.Controls.Add(logLabel, 0, 5);
        layout.SetColumnSpan(logLabel, 3);
        layout.Controls.Add(log, 0, 6);
        layout.SetColumnSpan(log, 3);

        var footer = new Label { Text = "Локальная утилита. Нет авторизации, автообновления или сетевого сервера.", AutoSize = true, ForeColor = Color.DimGray };
        layout.Controls.Add(footer, 0, 7);
        layout.SetColumnSpan(footer, 3);
        Controls.Add(layout);

        browseGameButton.Click += (_, _) => BrowseGame();
        browseDllButton.Click += (_, _) => BrowseDll();
        launchButton.Click += (_, _) => LaunchGame();
        injectButton.Click += (_, _) => InjectAnalyzer();
        monitor.Tick += (_, _) => RefreshGameState();
        monitor.Start();
        RestorePaths();
        UpdateControls();
    }

    private string SettingsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "StrafeAnalyzerLocal", "launcher.ini");

    private void RestorePaths()
    {
        try
        {
            if (!File.Exists(SettingsPath)) return;
            var lines = File.ReadAllLines(SettingsPath);
            if (lines.Length > 0 && File.Exists(lines[0])) gamePath.Text = lines[0];
            if (lines.Length > 1 && File.Exists(lines[1])) dllPath.Text = lines[1];
        }
        catch (Exception ex) { Log("Не удалось прочитать настройки: " + ex.Message); }
    }

    private void SavePaths()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
            File.WriteAllLines(SettingsPath, new[] { gamePath.Text, dllPath.Text });
        }
        catch (Exception ex) { Log("Не удалось сохранить настройки: " + ex.Message); }
    }

    private void BrowseGame()
    {
        using var dialog = new OpenFileDialog { Title = "Выберите hl2.exe из папки Counter-Strike Source", Filter = "hl2.exe|hl2.exe|Executable files|*.exe" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        if (!Directory.Exists(Path.Combine(Path.GetDirectoryName(dialog.FileName)!, "cstrike")))
        {
            MessageBox.Show(this, "В выбранной папке не найдена подпапка cstrike. Выберите hl2.exe из установки Counter-Strike: Source.", "Неверная папка игры", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        gamePath.Text = dialog.FileName;
        SavePaths();
        UpdateControls();
    }

    private void BrowseDll()
    {
        using var dialog = new OpenFileDialog { Title = "Выберите собранную Analyzer DLL", Filter = "Analyzer DLL|*.dll|All files|*.*" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        dllPath.Text = dialog.FileName;
        SavePaths();
        UpdateControls();
    }

    private void LaunchGame()
    {
        try
        {
            if (!File.Exists(gamePath.Text)) throw new FileNotFoundException("Не найден hl2.exe.");
            if (!IsValidCssFolder(gamePath.Text)) throw new InvalidOperationException("Путь не похож на установку Counter-Strike: Source.");

            if (launchedGame is { HasExited: false })
            {
                MessageBox.Show(this, "Игра, запущенная этим Launcher, уже работает.", "CS:S уже запущена", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var start = new ProcessStartInfo
            {
                FileName = gamePath.Text,
                WorkingDirectory = Path.GetDirectoryName(gamePath.Text)!,
                Arguments = "-game cstrike -insecure",
                UseShellExecute = false
            };
            start.Environment["SteamAppId"] = SteamAppId.ToString();
            start.Environment["SteamGameId"] = SteamAppId.ToString();
            launchedGame = Process.Start(start) ?? throw new InvalidOperationException("Windows не вернула процесс игры.");

            Log("CS:S запущена с параметрами: -game cstrike -insecure");
            Log("PID процесса: " + launchedGame.Id);
            status.Text = "Ожидание запуска игры…";
            UpdateControls();
        }
        catch (Exception ex)
        {
            Log("Ошибка запуска: " + ex.Message);
            MessageBox.Show(this, ex.Message, "Не удалось запустить CS:S", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private static bool IsValidCssFolder(string exePath)
    {
        var dir = Path.GetDirectoryName(exePath);
        return Path.GetFileName(exePath).Equals("hl2.exe", StringComparison.OrdinalIgnoreCase)
            && dir is not null
            && Directory.Exists(Path.Combine(dir, "cstrike"));
    }

    private void RefreshGameState()
    {
        if (launchedGame is { HasExited: true })
        {
            Log("Процесс игры завершён.");
            launchedGame.Dispose();
            launchedGame = null;
        }
        UpdateControls();
    }

    private void UpdateControls()
    {
        var gameSelected = File.Exists(gamePath.Text) && IsValidCssFolder(gamePath.Text);
        var dllSelected = File.Exists(dllPath.Text);
        var running = launchedGame is { HasExited: false };
        launchButton.Enabled = gameSelected && !running;
        injectButton.Enabled = running && dllSelected;
        if (!running && status.Text.StartsWith("Ожидание", StringComparison.Ordinal))
            status.Text = "Игра не запущена этим Launcher.";
        else if (running)
            status.Text = "CS:S запущена в режиме -insecure (PID " + SafePid() + ").";
    }

    private string SafePid()
    {
        try { return launchedGame?.Id.ToString() ?? "—"; }
        catch { return "—"; }
    }

    private void InjectAnalyzer()
    {
        try
        {
            if (launchedGame is null || launchedGame.HasExited)
                throw new InvalidOperationException("Сначала запустите CS:S кнопкой этого Launcher.");
            if (!File.Exists(dllPath.Text))
                throw new FileNotFoundException("Analyzer DLL не найдена.");

            ValidateX86Dll(dllPath.Text);
            var expectedRoot = Path.GetFullPath(Path.GetDirectoryName(gamePath.Text)!);
            var actualExe = Path.GetFullPath(launchedGame.MainModule?.FileName ?? "");
            if (!actualExe.Equals(Path.GetFullPath(gamePath.Text), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("PID больше не соответствует выбранному hl2.exe. Перезапустите игру через Launcher.");
            if (!actualExe.StartsWith(expectedRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Процесс находится вне выбранной папки CS:S.");

            var digest = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(dllPath.Text))).ToLowerInvariant();
            Log("SHA-256 DLL: " + digest);
            var result = NativeLoader.LoadLibraryInProcess(launchedGame.Id, Path.GetFullPath(dllPath.Text));
            if (!result)
                throw new InvalidOperationException("Windows не подтвердила успешную загрузку DLL. Проверьте журнал и совместимость игры.");
            Log("LoadLibrary завершился успешно. Это подтверждает загрузку модуля, но не проверяет работу функций анализатора.");
            status.Text = "DLL загружена; проверьте меню в игре.";
            MessageBox.Show(this, "Analyzer DLL загружена в процесс CS:S. Проверьте появление меню и работу функций в локальной игре.", "Загрузка завершена", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            Log("Ошибка загрузки DLL: " + ex.Message);
            MessageBox.Show(this, ex.Message, "Не удалось загрузить Analyzer DLL", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private static void ValidateX86Dll(string path)
    {
        using var stream = File.OpenRead(path);
        using var reader = new BinaryReader(stream);
        if (reader.ReadUInt16() != 0x5A4D) throw new InvalidDataException("Файл не является корректной PE DLL (нет сигнатуры MZ).");
        stream.Position = 0x3C;
        var peOffset = reader.ReadInt32();
        if (peOffset < 0 || peOffset > stream.Length - 6) throw new InvalidDataException("Повреждён заголовок PE.");
        stream.Position = peOffset;
        if (reader.ReadUInt32() != 0x00004550 || reader.ReadUInt16() != 0x014c)
            throw new InvalidDataException("Ожидалась 32-битная x86 DLL.");
    }

    private void Log(string message)
    {
        log.AppendText($"[{DateTime.Now:HH:mm:ss}] {message}{Environment.NewLine}");
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        monitor.Stop();
        launchedGame?.Dispose();
        base.OnFormClosing(e);
    }
}

internal static class NativeLoader
{
    private const uint ProcessCreateThread = 0x0002;
    private const uint ProcessQueryInformation = 0x0400;
    private const uint ProcessVmOperation = 0x0008;
    private const uint ProcessVmWrite = 0x0020;
    private const uint MemCommit = 0x1000;
    private const uint MemReserve = 0x2000;
    private const uint MemRelease = 0x8000;
    private const uint PageReadWrite = 0x04;
    private const uint WaitObject0 = 0;
    private const uint WaitTimeout = 0x102;
    private const uint Infinite = 0xFFFFFFFF;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, bool inheritHandle, int processId);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr VirtualAllocEx(IntPtr process, IntPtr address, UIntPtr size, uint allocationType, uint protect);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool WriteProcessMemory(IntPtr process, IntPtr address, byte[] buffer, UIntPtr size, out UIntPtr written);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr CreateRemoteThread(IntPtr process, IntPtr attributes, UIntPtr stackSize, IntPtr startAddress, IntPtr parameter, uint flags, out uint threadId);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetExitCodeThread(IntPtr thread, out uint exitCode);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool VirtualFreeEx(IntPtr process, IntPtr address, UIntPtr size, uint freeType);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll", CharSet = CharSet.Ansi, SetLastError = true)]
    private static extern IntPtr GetModuleHandleA(string moduleName);
    [DllImport("kernel32.dll", CharSet = CharSet.Ansi, SetLastError = true)]
    private static extern IntPtr GetProcAddress(IntPtr module, string procedureName);

    public static bool LoadLibraryInProcess(int processId, string dllPath)
    {
        if (Environment.Is64BitProcess)
            throw new PlatformNotSupportedException("Для загрузки x86 DLL Launcher должен работать как 32-битный процесс.");

        var process = OpenProcess(ProcessCreateThread | ProcessQueryInformation | ProcessVmOperation | ProcessVmWrite, false, processId);
        if (process == IntPtr.Zero) throw new InvalidOperationException("OpenProcess: " + new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()).Message);

        IntPtr remoteBuffer = IntPtr.Zero;
        IntPtr thread = IntPtr.Zero;
        try
        {
            var bytes = Encoding.Unicode.GetBytes(dllPath + "\0");
            remoteBuffer = VirtualAllocEx(process, IntPtr.Zero, (UIntPtr)bytes.Length, MemCommit | MemReserve, PageReadWrite);
            if (remoteBuffer == IntPtr.Zero) throw new InvalidOperationException("VirtualAllocEx: " + new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()).Message);
            if (!WriteProcessMemory(process, remoteBuffer, bytes, (UIntPtr)bytes.Length, out var written) || written.ToUInt64() != (ulong)bytes.Length)
                throw new InvalidOperationException("WriteProcessMemory: " + new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()).Message);

            var kernel = GetModuleHandleA("kernel32.dll");
            var loadLibrary = kernel == IntPtr.Zero ? IntPtr.Zero : GetProcAddress(kernel, "LoadLibraryW");
            if (loadLibrary == IntPtr.Zero) throw new InvalidOperationException("Не удалось получить адрес LoadLibraryW.");
            thread = CreateRemoteThread(process, IntPtr.Zero, UIntPtr.Zero, loadLibrary, remoteBuffer, 0, out _);
            if (thread == IntPtr.Zero) throw new InvalidOperationException("CreateRemoteThread: " + new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()).Message);

            var wait = WaitForSingleObject(thread, 15000);
            if (wait == WaitTimeout) throw new TimeoutException("CS:S не завершила LoadLibraryW за 15 секунд.");
            if (wait != WaitObject0) throw new InvalidOperationException("Ожидание потока завершилось ошибкой: " + wait);
            if (!GetExitCodeThread(thread, out var moduleHandle) || moduleHandle == 0)
                throw new InvalidOperationException("LoadLibraryW вернула нулевой дескриптор модуля.");
            return true;
        }
        finally
        {
            if (thread != IntPtr.Zero) CloseHandle(thread);
            if (remoteBuffer != IntPtr.Zero) VirtualFreeEx(process, remoteBuffer, UIntPtr.Zero, MemRelease);
            CloseHandle(process);
        }
    }
}
