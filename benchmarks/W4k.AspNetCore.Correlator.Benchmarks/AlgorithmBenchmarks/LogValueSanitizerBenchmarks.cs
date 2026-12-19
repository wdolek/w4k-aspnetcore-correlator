using System;
using System.Buffers;
using System.Collections.Generic;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Jobs;
using Bogus;

namespace W4k.AspNetCore.Correlator.Benchmarks.AlgorithmBenchmarks;

[MemoryDiagnoser]
[SimpleJob(RuntimeMoniker.Net10_0, baseline: true)]
[SimpleJob(RuntimeMoniker.Net11_0)]
[GroupBenchmarksBy(BenchmarkLogicalGroupRule.ByParams)]
public class LogValueSanitizerBenchmarks
{
    private const string SafeChars = "#+-.abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
    private const string UnsafeChars = "<>/\r\n\t\b@'\"{}[]?\u00a2\u00a3\u20ac\u00a5¶Æ \u00ae\u00a9‹›«»バトル・ロワイアル";

    private string[] _correlationIds;

    [ParamsAllValues]
    public CorrelationIdLength Length { get; set; }

    [ParamsAllValues]
    public CorrelationIdContent Content { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _correlationIds = new string[1024];

        Randomizer.Seed = new Random(74656);
        var faker = new Faker();

        for (int i = 0; i < _correlationIds.Length; i++)
        {
            _correlationIds[i] = GenerateCorrelationId(faker, Length, Content);
        }
    }

    [Benchmark(Description = "Sanitize: Iterate one by one")]
    public string SanitizeIterating()
    {
        string last = null;
        foreach (var correlationId in _correlationIds)
        {
            last = CorrelationIdValueSanitizer_Iterate.Sanitize(correlationId);
        }

        return last;
    }

    [Benchmark(Description = "Sanitize: Iterate one by one, use hash set")]
    public string SanitizeIteratingWithHashSet()
    {
        string last = null;
        foreach (var correlationId in _correlationIds)
        {
            last = CorrelationIdValueSanitizer_HashSet.Sanitize(correlationId);
        }

        return last;
    }

    [Benchmark(Description = "Sanitize: Find next, sanitize one by one")]
    public string SanitizeSearchValuesAndIterating()
    {
        string last = null;
        foreach (var correlationId in _correlationIds)
        {
            last = CorrelationIdValueSanitizer_SearchValues_IterateRestOfStr.Sanitize(correlationId);
        }

        return last;
    }

    [Benchmark(Description = "Sanitize: Find next, sanitize, repeat")]
    public string SanitizeSearchValuesAndJumpingToNextUnsafe()
    {
        string last = null;
        foreach (var correlationId in _correlationIds)
        {
            last = CorrelationIdValueSanitizer_SearchValues_JumpToNextUnsafe.Sanitize(correlationId);
        }

        return last;
    }

    [Benchmark(Baseline = true, Description = "Master: multi-CopyTo + IndexOfAnyExcept(source)")]
    public string SanitizeMaster_JumpToNextUnsafe()
    {
        string last = null;
        foreach (var correlationId in _correlationIds)
        {
            last = Sanitizer_Master.Sanitize(correlationId);
        }

        return last;
    }

    [Benchmark(Description = "SingleCopy + IndexOfAnyExcept(buffer)")]
    public string SanitizeSingleCopy_ScanBuffer()
    {
        string last = null;
        foreach (var correlationId in _correlationIds)
        {
            last = Sanitizer_SingleCopy_ScanBuffer.Sanitize(correlationId);
        }

        return last;
    }

    [Benchmark(Description = "SingleCopy + IndexOfAnyExcept(source)")]
    public string SanitizeSingleCopy_ScanSource()
    {
        string last = null;
        foreach (var correlationId in _correlationIds)
        {
            last = Sanitizer_SingleCopy_ScanSource.Sanitize(correlationId);
        }

        return last;
    }

    [Benchmark(Description = "SingleCopy + scalar Contains(source)")]
    public string SanitizeSingleCopy_ScalarContains()
    {
        string last = null;
        foreach (var correlationId in _correlationIds)
        {
            last = Sanitizer_SingleCopy_ScalarContains.Sanitize(correlationId);
        }

        return last;
    }

    [Benchmark(Description = "PrefixCopy + scalar Contains(source)")]
    public string SanitizePrefixCopy_ScalarContains()
    {
        string last = null;
        foreach (var correlationId in _correlationIds)
        {
            last = Sanitizer_PrefixCopy_ScalarContains.Sanitize(correlationId);
        }

        return last;
    }

    private static string GenerateCorrelationId(
        Faker faker,
        CorrelationIdLength correlationIdLength,
        CorrelationIdContent correlationIdContent)
    {
        (int minLength, int maxLength) = correlationIdLength == CorrelationIdLength.Short
            ? (8, 32)
            : (100, 256);

        return correlationIdContent switch
        {
            CorrelationIdContent.AllSafe =>
                faker.Random.String2(minLength, maxLength, SafeChars),

            CorrelationIdContent.SingleUnsafe =>
                correlationIdLength == CorrelationIdLength.Short
                    ? faker.Random.String2(minLength / 2, maxLength / 2, SafeChars)
                        + " "
                        + faker.Random.String2(minLength / 2, maxLength / 2, SafeChars)
                    : faker.Random.String2(40, SafeChars)
                        + " "
                        + faker.Random.String2(minLength - 41, maxLength - 41, SafeChars),

            CorrelationIdContent.AllUnsafe =>
                faker.Random.String2(minLength, maxLength, UnsafeChars),

            CorrelationIdContent.Combined =>
                faker.Random.String2(minLength, maxLength, SafeChars + UnsafeChars),

            CorrelationIdContent.FirstPartUnsafe =>
                faker.Random.String2(minLength / 2, maxLength / 2, UnsafeChars)
                + faker.Random.String2(minLength / 2, maxLength / 2, SafeChars),

            CorrelationIdContent.SecondPartUnsafe =>
                faker.Random.String2(minLength / 2, maxLength / 2, SafeChars)
                + faker.Random.String2(minLength / 2, maxLength / 2, UnsafeChars),

            _ => throw new ArgumentException()
        };
    }

    public enum CorrelationIdLength
    {
        Short,
        Long,
    }

    public enum CorrelationIdContent
    {
        AllSafe,
        SingleUnsafe,
        AllUnsafe,
        Combined,
        FirstPartUnsafe,
        SecondPartUnsafe,
    }
}

file static class CorrelationIdValueSanitizer_Iterate
{
    private const int MaxValueLength = 64;
    private const char SanitizedChar = '_';

    public static string Sanitize(string value)
    {
        var valueLength = Math.Min(value.Length, MaxValueLength);
        for (int i = 0; i < valueLength; i++)
        {
            if (IsUnsafeChar(value[i]))
            {
                return SanitizeToNewString(value, valueLength, i);
            }
        }

        return value.Length > MaxValueLength
            ? value.Substring(0, valueLength)
            : value;
    }

    private static string SanitizeToNewString(string source, int length, int firstUnsafeCharPosition) =>
        string.Create(length, (firstUnsafeCharPosition, source), CreateValue);

    private static void CreateValue(Span<char> buffer, (int FirstUnsafeCharPos, string SourceValue) state)
    {
        (int firstUnsafeCharPosition, string source) = state;

        source.AsSpan(0, firstUnsafeCharPosition).CopyTo(buffer);
        for (int i = firstUnsafeCharPosition; i < buffer.Length; i++)
        {
            var c = source[i];
            buffer[i] = IsUnsafeChar(c)
                ? SanitizedChar
                : c;
        }
    }

    private static bool IsUnsafeChar(char c)
    {
        if (c <= ' ' || c >= '~')
        {
            return true;
        }

        if (char.IsLetterOrDigit(c))
        {
            return false;
        }

        return c == '"'
            || c == '%'
            || c is >= '\'' and <= '*'
            || c == ','
            || c == '?'
            || c == '@'
            || c == '<'
            || c == '>'
            || c == '{'
            || c == '}';
    }
}

file static class CorrelationIdValueSanitizer_HashSet
{
    private const int MaxValueLength = 64;
    private const char SanitizedChar = '_';

    private static readonly HashSet<char> ValidCorrelationIdChars = new(
        "!#$&+-./0123456789:=ABCDEFGHIJKLMNOPQRSTUVWXYZ^_`abcdefghijklmnopqrstuvwxyz|~");

    public static string Sanitize(string value)
    {
        var valueLength = Math.Min(value.Length, MaxValueLength);
        for (int i = 0; i < valueLength; i++)
        {
            if (IsUnsafeChar(value[i]))
            {
                return SanitizeToNewString(value, valueLength, i);
            }
        }

        return value.Length > MaxValueLength
            ? value.Substring(0, valueLength)
            : value;
    }

    private static string SanitizeToNewString(string source, int length, int firstUnsafeCharPosition) =>
        string.Create(length, (firstUnsafeCharPosition, source), CreateValue);

    private static void CreateValue(Span<char> buffer, (int FirstUnsafeCharPos, string SourceValue) state)
    {
        (int firstUnsafeCharPosition, string source) = state;

        source.AsSpan(0, firstUnsafeCharPosition).CopyTo(buffer);
        for (int i = firstUnsafeCharPosition; i < buffer.Length; i++)
        {
            var c = source[i];
            buffer[i] = IsUnsafeChar(c)
                ? SanitizedChar
                : c;
        }
    }

    private static bool IsUnsafeChar(char c) => !ValidCorrelationIdChars.Contains(c);
}

file static class CorrelationIdValueSanitizer_SearchValues_IterateRestOfStr
{
    private const int MaxValueLength = 64;
    private const char SanitizedChar = '_';

    private static readonly SearchValues<char> ValidCorrelationIdChars =
        SearchValues.Create("!#$&+-./0123456789:=ABCDEFGHIJKLMNOPQRSTUVWXYZ^_`abcdefghijklmnopqrstuvwxyz|~");

    public static string Sanitize(string value)
    {
        var valueLength = Math.Min(value.Length, MaxValueLength);
        var valueSpan = value.AsSpan(0, valueLength);

        var firstUnsafeCharPosition = valueSpan.IndexOfAnyExcept(ValidCorrelationIdChars);
        if (firstUnsafeCharPosition >= 0)
        {
            return SanitizeToNewString(value, valueLength, firstUnsafeCharPosition);
        }

        return value.Length > MaxValueLength
            ? valueSpan.ToString()
            : value;
    }

    private static string SanitizeToNewString(string source, int length, int firstUnsafeCharPosition) =>
        string.Create(length, (firstUnsafeCharPosition, source), CreateValue);

    private static void CreateValue(Span<char> buffer, (int FirstUnsafeCharPos, string SourceValue) state)
    {
        (int firstUnsafeCharPosition, string source) = state;

        source.AsSpan(0, firstUnsafeCharPosition).CopyTo(buffer);
        for (int i = firstUnsafeCharPosition; i < buffer.Length; i++)
        {
            var c = source[i];
            buffer[i] = IsUnsafeChar(c)
                ? SanitizedChar
                : c;
        }
    }

    private static bool IsUnsafeChar(char c) =>
        !ValidCorrelationIdChars.Contains(c);
}

file static class CorrelationIdValueSanitizer_SearchValues_JumpToNextUnsafe
{
    private static readonly SearchValues<char> ValidCorrelationIdChars =
        SearchValues.Create("!#$&+-./0123456789:=ABCDEFGHIJKLMNOPQRSTUVWXYZ^_`abcdefghijklmnopqrstuvwxyz|~");

    private const int MaxValueLength = 64;
    private const char SanitizedChar = '_';

    public static string Sanitize(string value)
    {
        var valueLength = Math.Min(value.Length, MaxValueLength);
        var valueSpan = value.AsSpan(0, valueLength);

        var firstInvalidCharPos = valueSpan.IndexOfAnyExcept(ValidCorrelationIdChars);
        if (firstInvalidCharPos >= 0)
        {
            return SanitizeToNewString(value, valueLength, firstInvalidCharPos);
        }

        return value.Length > MaxValueLength
            ? valueSpan.ToString()
            : value;
    }

    private static string SanitizeToNewString(string source, int length, int firstUnsafeCharPosition) =>
        string.Create(length, (firstUnsafeCharPosition, source), CreateValue);

    private static void CreateValue(Span<char> buffer, (int FirstUnsafeCharPos, string SourceValue) state)
    {
        (int sourceIndex, string source) = state;

        // copy all safe chars before first unsafe char
        source.AsSpan(0, sourceIndex).CopyTo(buffer);

        buffer[sourceIndex] = SanitizedChar;
        ++sourceIndex;

        // jump to next unsafe char, copy all safe chars between
        while (sourceIndex < buffer.Length)
        {
            var remainingSpan = source.AsSpan(sourceIndex);
            var nextUnsafeCharPos = remainingSpan.IndexOfAnyExcept(ValidCorrelationIdChars);

            // no more unsafe characters, copy remaining chars and break
            if (nextUnsafeCharPos == -1)
            {
                remainingSpan.CopyTo(buffer.Slice(sourceIndex));
                break;
            }

            remainingSpan
                .Slice(0, nextUnsafeCharPos)
                .CopyTo(buffer.Slice(sourceIndex));

            buffer[sourceIndex + nextUnsafeCharPos] = SanitizedChar;
            sourceIndex += nextUnsafeCharPos + 1;
        }
    }
}

file readonly ref struct BenchSanitizeState
{
    public BenchSanitizeState(ReadOnlySpan<char> source, int unsafeCharIndex)
    {
        Source = source;
        UnsafeCharIndex = unsafeCharIndex;
    }

    public ReadOnlySpan<char> Source { get; }
    public int UnsafeCharIndex { get; }
}

file static class Sanitizer_Master
{
    private const int MaxValueLength = 80;
    private const char SanitizedChar = '*';

    private static readonly SearchValues<char> SafeCorrelationIdChars =
        SearchValues.Create("#+-./0123456789:=ABCDEFGHIJKLMNOPQRSTUVWXYZ_abcdefghijklmnopqrstuvwxyz|~");

    public static string Sanitize(string value)
    {
        var valueLength = Math.Min(value.Length, MaxValueLength);
        var valueSpan = value.AsSpan(0, valueLength);

        var firstUnsafeCharPosition = valueSpan.IndexOfAnyExcept(SafeCorrelationIdChars);
        if (firstUnsafeCharPosition < 0)
        {
            return value.Length > MaxValueLength
                ? valueSpan.ToString()
                : value;
        }

        return string.Create(valueLength, new BenchSanitizeState(valueSpan, firstUnsafeCharPosition), CreateValue);
    }

    private static void CreateValue(Span<char> buffer, BenchSanitizeState state)
    {
        var source = state.Source;

        var currentIdx = 0;
        var unsafeCharIdx = state.UnsafeCharIndex;

        do
        {
            source
                .Slice(currentIdx, unsafeCharIdx - currentIdx)
                .CopyTo(buffer.Slice(currentIdx));

            buffer[unsafeCharIdx] = SanitizedChar;
            currentIdx = unsafeCharIdx + 1;

            unsafeCharIdx =
                source
                    .Slice(currentIdx)
                    .IndexOfAnyExcept(SafeCorrelationIdChars);

            unsafeCharIdx = unsafeCharIdx < 0
                ? buffer.Length
                : unsafeCharIdx + currentIdx;
        }
        while (unsafeCharIdx < buffer.Length);

        if (currentIdx < buffer.Length)
        {
            source
                .Slice(currentIdx)
                .CopyTo(buffer.Slice(currentIdx));
        }
    }
}

file static class Sanitizer_SingleCopy_ScanBuffer
{
    private const int MaxValueLength = 80;
    private const char SanitizedChar = '*';

    private static readonly SearchValues<char> SafeCorrelationIdChars =
        SearchValues.Create("#+-./0123456789:=ABCDEFGHIJKLMNOPQRSTUVWXYZ_abcdefghijklmnopqrstuvwxyz|~");

    public static string Sanitize(string value)
    {
        var valueLength = Math.Min(value.Length, MaxValueLength);
        var valueSpan = value.AsSpan(0, valueLength);

        var firstUnsafeCharPosition = valueSpan.IndexOfAnyExcept(SafeCorrelationIdChars);
        if (firstUnsafeCharPosition < 0)
        {
            return value.Length > MaxValueLength
                ? valueSpan.ToString()
                : value;
        }

        return string.Create(valueLength, new BenchSanitizeState(valueSpan, firstUnsafeCharPosition), CreateValue);
    }

    private static void CreateValue(Span<char> buffer, BenchSanitizeState state)
    {
        state.Source.CopyTo(buffer);

        var remaining = buffer.Slice(state.UnsafeCharIndex);
        while (true)
        {
            remaining[0] = SanitizedChar;
            remaining = remaining.Slice(1);

            var nextUnsafeOffset = remaining.IndexOfAnyExcept(SafeCorrelationIdChars);
            if (nextUnsafeOffset < 0)
            {
                break;
            }

            remaining = remaining.Slice(nextUnsafeOffset);
        }
    }
}

file static class Sanitizer_SingleCopy_ScanSource
{
    private const int MaxValueLength = 80;
    private const char SanitizedChar = '*';

    private static readonly SearchValues<char> SafeCorrelationIdChars =
        SearchValues.Create("#+-./0123456789:=ABCDEFGHIJKLMNOPQRSTUVWXYZ_abcdefghijklmnopqrstuvwxyz|~");

    public static string Sanitize(string value)
    {
        var valueLength = Math.Min(value.Length, MaxValueLength);
        var valueSpan = value.AsSpan(0, valueLength);

        var firstUnsafeCharPosition = valueSpan.IndexOfAnyExcept(SafeCorrelationIdChars);
        if (firstUnsafeCharPosition < 0)
        {
            return value.Length > MaxValueLength
                ? valueSpan.ToString()
                : value;
        }

        return string.Create(valueLength, new BenchSanitizeState(valueSpan, firstUnsafeCharPosition), CreateValue);
    }

    private static void CreateValue(Span<char> buffer, BenchSanitizeState state)
    {
        var source = state.Source;
        source.CopyTo(buffer);

        var idx = state.UnsafeCharIndex;
        while (true)
        {
            buffer[idx] = SanitizedChar;
            idx++;

            var nextUnsafeOffset = source.Slice(idx).IndexOfAnyExcept(SafeCorrelationIdChars);
            if (nextUnsafeOffset < 0)
            {
                break;
            }

            idx += nextUnsafeOffset;
        }
    }
}

file static class Sanitizer_SingleCopy_ScalarContains
{
    private const int MaxValueLength = 80;
    private const char SanitizedChar = '*';

    private static readonly SearchValues<char> SafeCorrelationIdChars =
        SearchValues.Create("#+-./0123456789:=ABCDEFGHIJKLMNOPQRSTUVWXYZ_abcdefghijklmnopqrstuvwxyz|~");

    public static string Sanitize(string value)
    {
        var valueLength = Math.Min(value.Length, MaxValueLength);
        var valueSpan = value.AsSpan(0, valueLength);

        var firstUnsafeCharPosition = valueSpan.IndexOfAnyExcept(SafeCorrelationIdChars);
        if (firstUnsafeCharPosition < 0)
        {
            return value.Length > MaxValueLength
                ? valueSpan.ToString()
                : value;
        }

        return string.Create(valueLength, new BenchSanitizeState(valueSpan, firstUnsafeCharPosition), CreateValue);
    }

    private static void CreateValue(Span<char> buffer, BenchSanitizeState state)
    {
        var source = state.Source;
        source.CopyTo(buffer);
        buffer[state.UnsafeCharIndex] = SanitizedChar;

        for (var i = state.UnsafeCharIndex + 1; i < buffer.Length; i++)
        {
            if (!SafeCorrelationIdChars.Contains(source[i]))
            {
                buffer[i] = SanitizedChar;
            }
        }
    }
}

file static class Sanitizer_PrefixCopy_ScalarContains
{
    private const int MaxValueLength = 80;
    private const char SanitizedChar = '*';

    private static readonly SearchValues<char> SafeCorrelationIdChars =
        SearchValues.Create("#+-./0123456789:=ABCDEFGHIJKLMNOPQRSTUVWXYZ_abcdefghijklmnopqrstuvwxyz|~");

    public static string Sanitize(string value)
    {
        var valueLength = Math.Min(value.Length, MaxValueLength);
        var valueSpan = value.AsSpan(0, valueLength);

        var firstUnsafeCharPosition = valueSpan.IndexOfAnyExcept(SafeCorrelationIdChars);
        if (firstUnsafeCharPosition < 0)
        {
            return value.Length > MaxValueLength
                ? valueSpan.ToString()
                : value;
        }

        return string.Create(valueLength, new BenchSanitizeState(valueSpan, firstUnsafeCharPosition), CreateValue);
    }

    private static void CreateValue(Span<char> buffer, BenchSanitizeState state)
    {
        var source = state.Source;
        source.Slice(0, state.UnsafeCharIndex).CopyTo(buffer);
        buffer[state.UnsafeCharIndex] = SanitizedChar;

        for (var i = state.UnsafeCharIndex + 1; i < buffer.Length; i++)
        {
            var c = source[i];
            buffer[i] = SafeCorrelationIdChars.Contains(c)
                ? c
                : SanitizedChar;
        }
    }
}