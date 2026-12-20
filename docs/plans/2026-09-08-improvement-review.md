# Improvement review - 2026-09-08

Review of `W4k.AspNetCore.Correlator` (originally reviewed at v3.4.0) focused on security,
performance, API design and usability. Findings reference the [ADRs](../adr/README.md) where
relevant and include concrete code locations.

> Revised: 2026-09-09 - security items reclassified per non-breaking policy, TFM/CI finding closed,
> U1/U4/U5 status recorded.
>
> Re-reviewed: 2026-09-13 - U1/U4/U5 merged (#73/#74/#75), S1 merged (#76, 3.5.0).
>
> Re-reviewed: 2026-10-05 - S2 merged (#80, 3.6.0) and S3 merged (#81, 3.7.0).
>
> Re-reviewed: 2026-11-11 - R1 executed in 4.0.0: net8.0/net9.0 dropped, net11.0 added
> (`net10.0;net11.0`), framework-reference-only deps, A6 resolved.
>
> Re-reviewed: 2026-12-20 - PRs #84-#94 landed on `master` (`feaeef1`, post-4.0.0), completing
> **P1** (#93) and **P2** (#90) plus additional hot-path optimizations and an empty-emit bug fix
> (#94). Completed/closed items have been compacted into [Completed / Closed](#completed--closed);
> active sections below track open items only.

Guiding constraints (deliberate design decisions - not defects):

- **High-availability APIs:** no unconditional per-request cost may be added. Validation is opt-in
  by design; trusted-network (intranet) deployments pay nothing for validation they don't need.
- **Minimal dependency footprint:** no `Microsoft.Extensions.Hosting` dependency; options
  validation is lazy (`Validate(...)` only, no `ValidateOnStart`).
- **Non-breaking policy (2026-09-09):** fixes must not change the library's default behavior.
  Anything that would change behavior ships as an **opt-in feature** (new option, new registration,
  new component) with the current behavior as default - or is deferred to the next major version.
- **Runtime lifecycle:** net8.0/net9.0 reached end of support 2026-11-10 and were dropped in
  4.0.0 (see R1); the library multi-targets the two newest .NET waves.

## Summary

| # | Finding | Area | Priority | Effort | Target |
|---|---------|------|----------|--------|--------|
| P4 | `CorrelatorHttpMessageHandler` overrides only `SendAsync` - sync `HttpClient.Send` silently skips forwarding | API/Correctness | High | S | 4.x |
| T1 | Coverage gaps: sync `HttpClient.Send` forwarding (drives P4), `Emit` first-wins, CRLF reaching emitter, fire-and-forget `AsyncLocal` behavior | Testing | High | S | 4.x |
| P5 | Collapse 3 nested `async Task` state machines in `CorrelatorMiddleware` into 1 (+ async middleware benchmark) | Performance | Medium | S | 4.x |
| S5 | `ReplaceTraceIdentifier` injects unsanitized value into platform trace logs - docs-first; sanitize only as opt-in | Security | Medium | S | 4.x |
| S4 | Invalid non-empty header value (e.g., CR/LF) reaching response emission fails as late 500 - opt-in skip only | Security | Medium | S | 4.x (optional) |
| A7 | `default(PropagationSettings)` fallback trap (`HeaderName ?? HttpHeaders.CorrelationId`) | API | Medium | S | 4.x |
| A1 | Missing type-based `WithValidator<T>()` overload (+ minor validation guard polish) | API | Low | S | 4.x |
| A2 | Single-validator limit - no built-in composite validator (`CompositeCorrelationValidator` / `WithValidators(...)`) | API | Low | M | 4.x |
| A5 | Options not bindable from `IConfiguration` - document consumer-side POCO mapping pattern (per ADR 0012) | Usability | Low | M | 4.x |
| T3 | Docs sample compilation guard in CI to prevent sample drift | Testing/CI | Low | S | 4.x |
| P3 | `CorrelationId` equality/hashing is `OrdinalIgnoreCase` instead of `Ordinal` (document current semantics in 4.x) | API/Perf | Medium | S | 5.0.0 (next major) |
| A4 | `ICorrelationContextAccessor` silently returns `EmptyCorrelationContext` when middleware not used (document fallback in 4.x) | API/UX | Medium | S | 5.0.0 (next major) |
| R2 | Remove 12 `[Obsolete]` extension forwarders in `W4k.AspNetCore.Correlator.Extensions*` (per ADR 0010) | Maintenance | Low | S | 5.0.0 (next major) |

---

## Security

Design context (ADR 0004): validation is deliberately opt-in. Trusted-network deployments - the
library's primary audience - get a validation-free hot path; log injection via correlator's own
output is already closed unconditionally by sanitization (ADR 0007).

**Policy (2026-09-09):** skip anything that changes default behavior; implement as opt-in feature
where valuable. Each item below states its breaking-change classification.

### S4. Invalid non-empty *value* reaching response emission fails late - optional feature only

**Behavior change if implemented as unconditional skip** (today: 500 at response start; after:
header silently skipped) - so not eligible as a default-path fix under the non-breaking policy.

Empty correlation values are already skipped before emission (fixed in #94). However, for
non-empty values containing invalid characters (e.g., CR/LF), `AddHeaderIfNotSet`
(`HeaderDictionaryExtensions.cs`) `TryAdd`s the value and Kestrel rejects it only when the response
actually starts - the `OnStarting` callback throwing produces a 500 with no useful diagnostics.

**Recommendation:**

- Primary mitigation is already opt-in: register a validator on untrusted boundaries (S1/S2).
- Optional feature (needs decision): skip response emission for values containing control
  characters - either unconditionally (arguably a bug fix of an attacker-triggered crash path,
  but technically a behavior change) or as an opt-in emitter setting. If implemented, pair with a
  test documenting the new behavior and an ADR-0008 amendment.

### S5. `ReplaceTraceIdentifier` + unsanitized value - docs-first, sanitize only as opt-in

**Behavior change if sanitized unconditionally** (the assigned `TraceIdentifier` would differ
from the raw correlation value) - so docs-first.

`CorrelatorMiddleware.Invoke` assigns the raw correlation value to `TraceIdentifier`, which then
appears in ASP.NET's own request logs / W3C logs / `Activity` diagnostics - outside the reach of
`CorrelationIdValueSanitizer` (which protects only correlator's log messages, ADR 0007).

**Recommendation:**

- Docs (non-breaking): document explicitly in `docs/configuration.md`'s `Replace Trace Identifier`
  section (and cross-reference README) that `ReplaceTraceIdentifier` should be combined with a
  validator when the API is reachable by untrusted parties.
- Optional feature (needs decision + ADR-0003 amendment): `options.SanitizeTraceIdentifier`
  (default `false`), sanitizing before assignment - cost only for opted-in requests with unsafe
  values, same fast-path profile as the existing sanitizer.

---

## Performance

Context: hot path is lean after PRs #84-#93 (source-generated `[LoggerMessage]`, cached
`OnStarting` emit callback, single-copy `SearchValues<char>` sanitizer with fast path, `IsEnabled`
guards, struct `CorrelationScope`, `CorrelatedLoggerState` explicit `IReadOnlyList` + cached
`ToString`). Validate any further changes against `benchmarks/` before/after.

### P3. `CorrelationId` equality semantics - next major

`CorrelationId.Equals/GetHashCode` use `OrdinalIgnoreCase`. Header *names* are case-insensitive in
HTTP, but correlation *values* are opaque tokens - treating `"abc"` and `"ABC"` as the same
correlation is surprising, slightly slower, and can cause false deduplication (e.g. grouping log
entries). **Behavior change** - defer to the next major version (`5.0.0`); document the current
semantics in XML docs meanwhile (**non-breaking**).

### P5. Collapse nested `async Task` state machines in `CorrelatorMiddleware`

`CorrelatorMiddleware.cs` currently chains three nested `async Task` methods
(`Invoke(HttpContext)` -> `Invoke(HttpContext, CorrelationContext)` -> `InvokeWithLoggingScope`).
Collapsing them into a single `async` method avoids 1-2 boxed state machines and extra
continuations per truly asynchronous request.

Add an async middleware benchmark variant alongside `DummyMiddleware` (which completes
synchronously) so the improvement is measurable. **Non-breaking.**

---

## API design

### P4. `CorrelatorHttpMessageHandler` ignores synchronous `HttpClient.Send`

The handler overrides only `SendAsync` (`CorrelatorHttpMessageHandler.cs`). Since .NET 5,
`HttpClient.Send`/sync paths call `HttpMessageHandler.Send`, which the base `DelegatingHandler`
forwards without correlation headers. Consumers using sync APIs (or libraries doing so internally)
silently lose correlation forwarding - for a correlation library this is a correctness bug, not
just an optimization miss. **Non-breaking** (fixes a silent no-op path).

**Recommendation:** override `protected override HttpResponseMessage Send(HttpRequestMessage,
CancellationToken)` with the same forwarding logic and test both paths. High value, trivial fix, no
API change.

### A1. Missing `WithValidator<T>()` overload (+ minor validation guard polish)

Factory and emitter have type-based registration (`WithCorrelationContextFactory<T>` /
`WithCorrelationEmitter<T>`), validator only instance-based (`WithValidator<T>(T validator)`,
`CorrelatorBuilderExtensions.cs`). Add `WithValidator<T>() where T : class, ICorrelationValidator`
for consistency. **Non-breaking** (new overload).

Related minor guard polish (non-breaking):

- `CorrelatorBuilderExtensions.WithValidator<T>(this ICorrelatorBuilder builder, T validator)` is
  missing `ArgumentNullException.ThrowIfNull(builder)` (its XML doc promises it, but it currently
  throws `NullReferenceException`).
- `CorrelationValuePatternValidator(int maxLength)` silently accepts `<= 0`.

### A2. Single-validator limit without built-in composite

ADR 0009 acknowledges consumers must hand-roll composite validation. Common ask will be
"length + charset". Provide a built-in composite:

```csharp
builder.WithValidators(new CorrelationValueLengthValidator(64), new CorrelationValuePatternValidator());
```

or at minimum a public `CompositeCorrelationValidator` they can assemble themselves. All opt-in;
unchanged default path. **Non-breaking.**

### A4. Accessor masks misconfiguration - next major

`ICorrelationContextAccessor.CorrelationContext` returns `EmptyCorrelationContext.Instance` both
for "no correlation received/generated" and "middleware never used / accessed outside request"
(`CorrelationContextContainer.cs`). A consumer with a DI misconfiguration silently gets empty IDs
everywhere. Changing the returned contract is a **behavior change** - defer to `5.0.0`. In the
meantime: document the fallback in `ICorrelationContextAccessor` XML docs (**non-breaking**).

### A5. Options not bindable from `IConfiguration`

`CorrelatorOptions` mixes a delegate (`Factory`), readonly-struct settings and a get-only
`List<string>` (`CorrelatorOptions.cs`) - only `ReadFrom` is partially binder-friendly. Full
binding support would add a parsing/binding subsystem the library deliberately avoids (ADR 0012).

**Recommendation:** document a consumer-side pattern (bind a POCO, map to `CorrelatorOptions` in
the configure delegate). Keep `Factory` code-only by design.

### A7. `default(PropagationSettings)` trap

`HeaderName`'s null-fallback makes `default(PropagationSettings)` behave as
`PropagateAs("X-Correlation-Id")` rather than `NoPropagation` (`PropagationSettings.cs`) -
`Settings` defaults to 0 (`NoPropagation`) but `HeaderName` "recovers", so the enum check saves it
today. Still, the `HeaderName ?? HttpHeaders.CorrelationId` fallback is a footgun for future
maintainers (it exists only because of the `default` struct case). Consider an internal
`IsDefault` check or documenting it (ADR 0005 already flags it). **Non-breaking** (internal/doc).

---

## Testing & CI

### T1. Coverage gaps for current behavior (drive P4 fix)

Unit tests for `Emit` + empty/invalid correlation values already landed in #94. Remaining missing
integration/unit tests:

- synchronous `HttpClient.Send` correlation forwarding (would currently **fail** - see P4),
- `Emit` when app pre-sets the correlation response header (first-wins semantics, ADR 0008),
- correlation value with CRLF reaching emitter without validator (documents current 500 behavior;
  see S4),
- fire-and-forget task accessing `ICorrelationContextAccessor` after scope disposal.
  **Note:** `CorrelationContextContainer` uses a direct `AsyncLocal<CorrelationContext?>` without
  a mutable holder box, so forked child tasks retain the original immutable `CorrelationContext`
  after `Dispose()` rather than seeing `EmptyCorrelationContext`. Add a test covering this actual
  behavior and reconcile ADR 0002's wording with runtime semantics.

### T3. Docs sample compilation

The broken configuration sample (U1) recurring suggests a small "docs snippets" test project
referenced from `docs/` samples, compiled in CI (docs paths currently ignored in CI, which is why
U1 went unnoticed). A tiny console project with the documented snippets as source would prevent
drift. Still relevant after U1 - guards future docs regressions.

---

## Maintenance & lifecycle

### R2. Remove obsolete API forwarders - next major (`5.0.0`)

Remove the 12 `[Obsolete]` extension forwarders in `W4k.AspNetCore.Correlator.Extensions*` (already
isolated in `DeprecatedApiTests.cs` in #82), per ADR 0010. **Breaking change** - schedule for
`5.0.0`.

*(Minor doc polish noted: ADR 0013's title still references `OnInvalid` instead of
`InvalidValuePolicy`.)*

---

## Suggested sequencing

1. **Quick wins (`4.x`, non-breaking):** P4 (sync `Send` override) + T1 (remaining coverage + ADR
   0002 fire-and-forget reconciliation); A1 (`WithValidator<T>()` + minor null/`maxLength` guard
   polish); docs-only parts of S5, P3, and A4.
2. **Performance (`4.x`, non-breaking):** P5 (collapse nested `async` state machines in
   `CorrelatorMiddleware` + async middleware benchmark).
3. **Opt-in features & usability (`4.x`, non-breaking):** A2 (composite validator); A5
   (`IConfiguration` POCO binding docs); A7 (`default(PropagationSettings)` guard/docs); T3 (docs
   snippet compilation guard in CI).
4. **Opt-in hardening (needs ADR amendment first):** S4 (emitter control-char skip, amends ADR
   0008); S5 optional `SanitizeTraceIdentifier` (amends ADR 0003).
5. **Next major (`5.0.0`, breaking):** P3 (`Ordinal` equality), A4 (accessor semantics when
   middleware not used), R2 (remove 12 `[Obsolete]` forwarders per ADR 0010).

---

## Completed / Closed

### Original plan items

| # | Resolution | PR / Release |
|---|------------|--------------|
| S1 | Security guidance in README + `docs/configuration.md` and `.WithDefaultValidator()` one-liner | #76 (3.5.0) |
| S2 | Opt-in `CorrelatorOptions.InvalidValuePolicy` (`KeepEmpty`/`GenerateNew`/`Reject`), `RegeneratedCorrelationContext`, middleware 400 on `Reject`, ADR 0013 | #80 (3.6.0) |
| S3 | Header name validation in `PropagationSettings` and unconditionally for `ReadFrom` in `CorrelatorOptionsValidator` | #81 (3.7.0, tagged at `9a9c523`) |
| P1 | Cached `OnStarting` emit callback delegate (`_emitCallback`) + 2-field `EmitState` | #93 (`master`) |
| P2 | `CorrelatedLoggerState` explicit `IReadOnlyList<KeyValuePair<string, object>>` implementation (with BCL rationale comment) + lazily cached `ToString()` | #90 (`master`) |
| A3 | `CorrelationValuePatternValidator` (allowlist-based, length-bounded) | #76 (3.5.0) |
| A6 | Removed unused `Microsoft.Extensions.Options.DataAnnotations` reference | #83 (4.0.0, with R1) |
| U1 | Fixed uncompilable `docs/configuration.md` configuration sample | #73 |
| U4 | Added CORS `WithExposedHeaders` guidance to `docs/configuration.md` | #74 |
| U5 | Dropped `PackageIconUrl`, fixed XML doc typo, corrected `Request-Id` claim, added `CHANGELOG.md` | #75 |
| T2 | Closed won't-fix - superseded by R1 (CI tests `net10.0` and `net11.0`) | - |
| R1 | Dropped `net8.0`/`net9.0`, added `net11.0` (`net10.0;net11.0`), framework-reference-only deps, collapsed dual sanitizer | #83 (4.0.0) |

### Additional post-4.0.0 PRs (beyond original plan items)

| PR | Summary |
|----|---------|
| #84 | Snapshot `ReadFrom` headers (`ToArray()`) and drop redundant `requestHeaders.Count == 0` check in `CorrelationContextFactory` |
| #85 | Share single `internal static readonly SearchValues<char> SafeCorrelationIdChars` across sanitizer and pattern validator |
| #86 | Defer `HttpRequestMessage.Headers` access in `CorrelatorHttpMessageHandler` until after `NoPropagation`/`IsEmpty` checks |
| #87 | Return `CorrelationId.Empty` singleton for `""` as well as `null` in `CorrelationId.FromString` |
| #88 | Convert `CorrelationScope` to `internal readonly struct` storing `CorrelationContext` directly; remove unused `ICorrelationScope` |
| #89 | Migrate `LoggerExtensions.*.cs` to source-generated `[LoggerMessage]` partial methods |
| #91 | Single `CopyTo` + scalar `SafeCorrelationIdChars.Contains(source[i])` in `CorrelationIdValueSanitizer.CreateValue` + fixed `LogValueSanitizerBenchmarks` |
| #92 | Guard `httpContext.TraceIdentifier` read behind `_logger.IsEnabled(LogLevel.Information)` (with `SkipEnabledCheck = true`) |
| #94 | Bug fix: skip emitting response header when `CorrelationId.IsEmpty` in `CorrelationEmitter` + `string.IsNullOrEmpty(value)` guard in `HeaderDictionaryExtensions.AddHeaderIfNotSet` (ADR 0008) |

*(Other notable landed housekeeping: docs/test modernization #70-#72, CI/pack workflow fixes #77-#79, public API analyzer modernization + `DeprecatedApiTests.cs` isolation #82.)*
