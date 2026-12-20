namespace W4k.AspNetCore.Correlator.Context;

/// <summary>
/// Correlation context accessor.
/// </summary>
public interface ICorrelationContextAccessor
{
    /// <summary>
    /// Gets current correlation context.
    /// </summary>
    /// <remarks>
    /// Returns <see cref="Types.EmptyCorrelationContext.Instance"/> both when no correlation ID was
    /// received or generated for the current request and when accessed outside a request pipeline
    /// (or when <c>UseCorrelator()</c> has not been registered).
    /// </remarks>
    CorrelationContext CorrelationContext { get; }
}