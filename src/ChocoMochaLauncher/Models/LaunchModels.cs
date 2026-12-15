using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

namespace ChocoMochaLauncher.Models;

public enum AccountKind
{
    Offline,
    Microsoft
}

public sealed class LauncherAccount
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public AccountKind Kind { get; set; } = AccountKind.Offline;
    public string Username { get; set; } = string.Empty;
    public string Uuid { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public string? ProtectedMicrosoftRefreshToken { get; set; }
    public string? ProtectedMinecraftAccessToken { get; set; }
    public DateTimeOffset? MinecraftTokenExpiresAt { get; set; }
    public DateTimeOffset? LastRefreshedAt { get; set; }

    public Guid ParsedUuid => Guid.TryParse(Uuid, out var parsed)
        ? parsed
        : HmclAuthInfo.ComputeOfflineUuid(Username);

    public override string ToString() => Kind == AccountKind.Microsoft
        ? $"{Username}（Microsoft）"
        : $"{Username}（离线）";
}

public sealed class AccountSettings
{
    public string? SelectedAccountId { get; set; }
    public List<LauncherAccount> Accounts { get; set; } = [];
}

/// <summary>
/// Port of HMCL's org.jackhuang.hmcl.auth.AuthInfo and OfflineAccountFactory UUID rule.
/// </summary>
public sealed record HmclAuthInfo(
    string Username,
    Guid Uuid,
    string AccessToken,
    string UserType,
    string UserProperties = "{}")
{
    public const string UserTypeMsa = "msa";
    public const string UserTypeMojang = "mojang";
    public const string UserTypeLegacy = "legacy";

    public string CompactUuid => Uuid.ToString("N");

    /// <summary>
    /// Computes the exact same RFC 4122 version 3 (MD5) UUID as Java's
    /// <c>UUID.nameUUIDFromBytes(("OfflinePlayer:" + username).getBytes(UTF_8))</c>.
    /// </summary>
    public static Guid ComputeOfflineUuid(string username)
    {
        var input = Encoding.UTF8.GetBytes("OfflinePlayer:" + (username ?? string.Empty));
        var hash = MD5.HashData(input);
        hash[6] = (byte)((hash[6] & 0x0F) | 0x30);
        hash[8] = (byte)((hash[8] & 0x3F) | 0x80);
        return new Guid(hash, bigEndian: true);
    }

    public static HmclAuthInfo CreateOffline(string username, Guid? customUuid = null)
    {
        var trimmed = (username ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
            throw new ArgumentException("离线玩家名称不能为空。", nameof(username));
        var uuid = customUuid ?? ComputeOfflineUuid(trimmed);
        // Matches HMCL OfflineAccount.logInWithoutSkin(): random compact UUID token, "msa" userType, "{}" properties.
        return new HmclAuthInfo(trimmed, uuid, Guid.NewGuid().ToString("N"), UserTypeMsa, "{}");
    }

    public static HmclAuthInfo CreateMicrosoft(string username, Guid uuid, string minecraftAccessToken)
    {
        var trimmed = (username ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
            throw new ArgumentException("Microsoft 玩家名称不能为空。", nameof(username));
        if (string.IsNullOrWhiteSpace(minecraftAccessToken))
            throw new ArgumentException("Minecraft 访问令牌不能为空。", nameof(minecraftAccessToken));
        return new HmclAuthInfo(trimmed, uuid, minecraftAccessToken.Trim(), UserTypeMsa, "{}");
    }
}

public enum LaunchStage
{
    Preparing,
    ResolvingManifest,
    SelectingJava,
    CheckingFiles,
    ExtractingNatives,
    PreparingConfig,
    StartingProcess,
    WaitingForWindow,
    Running,
    Exited,
    Failed,
    Cancelled
}

public enum GameExitType
{
    Normal,
    JvmError,
    ApplicationError,
    Interrupted
}

public enum GameLogLevel
{
    Fatal = 1,
    Error = 2,
    Warn = 3,
    Info = 4,
    Debug = 5,
    Trace = 6
}

public sealed record GameLogEntry(
    DateTimeOffset Timestamp,
    string Text,
    GameLogLevel Level,
    bool IsErrorStream);

public sealed record CrashDiagnosis(
    string RuleId,
    string Title,
    string Suggestion,
    string? Detail = null);

public enum GameProcessPriority
{
    High,
    AboveNormal,
    Normal,
    BelowNormal,
    Low
}

public abstract record QuickPlayTarget
{
    public sealed record MultiPlayer(string ServerAddress) : QuickPlayTarget;
    public sealed record SinglePlayer(string WorldFolderName) : QuickPlayTarget;
    public sealed record Realm(string RealmId) : QuickPlayTarget;
}

public sealed class HmclLaunchOptions
{
    public required string InstanceId { get; init; }
    public required string GameDirectory { get; init; }
    public required string InstanceDirectory { get; init; }
    public required string RunDirectory { get; init; }
    public required JavaInstallation Java { get; init; }
    public required string JavaExecutable { get; init; }
    public string LauncherName { get; init; } = "Choco";
    public string LauncherVersion { get; init; } = "0.1.0";
    public string? VersionName { get; init; }
    public string? ProfileName { get; init; } = "Choco";
    public string? VersionType { get; init; }
    public string? WindowTitle { get; init; }
    public int? MaxMemoryMb { get; init; }
    public int? MinMemoryMb { get; init; }
    public int? MetaspaceMb { get; init; }
    public int Width { get; init; } = 854;
    public int Height { get; init; } = 480;
    public bool Fullscreen { get; init; }
    public GcMode GcMode { get; init; } = GcMode.Auto;
    public bool NoGeneratedJvmArgs { get; init; }
    public bool NoGeneratedOptimizingJvmArgs { get; init; }
    public bool UseCustomNatives { get; init; }
    public string? CustomNativesDirectory { get; init; }
    public bool EnableDebugLogOutput { get; init; }
    public bool DisableAutoGameOptions { get; init; }
    public bool AllowAutoAgent { get; init; } = true;
    public bool SkipFileCheck { get; init; }
    public bool IntegrityCheck { get; init; }
    public GameProcessPriority ProcessPriority { get; init; } = GameProcessPriority.Normal;
    public QuickPlayTarget? QuickPlay { get; init; }
    public IReadOnlyList<string> OverrideJavaArguments { get; init; } = [];
    public IReadOnlyList<string> JavaArguments { get; init; } = [];
    public IReadOnlyList<string> JavaAgents { get; init; } = [];
    public IReadOnlyList<string> GameArguments { get; init; } = [];
    public IReadOnlyDictionary<string, string> EnvironmentVariables { get; init; } = new Dictionary<string, string>();
    public string? LanguageTag { get; init; }
}

public sealed class GameLaunchSession
{
    public const int MaxRetainedLogs = 4000;
    private readonly object _gate = new();
    private readonly List<GameLogEntry> _logs = new(256);
    private CancellationTokenSource? _prepareCts;
    private Process? _process;
    private volatile bool _stopRequested;

    public GameLaunchSession(string instanceKey, string displayName, string versionFolderName, string runDirectory, string playerName)
    {
        SessionId = Guid.NewGuid();
        InstanceKey = instanceKey;
        InstanceDisplayName = displayName;
        VersionFolderName = versionFolderName;
        RunDirectory = runDirectory;
        PlayerName = playerName;
        StartedAt = DateTimeOffset.Now;
    }

    public Guid SessionId { get; }
    public string InstanceKey { get; }
    public string InstanceDisplayName { get; }
    public string VersionFolderName { get; }
    public string RunDirectory { get; }
    public string PlayerName { get; }
    public DateTimeOffset StartedAt { get; }

    public LaunchStage Stage { get; private set; } = LaunchStage.Preparing;
    public string StageMessage { get; private set; } = "正在准备启动…";
    public int ProgressCurrent { get; private set; }
    public int ProgressTotal { get; private set; }
    public string? JavaPath { get; private set; }
    public string? JavaSummary { get; private set; }
    public int? AllocatedMemoryMb { get; private set; }
    public string? CommandLineRedacted { get; private set; }
    public string? LogFilePath { get; private set; }
    public int? ProcessId { get; private set; }
    public DateTimeOffset? ExitedAt { get; private set; }
    public int? ExitCode { get; private set; }
    public GameExitType? ExitType { get; private set; }
    public string? ErrorMessage { get; private set; }
    public string? CrashReportPath { get; private set; }
    public IReadOnlyList<CrashDiagnosis> Diagnoses { get; private set; } = [];
    public IReadOnlyList<string> CrashKeywords { get; private set; } = [];
    public IReadOnlyList<string> Warnings { get; private set; } = [];
    public bool StopRequested => _stopRequested;

    public bool IsActive => Stage is LaunchStage.Preparing or LaunchStage.ResolvingManifest or LaunchStage.SelectingJava
        or LaunchStage.CheckingFiles or LaunchStage.ExtractingNatives or LaunchStage.PreparingConfig
        or LaunchStage.StartingProcess or LaunchStage.WaitingForWindow or LaunchStage.Running;

    public bool IsProcessRunning => Stage is LaunchStage.WaitingForWindow or LaunchStage.Running;

    public event Action<GameLaunchSession>? Updated;
    public event Action<GameLaunchSession, GameLogEntry>? LogAdded;

    public IReadOnlyList<GameLogEntry> GetLogsSnapshot()
    {
        lock (_gate) return _logs.ToArray();
    }

    public string GetAllLogText()
    {
        lock (_gate)
        {
            var sb = new StringBuilder(_logs.Count * 80);
            foreach (var entry in _logs) sb.AppendLine(entry.Text);
            return sb.ToString();
        }
    }

    internal void BindPreparationCancellation(CancellationTokenSource cts)
    {
        lock (_gate) _prepareCts = cts;
    }

    internal void AttachProcess(Process process)
    {
        lock (_gate)
        {
            _process = process;
            try { ProcessId = process.Id; } catch (InvalidOperationException) { }
        }
        NotifyUpdated();
    }

    internal void SetMetadata(string? javaPath, string? javaSummary, int? memoryMb, string? logFilePath)
    {
        lock (_gate)
        {
            if (javaPath is not null) JavaPath = javaPath;
            if (javaSummary is not null) JavaSummary = javaSummary;
            if (memoryMb is not null) AllocatedMemoryMb = memoryMb;
            if (logFilePath is not null) LogFilePath = logFilePath;
        }
        NotifyUpdated();
    }

    internal void SetCommandLine(string redacted)
    {
        lock (_gate) CommandLineRedacted = redacted;
        NotifyUpdated();
    }

    internal void AddWarning(string warning)
    {
        if (string.IsNullOrWhiteSpace(warning)) return;
        lock (_gate)
        {
            var list = Warnings.ToList();
            if (!list.Contains(warning, StringComparer.Ordinal))
            {
                list.Add(warning);
                Warnings = list;
            }
        }
        NotifyUpdated();
    }

    internal void UpdateStage(LaunchStage stage, string message, int current = 0, int total = 0)
    {
        lock (_gate)
        {
            Stage = stage;
            StageMessage = message;
            ProgressCurrent = current;
            ProgressTotal = total;
        }
        NotifyUpdated();
    }

    internal void AppendLog(GameLogEntry entry)
    {
        lock (_gate)
        {
            if (_logs.Count >= MaxRetainedLogs)
                _logs.RemoveAt(0);
            _logs.Add(entry);
        }
        LogAdded?.Invoke(this, entry);
    }

    internal void MarkExited(int exitCode, GameExitType exitType, string? crashReportPath, IReadOnlyList<CrashDiagnosis> diagnoses, IReadOnlyList<string> keywords)
    {
        lock (_gate)
        {
            ExitCode = exitCode;
            ExitType = exitType;
            ExitedAt = DateTimeOffset.Now;
            CrashReportPath = crashReportPath;
            Diagnoses = diagnoses;
            CrashKeywords = keywords;
            Stage = exitType == GameExitType.Interrupted ? LaunchStage.Cancelled
                : exitType == GameExitType.Normal ? LaunchStage.Exited
                : LaunchStage.Failed;
            StageMessage = exitType switch
            {
                GameExitType.Normal => $"游戏已正常退出（退出码 {exitCode}）",
                GameExitType.Interrupted => "游戏进程已被手动终止",
                GameExitType.JvmError => $"JVM 启动失败（退出码 {exitCode}）",
                _ => $"游戏异常退出（退出码 {exitCode}）"
            };
            _process = null;
        }
        NotifyUpdated();
    }

    internal void MarkFailed(string message)
    {
        lock (_gate)
        {
            Stage = LaunchStage.Failed;
            ErrorMessage = message;
            StageMessage = message;
            ExitedAt = DateTimeOffset.Now;
            _process = null;
        }
        NotifyUpdated();
    }

    internal void MarkCancelled(string message = "已取消启动")
    {
        lock (_gate)
        {
            Stage = LaunchStage.Cancelled;
            StageMessage = message;
            ExitedAt = DateTimeOffset.Now;
            _process = null;
        }
        NotifyUpdated();
    }

    public bool Stop()
    {
        _stopRequested = true;
        CancellationTokenSource? cts;
        Process? proc;
        lock (_gate)
        {
            cts = _prepareCts;
            proc = _process;
        }

        var acted = false;
        if (cts is not null)
        {
            try
            {
                if (!cts.IsCancellationRequested)
                {
                    cts.Cancel();
                    acted = true;
                }
            }
            catch (ObjectDisposedException) { }
        }

        if (proc is not null)
        {
            try
            {
                if (!proc.HasExited)
                {
                    proc.Kill(entireProcessTree: true);
                    acted = true;
                }
            }
            catch (Exception exception) when (exception is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { }
        }

        return acted;
    }

    private void NotifyUpdated() => Updated?.Invoke(this);
}
