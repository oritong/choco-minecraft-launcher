/*
 * Ported from Hello Minecraft! Launcher (HMCLCore)
 * Copyright (C) 2020-2026 huangyuhui <huanghongxun2008@126.com> and contributors
 * Originally derived in HMCL from org.apache.maven.artifact.versioning.ComparableVersion (Apache-2.0).
 * Licensed under GNU General Public License v3.0 or later.
 */
using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;

namespace ChocoMochaLauncher.Services.Launch;

/// <summary>
/// Port of HMCL's <c>org.jackhuang.hmcl.util.versioning.VersionNumber</c>.
/// </summary>
public sealed class HmclVersionNumber : IComparable<HmclVersionNumber>, IEquatable<HmclVersionNumber>
{
    private const int MaxLongItemLength = 18;
    private const string Separators = "!\"#$%&'()*+,-/:;<=>?@[\\]^_`{|}~";
    private static readonly string[] PreReleasePrefixes = ["alpha", "beta", "pre", "rc", "experimental"];

    private enum ItemType { Long = 0, BigInteger = 1, String = 2, List = 3 }

    private interface IItem
    {
        ItemType Type { get; }
        bool IsNull { get; }
        int CompareTo(IItem? other);
        void AppendTo(StringBuilder buffer);
    }

    private sealed record LongItem(long Value) : IItem
    {
        public static readonly LongItem Zero = new(0);
        public ItemType Type => ItemType.Long;
        public bool IsNull => Value == 0;

        public int CompareTo(IItem? other)
        {
            if (other is null) return Value == 0 ? 0 : 1;
            return other.Type switch
            {
                ItemType.Long => Value.CompareTo(((LongItem)other).Value),
                ItemType.BigInteger => -1,
                ItemType.String => 1,
                ItemType.List => 1,
                _ => throw new InvalidOperationException()
            };
        }

        public void AppendTo(StringBuilder buffer) => buffer.Append(Value.ToString(CultureInfo.InvariantCulture));
    }

    private sealed record BigIntItem(BigInteger Value) : IItem
    {
        public ItemType Type => ItemType.BigInteger;
        public bool IsNull => false;

        public int CompareTo(IItem? other)
        {
            if (other is null) return 1;
            return other.Type switch
            {
                ItemType.Long => 1,
                ItemType.BigInteger => Value.CompareTo(((BigIntItem)other).Value),
                ItemType.String => 1,
                ItemType.List => 1,
                _ => throw new InvalidOperationException()
            };
        }

        public void AppendTo(StringBuilder buffer) => buffer.Append(Value.ToString(CultureInfo.InvariantCulture));
    }

    private sealed record StringItem(string Value, bool IsPre) : IItem
    {
        public StringItem(string value)
            : this(value, PreReleasePrefixes.Any(prefix => value.Trim().StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
        {
        }

        public ItemType Type => ItemType.String;
        public bool IsNull => Value.Length == 0;

        public int CompareTo(IItem? other)
        {
            if (other is null) return IsPre ? -1 : 1;
            return other.Type switch
            {
                ItemType.Long or ItemType.BigInteger => -1,
                ItemType.String => string.CompareOrdinal(Value, ((StringItem)other).Value),
                ItemType.List => -1,
                _ => throw new InvalidOperationException()
            };
        }

        public void AppendTo(StringBuilder buffer) => buffer.Append(Value);
    }

    private sealed class ListItem : List<IItem>, IItem
    {
        private readonly char? _separator;
        public ListItem(char? separator = null) => _separator = separator;
        public ItemType Type => ItemType.List;
        public bool IsNull => Count == 0;

        public void Normalize()
        {
            for (var i = Count - 1; i >= 0; i--)
            {
                var last = this[i];
                if (last.IsNull) RemoveAt(i);
                else if (last is not ListItem) break;
            }
        }

        public int CompareTo(IItem? other)
        {
            if (other is null) return Count == 0 ? 0 : this[0].CompareTo(null);
            switch (other.Type)
            {
                case ItemType.Long:
                case ItemType.BigInteger:
                    return -1;
                case ItemType.String:
                    return 1;
                case ItemType.List:
                    var right = (ListItem)other;
                    var max = Math.Max(Count, right.Count);
                    for (var i = 0; i < max; i++)
                    {
                        var l = i < Count ? this[i] : null;
                        var r = i < right.Count ? right[i] : null;
                        var cmp = l is null ? (r is null ? 0 : -r.CompareTo(null)) : l.CompareTo(r);
                        if (cmp != 0) return cmp;
                    }
                    return 0;
                default:
                    throw new InvalidOperationException();
            }
        }

        public void AppendTo(StringBuilder buffer)
        {
            if (_separator.HasValue) buffer.Append(_separator.Value);
            var initLen = buffer.Length;
            foreach (var item in this)
            {
                if (buffer.Length > initLen && item is not ListItem) buffer.Append('.');
                item.AppendTo(buffer);
            }
        }

        public override string ToString()
        {
            var sb = new StringBuilder();
            AppendTo(sb);
            return sb.ToString();
        }
    }

    private readonly ListItem _items;
    public string RawValue { get; }
    public string Canonical { get; }

    private HmclVersionNumber(string version)
    {
        RawValue = version ?? throw new ArgumentNullException(nameof(version));
        var list = _items = new ListItem();
        var stack = new Stack<ListItem>();
        stack.Push(list);

        var isDigit = false;
        var startIndex = 0;
        for (var i = 0; i < version.Length; i++)
        {
            var c = version[i];
            if (c == '.')
            {
                list.Add(i == startIndex ? LongItem.Zero : ParseItem(version[startIndex..i]));
                startIndex = i + 1;
            }
            else if (Separators.IndexOf(c) >= 0)
            {
                list.Add(i == startIndex ? LongItem.Zero : ParseItem(version[startIndex..i]));
                startIndex = i + 1;
                list = new ListItem(c);
                stack.Peek().Add(list);
                stack.Push(list);
            }
            else if (c is >= '0' and <= '9')
            {
                if (!isDigit && i > startIndex)
                {
                    list.Add(ParseItem(version[startIndex..i]));
                    startIndex = i;
                    list = new ListItem();
                    stack.Peek().Add(list);
                    stack.Push(list);
                }
                isDigit = true;
            }
            else
            {
                if (isDigit && i > startIndex)
                {
                    list.Add(ParseItem(version[startIndex..i]));
                    startIndex = i;
                    list = new ListItem();
                    stack.Peek().Add(list);
                    stack.Push(list);
                }
                isDigit = false;
            }
        }

        if (version.Length > startIndex)
            list.Add(ParseItem(version[startIndex..]));

        while (stack.Count > 0)
            stack.Pop().Normalize();

        Canonical = _items.ToString();
    }

    public static HmclVersionNumber Parse(string version) => new(version);

    public static int Compare(string v1, string v2) => Parse(v1).CompareTo(Parse(v2));

    public static bool IsBetween(string value, string minInclusive, string maxInclusive)
    {
        var v = Parse(value);
        return v.CompareTo(Parse(minInclusive)) >= 0 && v.CompareTo(Parse(maxInclusive)) <= 0;
    }

    private static IItem ParseItem(string buf)
    {
        var numberLength = 0;
        var leadingZero = true;
        foreach (var ch in buf)
        {
            if (ch is >= '0' and <= '9')
            {
                if (ch != '0') leadingZero = false;
                if (!leadingZero) numberLength++;
            }
            else
            {
                return new StringItem(buf);
            }
        }

        if (numberLength == 0) return LongItem.Zero;
        if (numberLength <= MaxLongItemLength) return new LongItem(long.Parse(buf, CultureInfo.InvariantCulture));
        return new BigIntItem(BigInteger.Parse(buf, CultureInfo.InvariantCulture));
    }

    public int CompareTo(HmclVersionNumber? other) => other is null ? 1 : _items.CompareTo(other._items);
    public int CompareTo(string other) => CompareTo(Parse(other));
    public bool Equals(HmclVersionNumber? other) => other is not null && string.Equals(Canonical, other.Canonical, StringComparison.Ordinal);
    public override bool Equals(object? obj) => obj is HmclVersionNumber other && Equals(other);
    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Canonical);
    public override string ToString() => RawValue;
}

/// <summary>
/// Compares Minecraft game version strings across classic/alpha/beta, standard 1.x releases,
/// modern year-based 26.x releases, and weekly snapshots (e.g. 23w14a).
/// </summary>
public static partial class HmclGameVersion
{
    public static int Compare(string? version, string targetRelease)
    {
        if (string.IsNullOrWhiteSpace(version)) return -1;
        var trimmed = version.Trim();

        // Pre-1.0 eras are always earlier than any 1.x+ release.
        if (IsPreReleaseEra(trimmed))
            return IsPreReleaseEra(targetRelease) ? HmclVersionNumber.Compare(trimmed, targetRelease) : -1;

        var snap = WeeklySnapshotRegex().Match(trimmed);
        if (snap.Success)
        {
            var mapped = MapSnapshotToApproximateRelease(
                int.Parse(snap.Groups[1].Value, CultureInfo.InvariantCulture),
                int.Parse(snap.Groups[2].Value, CultureInfo.InvariantCulture));
            return HmclVersionNumber.Compare(mapped, targetRelease);
        }

        return HmclVersionNumber.Compare(trimmed, targetRelease);
    }

    public static bool IsAtLeast(string? version, string release, string? snapshot = null)
    {
        if (string.IsNullOrWhiteSpace(version)) return false;
        var trimmed = version.Trim();
        var snap = WeeklySnapshotRegex().Match(trimmed);
        if (snap.Success && !string.IsNullOrWhiteSpace(snapshot))
        {
            var targetSnap = WeeklySnapshotRegex().Match(snapshot.Trim());
            if (targetSnap.Success)
            {
                var y1 = int.Parse(snap.Groups[1].Value, CultureInfo.InvariantCulture);
                var w1 = int.Parse(snap.Groups[2].Value, CultureInfo.InvariantCulture);
                var c1 = snap.Groups[3].Value;
                var y2 = int.Parse(targetSnap.Groups[1].Value, CultureInfo.InvariantCulture);
                var w2 = int.Parse(targetSnap.Groups[2].Value, CultureInfo.InvariantCulture);
                var c2 = targetSnap.Groups[3].Value;
                if (y1 != y2) return y1 > y2;
                if (w1 != w2) return w1 > w2;
                return string.CompareOrdinal(c1, c2) >= 0;
            }
        }
        return Compare(trimmed, release) >= 0;
    }

    public static bool SupportsQuickPlay(string? gameVersion) => IsAtLeast(gameVersion, "1.20", "23w14a");

    private static bool IsPreReleaseEra(string v) =>
        v.StartsWith("rd-", StringComparison.OrdinalIgnoreCase)
        || v.StartsWith("c0.", StringComparison.OrdinalIgnoreCase)
        || v.StartsWith("in-", StringComparison.OrdinalIgnoreCase)
        || v.StartsWith("inf-", StringComparison.OrdinalIgnoreCase)
        || (v.Length >= 2 && (v[0] is 'a' or 'b') && char.IsDigit(v[1]));

    private static string MapSnapshotToApproximateRelease(int year, int week) => (year, week) switch
    {
        (>= 26, _) => $"{year}.1-snapshot",
        (25, >= 40) => "26.1-snapshot",
        (25, >= 15) => "1.21.6-snapshot",
        (25, _) => "1.21.5-snapshot",
        (24, >= 18) => "1.21-snapshot",
        (24, >= 14) => "1.20.5-snapshot",
        (24, _) => "1.20.5-snapshot",
        (23, >= 51) => "1.20.5-snapshot",
        (23, >= 40) => "1.20.3-snapshot",
        (23, >= 31) => "1.20.2-snapshot",
        (23, >= 12) => "1.20-snapshot",
        (23, _) => "1.19.4-snapshot",
        (22, >= 42) => "1.19.3-snapshot",
        (22, >= 11) => "1.19-snapshot",
        (22, _) => "1.18.2-snapshot",
        (21, >= 37) => "1.18-snapshot",
        (21, _) => "1.17-snapshot",
        (20, >= 45) => "1.17-snapshot",
        (20, >= 6) => "1.16-snapshot",
        (19, >= 34) => "1.15-snapshot",
        (18, >= 43) => "1.14-snapshot",
        (17, >= 43) => "1.13-snapshot",
        (17, >= 6) => "1.12-snapshot",
        (16, >= 32) => "1.11-snapshot",
        (16, >= 20) => "1.10-snapshot",
        (15, >= 31) => "1.9-snapshot",
        (14, >= 2) => "1.8-snapshot",
        (13, >= 36) => "1.7-snapshot",
        (13, >= 16) => "1.6-snapshot",
        _ => "1.5-snapshot"
    };

    /// <summary>
    /// Parses Maven-style version ranges such as <c>[17,25)</c>, <c>[17,]</c>, <c>17</c>, or <c>(8,21]</c>.
    /// </summary>
    public static bool TryParseJavaVersionRange(string? spec, out Func<Version, bool>? predicate)
    {
        predicate = null;
        if (string.IsNullOrWhiteSpace(spec)) return false;
        var trimmed = spec.Trim();

        if ((trimmed[0] is '[' or '(') && (trimmed[^1] is ']' or ')') && trimmed.Length >= 3)
        {
            var minInclusive = trimmed[0] == '[';
            var maxInclusive = trimmed[^1] == ']';
            var inner = trimmed[1..^1];
            var parts = inner.Split(',', 2);
            if (parts.Length == 1)
            {
                if (!TryParseJavaBound(parts[0], out var exact)) return false;
                predicate = v => CompareJavaVersion(v, exact) == 0;
                return true;
            }

            HmclVersionNumber? min = null;
            HmclVersionNumber? max = null;
            if (!string.IsNullOrWhiteSpace(parts[0]))
            {
                if (!TryParseJavaBound(parts[0], out min)) return false;
            }
            if (!string.IsNullOrWhiteSpace(parts[1]))
            {
                if (!TryParseJavaBound(parts[1], out max)) return false;
            }
            if (min is null && max is null) return false;

            predicate = v =>
            {
                if (min is not null)
                {
                    var cmp = CompareJavaVersion(v, min);
                    if (minInclusive ? cmp < 0 : cmp <= 0) return false;
                }
                if (max is not null)
                {
                    var cmp = CompareJavaVersion(v, max);
                    if (maxInclusive ? cmp > 0 : cmp >= 0) return false;
                }
                return true;
            };
            return true;
        }

        if (int.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out var major) && major > 0)
        {
            predicate = v => (v.Major == 1 ? v.Minor : v.Major) == major;
            return true;
        }

        if (TryParseJavaBound(trimmed, out var single))
        {
            predicate = v => CompareJavaVersion(v, single) >= 0;
            return true;
        }

        return false;
    }

    private static bool TryParseJavaBound(string raw, out HmclVersionNumber parsed)
    {
        var t = raw.Trim();
        if (t.StartsWith("1.", StringComparison.Ordinal) && t.Length > 2 && char.IsDigit(t[2]))
            t = t[2..];
        if (t.Length == 0 || !char.IsDigit(t[0]))
        {
            parsed = HmclVersionNumber.Parse("0");
            return false;
        }
        parsed = HmclVersionNumber.Parse(t);
        return true;
    }

    private static int CompareJavaVersion(Version javaVersion, HmclVersionNumber bound)
    {
        var normalized = javaVersion.Major == 1
            ? $"{Math.Max(0, javaVersion.Minor)}.{Math.Max(0, javaVersion.Build)}.{Math.Max(0, javaVersion.Revision)}"
            : $"{javaVersion.Major}.{Math.Max(0, javaVersion.Build < 0 ? Math.Max(0, javaVersion.Minor) : javaVersion.Minor)}.{Math.Max(0, javaVersion.Build)}";
        return HmclVersionNumber.Compare(normalized, bound.RawValue);
    }

    [GeneratedRegex(@"^(\d{2})w(\d{2})([a-z])$", RegexOptions.IgnoreCase)]
    private static partial Regex WeeklySnapshotRegex();
}
