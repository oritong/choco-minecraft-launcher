/*
 * Ported from Hello Minecraft! Launcher (HMCLCore)
 * Copyright (C) 2020-2026 huangyuhui <huanghongxun2008@126.com> and contributors
 * Licensed under GNU General Public License v3.0 or later.
 */
namespace ChocoMochaLauncher.Services.Launch;

/// <summary>
/// Port of HMCL's <c>org.jackhuang.hmcl.game.LaunchManifestNormalizer</c> and <c>GameInstanceLibraryBuilder</c>.
/// Performs library deduplication and loader-specific argument/library repairs at launch time.
/// </summary>
public static class HmclManifestNormalizer
{
    public static HmclInstanceManifest RepairForLaunch(HmclInstanceManifest manifest)
    {
        if (!string.IsNullOrWhiteSpace(manifest.InheritsFrom) || manifest.EffectivePatches.Count > 0)
            throw new ArgumentException("启动清单必须先完成 inheritsFrom 与 patches 合并。", nameof(manifest));

        var analyzer = HmclGameComponentAnalyzer.Analyze(manifest, null);
        var repaired = UniqueLibraries(manifest);
        var mainClass = repaired.MainClass;

        if (string.Equals(mainClass, HmclGameComponentAnalyzer.LaunchWrapperMain, StringComparison.Ordinal))
        {
            repaired = RepairLaunchWrapper(repaired, analyzer, reorderTweakClass: true);
            if (string.Equals(repaired.MainClass, HmclGameComponentAnalyzer.ModLauncherMain, StringComparison.Ordinal))
                repaired = RepairModLauncher(repaired, analyzer);
        }
        else if (string.Equals(mainClass, HmclGameComponentAnalyzer.ModLauncherMain, StringComparison.Ordinal))
        {
            repaired = RepairModLauncher(repaired, analyzer);
        }
        else if (string.Equals(mainClass, HmclGameComponentAnalyzer.BootstrapLauncherMain, StringComparison.Ordinal))
        {
            repaired = RepairBootstrapLauncher(repaired, analyzer);
        }

        if (analyzer.Has(HmclComponentType.LegacyFabric))
            repaired = RepairDuplicateAsm(repaired, analyzer);

        return RemoveLegacyLog4jPatch(repaired);
    }

    private static HmclInstanceManifest RepairLaunchWrapper(
        HmclInstanceManifest manifest,
        HmclGameComponentAnalyzer analyzer,
        bool reorderTweakClass)
    {
        var builder = new LibraryArgumentBuilder(manifest);
        string? newMainClass = null;

        if (analyzer.Has(HmclComponentType.LiteLoader) && !analyzer.HasForgeModLauncher())
        {
            builder.ReplaceTweakClass(
                HmclGameComponentAnalyzer.LiteLoaderTweaker,
                HmclGameComponentAnalyzer.LiteLoaderTweaker,
                inPlace: !reorderTweakClass,
                reserve: reorderTweakClass);
        }
        else
        {
            builder.RemoveTweakClass(HmclGameComponentAnalyzer.LiteLoaderTweaker);
        }

        if (analyzer.Has(HmclComponentType.OptiFine))
        {
            if (!analyzer.Has(HmclComponentType.LiteLoader) && !analyzer.Has(HmclComponentType.Forge))
            {
                if (builder.HasTweakClass(HmclGameComponentAnalyzer.OptiFineTweakers[1]))
                {
                    builder.ReplaceTweakClass(
                        HmclGameComponentAnalyzer.OptiFineTweakers[1],
                        HmclGameComponentAnalyzer.OptiFineTweakers[0],
                        inPlace: !reorderTweakClass,
                        reserve: reorderTweakClass);
                }
            }
            else if (analyzer.HasForgeModLauncher())
            {
                newMainClass = HmclGameComponentAnalyzer.ModLauncherMain;
                foreach (var tweaker in HmclGameComponentAnalyzer.OptiFineTweakers)
                    builder.RemoveTweakClass(tweaker);
            }
            else if (builder.HasTweakClass(HmclGameComponentAnalyzer.OptiFineTweakers[0]))
            {
                builder.ReplaceTweakClass(
                    HmclGameComponentAnalyzer.OptiFineTweakers[0],
                    HmclGameComponentAnalyzer.OptiFineTweakers[1],
                    inPlace: !reorderTweakClass,
                    reserve: reorderTweakClass);
            }
        }
        else
        {
            foreach (var tweaker in HmclGameComponentAnalyzer.OptiFineTweakers)
                builder.RemoveTweakClass(tweaker);
        }

        var hasForge = analyzer.Has(HmclComponentType.Forge);
        var hasModLauncher = analyzer.HasForgeModLauncher();
        foreach (var forgeTweaker in HmclGameComponentAnalyzer.ForgeTweakers)
        {
            if (!hasForge)
            {
                builder.RemoveTweakClass(forgeTweaker);
            }
            else if (!hasModLauncher && builder.HasTweakClass(forgeTweaker))
            {
                builder.ReplaceTweakClass(
                    forgeTweaker,
                    forgeTweaker,
                    inPlace: !reorderTweakClass,
                    reserve: reorderTweakClass);
            }
        }

        var built = builder.Build();
        return newMainClass is null ? built : built with { MainClass = newMainClass };
    }

    private static HmclInstanceManifest RepairModLauncher(
        HmclInstanceManifest manifest,
        HmclGameComponentAnalyzer analyzer)
    {
        if (!analyzer.Has(HmclComponentType.Forge) || !analyzer.Has(HmclComponentType.OptiFine))
            return manifest;

        var optiFine = manifest.EffectiveLibraries.FirstOrDefault(l => l.Is("optifine", "OptiFine"));
        if (optiFine is null) return manifest;

        var builder = new LibraryArgumentBuilder(manifest);
        var candidateArg = "-Dhmcl.transformer.candidates=${library_directory}/" + optiFine.GetRelativePath();
        var jvmArgs = builder.GetMutableJvmArguments();
        if (jvmArgs.All(arg => !string.Equals(arg.ToString(), candidateArg, StringComparison.Ordinal)))
            jvmArgs.Add(new HmclStringArgument(candidateArg));

        var servicePresent = manifest.EffectiveLibraries.Any(l => l.Is("org.jackhuang.hmcl", "transformer-discovery-service"));
        if (!servicePresent)
        {
            builder.AddLibrary(new HmclLibrary(new HmclArtifact("org.jackhuang.hmcl", "transformer-discovery-service", "1.0")));
        }

        return builder.Build();
    }

    private static HmclInstanceManifest RepairBootstrapLauncher(
        HmclInstanceManifest manifest,
        HmclGameComponentAnalyzer analyzer)
    {
        if (!analyzer.Has(HmclComponentType.Forge) && !analyzer.Has(HmclComponentType.NeoForge))
            return manifest;

        var bootstrapVersion = analyzer.BootstrapVersion;
        if (string.IsNullOrWhiteSpace(bootstrapVersion) || HmclVersionNumber.Compare(bootstrapVersion, "0.1.17") < 0)
            return manifest;

        var builder = new LibraryArgumentBuilder(manifest);
        var jvmArgs = builder.GetMutableJvmArguments();
        var changed = false;
        for (var i = 0; i < jvmArgs.Count; i++)
        {
            if (jvmArgs[i] is HmclStringArgument strArg)
            {
                var value = strArg.Value;
                if (value.StartsWith("-DignoreList=", StringComparison.Ordinal)
                    && !ContainsCommaToken(value["-DignoreList=".Length..], "${primary_jar_name}"))
                {
                    jvmArgs[i] = new HmclStringArgument(value + ",${primary_jar_name}");
                    changed = true;
                }
            }
        }
        return changed ? builder.Build() : manifest;
    }

    private static HmclInstanceManifest RepairDuplicateAsm(
        HmclInstanceManifest manifest,
        HmclGameComponentAnalyzer analyzer)
    {
        if (!analyzer.Has(HmclComponentType.LegacyFabric)) return manifest;
        var libs = manifest.EffectiveLibraries;
        if (!libs.Any(l => l.Is("org.ow2.asm", "asm"))) return manifest;
        var filtered = libs.Where(l => !l.Is("org.ow2.asm", "asm-all")).ToList();
        return filtered.Count == libs.Count ? manifest : manifest with { Libraries = filtered };
    }

    private static HmclInstanceManifest RemoveLegacyLog4jPatch(HmclInstanceManifest manifest)
    {
        var libs = manifest.EffectiveLibraries;
        if (libs.Count == 0) return manifest;
        var filtered = libs.Where(lib => !(string.Equals(lib.GroupId, "org.glavo", StringComparison.Ordinal)
            && (string.Equals(lib.ArtifactId, "log4j-patch", StringComparison.Ordinal)
                || string.Equals(lib.ArtifactId, "log4j-patch-beta9", StringComparison.Ordinal))
            && string.Equals(lib.Version, "1.0", StringComparison.Ordinal))).ToList();
        return filtered.Count == libs.Count ? manifest : manifest with { Libraries = filtered };
    }

    public static HmclInstanceManifest UniqueLibraries(HmclInstanceManifest manifest)
    {
        var input = manifest.EffectiveLibraries;
        var libraries = new List<HmclLibrary>(input.Count);
        var indexes = new Dictionary<string, List<int>>(StringComparer.Ordinal);

        foreach (var library in input)
        {
            var id = $"{library.GroupId}:{library.ArtifactId}";
            if (!indexes.TryGetValue(id, out var bucket))
            {
                bucket = [libraries.Count];
                indexes[id] = bucket;
                libraries.Add(library);
                continue;
            }

            var duplicate = false;
            foreach (var otherIndex in bucket)
            {
                var other = libraries[otherIndex];
                if (!HmclCompatibilityRule.RulesStructurallyEqual(library.Rules, other.Rules))
                    continue;

                var comparison = HmclVersionNumber.Compare(library.Version, other.Version);
                if (comparison > 0)
                {
                    // Keep distinct classifier/native variants when one is a native classifier (e.g. lwjgl + lwjgl:natives-windows).
                    if (library.IsNative != other.IsNative || !string.Equals(library.Artifact.Classifier, other.Artifact.Classifier, StringComparison.Ordinal))
                        continue;
                    libraries[otherIndex] = library;
                }
                else if (comparison == 0)
                {
                    if (library.CoordinatesEqual(other))
                    {
                        if (library.RawMetadataLength > other.RawMetadataLength)
                            libraries[otherIndex] = library;
                    }
                    else
                    {
                        continue;
                    }
                }
                else
                {
                    if (library.IsNative != other.IsNative || !string.Equals(library.Artifact.Classifier, other.Artifact.Classifier, StringComparison.Ordinal))
                        continue;
                }

                duplicate = true;
                break;
            }

            if (!duplicate)
            {
                bucket.Add(libraries.Count);
                libraries.Add(library);
            }
        }

        return libraries.Count == input.Count ? manifest : manifest with { Libraries = libraries };
    }

    private static bool ContainsCommaToken(string csv, string target)
    {
        foreach (var part in csv.Split(','))
            if (string.Equals(part, target, StringComparison.Ordinal)) return true;
        return false;
    }

    private sealed class LibraryArgumentBuilder
    {
        private readonly HmclInstanceManifest _manifest;
        private readonly List<string>? _mcArgs;
        private readonly List<HmclArgument> _game;
        private readonly List<HmclArgument> _jvm;
        private readonly List<HmclLibrary> _libraries;
        private readonly bool _useMcArgs;
        private bool _jvmChanged;

        public LibraryArgumentBuilder(HmclInstanceManifest manifest)
        {
            _manifest = manifest;
            _libraries = [.. manifest.EffectiveLibraries];
            _mcArgs = manifest.MinecraftArguments is not null ? HmclStringTokenizer.Tokenize(manifest.MinecraftArguments) : null;
            _game = manifest.Arguments?.Game is not null ? [.. manifest.Arguments.Game] : [];
            _jvm = manifest.Arguments?.Jvm is not null ? [.. manifest.Arguments.Jvm] : [.. HmclArguments.DefaultJvmArguments];
            _useMcArgs = _mcArgs is not null;
        }

        public bool HasTweakClass(string tweakClass) =>
            (_useMcArgs && _mcArgs!.Contains(tweakClass))
            || _game.Any(arg => string.Equals(arg.ToString(), tweakClass, StringComparison.Ordinal));

        public void RemoveTweakClass(string target) => ReplaceTweakClass(target, null, inPlace: false, reserve: false);

        public void ReplaceTweakClass(string target, string? replacement, bool inPlace, bool reserve)
        {
            if (replacement is null && inPlace)
                throw new ArgumentException("Replacement cannot be null in in-place mode.", nameof(replacement));

            var replaced = false;
            if (_useMcArgs)
            {
                for (var i = 0; i + 1 < _mcArgs!.Count; i++)
                {
                    if (_mcArgs[i] == "--tweakClass" && _mcArgs[i + 1] == target)
                    {
                        if (!replaced && inPlace)
                        {
                            _mcArgs[i + 1] = replacement!;
                            replaced = true;
                        }
                        else
                        {
                            _mcArgs.RemoveAt(i);
                            _mcArgs.RemoveAt(i);
                            i--;
                        }
                    }
                }
            }

            for (var i = 0; i + 1 < _game.Count; i++)
            {
                if (_game[i] is HmclStringArgument a0 && _game[i + 1] is HmclStringArgument a1
                    && a0.Value == "--tweakClass" && a1.Value == target)
                {
                    if (!replaced && inPlace)
                    {
                        _game[i + 1] = new HmclStringArgument(replacement!);
                        replaced = true;
                    }
                    else
                    {
                        _game.RemoveAt(i);
                        _game.RemoveAt(i);
                        i--;
                    }
                }
            }

            if (!replaced && replacement is not null)
            {
                if (reserve)
                {
                    if (_useMcArgs)
                    {
                        _mcArgs!.Insert(0, replacement);
                        _mcArgs.Insert(0, "--tweakClass");
                    }
                    else
                    {
                        _game.Insert(0, new HmclStringArgument(replacement));
                        _game.Insert(0, new HmclStringArgument("--tweakClass"));
                    }
                }
                else
                {
                    _game.Add(new HmclStringArgument("--tweakClass"));
                    _game.Add(new HmclStringArgument(replacement));
                }
            }
        }

        public List<HmclArgument> GetMutableJvmArguments()
        {
            _jvmChanged = true;
            return _jvm;
        }

        public void AddLibrary(HmclLibrary library) => _libraries.Add(library);

        public HmclInstanceManifest Build()
        {
            var ret = _manifest;
            if (_useMcArgs)
            {
                var emptyKeys = new Dictionary<string, string>();
                var emptyFeatures = new Dictionary<string, bool>();
                foreach (var arg in _game)
                    _mcArgs!.AddRange(arg.Expand(emptyKeys, emptyFeatures));
                var cmd = new HmclCommandBuilder().AddAllWithoutParsing(_mcArgs!).ToBatchCommandLine();
                ret = ret with { Arguments = null, MinecraftArguments = cmd };
            }
            else
            {
                var existing = ret.Arguments;
                ret = ret with
                {
                    Arguments = new HmclArguments(_game, _jvmChanged ? _jvm : existing?.Jvm)
                };
            }
            return ret with { Libraries = _libraries };
        }
    }
}
