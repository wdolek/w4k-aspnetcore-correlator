using System;
using W4k.AspNetCore.Correlator.Http;

namespace W4k.AspNetCore.Correlator.Options;

/// <summary>
/// Header propagation settings.
/// </summary>
/// <remarks>
/// <para>
/// Prefer <see cref="NoPropagation"/>, <see cref="PropagateAs"/>, or <see cref="KeepIncomingHeaderName"/>
/// over <c>default(PropagationSettings)</c>.
/// </para>
/// <para>
/// While <c>default(PropagationSettings)</c> has <see cref="Settings"/> set to
/// <see cref="HeaderPropagation.NoPropagation"/> and does not propagate headers, its
/// <see cref="HeaderName"/> falls back to <see cref="HttpHeaders.CorrelationId"/> (whereas
/// <see cref="NoPropagation"/> uses <see cref="string.Empty"/>), so it does not compare equal to
/// <see cref="NoPropagation"/>.
/// </para>
/// </remarks>
public readonly struct PropagationSettings : IEquatable<PropagationSettings>
{
    /// <summary>
    /// Don't propagate header.
    /// </summary>
    public static readonly PropagationSettings NoPropagation = new(HeaderPropagation.NoPropagation, string.Empty);

    /// <summary>
    /// Internal header name.
    /// </summary>
    private readonly string _headerName;

    /// <summary>
    /// Initializes a new instance of the <see cref="PropagationSettings"/> struct.
    /// </summary>
    /// <param name="propagation">Header propagation.</param>
    /// <param name="headerName">Header name.</param>
    private PropagationSettings(HeaderPropagation propagation, string headerName)
    {
        Settings = propagation;
        _headerName = headerName;
    }

    /// <summary>
    /// Gets header propagation.
    /// </summary>
    public HeaderPropagation Settings { get; }

    /// <summary>
    /// Gets custom header name (not set for all header propagation types).
    /// </summary>
    /// <remarks>
    /// Defaults to <see cref="HttpHeaders.CorrelationId"/> when the struct is instantiated via
    /// <c>default</c> (even though <see cref="Settings"/> is <see cref="HeaderPropagation.NoPropagation"/>).
    /// Always check <see cref="Settings"/> before reading this property.
    /// </remarks>
    public string HeaderName => _headerName ?? HttpHeaders.CorrelationId;

    /// <summary>
    /// Gets a value indicating whether header propagation is enabled.
    /// </summary>
    internal bool IsEnabled => Settings != HeaderPropagation.NoPropagation;

    /// <summary>
    /// Performs equal comparison between two values.
    /// </summary>
    /// <param name="left">Left value.</param>
    /// <param name="right">Right value.</param>
    /// <returns>
    /// Returns <c>true</c> if both values are equal, <c>false</c> otherwise.
    /// </returns>
    public static bool operator ==(PropagationSettings left, PropagationSettings right) =>
        left.Equals(right);

    /// <summary>
    /// Performs equal comparison between two values.
    /// </summary>
    /// <param name="left">Left value.</param>
    /// <param name="right">Right value.</param>
    /// <returns>
    /// Returns <c>true</c> if values differ, <c>false</c> otherwise.
    /// </returns>
    public static bool operator !=(PropagationSettings left, PropagationSettings right) =>
        !left.Equals(right);

    /// <summary>
    /// Creates settings to propagate header with provided name.
    /// </summary>
    /// <param name="headerName">Custom header name.</param>
    /// <returns>
    /// Propagation settings with custom header name.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="headerName"/> is <c>null</c>.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="headerName"/> is empty or is not a valid HTTP header name.</exception>
    public static PropagationSettings PropagateAs(string headerName)
    {
        ArgumentException.ThrowIfNullOrEmpty(headerName);

        if (!HeaderNameValidator.IsValidHeaderName(headerName))
        {
            throw new ArgumentException($"Invalid HTTP header name: '{headerName}'", nameof(headerName));
        }

        return new PropagationSettings(HeaderPropagation.UsePredefinedHeaderName, headerName);
    }

    /// <summary>
    /// Propagate header with original name.
    /// </summary>
    /// <param name="defaultHeaderName">Default header name in case correlation ID has been generated (and not received).</param>
    /// <returns>
    /// Propagation settings for keeping incoming header, or using <paramref name="defaultHeaderName"/> if generated.
    /// </returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="defaultHeaderName"/> is not a valid HTTP header name (when provided).</exception>
    public static PropagationSettings KeepIncomingHeaderName(string? defaultHeaderName = null)
    {
        if (!string.IsNullOrEmpty(defaultHeaderName) && !HeaderNameValidator.IsValidHeaderName(defaultHeaderName))
        {
            throw new ArgumentException($"Invalid HTTP header name: '{defaultHeaderName}'", nameof(defaultHeaderName));
        }

        defaultHeaderName = string.IsNullOrEmpty(defaultHeaderName)
            ? HttpHeaders.CorrelationId
            : defaultHeaderName;

        return new PropagationSettings(HeaderPropagation.KeepIncomingHeaderName, defaultHeaderName);
    }

    /// <inheritdoc />
    public override bool Equals(object? obj) =>
        obj is PropagationSettings other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var hashCode = new HashCode();
        hashCode.Add(Settings);
        hashCode.Add(HeaderName, StringComparer.OrdinalIgnoreCase);

        return hashCode.ToHashCode();
    }

    /// <inheritdoc />
    public bool Equals(PropagationSettings other) =>
        Settings == other.Settings
        && string.Equals(HeaderName, other.HeaderName, StringComparison.OrdinalIgnoreCase);
}