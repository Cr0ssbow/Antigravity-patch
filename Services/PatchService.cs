using System.Diagnostics;
using System.IO;
using System.Text;

namespace AntigravityPatch.Services;

/// <summary>Состояние файла language_server относительно патча.</summary>
public enum PatchState
{
    /// <summary>Файл не найден.</summary>
    NotFound,

    /// <summary>В файле нет ни одной из строк патча (другая версия / не тот файл).</summary>
    Unknown,

    /// <summary>Файл в оригинальном состоянии.</summary>
    Original,

    /// <summary>Файл пропатчен.</summary>
    Patched,

    /// <summary>Найдены и оригинальная, и патченная строки.</summary>
    Mixed,

    /// <summary>Файл не удалось прочитать.</summary>
    Error,
}

/// <summary>Результат проверки файла.</summary>
public sealed record FileStatus(PatchState State, int OriginalCount, int PatchedCount, long FileSize)
{
    public static FileStatus NotFound { get; } = new(PatchState.NotFound, 0, 0, 0);
    public static FileStatus Error { get; } = new(PatchState.Error, 0, 0, 0);
}

/// <summary>Полная информация о файле для интерфейса.</summary>
public sealed record FileInspection(
    FileStatus Status,
    IReadOnlyList<string> RunningServerProcesses,
    bool IsLocked,
    bool IsReadOnly);

/// <summary>Результат применения или снятия патча.</summary>
public sealed record PatchResult(
    int ReplacedCount,
    string BackupPath,
    bool RestoredFromBackup,
    bool BackupCreated);

/// <summary>
/// Логика патча: замена ASCII-строки "ineligible" на "inexigible" (обе длиной 10 байт)
/// и обратная замена. Перед изменением файла создаётся резервная копия .bak.
/// </summary>
public static class PatchService
{
    public const string BackupExtension = ".bak";
    public const string OriginalTokenText = "ineligible";
    public const string PatchedTokenText = "inexigible";

    private const int WindowSize = 8 * 1024 * 1024;

    private static readonly byte[] OriginalToken = Encoding.ASCII.GetBytes(OriginalTokenText);
    private static readonly byte[] PatchedToken = Encoding.ASCII.GetBytes(PatchedTokenText);

    private static readonly string[] ServerFileNames =
    {
        "language_server.exe",
        "language_server_windows_x64.exe",
    };

    private static readonly string[] ServerProcessNames =
    {
        "language_server",
        "language_server_windows_x64",
        "language_server_windows_arm64",
        "agy",
    };

    /// <summary>Ищет language_server.exe / language_server_windows_x64.exe в стандартных местах установки Antigravity.</summary>
    public static string? FindLanguageServerExe()
    {
        foreach (var directory in GetCandidateDirectories())
        {
            foreach (var fileName in ServerFileNames)
            {
                var candidate = Path.Combine(directory, fileName);
                if (File.Exists(candidate))
                    return candidate;
            }
        }

        return null;
    }

    /// <summary>Ищет language_server.exe, а если его нет — agy.exe (Antigravity IDE).</summary>
    public static string? FindLanguageServer()
    {
        var languageServer = FindLanguageServerExe();
        if (languageServer is not null)
            return languageServer;

        var agyPath = GetAgyPath();
        return File.Exists(agyPath) ? agyPath : null;
    }

    /// <summary>Стандартный путь language_server.exe (для подсказок, если файл не найден).</summary>
    public static string GetDefaultLanguageServerPath()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(localAppData, "Programs", "antigravity", "resources", "bin", "language_server.exe");
    }

    /// <summary>Путь к бэкенду Antigravity IDE — agy.exe.</summary>
    public static string GetAgyPath()
    {
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Path.Combine(userProfile, ".gemini", "bin", "agy.exe");
    }

    /// <summary>Возвращает список стандартных папок, где может лежать language_server.</summary>
    public static IReadOnlyList<string> GetCandidateDirectories()
    {
        var directories = new List<string>();
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var programs = Path.Combine(localAppData, "Programs");

        foreach (var folder in new[] { "antigravity", "Antigravity", "Antigravity IDE", "antigravity-ide" })
            directories.Add(Path.Combine(programs, folder, "resources", "bin"));

        // Динамически добавляем папки Programs, в имени которых есть "antigravity".
        try
        {
            if (Directory.Exists(programs))
            {
                foreach (var subDirectory in Directory.EnumerateDirectories(programs))
                {
                    var name = Path.GetFileName(subDirectory);
                    if (name.Contains("antigravity", StringComparison.OrdinalIgnoreCase))
                        directories.Add(Path.Combine(subDirectory, "resources", "bin"));
                }
            }
        }
        catch (IOException)
        {
            // Поиск не должен падать из-за проблем с доступом к отдельной папке.
        }
        catch (UnauthorizedAccessException)
        {
        }

        // На случай установки для всех пользователей.
        foreach (var root in new[]
                 {
                     Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                     Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                 })
        {
            if (string.IsNullOrWhiteSpace(root))
                continue;

            foreach (var folder in new[] { "Antigravity", "antigravity" })
                directories.Add(Path.Combine(root, folder, "resources", "bin"));
        }

        return directories.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Проверяет состояние файла (только чтение, без изменений).</summary>
    public static FileStatus Check(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return FileStatus.NotFound;

        using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete,
            1024 * 1024,
            FileOptions.SequentialScan);

        long length = stream.Length;
        var (originalCount, patchedCount) = CountTokens(stream, length);

        return new FileStatus(DetermineState(originalCount, patchedCount), originalCount, patchedCount, length);
    }

    /// <summary>Проверяет файл и собирает дополнительную информацию (процессы, блокировка, атрибуты).</summary>
    public static FileInspection Inspect(string path)
    {
        var status = Check(path);
        var runningProcesses = GetRunningServerProcesses();

        if (status.State == PatchState.NotFound)
            return new FileInspection(status, runningProcesses, false, false);

        bool isReadOnly = false;
        try
        {
            isReadOnly = new FileInfo(path).IsReadOnly;
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }

        bool isLocked = !isReadOnly && IsLocked(path);
        return new FileInspection(status, runningProcesses, isLocked, isReadOnly);
    }

    /// <summary>Применяет патч: ineligible → inexigible. Перед изменением создаёт .bak.</summary>
    public static PatchResult ApplyPatch(string path, Action<string>? log = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        if (!File.Exists(path))
            throw new FileNotFoundException("Файл не найден.", path);

        var status = Check(path);
        log?.Invoke($"Состояние до патча: {StateName(status.State)} (ineligible: {status.OriginalCount}, inexigible: {status.PatchedCount}).");

        switch (status.State)
        {
            case PatchState.Patched:
                throw new InvalidOperationException("Файл уже пропатчен — повторный патч не требуется.");
            case PatchState.Mixed:
                throw new InvalidOperationException("Файл в смешанном состоянии: есть и «ineligible», и «inexigible». Сначала нажмите «Убрать патч».");
            case PatchState.Unknown:
                throw new InvalidOperationException("В файле не найдено вхождений «ineligible» — патчить нечего. Возможно, это другая версия language_server.");
        }

        EnsureServerNotRunning();
        EnsureWritable(path);

        string backupPath = path + BackupExtension;
        bool backupCreated = false;

        if (File.Exists(backupPath))
        {
            var backupStatus = Check(backupPath);
            if (backupStatus.State == PatchState.Original)
            {
                log?.Invoke($"Бэкап уже существует и корректен: {Path.GetFileName(backupPath)}");
            }
            else
            {
                log?.Invoke($"Существующий бэкап не является оригиналом ({StateName(backupStatus.State)}) — перезаписываю корректным бэкапом.");
                File.Copy(path, backupPath, overwrite: true);
                backupCreated = true;
            }
        }
        else
        {
            log?.Invoke("Создание резервной копии…");
            File.Copy(path, backupPath, overwrite: false);
            backupCreated = true;
        }

        if (backupCreated)
        {
            var backupStatus = Check(backupPath);
            if (backupStatus.State != PatchState.Original)
                throw new IOException($"Не удалось создать корректный бэкап: {backupPath}");

            log?.Invoke($"Бэкап создан: {backupPath}");
        }

        int replaced = ReplaceInPlace(path, OriginalToken, PatchedToken, log, cancellationToken);
        if (replaced == 0)
            throw new InvalidOperationException("При повторном сканировании вхождения «ineligible» не найдены — файл не изменён.");

        var after = Check(path);
        if (after.State != PatchState.Patched)
        {
            log?.Invoke("Контрольная проверка после патча не пройдена — восстанавливаю файл из бэкапа.");
            File.Copy(backupPath, path, overwrite: true);
            throw new IOException("Патч не применён: контрольная проверка не пройдена. Файл восстановлен из бэкапа.");
        }

        return new PatchResult(replaced, backupPath, RestoredFromBackup: false, BackupCreated: backupCreated);
    }

    /// <summary>Снимает патч. Если есть корректный .bak — восстанавливает из него, иначе делает обратную замену.</summary>
    public static PatchResult RemovePatch(string path, Action<string>? log = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        if (!File.Exists(path))
            throw new FileNotFoundException("Файл не найден.", path);

        var status = Check(path);
        log?.Invoke($"Состояние до снятия патча: {StateName(status.State)} (ineligible: {status.OriginalCount}, inexigible: {status.PatchedCount}).");

        switch (status.State)
        {
            case PatchState.Original:
                throw new InvalidOperationException("Файл не пропатчен — снимать нечего.");
            case PatchState.Unknown:
                throw new InvalidOperationException("В файле не найдено ни «ineligible», ни «inexigible» — нечего восстанавливать.");
        }

        EnsureServerNotRunning();
        EnsureWritable(path);

        string backupPath = path + BackupExtension;
        bool restoredFromBackup = false;
        bool backupCreated = false;

        if (File.Exists(backupPath))
        {
            var backupStatus = Check(backupPath);
            if (backupStatus.State == PatchState.Original)
            {
                log?.Invoke($"Восстановление из бэкапа: {backupPath}");
                File.Copy(backupPath, path, overwrite: true);
                restoredFromBackup = true;
            }
            else
            {
                log?.Invoke($"Бэкап не является оригиналом ({StateName(backupStatus.State)}) — выполняю обратную замену байтов.");
            }
        }
        else
        {
            log?.Invoke("Бэкап не найден — выполняю обратную замену байтов (inexigible → ineligible).");
        }

        int replaced = 0;
        if (!restoredFromBackup)
        {
            replaced = ReplaceInPlace(path, PatchedToken, OriginalToken, log, cancellationToken);
            if (replaced == 0)
                throw new InvalidOperationException("Вхождения «inexigible» не найдены — файл не изменён.");
        }

        var after = Check(path);
        if (after.State != PatchState.Original)
            throw new IOException($"После снятия патча состояние файла: {StateName(after.State)}. Проверьте файл вручную.");

        // Если бэкапа не было или он был повреждён, сохраняем восстановленный оригинал как новый .bak.
        if (!restoredFromBackup)
        {
            var backupStatus = File.Exists(backupPath) ? Check(backupPath) : FileStatus.NotFound;
            if (backupStatus.State != PatchState.Original)
            {
                File.Copy(path, backupPath, overwrite: true);
                backupCreated = true;
                log?.Invoke($"Оригинальный файл сохранён как бэкап: {Path.GetFileName(backupPath)}");
            }
        }

        return new PatchResult(replaced, backupPath, restoredFromBackup, backupCreated);
    }

    /// <summary>Возвращает запущенные процессы языкового сервера в виде "имя (PID n)".</summary>
    public static IReadOnlyList<string> GetRunningServerProcesses()
    {
        var result = new List<string>();

        foreach (var processName in ServerProcessNames)
        {
            Process[] processes;
            try
            {
                processes = Process.GetProcessesByName(processName);
            }
            catch (Exception)
            {
                continue;
            }

            foreach (var process in processes)
            {
                try
                {
                    result.Add($"{process.ProcessName}.exe (PID {process.Id})");
                }
                catch (InvalidOperationException)
                {
                    // Процесс успел завершиться.
                }
                finally
                {
                    process.Dispose();
                }
            }
        }

        return result;
    }

    /// <summary>Проверяет, можно ли открыть файл монопольно (не блокирует ли его кто-то).</summary>
    public static bool IsLocked(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            return false;
        }
        catch (IOException)
        {
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return true;
        }
    }

    /// <summary>Человекочитаемое название состояния.</summary>
    public static string StateName(PatchState state) => state switch
    {
        PatchState.Original => "Оригинал",
        PatchState.Patched => "Пропатчен",
        PatchState.Mixed => "Смешанное состояние",
        PatchState.NotFound => "Файл не найден",
        PatchState.Error => "Ошибка доступа",
        _ => "Неизвестно",
    };

    private static PatchState DetermineState(int originalCount, int patchedCount) => (originalCount, patchedCount) switch
    {
        (> 0, 0) => PatchState.Original,
        (0, > 0) => PatchState.Patched,
        (> 0, > 0) => PatchState.Mixed,
        _ => PatchState.Unknown,
    };

    private static void EnsureServerNotRunning()
    {
        var running = GetRunningServerProcesses();
        if (running.Count == 0)
            return;

        throw new InvalidOperationException(
            "Запущен процесс " + string.Join(", ", running) +
            ". Закройте Antigravity / Antigravity IDE (и языковой сервер) и повторите попытку.");
    }

    private static void EnsureWritable(string path)
    {
        bool isReadOnly = false;
        try
        {
            isReadOnly = new FileInfo(path).IsReadOnly;
        }
        catch (IOException)
        {
        }

        if (isReadOnly)
            throw new IOException("Файл доступен только для чтения. Снимите атрибут «Только чтение» и повторите попытку.");

        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new IOException("Нет прав на запись в файл. Попробуйте запустить приложение от имени администратора.", ex);
        }
        catch (IOException ex)
        {
            throw new IOException(
                "Файл заблокирован другим процессом (возможно, запущен language_server или его проверяет антивирус). " +
                "Закройте Antigravity и повторите попытку.", ex);
        }
    }

    /// <summary>Считает вхождения обеих строк, читая файл окнами по 8 МБ.</summary>
    private static (int OriginalCount, int PatchedCount) CountTokens(Stream stream, long length)
    {
        int originalCount = 0;
        int patchedCount = 0;

        if (length <= 0)
            return (0, 0);

        var buffer = new byte[WindowSize + OriginalToken.Length - 1];
        long position = 0;

        while (position < length)
        {
            stream.Position = position;
            int wanted = (int)Math.Min(buffer.Length, length - position);
            int read = ReadFull(stream, buffer, wanted);
            if (read <= 0)
                break;

            var window = buffer.AsSpan(0, read);
            originalCount += CountInWindow(window, OriginalToken);
            patchedCount += CountInWindow(window, PatchedToken);

            position += WindowSize;
        }

        return (originalCount, patchedCount);
    }

    /// <summary>
    /// Ищет абсолютные смещения строки. Последние 9 байт окна перекрываются со следующим окном,
    /// поэтому совпадения, начинающиеся в перекрытии, считаются в следующем окне.
    /// </summary>
    private static List<long> FindOffsets(Stream stream, long length, byte[] token, CancellationToken cancellationToken)
    {
        var offsets = new List<long>();
        if (length <= 0)
            return offsets;

        var buffer = new byte[WindowSize + token.Length - 1];
        long position = 0;

        while (position < length)
        {
            cancellationToken.ThrowIfCancellationRequested();

            stream.Position = position;
            int wanted = (int)Math.Min(buffer.Length, length - position);
            int read = ReadFull(stream, buffer, wanted);
            if (read <= 0)
                break;

            var window = buffer.AsSpan(0, read);
            int offset = 0;

            while (offset < window.Length)
            {
                int index = window[offset..].IndexOf(token);
                if (index < 0)
                    break;

                int absolute = offset + index;
                if (absolute >= WindowSize)
                    break;

                offsets.Add(position + absolute);
                offset = absolute + 1;
            }

            position += WindowSize;
        }

        return offsets;
    }

    private static int CountInWindow(ReadOnlySpan<byte> window, ReadOnlySpan<byte> token)
    {
        int count = 0;
        int offset = 0;

        while (offset < window.Length)
        {
            int index = window[offset..].IndexOf(token);
            if (index < 0)
                break;

            int absolute = offset + index;
            if (absolute >= WindowSize)
                break;

            count++;
            offset = absolute + 1;
        }

        return count;
    }

    private static int ReadFull(Stream stream, byte[] buffer, int count)
    {
        int total = 0;

        while (total < count)
        {
            int read = stream.Read(buffer, total, count - total);
            if (read == 0)
                break;

            total += read;
        }

        return total;
    }

    /// <summary>Заменяет все вхождения from на to прямо в файле (длины строк совпадают).</summary>
    private static int ReplaceInPlace(
        string path,
        byte[] from,
        byte[] to,
        Action<string>? log,
        CancellationToken cancellationToken)
    {
        if (from.Length != to.Length)
            throw new ArgumentException("Строки патча должны быть одинаковой длины.");

        using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.ReadWrite,
            FileShare.None,
            1024 * 1024);

        long length = stream.Length;
        var offsets = FindOffsets(stream, length, from, cancellationToken);
        if (offsets.Count == 0)
            return 0;

        log?.Invoke($"Найдено вхождений «{Encoding.ASCII.GetString(from)}»: {offsets.Count}. Выполняется замена…");

        foreach (long offset in offsets)
        {
            cancellationToken.ThrowIfCancellationRequested();
            stream.Position = offset;
            stream.Write(to, 0, to.Length);
        }

        stream.Flush(flushToDisk: true);
        log?.Invoke($"Заменено вхождений: {offsets.Count}.");

        return offsets.Count;
    }
}
