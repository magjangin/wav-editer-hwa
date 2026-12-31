using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using PowerRenameAvalonia.Models;

namespace PowerRenameAvalonia.Services;

/// <summary>
/// 치환 규칙을 한 번만 컴파일해 두고 여러 파일명에 반복 적용하는 변환기.
/// (이전 구현은 파일마다 Regex를 새로 생성해 키 입력마다 N번 파싱했다.)
/// </summary>
public sealed class RenameEngine
{
    // 파국적 백트래킹 패턴이 UI 스레드를 멈추지 않도록 항목당 매치 시간을 제한한다.
    private static readonly TimeSpan RegexTimeout = TimeSpan.FromSeconds(1);
    private static readonly char[] InvalidFileNameChars = Path.GetInvalidFileNameChars();

    private readonly RenameOptions _options;
    private readonly Regex? _regex;
    private readonly StringComparison _comparison;

    /// <summary>검색 패턴이 잘못되어 변환을 수행할 수 없을 때의 오류 메시지 (정상이면 null).</summary>
    public string? Error { get; }

    private RenameEngine(RenameOptions options, Regex? regex, string? error)
    {
        _options = options with { SearchText = NameText.Compose(options.SearchText), ReplaceText = NameText.Compose(options.ReplaceText) };
        _regex = regex;
        Error = error;
        _comparison = options.MatchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
    }

    public static RenameEngine Create(RenameOptions options)
    {
        if (!options.UseRegex || string.IsNullOrEmpty(options.SearchText))
            return new RenameEngine(options, null, null);

        try
        {
            var regexOptions = RegexOptions.CultureInvariant | (options.MatchCase ? RegexOptions.None : RegexOptions.IgnoreCase);
            return new RenameEngine(options, new Regex(NameText.Compose(options.SearchText), regexOptions, RegexTimeout), null);
        }
        catch (ArgumentException ex)
        {
            return new RenameEngine(options, null, $"정규식 오류: {ex.Message}");
        }
    }

    /// <summary>단건 변환 편의 함수 (테스트·일회성 호출용).</summary>
    public static string Transform(string originalFullName, bool isDirectory, RenameOptions options, out string? errorMessage)
        => Create(options).Transform(originalFullName, isDirectory, out errorMessage);

    /// <summary>
    /// 파일/폴더 이름 하나를 변환한다. 오류가 나면 원래 이름을 그대로 돌려준다.
    /// </summary>
    public string Transform(string originalFullName, bool isDirectory, out string? errorMessage)
    {
        errorMessage = Error;
        if (Error != null || string.IsNullOrEmpty(originalFullName))
            return originalFullName;

        // 폴더는 확장명 개념이 없으므로 항상 이름 전체가 대상이다.
        var scope = isDirectory ? RenameScope.NameAndExtension : _options.Scope;
        string name = NameText.Compose(originalFullName);
        string extension = scope == RenameScope.NameAndExtension ? string.Empty : Path.GetExtension(name);
        string stem = name[..^extension.Length];

        string target = scope == RenameScope.ExtensionOnly ? extension : stem;

        try
        {
            target = Replace(target);
        }
        catch (RegexMatchTimeoutException)
        {
            errorMessage = "정규식 오류: 매칭 시간이 초과되었습니다 (패턴을 단순화하세요).";
            return originalFullName;
        }

        target = ApplyFormatting(target, _options.Formatting);

        string result = scope switch
        {
            RenameScope.ExtensionOnly => stem + target,
            RenameScope.NameOnly => target + extension,
            _ => target
        };

        // 바뀐 것이 없으면 자모가 풀린 이름도 디스크에 있는 그대로 둔다.
        if (string.Equals(result, name, StringComparison.Ordinal))
            return originalFullName;

        if (!IsValidFileName(result))
        {
            errorMessage = "파일 이름에 사용할 수 없는 문자가 포함되어 있거나 이름이 비어 있습니다.";
            return originalFullName;
        }

        return result;
    }

    // Windows 예약 장치 이름(확장명이 붙어도 예약): 이런 이름으로 바꾸면 파일이 아닌 장치로 해석된다.
    private static readonly HashSet<string> ReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    };

    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> ReservedNamesLookup =
        ReservedNames.GetAlternateLookup<ReadOnlySpan<char>>();

    private static bool IsValidFileName(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name is "." or ".." || name.IndexOfAny(InvalidFileNameChars) >= 0)
            return false;

        // Windows는 이름 끝의 '.'/공백을 조용히 잘라내 의도와 다른 이름(또는 충돌)이 된다.
        if (name[^1] is '.' or ' ')
            return false;

        int dot = name.IndexOf('.');
        ReadOnlySpan<char> baseName = (dot < 0 ? name.AsSpan() : name.AsSpan(0, dot)).TrimEnd(' ');
        return !ReservedNamesLookup.Contains(baseName);
    }

    private string Replace(string target)
    {
        string search = _options.SearchText;
        if (string.IsNullOrEmpty(search))
            return target;

        string replace = _options.ReplaceText ?? string.Empty;

        if (_regex != null)
            return _options.MatchAll ? _regex.Replace(target, replace) : _regex.Replace(target, replace, 1);

        return _options.MatchAll
            ? ReplaceAll(target, search, replace, _comparison)
            : ReplaceFirst(target, search, replace, _comparison);
    }

    private static string ApplyFormatting(string input, TextFormatting formatting)
    {
        if (string.IsNullOrEmpty(input) || formatting == TextFormatting.None)
            return input;

        // 파일 이름 변환은 사용자 로캘(예: 터키어 İ/ı)에 따라 결과가 달라지면 안 되므로 항상 Invariant.
        var culture = CultureInfo.InvariantCulture;
        return formatting switch
        {
            TextFormatting.Lowercase => input.ToLower(culture),
            TextFormatting.Uppercase => input.ToUpper(culture),
            TextFormatting.TitleCase => culture.TextInfo.ToTitleCase(input),
            TextFormatting.SentenceCase => ToSentenceCase(input, culture),
            _ => input
        };
    }

    private static string ToSentenceCase(string input, CultureInfo culture)
    {
        if (string.IsNullOrWhiteSpace(input))
            return input;

        var chars = input.ToCharArray();
        bool isNewSentence = true;

        for (int i = 0; i < chars.Length; i++)
        {
            if (char.IsLetter(chars[i]))
            {
                chars[i] = isNewSentence ? char.ToUpper(chars[i], culture) : char.ToLower(chars[i], culture);
                isNewSentence = false;
            }
            else if (chars[i] is '.' or '!' or '?')
            {
                isNewSentence = true;
            }
        }

        return new string(chars);
    }

    private static string ReplaceAll(string text, string search, string replace, StringComparison comparison)
    {
        int nextMatch = text.IndexOf(search, comparison);
        if (nextMatch < 0)
            return text;

        int estimatedCapacity = Math.Max(text.Length, text.Length + (replace.Length - search.Length) * 2);
        var sb = new StringBuilder(estimatedCapacity);
        int pos = 0;
        while (nextMatch >= 0)
        {
            sb.Append(text, pos, nextMatch - pos).Append(replace);
            pos = nextMatch + search.Length;
            nextMatch = text.IndexOf(search, pos, comparison);
        }
        return sb.Append(text, pos, text.Length - pos).ToString();
    }

    private static string ReplaceFirst(string text, string search, string replace, StringComparison comparison)
    {
        int pos = text.IndexOf(search, comparison);
        return pos < 0 ? text : string.Concat(text.AsSpan(0, pos), replace, text.AsSpan(pos + search.Length));
    }
}
