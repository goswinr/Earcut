# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.0.0/).

The first three digits of the version number correspond to the original Mapbox Earcut version (e.g. `3.2.42` = original Earcut 3.2.4),
while the last digits indicate the release number of this F# port. So the version numbers do not follow Semantic Versioning.
The first release for an original version ending in `.0` has no extra digit (`3.3.0`), because NuGet shortens `3.3.01` to `3.3.1`.

## [3.3.0] - 2026-12-24
### Added
- `lastDeviation()` returns the deviation of the last `earcut` call at almost no cost, because the areas are summed up during triangulation, porting Mapbox Earcut commit [e073001](https://github.com/mapbox/earcut/commit/e073001246c0f962745a9db64043ff69366d0ce2). On .NET the result is kept per thread.
- `earcutWithDeviation` returns the triangles and their deviation together, so no other `earcut` call or thread switch can get in between. It is not in the original.
- The upstream `lastDeviation` and far-from-origin tests in both the .NET and Fable/JS test suites.
### Changed
- Port of Mapbox Earcut version 3.3.0. Upstream 3.2.5 has no further changes, its fixes were already ported in 3.2.42. Triangulation results are unchanged on all fixtures.
- The .NET test suite now runs in CI too, and has to pass before a release is published.
### Fixed
- `deviation` no longer reports a big roundoff error for small polygons far from the origin, porting the same commit. The ring areas in `validate` and the winding check in `earcut` use the more precise formula too.

## [3.2.43] - 2026-11-16
### Changed
- The NuGet release workflow publishes with [trusted publishing](https://learn.microsoft.com/en-us/nuget/nuget-org/trusted-publishing) (GitHub OIDC) instead of a long-lived API key secret. The 3.2.42 push failed because that key had expired, so 3.2.43 has the same library code.
### Fixed
- `ResizeArr.pop` emits the unchecked `pop()` only in Fable Release builds, like the other `Arr` and `ResizeArr` helpers. Debug builds keep the bounds check.

## [3.2.42] - 2026-11-15
### Fixed
- Avoid quadratic point checks when triangulating large strictly convex polygons, porting [mapbox/earcut#212](https://github.com/mapbox/earcut/pull/212). The hashed ear-slicing loop skips point checks until a candidate fails its convexity check.
- `flatten` skips empty rings instead of adding a hole index for them, which made `earcut` fail on an empty last ring, porting [mapbox/earcut#214](https://github.com/mapbox/earcut/pull/214).
- `refine` now also works on clockwise triangle meshes, which it used to leave unchanged. It takes the winding from the first non-degenerate triangle, porting Mapbox Earcut commit [2ba39c3](https://github.com/mapbox/earcut/commit/2ba39c3eec13465ba3aeae77ad977d1fe6cac9cd).
- Deeply nested polygon splits no longer overflow the call stack: `splitEarcut` queues both halves on a stack that `earcut` drains in a loop instead of recursing, porting [mapbox/earcut#215](https://github.com/mapbox/earcut/issues/215). On .NET a stack overflow terminates the process.
- Two hole-bridging edge cases where healing collinear points around a new bridge let a later hole bridge in from outside its sector, dropping triangles, porting [mapbox/earcut#219](https://github.com/mapbox/earcut/issues/219) and [mapbox/earcut#221](https://github.com/mapbox/earcut/issues/221). This changes the triangle counts of the `water-huge` (5174 to 5170) and `water-huge2` (4484 to 4462) fixtures.
- On .NET, holes that compare as equal when sorted (same leftmost point and same slope, for example duplicate Steiner points) are now merged in input order, as in the JS original. The unstable `List.Sort` used to reorder them from three holes on, which could change or lose triangles on such degenerate input.
- `earcutTriangles`, `earcutTrianglesFromMembersxy` and `earcutTrianglesFromMembersXY` skip empty holes instead of throwing a `NullReferenceException`.
### Changed
- Dropped redundant liveness checks in the hole-bridge search, porting [mapbox/earcut#217](https://github.com/mapbox/earcut/pull/217). Results are unchanged.
- Fable/JS Release builds are about 1.3 times faster for `earcut` and about 2 times faster for `refine`, back on par with the JS original. Array access now goes through the internal `Arr` and `ResizeArr` helpers, which emit plain `a[i]` instead of the bounds-checked `item()` and `setItem()` calls of Fable 5. Debug builds keep the checks. As in the original, malformed input no longer raises an index error in Release builds, so use `validate` if the input is not trusted.
- `earcut` and `deviation` raise an `ArgumentException` if `dimensions` is below 2. Before, this was an `IndexOutOfRangeException`, and with unchecked array access 0 would never return.
- `earcutTriangles`, `earcutTrianglesFromMembersxy` and `earcutTrianglesFromMembersXY` take any `IList` (for example a `ResizeArray` or an array) for the outer ring and for each hole, instead of requiring a `ResizeArray`. Source compatible, but `earcutTriangles` is now generic over the hole type.
- Packaging: SourceLink now comes from the .NET SDK instead of the `Microsoft.SourceLink.GitHub` package, the `fable-all` NuGet tag is dropped and the copyright years are 2025-2026. Fable is pinned to 5.27.0 for development.
### Added
- Tests for `validate`, `earcutTriangles`, `earcutTrianglesFromMembersxy`, `earcutTrianglesFromMembersXY` and for the merge order of tied holes.
- `LICENSE.md` contains the ISC license notice of the original Mapbox Earcut next to the MIT license. It is included in the NuGet package.
- The upstream 100,000-vertex convex polygon regression test in both the .NET and Fable/JS test suites, checking triangle count and area deviation.
- The upstream `issue219` and `issue221` fixtures, the clockwise `refine` test and the nested-splits small-stack test in both the .NET and Fable/JS test suites. On .NET the nested-splits test runs on a thread with a 256 KB stack.
- Large-polygon benchmarks for .NET and Fable/JS, with concave and collinear control cases.

## [3.2.41] - 2026-10-04
### Changed
- Port of Mapbox Earcut version 3.2.4. Its other two fixes, [mapbox/earcut#207](https://github.com/mapbox/earcut/issues/207) and [mapbox/earcut#208](https://github.com/mapbox/earcut/issues/208), were already ported in 3.2.32.
### Removed
- The public `arrayZeroCreateInt` and `arrayZeroCreateFloat` helpers. Use `Array.zeroCreate` instead.
### Fixed
- The reusable z-order sort buffers no longer keep references to the nodes of the last triangulated polygon, so they can be garbage-collected, porting [mapbox/earcut#210](https://github.com/mapbox/earcut/pull/210).

## [3.2.33] - 2026-09-07
### Fixed
- Packaging: the Fable content glob is no longer recursive, so the package no longer ships generated obj AssemblyInfo files; only Earcut.fs is packed under fable/.

## [3.2.32] - 2026-09-06
### Changed
- On .NET, `earcut`, its convenience wrappers and `refine` are thread-safe again: the reusable scratch buffers now live in a per-thread `Workspace` instead of module-level mutable state. Fable/JS keeps one workspace per JS context. This reverts the thread-safety caveat introduced in 3.2.31.
- Removed a redundant per-iteration bounding box expansion in the hole-bridge block index, see [mapbox/earcut#207](https://github.com/mapbox/earcut/issues/207). Triangulation results are unchanged.
### Added
- Regression test that runs `earcut` and `refine` concurrently on multiple threads and compares indices element-for-element against sequential results.
- `.claude/hooks/session-start.sh`: a SessionStart hook that installs the .NET SDK, the pinned Fable and fsdocs tools and runs `dotnet fable`, so builds and tests work in Claude Code on the web. Development only, it is not part of the published package.
- Regression coverage for degenerate and zero-area deviation handling.
### Fixed
- Avoid false-positive deviation for degenerate collinear inputs with shoelace roundoff, porting Mapbox Earcut commit [0302a75](https://github.com/mapbox/earcut/commit/0302a7564198774d52d8763aacaf6c0f453f6f16).


## [3.2.31] - 2026-07-12
### Changed
- Target .NET Standard 2.0 only, replacing the .NET Framework 4.7.2 and .NET 6.0 targets
- Port of Mapbox Earcut version 3.2.3 (upstream versions 3.1.0 through 3.2.3)
- Much faster hole elimination via a block-bbox spatial index for hole bridge search
- Z-order sorting switched from linked-list merge sort to insertion/radix sort over arrays
- Simplified `earcutLinked` ear-slicing loop and `isEar`/`isEarHashed` checks
- Better filtering of collinear/coincident points for pathological cases
- Fixed a rare self-tangency issue and an edge case with coincident holes
- Triangulations can differ from previous releases (equally valid results, verified element-for-element identical to the reference JS implementation)
- Breaking: the module now keeps reusable scratch state at module level (mirroring the upstream JS), so calls into the Earcut module are no longer thread-safe
### Added
- `refine` function: optional Delaunay refinement post-pass (Lawson flips) that improves triangle quality in place while preserving the polygon boundary, holes and triangle count
- MVT regression test suite over 119,680 real-world polygons and new upstream test fixtures
- MVT benchmarks (`Test/bench/bench-tiles.js` and `Test/bench/bench-refine.js`)

## [3.0.24] - 2026-06-17
### Fixed
- Fix bad index in `earcutTriangles`


## [3.0.23] - 2026-06-15
### Changed
- rename `earcut_xy` to `earcutTrianglesFromMembersxy`
- rename `earcut_XY` to `earcutTrianglesFromMembersXY`
### Added
- `earcutTriangles`


## [3.0.22] - 2026-03-15
### Added
- `validate` function to verify earcut input data before triangulation

## [3.0.21] - 2026-03-11
### Added
- earcut_XY function for point objects with X/Y properties
- earcut_xy function for point objects with x/y properties

## [3.0.2-r3] - 2025-11-08
### Fixed
- Image links in README.md

## [3.0.2-r2] - 2025-11-08
### Added
- More test documentation in README.md


## [3.0.2-r1] - 2025-11-08
### Changed
- First release of Port of Mapbox Earcut version 3.0.2 to F#



[Unreleased]: https://github.com/goswinr/Earcut/compare/3.2.42...HEAD
[3.2.42]: https://github.com/goswinr/Earcut/compare/3.2.41...3.2.42
[3.2.41]: https://github.com/goswinr/Earcut/compare/3.2.33...3.2.41
[3.2.33]: https://github.com/goswinr/Earcut/compare/3.2.32...3.2.33
[3.2.32]: https://github.com/goswinr/Earcut/compare/3.2.31...3.2.32
[3.2.31]: https://github.com/goswinr/Earcut/compare/3.0.24...3.2.31
[3.0.24]: https://github.com/goswinr/Earcut/compare/3.0.23...3.0.24
[3.0.23]: https://github.com/goswinr/Earcut/compare/3.0.22...3.0.23
[3.0.22]: https://github.com/goswinr/Earcut/compare/3.0.21...3.0.22
[3.0.21]: https://github.com/goswinr/Earcut/compare/3.0.2-r3...3.0.21
[3.0.2-r3]: https://github.com/goswinr/Earcut/compare/3.0.2-r2...3.0.2-r3
[3.0.2-r2]: https://github.com/goswinr/Earcut/compare/3.0.2-r1...3.0.2-r2
[3.0.2-r1]: https://github.com/goswinr/Earcut/releases/tag/3.0.2-r1
