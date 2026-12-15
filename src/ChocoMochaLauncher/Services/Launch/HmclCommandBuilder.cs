/*
 * Ported from Hello Minecraft! Launcher (HMCLCore)
 * Copyright (C) 2020-2026 huangyuhui <huanghongxun2008@126.com> and contributors
 * Licensed under GNU General Public License v3.0 or later.
 */
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace ChocoMochaLauncher.Services.Launch;

/// <summary>
/// Port of HMCL's <c>org.jackhuang.hmcl.util.platform.CommandBuilder</c>.
/// Preserves argument order, handles deduplication for <c>-D</c>, <c>-XX:</c>, and <c>-Xms/-Xmx/-Xmn/-Xss</c>,
/// reads Java 9+ <c>@argfile</c> files, and formats Windows batch / PowerShell command lines.
/// </summary>
public sealed partial class HmclCommandBuilder
{
    private sealed record Item(string Arg, bool Parse);

    private static readonly string[] MemoryPrefixes = ["-Xmx", "-Xms", "-Xmn", "-Xss"];
    private readonly List<Item> _raw = [];
    private readonly List<string> _external = [];

    private IEnumerable<string> AllExistingArgs() => _raw.Select(i => i.Arg).Concat(_external);

    public HmclCommandBuilder Add(string arg)
    {
        _raw.Add(new Item(arg, true));
        return this;
    }

    public HmclCommandBuilder AddAll(params string[] args)
    {
        foreach (var s in args) _raw.Add(new Item(s, true));
        return this;
    }

    public HmclCommandBuilder AddAll(IEnumerable<string> args)
    {
        foreach (var s in args) _raw.Add(new Item(s, true));
        return this;
    }

    public HmclCommandBuilder AddWithoutParsing(string arg)
    {
        _raw.Add(new Item(arg, false));
        return this;
    }

    public HmclCommandBuilder AddAllWithoutParsing(IEnumerable<string> args)
    {
        foreach (var s in args) _raw.Add(new Item(s, false));
        return this;
    }

    public HmclCommandBuilder AddAllWithoutParsingAndReadExternal(IEnumerable<string> args)
    {
        foreach (var s in args)
        {
            _raw.Add(new Item(s, false));
            if (s.StartsWith('@') && s.Length > 1)
            {
                try
                {
                    var filePath = s[1..];
                    if (File.Exists(filePath))
                        _external.AddRange(ParseArgumentFile(File.ReadLines(filePath)));
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
                {
                    // Match HMCL: ignore unreadable external @argfile and keep raw token.
                }
            }
        }
        return this;
    }

    public void AddAllDefault(IEnumerable<string> args) => AddAllDefault(args, true);

    public void AddAllDefaultWithoutParsing(IEnumerable<string> args) => AddAllDefault(args, false);

    private void AddAllDefault(IEnumerable<string> args, bool parse)
    {
        foreach (var arg in args)
        {
            if (arg.StartsWith("-D", StringComparison.Ordinal))
            {
                var idx = arg.IndexOf('=');
                if (idx >= 0)
                {
                    AddDefault(arg[..(idx + 1)], arg[(idx + 1)..], parse);
                }
                else
                {
                    var opt = arg + "=";
                    if (AllExistingArgs().Any(it => it.StartsWith(opt, StringComparison.Ordinal) || it == arg))
                        continue;
                    _raw.Add(new Item(arg, parse));
                }
                continue;
            }

            if (arg.StartsWith("-XX:", StringComparison.Ordinal))
            {
                var kv = UnstableOptionRegex().Match(arg);
                if (kv.Success)
                {
                    AddUnstableDefault(kv.Groups["key"].Value, kv.Groups["value"].Value, parse);
                    continue;
                }

                var boolean = UnstableBooleanOptionRegex().Match(arg);
                if (boolean.Success)
                {
                    AddUnstableDefault(boolean.Groups["key"].Value, boolean.Groups["value"].Value == "+", parse);
                    continue;
                }
            }

            if (arg.StartsWith("-X", StringComparison.Ordinal))
            {
                string? opt = null;
                string? value = null;
                foreach (var prefix in MemoryPrefixes)
                {
                    if (arg.StartsWith(prefix, StringComparison.Ordinal))
                    {
                        opt = prefix;
                        value = arg[prefix.Length..];
                        break;
                    }
                }
                if (opt is not null && value is not null)
                {
                    AddDefault(opt, value, parse);
                    continue;
                }
            }

            if (AllExistingArgs().All(it => it != arg))
                _raw.Add(new Item(arg, parse));
        }
    }

    public string? AddDefault(string opt, string value) => AddDefault(opt, value, true);

    private string? AddDefault(string opt, string value, bool parse)
    {
        var existing = AllExistingArgs().FirstOrDefault(arg => arg.StartsWith(opt, StringComparison.Ordinal));
        if (existing is not null) return existing;
        _raw.Add(new Item(opt + value, parse));
        return null;
    }

    public string? AddUnstableDefault(string opt, bool value) => AddUnstableDefault(opt, value, true);

    private string? AddUnstableDefault(string opt, bool value, bool parse)
    {
        foreach (var existing in AllExistingArgs())
        {
            var m = UnstableBooleanOptionRegex().Match(existing);
            if (m.Success && m.Groups["key"].Value == opt) return existing;
        }
        _raw.Add(new Item(value ? "-XX:+" + opt : "-XX:-" + opt, parse));
        return null;
    }

    public string? AddUnstableDefault(string opt, string value) => AddUnstableDefault(opt, value, true);

    private string? AddUnstableDefault(string opt, string value, bool parse)
    {
        foreach (var existing in AllExistingArgs())
        {
            var m = UnstableOptionRegex().Match(existing);
            if (m.Success && m.Groups["key"].Value == opt) return existing;
        }
        _raw.Add(new Item($"-XX:{opt}={value}", parse));
        return null;
    }

    public int RemoveAll(Predicate<string> predicate) => _raw.RemoveAll(item => predicate(item.Arg));

    public bool NoneMatch(Func<string, bool> predicate) => AllExistingArgs().All(arg => !predicate(arg));

    public List<string> ToList() => _raw.Select(item => item.Arg).ToList();

    public string ToBatchCommandLine() =>
        string.Join(" ", _raw.Select(item => item.Parse ? ToBatchStringLiteral(item.Arg) : item.Arg));

    public override string ToString() => ToBatchCommandLine();

    public static string ToBatchStringLiteral(string s)
    {
        const string escapeChars = " \t\"^&<>|";
        if (s.IndexOfAny(escapeChars.ToCharArray()) < 0) return s;
        return '"' + s.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + '"';
    }

    public static string ToPowerShellString(string s) => "'" + s.Replace("'", "''", StringComparison.Ordinal) + "'";

    /// <summary>
    /// Formats a redacted command line suitable for logs and UI clipboard display.
    /// </summary>
    public static string FormatRedacted(IEnumerable<string> args, string? accessToken)
    {
        var masked = args.Select(arg =>
        {
            if (!string.IsNullOrEmpty(accessToken))
                arg = arg.Replace(accessToken, "<access token>", StringComparison.Ordinal);
            return ToBatchStringLiteral(arg);
        });
        return string.Join(" ", masked);
    }

    /// <summary>
    /// Port of HMCL's <c>CommandBuilder.parseArgumentFile</c> for Java 9+ <c>@argfile</c>.
    /// </summary>
    public static List<string> ParseArgumentFile(IEnumerable<string> lines)
    {
        var result = new List<string>();
        StringBuilder? pending = null;
        var pendingQuote = '\0';

        foreach (var line in lines)
        {
            var len = line.Length;
            var i = 0;

            if (pending is not null)
            {
                pending.Append('\n');
                while (i < len)
                {
                    var ch = line[i];
                    if (ch == pendingQuote)
                    {
                        i++;
                        pendingQuote = '\0';
                        break;
                    }
                    if (ch == '\\' && i + 1 < len)
                    {
                        pending.Append(UnescapeArgFileChar(line[++i]));
                        i++;
                    }
                    else
                    {
                        pending.Append(ch);
                        i++;
                    }
                }
                if (pendingQuote != '\0') continue;
            }

            while (i < len)
            {
                var ch = line[i];
                if (ch is ' ' or '\t')
                {
                    if (pending is not null)
                    {
                        result.Add(pending.ToString());
                        pending = null;
                    }
                    i++;
                    continue;
                }
                if (ch == '#' && pending is null) break;
                pending ??= new StringBuilder();
                if (ch is '\'' or '"')
                {
                    pendingQuote = ch;
                    i++;
                    while (i < len)
                    {
                        ch = line[i];
                        if (ch == pendingQuote)
                        {
                            pendingQuote = '\0';
                            i++;
                            break;
                        }
                        if (ch == '\\' && i + 1 < len)
                        {
                            pending.Append(UnescapeArgFileChar(line[++i]));
                            i++;
                        }
                        else
                        {
                            pending.Append(ch);
                            i++;
                        }
                    }
                    if (pendingQuote != '\0') break;
                }
                else
                {
                    pending.Append(ch);
                    i++;
                }
            }

            if (pending is not null && pendingQuote == '\0')
            {
                result.Add(pending.ToString());
                pending = null;
            }
        }

        if (pending is not null) result.Add(pending.ToString());
        return result;
    }

    private static char UnescapeArgFileChar(char ch) => ch switch
    {
        'n' => '\n',
        't' => '\t',
        'r' => '\r',
        'f' => '\f',
        _ => ch
    };

    [GeneratedRegex(@"^-XX:(?<key>[a-zA-Z0-9]+)=(?<value>.*)$")]
    private static partial Regex UnstableOptionRegex();

    [GeneratedRegex(@"^-XX:(?<value>[+\-])(?<key>[a-zA-Z0-9]+)$")]
    private static partial Regex UnstableBooleanOptionRegex();
}

/// <summary>
/// Port of HMCL's <c>StringUtils.tokenize</c>.
/// </summary>
public static class HmclStringTokenizer
{
    public static List<string> Tokenize(string? str, IReadOnlyDictionary<string, string>? vars = null)
    {
        if (string.IsNullOrWhiteSpace(str)) return [];
        var parts = new List<string>();
        var current = new StringBuilder(str.Length);
        var hasValue = false;

        for (var i = 0; i < str.Length;)
        {
            var c = str[i];
            if (c == '\'')
            {
                hasValue = true;
                var end = str.IndexOf('\'', i + 1);
                if (end < 0) end = str.Length;
                current.Append(str, i + 1, end - (i + 1));
                i = end + 1;
            }
            else if (c == '"')
            {
                hasValue = true;
                i++;
                while (i < str.Length)
                {
                    c = str[i++];
                    if (c == '"') break;
                    if (c == '`' && i < str.Length)
                    {
                        c = str[i++] switch
                        {
                            'a' => '\a',
                            'b' => '\b',
                            'f' => '\f',
                            'n' => '\n',
                            'r' => '\r',
                            't' => '\t',
                            'v' => '\v',
                            var other => other
                        };
                        current.Append(c);
                    }
                    else if (c == '$' && FindVarEnd(str, i) is var varEnd and >= 0)
                    {
                        var key = str[i..varEnd];
                        if (vars is not null && vars.TryGetValue(key, out var val)) current.Append(val);
                        else current.Append('$').Append(key);
                        i = varEnd;
                    }
                    else
                    {
                        current.Append(c);
                    }
                }
            }
            else if (c is ' ' or '\t' or '\r' or '\n')
            {
                if (hasValue)
                {
                    parts.Add(current.ToString());
                    current.Clear();
                    hasValue = false;
                }
                i++;
            }
            else if (c == '$' && FindVarEnd(str, i + 1) is var varEnd2 and >= 0)
            {
                hasValue = true;
                var key = str[(i + 1)..varEnd2];
                if (vars is not null && vars.TryGetValue(key, out var val)) current.Append(val);
                else current.Append('$').Append(key);
                i = varEnd2;
            }
            else
            {
                hasValue = true;
                current.Append(c);
                i++;
            }
        }

        if (hasValue) parts.Add(current.ToString());
        return parts;
    }

    private static bool IsVarStart(char ch) => ch is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or '_';
    private static bool IsVarPart(char ch) => IsVarStart(ch) || ch is >= '0' and <= '9';

    private static int FindVarEnd(string str, int offset)
    {
        if (offset < str.Length && IsVarStart(str[offset]))
        {
            var end = offset + 1;
            while (end < str.Length && IsVarPart(str[end])) end++;
            return end;
        }
        return -1;
    }
}

/// <summary>
/// Port of HMCL's <c>org.jackhuang.hmcl.util.ServerAddress</c>.
/// </summary>
public readonly record struct HmclServerAddress(string Host, int Port)
{
    public const int UnknownPort = -1;

    public static bool TryParse(string? raw, out HmclServerAddress parsed)
    {
        parsed = default;
        if (string.IsNullOrWhiteSpace(raw)) return false;
        var address = raw.Trim();
        if (!address.StartsWith('['))
        {
            var colon = address.IndexOf(':');
            if (colon >= 0)
            {
                if (colon == 0 || colon == address.Length - 1) return false;
                var host = address[..colon];
                if (!int.TryParse(address[(colon + 1)..], out var port) || port is < 0 or > 0xFFFF) return false;
                parsed = new HmclServerAddress(host, port);
                return true;
            }
            parsed = new HmclServerAddress(address, UnknownPort);
            return true;
        }

        var close = address.LastIndexOf(']');
        var firstColon = address.IndexOf(':');
        if (firstColon < 0 || close < firstColon) return false;
        var ipv6Host = address[1..close];
        if (close == address.Length - 1)
        {
            parsed = new HmclServerAddress(ipv6Host, UnknownPort);
            return true;
        }
        if (address.Length < close + 3 || address[close + 1] != ':') return false;
        if (!int.TryParse(address[(close + 2)..], out var ipv6Port) || ipv6Port is < 0 or > 0xFFFF) return false;
        parsed = new HmclServerAddress(ipv6Host, ipv6Port);
        return true;
    }
}
