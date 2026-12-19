using System;
using System.Buffers;

namespace W4k.AspNetCore.Correlator.Logging;

internal static class CorrelationIdValueSanitizer
{
    internal const int MaxValueLength = 80;
    internal const char SanitizedChar = '*';

    private const string SafeCorrelationIdCharsString = "#+-./0123456789:=ABCDEFGHIJKLMNOPQRSTUVWXYZ_abcdefghijklmnopqrstuvwxyz|~";

    internal static readonly SearchValues<char> SafeCorrelationIdChars =
        SearchValues.Create(SafeCorrelationIdCharsString);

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

        return string.Create(valueLength, new SanitizeState(valueSpan, firstUnsafeCharPosition), CreateValue);
    }

    private static void CreateValue(Span<char> buffer, SanitizeState state)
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

    private readonly ref struct SanitizeState
    {
        public SanitizeState(ReadOnlySpan<char> source, int unsafeCharIndex)
        {
            UnsafeCharIndex = unsafeCharIndex;
            Source = source;
        }

        public int UnsafeCharIndex { get; }
        public ReadOnlySpan<char> Source { get; }
    }
}
