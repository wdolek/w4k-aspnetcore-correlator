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

- Minimize per-request heap allocations, continuation hops, and `ExecutionContext` churn on real
  asynchronous ASP.NET Core requests.
- Preserve exact execution order, logging order, scope disposal order (`loggingScope` before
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
- Track real async-path allocations and latency with `AsyncCorrelatorBenchmarks` (using
  `AsyncDummyMiddleware` with `await Task.Yield()`), since synchronous-only benchmarks do not
  exercise async state machine boxing.

### Consequences

- **Positive:** on 64-bit .NET 10 / .NET 11 (Release builds), eliminates 1
  `AsyncStateMachineBox<TStateMachine>` (~136 B, net **~128 B** after the +8 B hoisted
  `IDisposable?` field) on default async requests and 2 boxes (~280 B gross, net **~272 B**) when
  `LoggingScope` is enabled.
- **Positive:** eliminates 1-2 continuation hops and 1-2 `ExecutionContext` capture/restore cycles
  on async resume, as well as 1-2 `AsyncMethodBuilderCore.Start` `ExecutionContext` save/restore
  wrappers on the synchronous fast path.
- **Positive:** explicit architectural invariant prevents future refactors from silently
  reintroducing nested async allocations.
- **Negative:** `Invoke(HttpContext)` is slightly longer in a single method body.
- **Negative:** `using var loggingScope` hoists an 8-byte `IDisposable?` field into the remaining
  state machine even when `LoggingScope` is disabled (when `null`, the `finally` null-check skips
  interface dispatch).
- **Negative:** one `async` state machine remains irreducible whenever `_next.Invoke(httpContext)`
  suspends asynchronously, because `loggingScope?.Dispose()`, `correlationScope.Dispose()`, and
  `_logger.CorrelatedRequestEnd()` must execute after `_next` completes.

## Pros and Cons of the Options

### Keep nested `async Task` helper methods

Slightly shorter individual methods, but silently allocates 1-2 extra `AsyncStateMachineBox<T>`
instances and adds continuation / `ExecutionContext` overhead on every real asynchronous request.

### Collapse into a single `async Task Invoke(HttpContext)`

Minimal code (shorter overall), zero behavior change, and achieves the lowest possible allocation
count on asynchronous requests without complicating control flow.

### Manual `IsCompletedSuccessfully` fast path

Could skip `AsyncMethodBuilderCore.Start` when `_next` completes synchronously, at the cost of
duplicating cleanup/logging logic across sync and async paths — and still allocates the single
continuation box whenever `_next` suspends asynchronously. Rejected as unnecessary complexity for
real-world I/O-bound pipelines.
