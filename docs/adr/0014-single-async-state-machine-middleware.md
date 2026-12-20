# 14. Keep `CorrelatorMiddleware` as a single async state machine

- Status: Accepted
- Date: 2026-12-20
- Tags: `middleware`, `performance`, `async`
- Amends: [ADR 0003](0003-single-middleware-pipeline.md)

## Context and Problem Statement

`CorrelatorMiddleware` runs on every HTTP request and wraps the rest of the pipeline inside a
correlation scope (`ICorrelationScopeFactory.CreateScope`) and an optional logging scope
(`ILogger.BeginScope`), emitting start/end debug log messages around `_next.Invoke(httpContext)`.

Historically, the middleware split this logic across three nested `async Task` methods for
readability:

1. `Invoke(HttpContext)` (creates/disposes `correlationScope`, logs begin/end)
2. `Invoke(HttpContext, CorrelationContext)` (reject check, `OnStarting` emit, `TraceIdentifier` replacement)
3. `InvokeWithLoggingScope(...)` (opens/disposes logging scope when enabled)

In synchronous test/benchmark pipelines (such as `DummyMiddleware`, which completes synchronously),
`await` never suspends and the compiler-generated state machines remain on the stack in Release
builds, hiding this cost. In real ASP.NET Core applications, however, downstream endpoints almost
always perform asynchronous I/O and yield an incomplete `Task`. Whenever `_next.Invoke(httpContext)`
suspends asynchronously, the .NET runtime heap-allocates an `AsyncStateMachineBox<TStateMachine>`
(state machine + `Task`) and chains a continuation — **once for every active `async Task` frame on
the stack**.

## Decision Drivers

- Minimize per-request heap allocations, synchronous continuation chaining, and `ExecutionContext`
  churn on real asynchronous ASP.NET Core requests.
- Preserve execution order, logging order, scope disposal order (`loggingScope` before
  `correlationScope`, `CorrelatedRequestEnd` after both), exception propagation, and synchronous
  `InvalidValuePolicy.Reject` (HTTP 400) behavior.
- Record this invariant explicitly so future readability refactors do not reintroduce nested
  `async Task` helper methods on the middleware hot path.

## Considered Options

- Keep nested `async Task` helper methods
- Collapse `CorrelatorMiddleware` into a single `async Task Invoke(HttpContext)` state machine
- Manual `task.IsCompletedSuccessfully` fast path with a separate async continuation helper

## Decision Outcome

Chosen option: "Collapse `CorrelatorMiddleware` into a single `async Task Invoke(HttpContext)` state machine".

- Keep `CorrelatorMiddleware.Invoke(HttpContext)` as a single `async Task` method with one
  `await _next.Invoke(httpContext)` suspension point.
- Declare `using var loggingScope = ... ? _logger.BeginScope(...) : null;` directly inside
  `using (var correlationScope = _scopeFactory.CreateScope(httpContext))` so disposal order is
  guaranteed without introducing a nested `async` method.
- **Maintainer invariant:** do not extract `async Task` helper methods on the request path inside
  `CorrelatorMiddleware`. Synchronous helper methods that do not `await` are fine.
- Track real async-path allocations with `AsyncCorrelatorBenchmarks` (using
  `AsyncDummyMiddleware` with `await Task.Yield()`), since synchronous-only benchmarks do not
  exercise async state machine boxing.

### Measured impact (`AsyncCorrelatorBenchmarks`, BenchmarkDotNet `[MemoryDiagnoser]`)

Measured on Windows 11, AMD Ryzen 9 9900X, .NET SDK 11.0.101 (A/B comparing `master`
`CorrelatorMiddleware.cs` vs this branch with identical benchmark harness):

| Scenario | Runtime | Mean (before → after) | Allocated (before → after) | Δ Allocated |
|---|---|---|---|---|
| Default | .NET 10.0 | 3.885 μs → 3.828 μs (−1.5%) | 9.86 KB → 9.75 KB | **−0.11 KB** |
| Configured (`LoggingScope` + `Emit` + `ReplaceTraceIdentifier`) | .NET 10.0 | 4.258 μs → 4.048 μs (−4.9%) | 10.66 KB → 10.41 KB | **−0.25 KB** |
| Default | .NET 11.0 | 3.669 μs → 3.568 μs (−2.8%) | 11.20 KB → 11.09 KB | **−0.11 KB** |
| Configured (`LoggingScope` + `Emit` + `ReplaceTraceIdentifier`) | .NET 11.0 | 3.939 μs → 3.846 μs (−2.4%) | 11.99 KB → 11.75 KB | **−0.24 KB** |

*(Note: `Task.Yield()` guarantees suspension for deterministic allocation deltas; ThreadPool
scheduling adds variance to absolute latency numbers.)*

### Consequences

- **Positive:** on 64-bit .NET 10 / .NET 11 with default compiler-generated state machines,
  eliminates 1 `AsyncStateMachineBox<TStateMachine>` (theoretical layout: ~136 B, net **~128 B**
  after the +8 B hoisted `IDisposable?` field) on default async requests and 2 boxes
  (~136 B + ~152 B = ~288 B gross, net **~280 B**) when `LoggingScope` is enabled — consistent
  with the measured −0.11 KB and −0.24 to −0.25 KB reductions above.
- **Positive:** removes 1-2 synchronous chained `Task` completion / `MoveNext` invocations (not
  extra ThreadPool queue hops) and 1-2 `ExecutionContext` field reads/restores on async resume
  (in .NET 6+, `ExecutionContext` is immutable, so capture is a field read and restore skips
  swapping when unchanged).
- **Positive:** removes 1-2 `AsyncMethodBuilderCore.Start` wrappers on entry for both synchronous
  and asynchronous paths (each wraps `MoveNext()` in a `try/finally` with 2 field reads and 2
  pointer comparisons, calling `RestoreChangedContextToThread` only on mismatch).
- **Positive:** explicit architectural invariant prevents future refactors from silently
  reintroducing nested async allocations.
- **Negative:** `Invoke(HttpContext)` is slightly longer in a single method body.
- **Negative:** `using var loggingScope` hoists an 8-byte `IDisposable?` field into the remaining
  state machine even when `LoggingScope` is disabled and nests an inner `try/finally` around
  `await _next.Invoke(httpContext)` (when `null`, the `finally` null-check skips interface
  dispatch).
- **Negative:** removes intermediate `AsyncMethodBuilderCore.Start` isolation boundaries between
  `BeginScope`/`_next` and `correlationScope.Dispose()`/`_logger.CorrelatedRequestEnd()`. If a
  non-`async` `_next` delegate or a buggy custom `ILogger.BeginScope` mutates an `AsyncLocal` or
  `SynchronizationContext.Current` without restoring it, that mutation is visible during scope
  disposal and `CorrelatedRequestEnd()` (it is still reverted when `Invoke` exits to its caller).
  Exception stack traces also contain 1-2 fewer `TaskAwaiter` frames. Well-behaved `ILogger` scope
  providers and `async` downstream middlewares are unaffected.
- **Negative:** one `async` state machine remains irreducible whenever `_next.Invoke(httpContext)`
  suspends asynchronously, because `loggingScope?.Dispose()`, `correlationScope.Dispose()`, and
  `_logger.CorrelatedRequestEnd()` must execute after `_next` completes.
- **Caveat (.NET 11):** the `AsyncStateMachineBox<TStateMachine>` layout analysis applies to
  default compiler-generated state machines, not opt-in .NET 11 `runtime-async` lowering.

## Pros and Cons of the Options

### Keep nested `async Task` helper methods

Slightly shorter individual methods, but silently allocates 1-2 extra `AsyncStateMachineBox<T>`
instances and adds synchronous continuation chaining and `AsyncMethodBuilderCore.Start` overhead
on every real asynchronous request.

### Collapse into a single `async Task Invoke(HttpContext)`

Minimal code (shorter overall), identical behavior for `async` downstream middleware and
well-behaved `ILogger` scope providers, and achieves the lowest possible allocation count on
asynchronous requests without complicating control flow.

### Manual `IsCompletedSuccessfully` fast path

Could skip `AsyncMethodBuilderCore.Start` when `_next` completes synchronously, at the cost of
duplicating cleanup/logging logic across sync and async paths — and still allocates the single
continuation box whenever `_next` suspends asynchronously. Making `Invoke` non-`async` would also
lose its `AsyncMethodBuilderCore.Start` guard against leaked `AsyncLocal`/`SynchronizationContext`
mutations on the synchronous path. Rejected as unnecessary complexity for real-world I/O-bound
pipelines.
