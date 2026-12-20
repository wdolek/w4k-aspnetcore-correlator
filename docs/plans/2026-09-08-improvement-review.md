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
> Re-reviewed: 2026-12-20 - PRs #84-#94 landed post-4.0.0 (completing P1, P2, and empty-emit fix).
>
> Re-reviewed: 2026-12-20 (later) - PRs #96-#103 merged (`master` at `5854057`), completing **P4**
> (#97), **T1** (#98), **A7** (#99), **A1** (#100), docs fixes (#101), **S5** (#102, docs-only),
> and **P5** (#103, with ADR 0014). **A2**, **A5**, and **T3** closed won't-do. Active sections
> below track only the remaining open items.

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
| S4 | Invalid non-empty header value (e.g., CR/LF) reaching response emission fails as late 500 - opt-in skip only | Security | Medium | S | 4.x (optional - decision needed) |
| P3 | `CorrelationId` equality/hashing is `OrdinalIgnoreCase` instead of `Ordinal` (interim XML doc open on `docs/xml-and-adr-polish`) | API/Perf | Medium | S | 5.0.0 (next major) |
| A4 | `ICorrelationContextAccessor` silently returns `EmptyCorrelationContext` when middleware not used (interim XML doc open on `docs/xml-and-adr-polish`) | API/UX | Medium | S | 5.0.0 (next major) |
| R2 | Remove 12 `[Obsolete]` extension forwarders in `W4k.AspNetCore.Correlator.Extensions*` (per ADR 0010) | Maintenance | Low | S | 5.0.0 (next major) |

---

## Security

Design context (ADR 0004): validation is deliberately opt-in. Trusted-network deployments - the
library's primary audience - get a validation-free hot path; log injection via correlator's own
output is already closed unconditionally by sanitization (ADR 0007).

### S4. Invalid non-empty *value* reaching response emission fails late - optional feature only

**Behavior change if implemented as unconditional skip** (today: 500 at response start; after:
header silently skipped) - so not eligible as a default-path fix under the non-breaking policy.

Empty correlation values are already skipped before emission (fixed in #94). However, if a
non-empty value containing invalid characters (e.g., CR/LF) reaches `AddHeaderIfNotSet`
(`HeaderDictionaryExtensions.cs`) without a validator registered, Kestrel rejects it only when the
response starts - the `OnStarting` callback throwing produces a 500 with no useful diagnostics
(covered by `ResponseEmissionTests` from #98).

**Recommendation:**

- Primary mitigation is already opt-in: register a validator on untrusted boundaries (S1/S2).
- Decision needed: either close as won't-do (since Kestrel rejects CR/LF in HTTP/1.1 request headers
  and `.WithDefaultValidator()` blocks unsafe values at ingress), or add an opt-in emitter setting
  paired with an ADR-0008 amendment.

---

## Performance

### P3. `CorrelationId` equality semantics - next major (`5.0.0`)

`CorrelationId.Equals/GetHashCode` use `OrdinalIgnoreCase`. Header *names* are case-insensitive in
HTTP, but correlation *values* are opaque tokens - treating `"abc"` and `"ABC"` as the same
correlation is surprising, slightly slower, and can cause false deduplication (e.g. grouping log
entries). **Behavior change** - defer to `5.0.0`. *(Interim XML doc clarification open on
`docs/xml-and-adr-polish`.)*

---

## API design

### A4. Accessor masks misconfiguration - next major (`5.0.0`)

`ICorrelationContextAccessor.CorrelationContext` returns `EmptyCorrelationContext.Instance` both
for "no correlation received/generated" and "middleware never used / accessed outside request"
(`CorrelationContextContainer.cs`). A consumer with a DI misconfiguration silently gets empty IDs
everywhere. Changing the returned contract is a **behavior change** - defer to `5.0.0`. *(Interim
XML doc clarification open on `docs/xml-and-adr-polish`.)*

---

## Maintenance & lifecycle

### R2. Remove obsolete API forwarders - next major (`5.0.0`)

Remove the 12 `[Obsolete]` extension forwarders in `W4k.AspNetCore.Correlator.Extensions*` (already
isolated in `DeprecatedApiTests.cs` in #82), per ADR 0010. **Breaking change** - schedule for
`5.0.0`.

*(ADR 0013 title/body `OnInvalid` -> `InvalidValuePolicy` fix open on `docs/xml-and-adr-polish`.)*

---

## Suggested sequencing

1. **Decision (`4.x`):** decide whether to close **S4** as won't-do or keep as an optional feature.
2. **Next major (`5.0.0`, breaking):** **P3** (`Ordinal` equality), **A4** (accessor semantics
   when middleware not used), **R2** (remove 12 `[Obsolete]` forwarders per ADR 0010).

---

## Completed / Closed

### Plan items

| # | Resolution | PR / Release |
|---|------------|--------------|
| S1 | Security guidance in README + `docs/configuration.md` and `.WithDefaultValidator()` one-liner | #76 (3.5.0) |
| S2 | Opt-in `CorrelatorOptions.InvalidValuePolicy` (`KeepEmpty`/`GenerateNew`/`Reject`), `RegeneratedCorrelationContext`, middleware 400 on `Reject`, ADR 0013 | #80 (3.6.0) |
| S3 | Header name validation in `PropagationSettings` and unconditionally for `ReadFrom` in `CorrelatorOptionsValidator` | #81 (3.7.0, tagged at `9a9c523`) |
| S5 | Docs security warning for `ReplaceTraceIdentifier` in `docs/configuration.md` and `README.md` (no optional `SanitizeTraceIdentifier` code knob needed - `.WithDefaultValidator()` covers ingress) | #102 |
| P1 | Cached `OnStarting` emit callback delegate (`_emitCallback`) + 2-field `EmitState` | #93 |
| P2 | `CorrelatedLoggerState` explicit `IReadOnlyList<KeyValuePair<string, object>>` implementation (with BCL rationale comment) + lazily cached `ToString()` | #90 |
| P4 | Overrode synchronous `Send` in `CorrelatorHttpMessageHandler` (+ docs and unit tests) | #97 (4.0.1) |
| P5 | Collapsed 3 nested `async Task` methods in `CorrelatorMiddleware` into 1 (+ unit tests, `AsyncCorrelatorBenchmarks`, ADR 0014) | #103 |
| A1 | Added type-based `WithValidator<T>()` overload, missing `ArgumentNullException.ThrowIfNull(builder)` check, and `maxLength <= 0` guard in `CorrelationValuePatternValidator` | #100 (4.0.1) |
| A2 | **Closed - won't fix:** `CorrelationValuePatternValidator` (A3/#76) already combines length + safe chars, and `WithValidator<T>()` (#100) makes custom validators trivial | - |
| A3 | `CorrelationValuePatternValidator` (allowlist-based, length-bounded) | #76 (3.5.0) |
| A5 | **Closed - won't fix:** `IConfiguration` POCO mapping is generic ASP.NET Core plumbing; rationale already documented in ADR 0012 | - |
| A6 | Removed unused `Microsoft.Extensions.Options.DataAnnotations` reference | #83 (4.0.0, with R1) |
| A7 | Added internal `PropagationSettings.IsEnabled`, clarified `default(PropagationSettings)` XML docs and ADR 0005 | #99 (4.0.1) |
| U1 | Fixed uncompilable `docs/configuration.md` configuration sample | #73 |
| U4 | Added CORS `WithExposedHeaders` guidance to `docs/configuration.md` | #74 |
| U5 | Dropped `PackageIconUrl`, fixed XML doc typo, corrected `Request-Id` claim, added `CHANGELOG.md` | #75 |
| T1 | Sync `HttpClient.Send` integration test, `Emit` first-wins unit/integration tests, Kestrel CRLF 500 test, fire-and-forget `AsyncLocal` test + ADR 0002 reconciliation | #98 (4.0.1) |
| T2 | **Closed - won't fix:** superseded by R1 (CI tests `net10.0` and `net11.0`) | - |
| T3 | **Closed - won't fix:** full snippet-sync harness over-engineered for a small stable API; drifted `docs/registration.md` samples and `ReadFrom` type fixed directly in #101 | - |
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
| #96 | Cleaned up completed plans in improvement review |
| #101 | Fixed invalid registration samples in `docs/registration.md` and `CorrelatorOptions.ReadFrom` type (`List<string>`) in `docs/configuration.md` |

*(Other notable landed housekeeping: docs/test modernization #70-#72, CI/pack workflow fixes #77-#79, public API analyzer modernization + `DeprecatedApiTests.cs` isolation #82.)*
