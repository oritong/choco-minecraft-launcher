/*
 * Ported / integrated from Hello Minecraft! Launcher (HMCL / HMCLCore)
 * Copyright (C) 2020-2026 huangyuhui <huanghongxun2008@126.com> and contributors
 * Licensed under GNU General Public License v3.0 or later.
 */
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using ChocoMochaLauncher.Models;
using ChocoMochaLauncher.Services.Java;

namespace ChocoMochaLauncher.Services.Launch;

/// <summary>
/// High-level HMCL launch core orchestrator for Choco Mocha Launcher.
/// Handles manifest resolution, Java constraint matching, file completion, native extraction,
/// log streaming with access-token redaction, abnormal-exit integrity flags, and script export.
/// </summary>
public sealed class GameLaunchService
{
    private readonly InstanceCatalog _instances;
    private readonly JavaManager _javaManager;
    private readonly HmclCompletionService _completion;
    private readonly SettingsStore? _launcherSettings;
    private readonly string _logsDirectory;
    private readonly string _stateFilePath;
    private readonly object _stateGate = new();
    private readonly ConcurrentDictionary<string, GameLaunchSession> _latestByInstance = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<GameLaunchSession> _history = [];
    private HashSet<string>? _abnormallyExitedKeys;

    public GameLaunchService(
        InstanceCatalog instances,
        JavaManager javaManager,
        DownloadTransport downloadTransport,
        DownloadSettingsStore downloadSettings,
        string? logsDirectory = null,
        string? stateFilePath = null,
        SettingsStore? launcherSettings = null)
    {
        _instances = instances;
        _javaManager = javaManager;
        _completion = new HmclCompletionService(downloadTransport, downloadSettings);
        _logsDirectory = logsDirectory ?? LauncherPaths.LogsDirectory;
        _stateFilePath = stateFilePath ?? LauncherPaths.LaunchStatePath;
        _launcherSettings = launcherSettings;
    }

    public event Action? SessionsChanged;

    public bool IsInstanceRunning(string instanceKey) =>
        _latestByInstance.TryGetValue(instanceKey, out var session) && session.IsActive;

    public bool HasActiveSessions => _latestByInstance.Values.Any(s => s.IsActive);

    public int ActiveSessionCount => _latestByInstance.Values.Count(s => s.IsActive);

    public GameLaunchSession? GetLatestSession(string? instanceKey)
    {
        if (string.IsNullOrWhiteSpace(instanceKey))
        {
            lock (_stateGate) return _history.LastOrDefault();
        }
        return _latestByInstance.TryGetValue(instanceKey, out var session) ? session : null;
    }

    public IReadOnlyList<GameLaunchSession> GetSessionsSnapshot()
    {
        lock (_stateGate) return _history.AsEnumerable().Reverse().ToArray();
    }

    public void StopAllActive()
    {
        foreach (var session in _latestByInstance.Values)
        {
            if (session.IsActive) session.Stop();
        }
    }

    /// <summary>
    /// Starts an asynchronous HMCL launch pipeline and returns the live <see cref="GameLaunchSession"/> immediately.
    /// </summary>
    public GameLaunchSession StartLaunch(
        MinecraftInstance instance,
        HmclAuthInfo auth,
        bool enableDebugLogOutput = false,
        bool preferJavaw = true,
        Action<Task>? onCompleted = null)
    {
        ArgumentNullException.ThrowIfNull(instance);
        ArgumentNullException.ThrowIfNull(auth);

        if (instance.IsBroken)
            throw new InvalidOperationException($"实例「{_instances.GetDisplayName(instance)}」已损坏：{instance.Error ?? "无法读取版本清单"}");

        if (_latestByInstance.TryGetValue(instance.Key, out var existing) && existing.IsActive)
            return existing;

        var settings = _instances.GetSettings(instance);
        var gameDir = ResolveGameDirectory(instance);
        var runDir = ResolveRunDirectory(instance, gameDir, settings, _launcherSettings?.Launcher);
        var displayName = _instances.GetDisplayName(instance);
        var session = new GameLaunchSession(instance.Key, displayName, instance.VersionFolderName, runDir, auth.Username);

        _latestByInstance[instance.Key] = session;
        lock (_stateGate)
        {
            _history.Add(session);
            if (_history.Count > 24) _history.RemoveAt(0);
        }
        SessionsChanged?.Invoke();

        var cts = new CancellationTokenSource();
        session.BindPreparationCancellation(cts);

        var runTask = Task.Run(() => RunLaunchPipelineAsync(session, instance, settings, gameDir, runDir, auth, enableDebugLogOutput, preferJavaw, cts));
        if (onCompleted is not null)
            _ = runTask.ContinueWith(onCompleted, TaskScheduler.Default);
        return session;
    }

    public async Task ExportLaunchScriptAsync(
        MinecraftInstance instance,
        HmclAuthInfo auth,
        string scriptPath,
        bool enableDebugLogOutput = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(instance);
        ArgumentNullException.ThrowIfNull(auth);
        if (instance.IsBroken)
            throw new InvalidOperationException($"实例已损坏：{instance.Error ?? "无法读取版本清单"}");

        var settings = _instances.GetSettings(instance);
        var gameDir = ResolveGameDirectory(instance);
        var runDir = ResolveRunDirectory(instance, gameDir, settings, _launcherSettings?.Launcher);

        var resolved = await Task.Run(() =>
            HmclManifestLoader.LoadAndResolve(gameDir, instance.VersionFolderName, instance.MinecraftVersion), cancellationToken);
        var javaChoice = await HmclJavaResolver.ResolveAsync(resolved, settings, _javaManager, preferJavaw: false, cancellationToken);

        if (!settings.SkipFileCheck)
        {
            var integrityCheck = PeekAbnormallyExited(instance.Key);
            await _completion.EnsureCompleteAsync(resolved, integrityCheck, null, cancellationToken);
        }
        else
        {
            HmclCompletionService.ApplyLegacyForgeSignatureFix(resolved);
        }

        var options = BuildLaunchOptions(instance, settings, gameDir, runDir, javaChoice, enableDebugLogOutput, integrityCheck: false, _launcherSettings?.Launcher);
        var launcher = new HmclDefaultLauncher(resolved, auth, options);
        await Task.Run(() => launcher.MakeLaunchScript(scriptPath), cancellationToken);
    }

    public static HmclLaunchOptions BuildLaunchOptions(
        MinecraftInstance instance,
        InstanceSettings settings,
        string gameDir,
        string runDir,
        ResolvedJavaChoice javaChoice,
        bool enableDebugLogOutput,
        bool integrityCheck,
        LauncherRuntimeSettings? globalLauncherSettings = null)
    {
        var resolvedMemoryMode = settings.MemoryMode == MemoryMode.Inherit
            ? (globalLauncherSettings?.DefaultMemoryMode ?? MemoryMode.Auto)
            : settings.MemoryMode;
        var maxMemory = resolvedMemoryMode == MemoryMode.Custom
            ? (settings.MemoryMode == MemoryMode.Custom && settings.MemoryMb is >= 256
                ? settings.MemoryMb.Value
                : Math.Clamp(globalLauncherSettings?.DefaultMemoryMb ?? 4096, 1024, 32768))
            : HmclSystemMemory.GetAutoAllocatedMemoryMb(!javaChoice.Installation.Is64Bit);

        var overrideJvmArgs = HmclStringTokenizer.Tokenize(settings.JvmArgs);
        if (resolvedMemoryMode != MemoryMode.Custom
            && overrideJvmArgs.Any(arg => arg.StartsWith("-Xmx", StringComparison.Ordinal)))
        {
            maxMemory = 0; // Let explicit user -Xmx take effect without duplicate default.
        }

        QuickPlayTarget? quickPlay = string.IsNullOrWhiteSpace(settings.AutoJoinServer)
            ? null
            : new QuickPlayTarget.MultiPlayer(settings.AutoJoinServer.Trim());

        var width = settings.ResolutionWidth is >= 320 and <= 7680 ? settings.ResolutionWidth.Value : 854;
        var height = settings.ResolutionHeight is >= 240 and <= 7680 ? settings.ResolutionHeight.Value : 480;

        return new HmclLaunchOptions
        {
            InstanceId = instance.VersionFolderName,
            GameDirectory = gameDir,
            InstanceDirectory = instance.Path,
            RunDirectory = runDir,
            Java = javaChoice.Installation,
            JavaExecutable = javaChoice.ExecutablePath,
            LauncherName = "Choco",
            LauncherVersion = "0.1.0",
            VersionName = instance.VersionFolderName,
            ProfileName = "Choco",
            VersionType = string.IsNullOrWhiteSpace(settings.CustomInfo) ? "Choco 0.1.0" : settings.CustomInfo.Trim(),
            WindowTitle = string.IsNullOrWhiteSpace(settings.WindowTitle) ? null : settings.WindowTitle.Trim(),
            MaxMemoryMb = maxMemory > 0 ? maxMemory : null,
            Width = width,
            Height = height,
            Fullscreen = settings.Fullscreen,
            GcMode = settings.GcMode,
            NoGeneratedOptimizingJvmArgs = settings.MemoryOptimization == InheritChoice.Off,
            EnableDebugLogOutput = enableDebugLogOutput,
            AllowAutoAgent = !settings.DisableLwjglUnsafeAgent,
            SkipFileCheck = settings.SkipFileCheck,
            IntegrityCheck = integrityCheck,
            QuickPlay = quickPlay,
            OverrideJavaArguments = overrideJvmArgs,
            GameArguments = HmclStringTokenizer.Tokenize(settings.GameArgs)
        };
    }

    private async Task RunLaunchPipelineAsync(
        GameLaunchSession session,
        MinecraftInstance instance,
        InstanceSettings settings,
        string gameDir,
        string runDir,
        HmclAuthInfo auth,
        bool enableDebugLogOutput,
        bool preferJavaw,
        CancellationTokenSource cts)
    {
        StreamWriter? logWriter = null;
        var logWriterGate = new object();
        void WriteInfoLog(string message, GameLogLevel level = GameLogLevel.Info)
        {
            var line = $"[{DateTimeOffset.Now:HH:mm:ss}] [Choco/HMCL-Core] {message}";
            session.AppendLog(new GameLogEntry(DateTimeOffset.Now, line, level, level <= GameLogLevel.Error));
            if (logWriter is not null)
            {
                lock (logWriterGate)
                {
                    try { logWriter.WriteLine(line); } catch (IOException) { }
                }
            }
        }

        try
        {
            var ct = cts.Token;
            var logFilePath = CreateLaunchLogPath(instance.VersionFolderName);
            Directory.CreateDirectory(Path.GetDirectoryName(logFilePath)!);
            logWriter = new StreamWriter(logFilePath, append: false, new UTF8Encoding(false)) { AutoFlush = true };
            session.SetMetadata(null, null, null, logFilePath);

            WriteInfoLog($"准备启动实例：{session.InstanceDisplayName}（目录：{instance.VersionFolderName}，玩家：{auth.Username}）");
            WriteInfoLog($"游戏根目录：{gameDir}");
            WriteInfoLog($"运行目录：{runDir}");

            if (!string.IsNullOrWhiteSpace(settings.PreLaunchCommand))
                session.AddWarning("已忽略「启动前执行命令」：当前安全策略仅保存命令，不自动执行任意外部脚本。");

            // 1. Resolve manifest inheritance, HMCL patches, and loader repairs.
            session.UpdateStage(LaunchStage.ResolvingManifest, "正在解析版本清单与加载器补丁…");
            ct.ThrowIfCancellationRequested();
            var resolved = HmclManifestLoader.LoadAndResolve(gameDir, instance.VersionFolderName, instance.MinecraftVersion);
            WriteInfoLog($"清单解析完成：mainClass={resolved.LaunchManifest.MainClass ?? "(null)"}，MC={resolved.DetectedGameVersion ?? "未知"}，依赖库={resolved.LaunchManifest.EffectiveLibraries.Count}");

            // 2. Select compatible Java runtime via HMCL constraints + Choco JavaManager.
            session.UpdateStage(LaunchStage.SelectingJava, "正在匹配兼容的 Java 运行时…");
            var javaChoice = await HmclJavaResolver.ResolveAsync(resolved, settings, _javaManager, preferJavaw, ct);
            foreach (var warning in javaChoice.Warnings)
            {
                session.AddWarning(warning);
                WriteInfoLog($"警告：{warning}", GameLogLevel.Warn);
            }

            if (HmclDefaultLauncher.NeedsLwjglUnsafeAgent(resolved.LaunchManifest, javaChoice.Installation.MajorVersion) && !settings.DisableLwjglUnsafeAgent)
            {
                const string tip = "检测到 LWJGL 3.4.1 运行在 Java 25/26 上；如遇 MemoryUtil 崩溃，建议更换 Java 21 或在高级选项调整参数。";
                session.AddWarning(tip);
                WriteInfoLog($"提示：{tip}", GameLogLevel.Warn);
            }

            var integrityCheck = ConsumeAbnormallyExited(instance.Key);
            var options = BuildLaunchOptions(instance, settings, gameDir, runDir, javaChoice, enableDebugLogOutput, integrityCheck, _launcherSettings?.Launcher);
            session.SetMetadata(
                javaChoice.ExecutablePath,
                $"{javaChoice.Installation.DisplayName} · {javaChoice.Installation.Version} ({(javaChoice.Installation.Is64Bit ? "64-bit" : "32-bit")})",
                options.MaxMemoryMb,
                logFilePath);
            WriteInfoLog($"已选择 Java：{javaChoice.ExecutablePath}（{javaChoice.Installation.Version}，内存上限：{(options.MaxMemoryMb?.ToString() ?? "自定义 -Xmx")} MB）");

            // 3. Verify and complete missing client JAR, libraries/natives, and assets.
            if (!settings.SkipFileCheck)
            {
                session.UpdateStage(LaunchStage.CheckingFiles, integrityCheck ? "上次异常退出，正在校验并修复游戏文件…" : "正在检查缺失的客户端、依赖库与资源…");
                await _completion.EnsureCompleteAsync(
                    resolved,
                    integrityCheck,
                    (msg, cur, tot) => session.UpdateStage(LaunchStage.CheckingFiles, msg, cur, tot),
                    ct);
                WriteInfoLog("游戏文件完整性检查完成。");
            }
            else
            {
                HmclCompletionService.ApplyLegacyForgeSignatureFix(resolved);
                WriteInfoLog("已按实例设置跳过文件校验。", GameLogLevel.Warn);
            }

            // 4. Generate options.txt, build command line, decompress natives, extract log4j2.xml.
            var launcher = new HmclDefaultLauncher(resolved, auth, options);
            session.UpdateStage(LaunchStage.PreparingConfig, "正在生成启动参数与默认配置…");
            ct.ThrowIfCancellationRequested();
            launcher.GenerateOptionsTxtIfAbsent();
            var command = launcher.GenerateCommandLine(reconstructAssets: true);
            var redactedCmd = HmclCommandBuilder.FormatRedacted(command.Arguments, auth.AccessToken);
            session.SetCommandLine(redactedCmd);

            if (!options.UseCustomNatives)
            {
                session.UpdateStage(LaunchStage.ExtractingNatives, "正在解压本地原生库（Natives）…");
                ct.ThrowIfCancellationRequested();
                launcher.DecompressNatives(command.JavaNativeDirectory);
                WriteInfoLog($"原生库已解压到：{command.JavaNativeDirectory}");
            }

            if (launcher.IsUsingLog4j())
            {
                launcher.ExtractLog4jConfigurationFile();
                WriteInfoLog($"已写入 Log4j2 安全配置：{launcher.GetLog4jConfigurationPath()}");
            }

            // 5. Launch child process.
            session.UpdateStage(LaunchStage.StartingProcess, "正在启动 Minecraft 进程…");
            ct.ThrowIfCancellationRequested();
            WriteInfoLog("启动命令（已脱敏）：" + redactedCmd);

            using var process = launcher.StartProcess(command);
            session.AttachProcess(process);
            session.UpdateStage(LaunchStage.WaitingForWindow, $"进程已启动（PID {process.Id}），正在等待游戏初始化…");
            SessionsChanged?.Invoke();

            try { await _instances.RecordLastLaunchedAsync(instance, DateTimeOffset.Now, CancellationToken.None); }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException) { }

            if (!string.IsNullOrWhiteSpace(options.WindowTitle))
                HmclDefaultLauncher.TryApplyCustomWindowTitle(process, options.WindowTitle);

            var lwjglReady = 0;
            void HandleOutputLine(string rawLine, bool isErrorStream)
            {
                var cleaned = HmclCrashAnalyzer.StripAnsiEscapes(rawLine);
                if (!string.IsNullOrEmpty(auth.AccessToken))
                    cleaned = cleaned.Replace(auth.AccessToken, "<access token>", StringComparison.Ordinal);

                var level = isErrorStream && !cleaned.StartsWith("[authlib-injector]", StringComparison.Ordinal)
                    ? GameLogLevel.Error
                    : HmclCrashAnalyzer.GuessLevel(cleaned) ?? GameLogLevel.Info;

                session.AppendLog(new GameLogEntry(DateTimeOffset.Now, cleaned, level, isErrorStream));
                if (logWriter is not null)
                {
                    lock (logWriterGate)
                    {
                        try { logWriter.WriteLine(cleaned); } catch (IOException) { }
                    }
                }

                if (Volatile.Read(ref lwjglReady) == 0
                    && (cleaned.Contains("lwjgl version", StringComparison.OrdinalIgnoreCase)
                        || cleaned.Contains("lwjgl openal", StringComparison.OrdinalIgnoreCase)
                        || cleaned.Contains("created:", StringComparison.OrdinalIgnoreCase) && cleaned.Contains("textures-atlas", StringComparison.OrdinalIgnoreCase)))
                {
                    if (Interlocked.Exchange(ref lwjglReady, 1) == 0 && session.Stage == LaunchStage.WaitingForWindow)
                        session.UpdateStage(LaunchStage.Running, $"游戏运行中（PID {session.ProcessId}）");
                }
            }

            var stdoutTask = PumpStreamAsync(process.StandardOutput, isError: false, HandleOutputLine);
            var stderrTask = PumpStreamAsync(process.StandardError, isError: true, HandleOutputLine);

            await process.WaitForExitAsync(CancellationToken.None);
            await Task.WhenAll(stdoutTask, stderrTask);

            var exitCode = process.ExitCode;
            var logs = session.GetLogsSnapshot();
            var exitType = HmclCrashAnalyzer.ClassifyExit(exitCode, logs, session.StopRequested);
            WriteInfoLog($"Minecraft 进程已退出，退出码 {exitCode} (0x{exitCode:x})，状态 {exitType}。",
                exitType == GameExitType.Normal ? GameLogLevel.Info : GameLogLevel.Error);

            string? crashReportPath = null;
            IReadOnlyList<CrashDiagnosis> diagnoses = [];
            IReadOnlyList<string> keywords = [];
            if (exitType is GameExitType.JvmError or GameExitType.ApplicationError)
            {
                MarkAbnormallyExited(instance.Key);
                (crashReportPath, diagnoses, keywords) = HmclCrashAnalyzer.Analyze(session.GetAllLogText());
            }

            session.MarkExited(exitCode, exitType, crashReportPath, diagnoses, keywords);
        }
        catch (OperationCanceledException)
        {
            WriteInfoLog("启动已由用户取消。", GameLogLevel.Warn);
            session.MarkCancelled();
        }
        catch (Exception exception)
        {
            WriteInfoLog($"启动失败：{exception.Message}", GameLogLevel.Fatal);
            session.MarkFailed(exception.Message);
        }
        finally
        {
            cts.Dispose();
            if (logWriter is not null)
            {
                lock (logWriterGate)
                {
                    try { logWriter.Dispose(); } catch (IOException) { }
                }
            }
            SessionsChanged?.Invoke();
        }
    }

    private static async Task PumpStreamAsync(StreamReader reader, bool isError, Action<string, bool> onLine)
    {
        try
        {
            while (await reader.ReadLineAsync() is { } line)
                onLine(line, isError);
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException) { }
    }

    private string ResolveGameDirectory(MinecraftInstance instance)
    {
        var folder = _instances.GetGameFolder(instance.FolderId);
        if (folder is not null && !string.IsNullOrWhiteSpace(folder.Path))
            return Path.GetFullPath(folder.Path);
        // Fallback: versions/<name> -> parent of versions
        var versionsDir = Directory.GetParent(instance.Path);
        var root = versionsDir?.Parent?.FullName ?? LauncherPaths.DefaultGameFolderPath;
        return Path.GetFullPath(root);
    }

    public static string ResolveRunDirectory(
        MinecraftInstance instance,
        string gameDir,
        InstanceSettings settings,
        LauncherRuntimeSettings? globalLauncherSettings = null)
    {
        var globalIsolated = globalLauncherSettings?.DefaultVersionIsolation != InheritChoice.Off;
        var isolated = settings.VersionIsolation switch
        {
            InheritChoice.On => true,
            InheritChoice.Off => false,
            _ => globalIsolated
        };
        return Path.GetFullPath(isolated ? instance.Path : gameDir);
    }

    private string CreateLaunchLogPath(string versionFolderName)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var safe = new string(versionFolderName.Select(ch => invalid.Contains(ch) ? '_' : ch).ToArray()).Trim();
        if (safe.Length > 48) safe = safe[..48];
        if (string.IsNullOrWhiteSpace(safe)) safe = "instance";
        return Path.Combine(_logsDirectory, $"launch-{safe}-{DateTime.Now:yyyyMMdd-HHmmss}.log");
    }

    private HashSet<string> EnsureAbnormalSetLoaded()
    {
        if (_abnormallyExitedKeys is not null) return _abnormallyExitedKeys;
        _abnormallyExitedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (File.Exists(_stateFilePath))
            {
                var parsed = JsonSerializer.Deserialize<List<string>>(File.ReadAllText(_stateFilePath));
                if (parsed is not null)
                    foreach (var key in parsed) _abnormallyExitedKeys.Add(key);
            }
        }
        catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException) { }
        return _abnormallyExitedKeys;
    }

    private void SaveAbnormalSetLocked()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_stateFilePath)!);
            File.WriteAllText(_stateFilePath, JsonSerializer.Serialize(_abnormallyExitedKeys!.ToArray()));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { }
    }

    private bool PeekAbnormallyExited(string instanceKey)
    {
        lock (_stateGate) return EnsureAbnormalSetLoaded().Contains(instanceKey);
    }

    private bool ConsumeAbnormallyExited(string instanceKey)
    {
        lock (_stateGate)
        {
            var set = EnsureAbnormalSetLoaded();
            if (!set.Remove(instanceKey)) return false;
            SaveAbnormalSetLocked();
            return true;
        }
    }

    private void MarkAbnormallyExited(string instanceKey)
    {
        lock (_stateGate)
        {
            var set = EnsureAbnormalSetLoaded();
            if (set.Add(instanceKey)) SaveAbnormalSetLocked();
        }
    }
}
