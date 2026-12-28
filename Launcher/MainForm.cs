using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace StrafeAnalyzer.Launcher;

internal sealed class MainForm : Form
{
    private readonly TextBox gamePath = new() { ReadOnly = true, Dock = DockStyle.Fill };
    private readonly TextBox dllPath = new() { ReadOnly = true, Dock = DockStyle.Fill };
    private readonly ComboBox processPicker = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
    private readonly Label status = new() { AutoSize = true, Text = "Ожидание настройки локального Injector." };
    private readonly Button injectButton = new() { Text = "Загрузить Analyzer DLL", AutoSize = true, Enabled = false };
    private readonly Button browseGameButton = new() { Text = "Обзор…", AutoSize = true };
    private readonly Button browseDllButton = new() { Text = "Обзор…", AutoSize = true };
    private readonly Button refreshButton = new() { Text = "Обновить список", AutoSize = true };
    private readonly CheckBox autoInject = new() { Text = "Автоматически загружать DLL при запуске CS:S", AutoSize = true };
    private readonly CheckBox insecureAck = new() { Text = "Подтверждаю: игра запущена с -insecure и используется только локальная/LAN-сессия", AutoSize = true }; 
    private readonly HashSet<int> autoAttemptedPids = new();
    private readonly TextBox log = new() { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill };
    private readonly System.Windows.Forms.Timer monitor = new() { Interval = 1500 };
    private readonly HashSet<int> loadedPids = new();

    public MainForm()
    {
        Text = "spicy's strafe analyzer — local";
        BackColor = Color.FromArgb(8, 12, 19);
        ForeColor = Color.FromArgb(190, 205, 220);
        Font = new Font("Segoe UI", 9F);
        MinimumSize = new Size(720, 480);
        Size = new Size(840, 570);
        StartPosition = FormStartPosition.CenterScreen;

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(14), ColumnCount = 3, RowCount = 8 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        for (var i = 0; i < 7; i++) layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        layout.Controls.Add(new Label { Text = "Установка CS:S:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        layout.Controls.Add(gamePath, 1, 0);
        layout.Controls.Add(browseGameButton, 2, 0);
        layout.Controls.Add(new Label { Text = "Analyzer DLL:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 1);
        layout.Controls.Add(dllPath, 1, 1);
        layout.Controls.Add(browseDllButton, 2, 1);

        var warning = new Label
        {
            Text = "Сначала самостоятельно запустите Counter-Strike: Source с параметром -insecure. " +
                   "Launcher не запускает игру: он обнаруживает уже работающий cstrike_win64.exe и загружает DLL только в выбранный процесс CS:S.",
            AutoSize = true,
            MaximumSize = new Size(760, 0),
            ForeColor = Color.DarkRed,
            Padding = new Padding(0, 10, 0, 10)
        };
        layout.Controls.Add(warning, 0, 2);
        layout.SetColumnSpan(warning, 3);

        layout.Controls.Add(new Label { Text = "Запущенная игра:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 3);
        layout.Controls.Add(processPicker, 1, 3);
        layout.Controls.Add(refreshButton, 2, 3);

        layout.Controls.Add(autoInject, 0, 4);
        layout.SetColumnSpan(autoInject, 3);
        layout.Controls.Add(insecureAck, 0, 5);
        layout.SetColumnSpan(insecureAck, 3);
        layout.Controls.Add(injectButton, 0, 6);
        layout.SetColumnSpan(injectButton, 3);
        layout.Controls.Add(new Label { Text = "Состояние:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 7);
        layout.Controls.Add(status, 1, 7);
        layout.SetColumnSpan(status, 2);

        var logLabel = new Label { Text = "Журнал", AutoSize = true, Padding = new Padding(0, 10, 0, 4) };
        layout.Controls.Add(logLabel, 0, 8);
        layout.SetColumnSpan(logLabel, 3);
        layout.Controls.Add(log, 0, 9);
        layout.SetColumnSpan(log, 3);
        layout.RowCount = 10;
        layout.RowStyles.Clear();
        for (var i = 0; i < 9; i++) layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(layout);
        ApplyTheme(layout);

        browseGameButton.Click += (_, _) => BrowseGame();
        browseDllButton.Click += (_, _) => BrowseDll();
        refreshButton.Click += (_, _) => RefreshProcesses();
        injectButton.Click += (_, _) => InjectAnalyzer();
        processPicker.SelectedIndexChanged += (_, _) => UpdateControls();
        autoInject.CheckedChanged += (_, _) => { SavePaths(); UpdateControls(); };
        insecureAck.CheckedChanged += (_, _) => { SavePaths(); UpdateControls(); };
        monitor.Tick += (_, _) => RefreshProcesses();
        RestorePaths();
        RefreshProcesses();
        monitor.Start();
    }


    private static void ApplyTheme(Control parent)
    {
        foreach (Control control in parent.Controls)
        {
            control.ForeColor = Color.FromArgb(176, 195, 216);
            if (control is TextBox textBox)
            {
                textBox.BackColor = Color.FromArgb(13, 19, 29);
                textBox.BorderStyle = BorderStyle.FixedSingle;
            }
            else if (control is ComboBox combo)
            {
                combo.BackColor = Color.FromArgb(13, 19, 29);
                combo.FlatStyle = FlatStyle.Flat;
            }
            else if (control is Button button)
            {
                button.FlatStyle = FlatStyle.Flat;
                button.FlatAppearance.BorderColor = Color.FromArgb(75, 96, 119);
                button.BackColor = Color.FromArgb(15, 23, 35);
                button.ForeColor = Color.FromArgb(244, 181, 54);
            }
            else if (control is CheckBox checkBox)
            {
                checkBox.BackColor = Color.Transparent;
                checkBox.ForeColor = Color.FromArgb(244, 181, 54);
            }
            else if (control is Label label)
            {
                label.BackColor = Color.Transparent;
            }
            if (control.HasChildren) ApplyTheme(control);
        }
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
            if (lines.Length > 2) autoInject.Checked = lines[2] == "1";
            if (lines.Length > 3) insecureAck.Checked = lines[3] == "1";
        }
        catch (Exception ex) { Log("Не удалось прочитать настройки: " + ex.Message); }
    }

    private void SavePaths()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
            File.WriteAllLines(SettingsPath, new[] { gamePath.Text, dllPath.Text, autoInject.Checked ? "1" : "0", insecureAck.Checked ? "1" : "0" });
        }
        catch (Exception ex) { Log("Не удалось сохранить настройки: " + ex.Message); }
    }

    private void BrowseGame()
    {
        using var dialog = new OpenFileDialog { Title = "Выберите cstrike_win64.exe из папки Counter-Strike Source", Filter = "cstrike_win64.exe|cstrike_win64.exe|Executable files|*.exe" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            ValidateX64Pe(dialog.FileName, 0x8664, "Counter-Strike: Source x64 executable");
            if (!IsValidCssFolder(dialog.FileName))
            {
                MessageBox.Show(this, "В выбранной папке не найдена подпапка cstrike. Выберите cstrike_win64.exe из актуальной установки Counter-Strike: Source.", "Неверная папка игры", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            gamePath.Text = dialog.FileName;
            SavePaths();
            RefreshProcesses();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Неверный исполняемый файл CS:S", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void BrowseDll()
    {
        using var dialog = new OpenFileDialog { Title = "Выберите собранную Analyzer DLL", Filter = "Analyzer DLL|*.dll|All files|*.*" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        dllPath.Text = dialog.FileName;
        SavePaths();
        UpdateControls();
    }

    private static bool IsValidCssFolder(string exePath)
    {
        var dir = Path.GetDirectoryName(exePath);
        return Path.GetFileName(exePath).Equals("cstrike_win64.exe", StringComparison.OrdinalIgnoreCase)
            && dir is not null
            && Directory.Exists(Path.Combine(dir, "cstrike"));
    }

    private void RefreshProcesses()
    {
        var selectedPid = (processPicker.SelectedItem as GameProcess)?.Id;
        var matches = new List<GameProcess>();
        if (IsValidCssFolder(gamePath.Text))
        {
            foreach (var process in Process.GetProcessesByName("cstrike_win64"))
            {
                using (process)
                {
                    try
                    {
                        var path = process.MainModule?.FileName;
                        if (!string.IsNullOrWhiteSpace(path) &&
                            Path.GetFullPath(path).Equals(Path.GetFullPath(gamePath.Text), StringComparison.OrdinalIgnoreCase))
                            matches.Add(new GameProcess(process.Id, path));
                    }
                    catch (Exception ex)
                    {
                        Log($"Не удалось проверить процесс {process.Id}: {ex.Message}");
                    }
                }
            }
        }

        var activePids = matches.Select(p => p.Id).ToHashSet();
        loadedPids.RemoveWhere(pid => !activePids.Contains(pid));
        autoAttemptedPids.RemoveWhere(pid => !activePids.Contains(pid));

        processPicker.BeginUpdate();
        processPicker.Items.Clear();
        foreach (var item in matches) processPicker.Items.Add(item);
        var selectedIndex = matches.FindIndex(p => p.Id == selectedPid);
        if (matches.Count > 0) processPicker.SelectedIndex = selectedIndex >= 0 ? selectedIndex : 0;
        processPicker.EndUpdate();

        if (matches.Count == 0)
            status.Text = "Ожидание CS:S. Запусти игру с -insecure.";
        UpdateControls();

        if (autoInject.Checked && insecureAck.Checked && matches.Count > 0)
        {
            var candidate = matches.FirstOrDefault(p => !loadedPids.Contains(p.Id) && !autoAttemptedPids.Contains(p.Id));
            if (candidate is not null)
            {
                autoAttemptedPids.Add(candidate.Id);
                processPicker.SelectedItem = candidate;
                Log($"Автообнаружение CS:S (PID {candidate.Id}); начинаю загрузку.");
                InjectAnalyzer();
            }
        }
    }

    private GameProcess? SelectedGame => processPicker.SelectedItem as GameProcess;

    private void UpdateControls()
    {
        var gameSelected = IsValidCssFolder(gamePath.Text);
        var dllSelected = File.Exists(dllPath.Text);
        var processSelected = SelectedGame is not null;
        var autoAllowed = autoInject.Checked && insecureAck.Checked;
        var alreadyLoaded = processSelected && loadedPids.Contains(SelectedGame!.Id);
        injectButton.Enabled = gameSelected && dllSelected && processSelected && !alreadyLoaded && insecureAck.Checked;
        autoInject.Enabled = gameSelected && dllSelected;
        insecureAck.Enabled = gameSelected && dllSelected;
        if (alreadyLoaded)
            status.Text = $"Analyzer DLL уже загружена в CS:S (PID {SelectedGame!.Id}).";
        else if (processSelected)
            status.Text = autoAllowed ? $"CS:S обнаружена (PID {SelectedGame!.Id}); автоинъекция включена." : $"CS:S обнаружена (PID {SelectedGame!.Id}); можно загрузить DLL после подтверждения -insecure.";
    }

    private void InjectAnalyzer()
    {
        try
        {
            if (!insecureAck.Checked)
                throw new InvalidOperationException("Подтверди запуск CS:S с -insecure и использование только локальной/LAN-сессии.");
            var selected = SelectedGame ?? throw new InvalidOperationException("Сначала запусти CS:S и обнови список процессов.");
            if (!File.Exists(dllPath.Text)) throw new FileNotFoundException("Analyzer DLL не найдена.");
            ValidateX64Dll(dllPath.Text);

            using var target = Process.GetProcessById(selected.Id);
            var actualExe = Path.GetFullPath(target.MainModule?.FileName ?? "");
            if (!actualExe.Equals(Path.GetFullPath(gamePath.Text), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Выбранный процесс больше не соответствует указанной установке CS:S. Обновите список.");

            var fullDllPath = Path.GetFullPath(dllPath.Text);
            foreach (ProcessModule module in target.Modules)
            {
                if (Path.GetFullPath(module.FileName).Equals(fullDllPath, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Эта DLL уже загружена в выбранный процесс. Повторная загрузка может установить хуки повторно.");
            }

            var digest = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(fullDllPath))).ToLowerInvariant();
            Log($"Целевой процесс: cstrike_win64.exe, PID {selected.Id}");
            Log("SHA-256 DLL: " + digest);
            if (!NativeLoader.LoadLibraryInProcess(selected.Id, fullDllPath))
                throw new InvalidOperationException("Windows не подтвердила успешную загрузку DLL.");

            loadedPids.Add(selected.Id);
            Log("LoadLibraryW завершилась успешно. DLL выполняет x64 ABI-диагностику, не устанавливает хуки и выгружается после проверки.");
            status.Text = "Диагностика завершена; функции x64 пока отключены.";
            MessageBox.Show(this, "DLL успешно запущена. Текущая x64-сборка проверяет интерфейсы в безопасном режиме, не устанавливает игровые хуки и выгружается. Меню и функции анализатора пока недоступны.", "Диагностика завершена", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            Log("Ошибка загрузки DLL: " + ex.Message);
            MessageBox.Show(this, ex.Message, "Не удалось загрузить Analyzer DLL", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        RefreshProcesses();
    }

    private static void ValidateX64Dll(string path) =>
        ValidateX64Pe(path, 0x8664, "Analyzer x64 DLL");

    private static void ValidateX64Pe(string path, ushort expectedMachine, string description)
    {
        using var stream = File.OpenRead(path);
        using var reader = new BinaryReader(stream);
        if (reader.ReadUInt16() != 0x5A4D)
            throw new InvalidDataException($"{description}: отсутствует сигнатура MZ.");
        stream.Position = 0x3C;
        var peOffset = reader.ReadInt32();
        if (peOffset < 0 || peOffset > stream.Length - 6)
            throw new InvalidDataException($"{description}: повреждён заголовок PE.");
        stream.Position = peOffset;
        if (reader.ReadUInt32() != 0x00004550 || reader.ReadUInt16() != expectedMachine)
            throw new InvalidDataException($"{description}: требуется архитектура x64 (PE machine 0x8664).");
    }

    private void Log(string message)
    {
        log.AppendText($"[{DateTime.Now:HH:mm:ss}] {message}{Environment.NewLine}");
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        monitor.Stop();
        base.OnFormClosing(e);
    }

    private sealed record GameProcess(int Id, string Path)
    {
        public override string ToString() => $"cstrike_win64.exe — PID {Id}";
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
        if (!Environment.Is64BitProcess)
            throw new PlatformNotSupportedException("Для загрузки x64 DLL Injector должен работать как 64-битный процесс.");

        var process = OpenProcess(ProcessCreateThread | ProcessQueryInformation | ProcessVmOperation | ProcessVmWrite, false, processId);
        if (process == IntPtr.Zero) throw new InvalidOperationException("OpenProcess: " + new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()).Message);

        IntPtr remoteBuffer = IntPtr.Zero;
        IntPtr thread = IntPtr.Zero;
        var remoteThreadFinished = false;
        try
        {
            var bytes = Encoding.Unicode.GetBytes(dllPath + "\0");
            remoteBuffer = VirtualAllocEx(process, IntPtr.Zero, (UIntPtr)bytes.Length, MemCommit | MemReserve, PageReadWrite);
            if (remoteBuffer == IntPtr.Zero) throw new InvalidOperationException("VirtualAllocEx: " + new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()).Message);
            if (!WriteProcessMemory(process, remoteBuffer, bytes, (UIntPtr)bytes.Length, out var written) || written.ToUInt64() != (ulong)bytes.Length)
                throw new InvalidOperationException("WriteProcessMemory: " + new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()).Message);

            var localKernel = GetModuleHandleA("kernel32.dll");
            var localLoadLibrary = localKernel == IntPtr.Zero ? IntPtr.Zero : GetProcAddress(localKernel, "LoadLibraryW");
            if (localKernel == IntPtr.Zero || localLoadLibrary == IntPtr.Zero)
                throw new InvalidOperationException("Не удалось получить адрес LoadLibraryW.");

            // GetProcAddress may return a forwarded address (for example, in KernelBase.dll).
            // Find the module that actually contains the local address, then apply its RVA
            // to the corresponding module in the target process.
            using var currentProcess = Process.GetCurrentProcess();
            using var targetForModules = Process.GetProcessById(processId);
            var localOwner = currentProcess.Modules.Cast<ProcessModule>()
                .FirstOrDefault(m =>
                {
                    var start = m.BaseAddress.ToInt64();
                    var address = localLoadLibrary.ToInt64();
                    return address >= start && address < start + m.ModuleMemorySize;
                });
            if (localOwner is null)
                throw new InvalidOperationException("Не удалось определить модуль, содержащий LoadLibraryW.");
            var remoteOwner = targetForModules.Modules.Cast<ProcessModule>()
                .FirstOrDefault(m => m.ModuleName.Equals(localOwner.ModuleName, StringComparison.OrdinalIgnoreCase));
            if (remoteOwner is null)
                throw new InvalidOperationException("В целевом процессе не найден модуль " + localOwner.ModuleName + ".");
            var loadLibraryRva = localLoadLibrary.ToInt64() - localOwner.BaseAddress.ToInt64();
            var remoteLoadLibrary = new IntPtr(remoteOwner.BaseAddress.ToInt64() + loadLibraryRva);

            thread = CreateRemoteThread(process, IntPtr.Zero, UIntPtr.Zero, remoteLoadLibrary, remoteBuffer, 0, out _);
            if (thread == IntPtr.Zero) throw new InvalidOperationException("CreateRemoteThread: " + new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()).Message);

            var wait = WaitForSingleObject(thread, 15000);
            if (wait == WaitObject0)
                remoteThreadFinished = true;
            else if (wait == WaitTimeout)
                throw new TimeoutException("CS:S не завершила LoadLibraryW за 15 секунд. Буфер пути оставлен в целевом процессе до его завершения, чтобы не повредить работающий поток.");
            else
                throw new InvalidOperationException("Ожидание потока завершилось ошибкой: " + wait);
            // GetExitCodeThread exposes only a 32-bit DWORD, which cannot represent
            // an x64 HMODULE reliably. Verify the full module path instead.
            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (DateTime.UtcNow < deadline)
            {
                targetForModules.Refresh();
                if (targetForModules.Modules.Cast<ProcessModule>().Any(m =>
                    Path.GetFullPath(m.FileName).Equals(dllPath, StringComparison.OrdinalIgnoreCase)))
                    return true;
                Thread.Sleep(100);
            }
            throw new InvalidOperationException("Поток LoadLibraryW завершился, но Analyzer DLL не появилась в списке модулей процесса.");
        }
        finally
        {
            if (thread != IntPtr.Zero) CloseHandle(thread);
            // Never free the argument while the remote thread may still be reading it.
            // On timeout/error before a confirmed thread exit, leave it allocated until
            // the target process exits rather than risk a remote use-after-free.
            if (remoteBuffer != IntPtr.Zero && (thread == IntPtr.Zero || remoteThreadFinished))
                VirtualFreeEx(process, remoteBuffer, UIntPtr.Zero, MemRelease);
            CloseHandle(process);
        }
    }
}
