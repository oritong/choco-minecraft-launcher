using System.Globalization;
using System.Text.RegularExpressions;
using ChocoMochaLauncher.Models;

namespace ChocoMochaLauncher.Services;

public enum InstanceSortField
{
    Name,
    MinecraftVersion,
    Loader,
    LastLaunched,
    Source
}

public sealed record InstanceSortOption(
    InstanceSortField Field,
    string Label,
    bool DefaultDescending,
    string Description)
{
    public string IconData => Field switch
    {
        InstanceSortField.Name => "M3 5H21M3 12H17M3 19H13",
        InstanceSortField.MinecraftVersion => "M4 4H20M4 10H16M4 16H12M4 22H8",
        InstanceSortField.Loader => "M4 4H20V20H4ZM8 8H16V16H8Z",
        InstanceSortField.LastLaunched => "M12 3A9 9 0 1 0 12 21A9 9 0 1 0 12 3ZM12 7V12L15 14",
        InstanceSortField.Source => "M3 6H10L12 8H21V19H3Z",
        _ => "M3 5H21M3 12H17M3 19H13"
    };
}

public static class InstanceSortOptions
{
    public static IReadOnlyList<InstanceSortOption> All { get; } =
    [
        new(InstanceSortField.Name, "名称（默认）", false, "按实例显示名称自然排序"),
        new(InstanceSortField.MinecraftVersion, "游戏版本", true, "按 Minecraft 版本排序"),
        new(InstanceSortField.Loader, "模组加载器", false, "按加载器分组，同组内比较版本"),
        new(InstanceSortField.LastLaunched, "最近启动", true, "按最近启动时间排序"),
        new(InstanceSortField.Source, "实例来源", false, "按来源文件夹顺序排序")
    ];

    public static InstanceSortOption For(InstanceSortField field) => All.First(option => option.Field == field);
}

public sealed class NaturalVersionComparer : IComparer<string?>
{
    public static readonly NaturalVersionComparer Instance = new();
    private static readonly CompareInfo CompareInfo = CultureInfo.CurrentCulture.CompareInfo;

    public int Compare(string? x, string? y)
    {
        if (ReferenceEquals(x, y)) return 0;
        if (x is null) return -1;
        if (y is null) return 1;

        x = Normalize(x);
        y = Normalize(y);
        var i = 0;
        var j = 0;
        while (i < x.Length && j < y.Length)
        {
            var xDigit = char.IsDigit(x[i]);
            var yDigit = char.IsDigit(y[j]);
            if (xDigit && yDigit)
            {
                var startX = i;
                var startY = j;
                while (i < x.Length && char.IsDigit(x[i])) i++;
                while (j < y.Length && char.IsDigit(y[j])) j++;
                var digitsX = TrimLeadingZeros(x.AsSpan(startX, i - startX));
                var digitsY = TrimLeadingZeros(y.AsSpan(startY, j - startY));
                var lengthCompare = digitsX.Length.CompareTo(digitsY.Length);
                if (lengthCompare != 0) return lengthCompare;
                var digitCompare = digitsX.SequenceCompareTo(digitsY);
                if (digitCompare != 0) return digitCompare;
            }
            else
            {
                var startX = i;
                var startY = j;
                while (i < x.Length && !char.IsDigit(x[i])) i++;
                while (j < y.Length && !char.IsDigit(y[j])) j++;
                var textCompare = CompareInfo.Compare(
                    x.AsSpan(startX, i - startX),
                    y.AsSpan(startY, j - startY),
                    CompareOptions.IgnoreCase);
                if (textCompare != 0) return textCompare;
            }
        }

        return (x.Length - i).CompareTo(y.Length - j);
    }

    private static string Normalize(string value) =>
        string.Join(' ', value.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static ReadOnlySpan<char> TrimLeadingZeros(ReadOnlySpan<char> value)
    {
        var index = 0;
        while (index < value.Length - 1 && value[index] == '0') index++;
        return value[index..];
    }
}

public enum VersionStage
{
    PreRelease = 1,
    ReleaseCandidate = 2,
    Release = 3
}

public readonly record struct MinecraftVersionKey(
    bool IsParsed,
    int[] ReleaseParts,
    VersionStage Stage,
    int StageNumber,
    int? SnapshotYear,
    int? SnapshotWeek,
    char? SnapshotLetter);

public static class MinecraftVersionParser
{
    private static readonly Regex ReleasePattern = new("^[vV]?(\\d+(?:\\.\\d+)*)(.*)$", RegexOptions.CultureInvariant | RegexOptions.Compiled);
    private static readonly Regex StagePattern = new("^(?:-)?(rc|pre)(\\d*)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
    private static readonly Regex SnapshotPattern = new("^(\\d{2})w(\\d{2})([a-z])$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public static MinecraftVersionKey Parse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return Unknown;
        var text = value.Trim();

        // Snapshots are intentionally kept in the non-release group. They are
        // recognized so callers never mistake them for a numbered release, but
        // there is no reliable local ordering between snapshots and releases.
        var snapshot = SnapshotPattern.Match(text);
        if (snapshot.Success)
        {
            return new MinecraftVersionKey(
                false,
                [],
                VersionStage.Release,
                0,
                int.Parse(snapshot.Groups[1].Value, CultureInfo.InvariantCulture),
                int.Parse(snapshot.Groups[2].Value, CultureInfo.InvariantCulture),
                snapshot.Groups[3].Value[0]);
        }

        var release = ReleasePattern.Match(text);
        if (release.Success)
        {
            var parts = release.Groups[1].Value.Split('.');
            var numbers = new int[parts.Length];
            for (var index = 0; index < parts.Length; index++)
            {
                if (!int.TryParse(parts[index], NumberStyles.None, CultureInfo.InvariantCulture, out numbers[index])) return Unknown;
            }

            var suffix = release.Groups[2].Value.Trim();
            var stage = VersionStage.Release;
            var stageNumber = 0;
            if (suffix.Length > 0)
            {
                var stageMatch = StagePattern.Match(suffix);
                if (stageMatch.Success && stageMatch.Length == suffix.Length)
                {
                    stage = stageMatch.Groups[1].Value.Equals("rc", StringComparison.OrdinalIgnoreCase)
                        ? VersionStage.ReleaseCandidate
                        : VersionStage.PreRelease;
                    _ = int.TryParse(stageMatch.Groups[2].Value, out stageNumber);
                }
                else if (!suffix.Equals("-release", StringComparison.OrdinalIgnoreCase))
                {
                    return Unknown;
                }
            }

            return new MinecraftVersionKey(true, numbers, stage, stageNumber, null, null, null);
        }

        return Unknown;
    }

    public static readonly MinecraftVersionKey Unknown = new(false, [], VersionStage.Release, 0, null, null, null);
}

public static class InstanceSorter
{
    public static IReadOnlyList<MinecraftInstance> Sort(
        IEnumerable<MinecraftInstance> source,
        InstanceSortField field,
        bool descending,
        Func<MinecraftInstance, string> displayName,
        Func<MinecraftInstance, DateTimeOffset?> lastLaunchedAt,
        Func<MinecraftInstance, int>? sourceOrder = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(displayName);
        ArgumentNullException.ThrowIfNull(lastLaunchedAt);
        sourceOrder ??= static _ => int.MaxValue;

        var items = source.ToArray();
        Array.Sort(items, (left, right) =>
        {
            var brokenCompare = (left.IsBroken ? 1 : 0).CompareTo(right.IsBroken ? 1 : 0);
            if (brokenCompare != 0) return brokenCompare;

            var compare = CompareField(left, right, field, descending, displayName, lastLaunchedAt, sourceOrder);
            if (compare != 0) return compare;
            compare = NaturalVersionComparer.Instance.Compare(displayName(left).Trim(), displayName(right).Trim());
            if (compare != 0) return compare;
            return StringComparer.OrdinalIgnoreCase.Compare(left.Key, right.Key);
        });
        return items;
    }

    private static int CompareField(
        MinecraftInstance left,
        MinecraftInstance right,
        InstanceSortField field,
        bool descending,
        Func<MinecraftInstance, string> displayName,
        Func<MinecraftInstance, DateTimeOffset?> lastLaunchedAt,
        Func<MinecraftInstance, int> sourceOrder)
    {
        return field switch
        {
            InstanceSortField.Name => ApplyDirection(NaturalVersionComparer.Instance.Compare(displayName(left), displayName(right)), descending),
            InstanceSortField.MinecraftVersion => CompareMinecraftVersion(left, right, descending),
            InstanceSortField.Loader => CompareLoader(left, right, descending),
            InstanceSortField.LastLaunched => CompareLastLaunched(lastLaunchedAt(left), lastLaunchedAt(right), descending),
            InstanceSortField.Source => CompareSource(left, right, sourceOrder, displayName, descending),
            _ => 0
        };
    }

    private static int CompareMinecraftVersion(MinecraftInstance left, MinecraftInstance right, bool descending)
    {
        var leftKey = MinecraftVersionParser.Parse(
            string.IsNullOrWhiteSpace(left.MinecraftVersion)
                ? ExtractVersionPrefix(left.VersionFolderName)
                : left.MinecraftVersion);
        var rightKey = MinecraftVersionParser.Parse(
            string.IsNullOrWhiteSpace(right.MinecraftVersion)
                ? ExtractVersionPrefix(right.VersionFolderName)
                : right.MinecraftVersion);

        // Snapshots and unrecognized values share the trailing "other
        // versions" group. Their internal order is the common name tie-breaker,
        // rather than a loader comparison that would imply a false version
        // relationship.
        if (!leftKey.IsParsed && !rightKey.IsParsed) return 0;

        var compare = CompareVersionKeys(leftKey, rightKey);
        if (compare != 0)
        {
            if (!leftKey.IsParsed || !rightKey.IsParsed) return compare;
            return descending ? -compare : compare;
        }
        compare = LoaderRank(left.Loader).CompareTo(LoaderRank(right.Loader));
        if (compare != 0) return compare;
        compare = CompareOptionalNaturalDescending(left.LoaderVersion, right.LoaderVersion);
        return compare;
    }

    private static int CompareLoader(MinecraftInstance left, MinecraftInstance right, bool descending)
    {
        var compare = LoaderRank(left.Loader).CompareTo(LoaderRank(right.Loader));
        if (compare != 0) return compare;
        compare = CompareOptionalNatural(left.LoaderVersion, right.LoaderVersion, !descending);
        if (compare != 0) return compare;
        compare = CompareMinecraftVersion(left, right, true);
        return compare;
    }

    private static int CompareLastLaunched(DateTimeOffset? left, DateTimeOffset? right, bool descending)
    {
        if (left is null && right is null) return 0;
        if (left is null) return 1;
        if (right is null) return -1;
        var compare = Nullable.Compare(left, right);
        return descending ? -compare : compare;
    }

    private static int CompareSource(MinecraftInstance left, MinecraftInstance right, Func<MinecraftInstance, int> sourceOrder, Func<MinecraftInstance, string> displayName, bool descending)
    {
        var compare = sourceOrder(left).CompareTo(sourceOrder(right));
        if (compare != 0) return ApplyDirection(compare, descending);
        compare = NaturalVersionComparer.Instance.Compare(displayName(left), displayName(right));
        return ApplyDirection(compare, descending);
    }

    private static int CompareVersionKeys(MinecraftVersionKey left, MinecraftVersionKey right)
    {
        if (left.IsParsed != right.IsParsed) return left.IsParsed ? -1 : 1;
        if (!left.IsParsed) return 0;
        var length = Math.Max(left.ReleaseParts.Length, right.ReleaseParts.Length);
        for (var index = 0; index < length; index++)
        {
            var leftPart = index < left.ReleaseParts.Length ? left.ReleaseParts[index] : 0;
            var rightPart = index < right.ReleaseParts.Length ? right.ReleaseParts[index] : 0;
            var compare = leftPart.CompareTo(rightPart);
            if (compare != 0) return compare;
        }
        var stageCompare = left.Stage.CompareTo(right.Stage);
        return stageCompare != 0 ? stageCompare : left.StageNumber.CompareTo(right.StageNumber);
    }

    private static int CompareOptionalNatural(string? left, string? right, bool descending)
    {
        if (left is null && right is null) return 0;
        if (left is null) return 1;
        if (right is null) return -1;
        return ApplyDirection(NaturalVersionComparer.Instance.Compare(left, right), descending);
    }

    private static int CompareOptionalNaturalDescending(string? left, string? right) => CompareOptionalNatural(left, right, true);

    private static int ApplyDirection(int compare, bool descending)
    {
        if (compare == 0) return 0;
        return descending ? -compare : compare;
    }

    private static int LoaderRank(string loader) => loader switch
    {
        "原版" => 0,
        _ when loader.Equals("Forge", StringComparison.OrdinalIgnoreCase) => 1,
        _ when loader.Equals("NeoForge", StringComparison.OrdinalIgnoreCase) || loader.Replace(" ", string.Empty, StringComparison.OrdinalIgnoreCase).Equals("neoforge", StringComparison.OrdinalIgnoreCase) => 2,
        _ when loader.Equals("Fabric", StringComparison.OrdinalIgnoreCase) => 3,
        _ when loader.Equals("Quilt", StringComparison.OrdinalIgnoreCase) => 4,
        _ when loader.Equals("LiteLoader", StringComparison.OrdinalIgnoreCase) => 5,
        _ => 6
    };

    private static string? ExtractVersionPrefix(string folderName)
    {
        var text = folderName.Trim();
        // Keep snapshot folders in the non-release bucket. A plain numeric
        // prefix would turn `25w14a` into the false release version `25`.
        if (Regex.IsMatch(text, "^\\d{2}w\\d{2}[a-z]$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            return text;

        var match = Regex.Match(text, "^[vV]?(\\d+(?:\\.\\d+)*)", RegexOptions.CultureInvariant);
        return match.Success ? match.Value : null;
    }
}
