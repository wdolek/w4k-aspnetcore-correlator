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
