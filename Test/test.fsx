// F# Script to test Earcut
// Translation of test.js to F#

#r "nuget: Newtonsoft.Json, 13.0.4"

#load "../Earcut.fs"

open System
open System.IO
open Newtonsoft.Json
open Earcut


// Helper to read JSON files
let readJson<'T> (filename: string) =
    let path = Path.Combine(__SOURCE_DIRECTORY__, filename)
    let json = File.ReadAllText(path)
    JsonConvert.DeserializeObject<'T>(json)

// Expected results
type ExpectedData = {
    triangles: Map<string, int>
    errors: Map<string, float>
    ``errors-with-rotation``: Map<string, float>
}

let expected = readJson<ExpectedData> "expected.json"

// Test assertion helper
let assertEqual (expected: 'T) (actual: 'T) (message: string) =
    if expected <> actual then
        printfn "❌ FAIL: %s" message
        printfn "   Expected: %A" expected
        printfn "   Actual:   %A" actual
        false
    else
        printfn "✅ PASS: %s" message
        true

let assertDeepEqual (expected: ResizeArray<int>) (actual: ResizeArray<int>) (message: string) =
    let exp = expected |> Seq.toArray
    let act = actual |> Seq.toArray
    assertEqual exp act message

let assertOk (condition: bool) (message: string) =
    if not condition then
        printfn "❌ FAIL: %s" message
        false
    else
        printfn "✅ PASS: %s" message
        true

// Track test results
let mutable passCount = 0
let mutable failCount = 0

let runTest (name: string) (testFn: unit -> bool) =
    try
        if testFn() then
            passCount <- passCount + 1
        else
            failCount <- failCount + 1
    with ex ->
        printfn "❌ FAIL: %s - Exception: %s" name ex.Message
        failCount <- failCount + 1

// Test: indices-2d
runTest "indices-2d" (fun () ->
    let indices = earcut([|10.0; 0.0; 0.0; 50.0; 60.0; 60.0; 70.0; 10.0|], null, 2)
    assertDeepEqual (ResizeArray([1; 0; 3; 1; 3; 2])) indices "indices-2d"
)

// Test: indices-3d
runTest "indices-3d" (fun () ->
    let indices = earcut([|10.0; 0.0; 0.0; 0.0; 50.0; 0.0; 60.0; 60.0; 0.0; 70.0; 10.0; 0.0|], null, 3)
    assertDeepEqual (ResizeArray([1; 0; 3; 1; 3; 2])) indices "indices-3d"
)

// Test: empty
runTest "empty" (fun () ->
    let indices = earcut([||], null, 2)
    assertDeepEqual (ResizeArray<int>()) indices "empty"
)

runTest "flatten skips empty rings" (fun () ->
    let outer = [| [|0.0; 0.0|]; [|10.0; 0.0|]; [|10.0; 10.0|]; [|0.0; 10.0|] |]
    let hole = [| [|2.0; 2.0|]; [|4.0; 2.0|]; [|3.0; 4.0|] |]
    let withEmpty = flatten [| outer; hole; [||] |]
    let withoutEmpty = flatten [| outer; hole |]
    let data = flatten [| outer; [||] |]
    assertEqual withoutEmpty.vertices withEmpty.vertices "flatten skips empty rings: vertices" &&
    assertEqual withoutEmpty.holes withEmpty.holes "flatten skips empty rings: holes" &&
    assertDeepEqual (earcut((flatten [| outer |]).vertices, null, 2)) (earcut(data.vertices, data.holes, data.dimensions)) "flatten skips empty rings: earcut"
)

runTest "deviation zero-area handling" (fun () ->
    let collinear = [| 0.1; 0.2; 1.3; 2.6; 2.5; 5.0; 3.7; 7.4 |]
    let collinearTriangles = earcut(collinear, null, 2)
    let valid = [| 0.0; 0.0; 1.0; 0.0; 1.0; 1.0; 0.0; 1.0 |]
    let validTriangles = ResizeArray([0; 1; 2; 0; 2; 3])
    let zIgnored = [| 0.0; 0.0; 1e300; 1.0; 0.0; 1e300; 1.0; 1.0; 1e300; 0.0; 1.0; 1e300 |]
    assertDeepEqual (ResizeArray<int>()) collinearTriangles "deviation collinear input has no triangles" &&
    assertEqual 0.0 (deviation(collinear, null, 2, collinearTriangles)) "deviation collinear input is zero" &&
    assertEqual 0.0 (deviation([||], null, 2, ResizeArray<int>())) "deviation empty input is zero" &&
    assertEqual 1.0 (deviation(valid, null, 2, ResizeArray<int>())) "deviation nondegenerate input without triangles is one" &&
    assertEqual 0.0 (deviation(valid, null, 2, validTriangles)) "deviation valid triangulation is zero" &&
    assertEqual 0.5 (deviation(valid, null, 2, ResizeArray([0; 1; 2]))) "deviation incomplete triangulation is nonzero" &&
    assertEqual 1.0 (deviation(zIgnored, null, 3, ResizeArray<int>())) "deviation ignores Z coordinates for tolerance"
)

// Test fixtures with rotations
let fixtureIds = expected.triangles |> Map.toList |> List.map fst

// tracks the worst deviation across the three non-zero rotations per fixture,
// so we can tell when the errors-with-rotation bound can be tightened
let maxRotated = System.Collections.Generic.Dictionary<string, float>()

for id in fixtureIds do
    for rotation in [0; 90; 180; 270] do
        runTest (sprintf "%s rotation %d" id rotation) (fun () ->
            let coords = readJson<float[][][]> (sprintf "fixtures/%s.json" id)

            let theta = float rotation * Math.PI / 180.0
            let xx = Math.Round(Math.Cos(theta))
            let xy = Math.Round(-Math.Sin(theta))
            let yx = Math.Round(Math.Sin(theta))
            let yy = Math.Round(Math.Cos(theta))

            // Apply rotation if needed
            if rotation <> 0 then
                for ring in coords do
                    for coord in ring do
                        let x = coord.[0]
                        let y = coord.[1]
                        coord.[0] <- xx * x + xy * y
                        coord.[1] <- yx * x + yy * y

            let data = flatten coords
            let indices = earcut(data.vertices, data.holes, data.dimensions)
            let lastErr = lastDeviation()
            let err = deviation(data.vertices, data.holes, data.dimensions, indices)

            let expectedTriangles = expected.triangles.[id]
            let expectedDeviation =
                if rotation <> 0 && expected.``errors-with-rotation``.ContainsKey(id) then
                    expected.``errors-with-rotation``.[id]
                elif expected.errors.ContainsKey(id) then
                    expected.errors.[id]
                else
                    0.0

            let numTriangles = indices.Count / 3

            let result1 =
                if rotation = 0 then
                    assertOk (numTriangles = expectedTriangles)
                        (sprintf "%s rotation %d: %d triangles when expected %d" id rotation numTriangles expectedTriangles)
                else
                    true

            let result2 =
                if expectedTriangles > 0 then
                    assertOk (err <= expectedDeviation)
                        (sprintf "%s rotation %d: deviation %f <= %f" id rotation err expectedDeviation)
                else
                    true

            // sums areas in another order, so it can differ by roundoff; ignores holes if the outer ring collapses
            let result3 =
                if indices.Count > 0 then
                    assertOk (abs (lastErr - err) <= 1e-12 * (1.0 + err))
                        (sprintf "%s rotation %d: last deviation %g, expected %g" id rotation lastErr err)
                else
                    true

            // surface fixtures whose deviation is well below the recorded threshold (at least 3x),
            // so improvements after a correctness fix are visible and the threshold can be tightened;
            // for rotations, compare the worst of the three against the shared errors-with-rotation bound
            if rotation = 0 then
                if expectedDeviation > 0.0 && err * 3.0 < expectedDeviation then
                    printfn "ℹ %s: deviation %g < recorded %g (improved)" id err expectedDeviation
            else
                let prev = match maxRotated.TryGetValue id with | true, v -> v | _ -> 0.0
                maxRotated.[id] <- max prev err
                if rotation = 270 && expectedDeviation > 0.0 && maxRotated.[id] * 3.0 < expectedDeviation then
                    printfn "ℹ %s rotated: max deviation %g < recorded %g (improved)" id maxRotated.[id] expectedDeviation

            result1 && result2 && result3
        )

// Test: infinite-loop
runTest "infinite-loop" (fun () ->
    try
        let _ = earcut([|1.0; 2.0; 2.0; 2.0; 1.0; 2.0; 1.0; 1.0; 1.0; 2.0; 4.0; 1.0; 5.0; 1.0; 3.0; 2.0; 4.0; 2.0; 4.0; 1.0|], [|5|], 2)
        printfn "✅ PASS: infinite-loop (completed without hanging)"
        true
    with ex ->
        printfn "❌ FAIL: infinite-loop - Exception: %s" ex.Message
        false
)

runTest "large convex polygon" (fun () ->
    // A strictly convex ring skips the point checks of ear slicing. Without this,
    // each hashed check of its fan of long triangles scans a large part of the ring.
    let n = 100000
    let vertices = Array.zeroCreate (2 * n)
    for i = 0 to n - 1 do
        let angle = 2.0 * Math.PI * float i / float n
        vertices.[2 * i] <- Math.Cos angle
        vertices.[2 * i + 1] <- Math.Sin angle
    let triangles = earcut(vertices, null, 2)
    assertEqual (n - 2) (triangles.Count / 3) "large convex polygon: n - 2 triangles" &&
    assertOk (deviation(vertices, null, 2, triangles) < 1e-12) "large convex polygon: deviation < 1e-12"
)

#if !FABLE_COMPILER
runTest "nested splits do not overflow a small call stack" (fun () ->
    // A rectangle with k small triangular holes, each one step right and down from the previous;
    // every hole adds a level of nested splits. Runs on a thread with a small fixed stack, which
    // recursive splitting overflows at k = 600. A .NET stack overflow can't be caught, so a
    // regression here crashes the whole test run instead of failing just this test.
    let k = 600
    let vertices = ResizeArray<float>([ -1.0; float -k; float (2 * k + 1); float -k; float (2 * k + 1); 7.0; -1.0; 7.0 ])
    let holes = ResizeArray<int>()
    for i = 0 to k - 1 do
        holes.Add(vertices.Count / 2)
        vertices.AddRange([ float (1 + 2 * i); float -i; float (2 * i); float (6 - i); float (2 + 2 * i); float (6 - i) ])
    let vertices = vertices.ToArray()
    let holes = holes.ToArray()
    let mutable triangles = ResizeArray<int>()
    let thread = System.Threading.Thread((fun () -> triangles <- earcut(vertices, holes, 2)), 256 * 1024)
    thread.Start()
    thread.Join()
    assertEqual 3002 (triangles.Count / 3) "nested splits: triangle count" &&
    assertEqual 0.0 (deviation(vertices, holes, 2, triangles)) "nested splits: deviation 0"
)
#endif

runTest "lastDeviation is that of the last call" (fun () ->
    let lastDeviationOf (vertices: float[]) (holes: int[]) =
        earcut(vertices, holes, 2) |> ignore
        lastDeviation()
    let selfIntersecting = [| 0.0; 0.0; 10.0; 10.0; 10.0; 0.0; 0.0; 20.0 |]
    assertOk (lastDeviationOf selfIntersecting null > 0.1) "lastDeviation: self-intersecting" &&
    assertEqual 0.0 (lastDeviationOf [| 0.0; 0.0; 10.0; 0.0; 10.0; 10.0; 0.0; 10.0 |] null) "lastDeviation: square" &&
    assertEqual 0.0 (lastDeviationOf [| 0.0; 0.0; 1.0; 1.0; 0.0; 0.0; 1.0; 0.0; 1.0; 1.0 |] [| 2 |]) "lastDeviation: the outer ring has no area, unlike the hole" &&
    assertEqual 0.0 (lastDeviationOf [||] null) "lastDeviation: empty" &&
    assertEqual 0.0 (lastDeviationOf [| 0.0; 0.0; 1.0; 2.0; 2.0; 4.0; 3.0; 6.0 |] null) "lastDeviation: collinear"
)

runTest "small polygon far from the origin has no big deviation from roundoff" (fun () ->
    let vertices =
        [| for i in 0 .. 11 do
            let a = 2.0 * Math.PI * float i / 12.0
            let r = if i % 2 = 1 then 2e-5 else 1.5e-5
            -122.4 + r * Math.Cos a
            37.7 + r * Math.Sin a |]
    let triangles = earcut(vertices, null, 2)
    assertOk (lastDeviation() < 1e-14) "small polygon far from the origin: lastDeviation" &&
    assertOk (deviation(vertices, null, 2, triangles) < 1e-14) "small polygon far from the origin: deviation"
)

// ============================================================
// Refine tests (port of the upstream refine unit tests)
// ============================================================

open System.Collections.Generic

// total edge length of all triangles (quality signal: refinement should reduce it)
let trianglePerimeter (triangles: ResizeArray<int>) (vertices: float[]) (dim: int) : float =
    let hyp (dx: float) (dy: float) = sqrt (dx * dx + dy * dy)
    let mutable perimeter = 0.0
    let mutable i = 0
    while i < triangles.Count do
        let ax = vertices.[triangles.[i] * dim]
        let ay = vertices.[triangles.[i] * dim + 1]
        let bx = vertices.[triangles.[i + 1] * dim]
        let by = vertices.[triangles.[i + 1] * dim + 1]
        let cx = vertices.[triangles.[i + 2] * dim]
        let cy = vertices.[triangles.[i + 2] * dim + 1]
        perimeter <- perimeter + hyp (ax - bx) (ay - by) + hyp (bx - cx) (by - cy) + hyp (cx - ax) (cy - ay)
        i <- i + 3
    perimeter

let nextHalfEdge (e: int) : int = e - e % 3 + (e + 1) % 3

let orientTest (ax, ay, bx, by, cx, cy) : float =
    (bx - ax) * (cy - ay) - (by - ay) * (cx - ax)

let inCircleTest (ax, ay, bx, by, cx, cy, px, py) : bool =
    let dx = ax - px
    let dy = ay - py
    let ex = bx - px
    let ey = by - py
    let fx = cx - px
    let fy = cy - py
    let ap = dx * dx + dy * dy
    let bp = ex * ex + ey * ey
    let cp = fx * fx + fy * fy
    dx * (ey * cp - bp * fy) - dy * (ex * cp - bp * fx) + ap * (ex * fy - ey * fx) <= 0.0

// count interior edges that are convex but not Delaunay (should be 0 after refine)
let countIllegalEdges (triangles: ResizeArray<int>) (vertices: float[]) (dim: int) : int =
    let n = triangles.Count
    let halfEdges = Array.create n -1
    let edges = Dictionary<struct (int * int), int>()

    for e = 0 to n - 1 do
        let a = triangles.[e]
        let b = triangles.[nextHalfEdge e]
        let key = if a < b then struct (a, b) else struct (b, a)
        match edges.TryGetValue key with
        | true, twin ->
            halfEdges.[e] <- twin
            halfEdges.[twin] <- e
            edges.Remove key |> ignore
        | _ ->
            edges.[key] <- e

    let mutable illegal = 0
    for a = 0 to n - 1 do
        let b = halfEdges.[a]
        if b <> -1 && a < b then
            let a0 = a - a % 3
            let b0 = b - b % 3
            let ar = a0 + (a + 2) % 3
            let al = a0 + (a + 1) % 3
            let bl = b0 + (b + 2) % 3
            let p0 = triangles.[ar]
            let pr = triangles.[a]
            let pl = triangles.[al]
            let p1 = triangles.[bl]

            let x0 = vertices.[p0 * dim]
            let y0 = vertices.[p0 * dim + 1]
            let xr = vertices.[pr * dim]
            let yr = vertices.[pr * dim + 1]
            let xl = vertices.[pl * dim]
            let yl = vertices.[pl * dim + 1]
            let x1 = vertices.[p1 * dim]
            let y1 = vertices.[p1 * dim + 1]
            let convex = orientTest (x0, y0, xr, yr, x1, y1) > 0.0 && orientTest (x0, y0, x1, y1, xl, yl) > 0.0

            if convex && not (inCircleTest (x0, y0, xr, yr, xl, yl, x1, y1)) then
                illegal <- illegal + 1
    illegal

runTest "refine improves a bad quad diagonal" (fun () ->
    let vertices = [| 0.0; 0.0;  3.0; 0.0;  10.0; 1.0;  0.0; 2.0 |]
    let triangles = ResizeArray([2; 3; 0;  2; 0; 1])
    let beforePerimeter = trianglePerimeter triangles vertices 2
    refine(triangles, vertices, 2)
    let afterPerimeter = trianglePerimeter triangles vertices 2

    assertDeepEqual (ResizeArray([2; 3; 1;  3; 0; 1])) triangles "refine improves a bad quad diagonal: indices" &&
    assertOk (afterPerimeter < beforePerimeter * 0.7) "refine improves a bad quad diagonal: perimeter reduced" &&
    assertOk (deviation(vertices, null, 2, triangles) = 0.0) "refine improves a bad quad diagonal: deviation 0"
)

runTest "refine improves a clockwise quad diagonal, keeping the winding" (fun () ->
    let vertices = [| 0.0; 0.0;  3.0; 0.0;  10.0; 1.0;  0.0; 2.0 |]
    let triangles = ResizeArray([2; 0; 3;  2; 1; 0])
    refine(triangles, vertices, 2)

    assertDeepEqual (ResizeArray([1; 0; 3;  2; 1; 3])) triangles "refine improves a clockwise quad diagonal: indices" &&
    assertOk (deviation(vertices, null, 2, triangles) = 0.0) "refine improves a clockwise quad diagonal: deviation 0"
)

runTest "refine leaves a good quad diagonal alone" (fun () ->
    let vertices = [| 0.0; 0.0;  5.0; 0.0;  4.0; 1.0;  0.0; 4.0 |]
    let triangles = ResizeArray([2; 3; 0;  2; 0; 1])

    refine(triangles, vertices, 2)

    assertDeepEqual (ResizeArray([2; 3; 0;  2; 0; 1])) triangles "refine leaves a good quad diagonal alone: indices" &&
    assertOk (deviation(vertices, null, 2, triangles) = 0.0) "refine leaves a good quad diagonal alone: deviation 0"
)

runTest "refine preserves a concave polygon" (fun () ->
    let vertices = [| 0.0; 0.0;  4.0; 0.0;  4.0; 1.0;  1.0; 1.0;  1.0; 4.0;  0.0; 4.0 |]
    let triangles = earcut(vertices, null, 2)
    let length = triangles.Count
    let beforePerimeter = trianglePerimeter triangles vertices 2
    refine(triangles, vertices, 2)
    let afterPerimeter = trianglePerimeter triangles vertices 2

    assertOk (triangles.Count = length) "refine preserves a concave polygon: triangle count" &&
    assertOk (afterPerimeter < beforePerimeter * 0.9) "refine preserves a concave polygon: perimeter reduced" &&
    assertOk (deviation(vertices, null, 2, triangles) = 0.0) "refine preserves a concave polygon: deviation 0"
)

runTest "refine terminates on near-cocircular points" (fun () ->
    // Four near-cocircular points make the non-robust inCircle test give inconsistent signs for an
    // edge and its flip; without the tie margin the Lawson cascade flips one edge back and forth
    // forever. Should return with a valid mesh of unchanged size and zero deviation.
    let vertices = [|
        127.65906365022843; 9.336137742499535; 124.21725103117963; 30.888097161477972
        91.35514946628345; 89.65621376119454; 40.10446780041529; 121.5550560957686
        -110.83205604043928; 64.03323632184248; -127.20394987965459; -14.253249980770189
        61.074962259031416; -112.48932831632469; 127.37846573978545; -12.598669206638515
        127.77010311801033; -7.668164657400608 |]
    let triangles = earcut(vertices, null, 2)
    let length = triangles.Count
    refine(triangles, vertices, 2)
    assertOk (triangles.Count = length) "refine terminates on near-cocircular points: triangle count" &&
    assertOk (deviation(vertices, null, 2, triangles) < 1e-15) "refine terminates on near-cocircular points: deviation"
)

runTest "refine legalizes all convex interior edges in earcut fixture" (fun () ->
    let coords = readJson<float[][][]> "fixtures/earcut.json"
    let data = flatten coords
    let triangles = earcut(data.vertices, data.holes, data.dimensions)

    refine(triangles, data.vertices, data.dimensions)

    assertOk (countIllegalEdges triangles data.vertices data.dimensions = 0)
        "refine legalizes all convex interior edges in earcut fixture: no illegal edges" &&
    assertOk (deviation(data.vertices, data.holes, data.dimensions, triangles) = 0.0)
        "refine legalizes all convex interior edges in earcut fixture: deviation 0"
)

// ============================================================
// MVT tiles fixture (port of Test/bench/tiles-fixture.js)
// ============================================================

// Reads tiles-fixture.bin: length-delimited packed-varint MVT geometry blobs,
// one per polygon feature. Decodes them with a small varint reader,
// reconstructs polygons by splitting multipolygons and classifying
// holes by signed area, per the MVT spec.
//
// tiles-fixture.bin format (little-endian LEB128 unsigned varints throughout):
//
//   file    := tile*                     (repeated until EOF)
//   tile    := zoom featureCount feature*
//   feature := geomLen geom              (geomLen = number of varints in geom)
//   geom    := uint32*                   (raw MVT command/parameter integers)
//
// The geom integers are the native MVT polygon encoding: MoveTo/LineTo/ClosePath
// command-integers interleaved with zigzag delta-encoded coordinate pairs.
type TilePoly = { vertices: float[]; holes: int[]; dimensions: int }

let readTilesFixture () : ResizeArray<TilePoly> =
    let buf = File.ReadAllBytes(Path.Combine(__SOURCE_DIRECTORY__, "bench", "tiles-fixture.bin"))
    let mutable pos = 0
    let polys = ResizeArray<TilePoly>()

    let readVarint () =
        let mutable value = 0
        let mutable shift = 0
        let mutable more = true
        while more do
            let b = buf.[pos]
            pos <- pos + 1
            value <- value ||| ((int (b &&& 0x7fuy)) <<< shift)
            shift <- shift + 7
            more <- b &&& 0x80uy <> 0uy
        value

    let zigZagDecode (n: int) = (n >>> 1) ^^^ (-(n &&& 1))

    let ringArea (ring: ResizeArray<float[]>) =
        let mutable sum = 0.0
        let mutable j = ring.Count - 1
        for i = 0 to ring.Count - 1 do
            sum <- sum + (ring.[j].[0] - ring.[i].[0]) * (ring.[i].[1] + ring.[j].[1])
            j <- i
        sum / 2.0

    let decodeMvtRings (geom: int[]) =
        let rings = ResizeArray<ResizeArray<float[]>>()
        let mutable x = 0
        let mutable y = 0
        let mutable ring : ResizeArray<float[]> = null
        let mutable i = 0
        while i < geom.Length do
            let cmd = geom.[i] &&& 0x7
            let count = geom.[i] >>> 3
            i <- i + 1
            if cmd = 1 then
                for _ = 1 to count do
                    x <- x + zigZagDecode geom.[i]
                    i <- i + 1
                    y <- y + zigZagDecode geom.[i]
                    i <- i + 1
                    if not (obj.ReferenceEquals(ring, null)) then rings.Add ring
                    ring <- ResizeArray([ [| float x; float y |] ])
            elif cmd = 2 then
                for _ = 1 to count do
                    x <- x + zigZagDecode geom.[i]
                    i <- i + 1
                    y <- y + zigZagDecode geom.[i]
                    i <- i + 1
                    ring.Add [| float x; float y |]
            elif cmd = 7 && not (obj.ReferenceEquals(ring, null)) then
                rings.Add ring
                ring <- null
        if not (obj.ReferenceEquals(ring, null)) then rings.Add ring
        rings

    let push (current: ResizeArray<ResizeArray<float[]>>) =
        let arr = current |> Seq.map (fun r -> r.ToArray()) |> Array.ofSeq
        let data = flatten arr
        polys.Add { vertices = data.vertices; holes = data.holes; dimensions = data.dimensions }

    while pos < buf.Length do
        readVarint () |> ignore // zoom (only used by the benchmarks)
        let features = readVarint ()
        for _ = 1 to features do
            let count = readVarint ()
            let geom = Array.zeroCreate count
            for i = 0 to count - 1 do
                geom.[i] <- readVarint ()

            let mutable current : ResizeArray<ResizeArray<float[]>> = null
            for ring in decodeMvtRings geom do
                if ring.Count >= 3 then
                    let area = ringArea ring
                    if area <> 0.0 then
                        if area > 0.0 then
                            if not (obj.ReferenceEquals(current, null)) then push current
                            current <- ResizeArray([ ring ])
                        elif not (obj.ReferenceEquals(current, null)) then
                            current.Add ring
            if not (obj.ReferenceEquals(current, null)) then push current

    polys

runTest "mvt fixture has zero deviation and refined quality" (fun () ->
    let polys = readTilesFixture ()
    let mutable nonzero = 0
    let mutable firstIndex = -1
    let mutable firstDev = 0.0
    let mutable worstIndex = -1
    let mutable worstDev = 0.0
    let mutable sumDev = 0.0
    let mutable refinedNonzero = 0
    let mutable refinedFirstIndex = -1
    let mutable refinedFirstDev = 0.0
    let mutable refinedWorstIndex = -1
    let mutable refinedWorstDev = 0.0
    let mutable refinedSumDev = 0.0
    let mutable lengthChanged = 0
    let mutable lastDiffers = 0
    let mutable basePerimeter = 0.0
    let mutable refinedPerimeter = 0.0

    for i = 0 to polys.Count - 1 do
        let data = polys.[i]
        let triangles = earcut(data.vertices, data.holes, data.dimensions)
        let length = triangles.Count
        basePerimeter <- basePerimeter + trianglePerimeter triangles data.vertices data.dimensions
        let dev = deviation(data.vertices, data.holes, data.dimensions, triangles)
        if lastDeviation() <> dev then lastDiffers <- lastDiffers + 1
        if dev <> 0.0 then
            if firstIndex < 0 then
                firstIndex <- i
                firstDev <- dev
            nonzero <- nonzero + 1
            sumDev <- sumDev + dev
            if dev > worstDev then
                worstIndex <- i
                worstDev <- dev

        refine(triangles, data.vertices, data.dimensions)
        refinedPerimeter <- refinedPerimeter + trianglePerimeter triangles data.vertices data.dimensions
        if triangles.Count <> length then lengthChanged <- lengthChanged + 1

        let refinedDev = deviation(data.vertices, data.holes, data.dimensions, triangles)
        if refinedDev <> 0.0 then
            if refinedFirstIndex < 0 then
                refinedFirstIndex <- i
                refinedFirstDev <- refinedDev
            refinedNonzero <- refinedNonzero + 1
            refinedSumDev <- refinedSumDev + refinedDev
            if refinedDev > refinedWorstDev then
                refinedWorstIndex <- i
                refinedWorstDev <- refinedDev

    assertOk (polys.Count = 119680) (sprintf "mvt fixture: %d polygons when expected 119680" polys.Count) &&
    assertOk (nonzero = 0)
        (sprintf "mvt fixture: %d polygons with nonzero deviation; first %d: %g, worst %d: %g, sum %g"
            nonzero firstIndex firstDev worstIndex worstDev sumDev) &&
    assertOk (lastDiffers = 0) (sprintf "mvt fixture: %d polygons where lastDeviation differs from deviation" lastDiffers) &&
    assertOk (lengthChanged = 0) (sprintf "mvt fixture: %d refined triangulations changed triangle count" lengthChanged) &&
    assertOk (refinedNonzero = 0)
        (sprintf "mvt fixture: %d refined polygons with nonzero deviation; first %d: %g, worst %d: %g, sum %g"
            refinedNonzero refinedFirstIndex refinedFirstDev refinedWorstIndex refinedWorstDev refinedSumDev) &&
    assertOk (refinedPerimeter < basePerimeter * 0.72)
        (sprintf "mvt fixture: refined perimeter ratio %g < 0.72" (refinedPerimeter / basePerimeter))
)

// Regression for the hole-bridge block index (issue #183): a collinear-rich outer ring
// (integer grid, like MVT data) plus multiple holes used to drop a hole when filterPoints
// healed a collinear run across a block boundary, leaving the surviving edge outside its
// block's stale bbox so the leftward-ray scan false-skipped it. Assert full coverage.
runTest "block-index-collinear" (fun () ->
    let N = 30
    let outer = ResizeArray<float[]>()
    for x = 0 to N do outer.Add [| float x; 0.0 |]
    for y = 1 to N do outer.Add [| float N; float y |]
    for x = N - 1 downto 0 do outer.Add [| float x; float N |]
    for y = N - 1 downto 1 do outer.Add [| 0.0; float y |]
    let rect (x0: float) (y0: float) (w: float) (h: float) =
        [| [| x0; y0 |]; [| x0; y0 + h |]; [| x0 + w; y0 + h |]; [| x0 + w; y0 |] |]
    let rings = [| outer.ToArray(); rect 5.0 5.0 2.0 4.0; rect 2.0 23.0 1.0 1.0 |]

    let mutable ok = true
    for rotation in [0; 90; 180; 270] do
        let theta = float rotation * Math.PI / 180.0
        let xx = Math.Round(Math.Cos(theta))
        let xy = Math.Round(-Math.Sin(theta))
        let yx = Math.Round(Math.Sin(theta))
        let yy = Math.Round(Math.Cos(theta))
        let rotated = rings |> Array.map (Array.map (fun c -> [| xx * c.[0] + xy * c.[1]; yx * c.[0] + yy * c.[1] |]))
        let data = flatten rotated
        let indices = earcut(data.vertices, data.holes, data.dimensions)
        let err = deviation(data.vertices, data.holes, data.dimensions, indices)
        ok <- assertOk (err < 1e-9) (sprintf "block-index-collinear rotation %d: deviation %g (hole dropped?)" rotation err) && ok
    ok
)

#if !FABLE_COMPILER
// Exercise every scratch buffer on dedicated threads, including growth and reuse with
// different polygon sizes. Compare exact indices against sequential results for both APIs.
runTest "concurrent triangulation and refinement" (fun () ->
    let cases =
        [| "steiner"; "earcut"; "filtered-bridge-jhl"; "water"; "bad-diagonals" |]
        |> Array.map (fun id ->
            let data = readJson<float[][][]> (sprintf "fixtures/%s.json" id) |> flatten
            let triangles = earcut(data.vertices, data.holes, data.dimensions)
            let expected = triangles.ToArray()
            refine(triangles, data.vertices, data.dimensions)
            {| id = id; data = data; expected = expected; refined = triangles.ToArray() |})
    let errors = System.Collections.Concurrent.ConcurrentQueue<exn>()
    use start = new System.Threading.Barrier(4)
    let threads = Array.init 4 (fun worker ->
        System.Threading.Thread(System.Threading.ThreadStart(fun () ->
            try
                start.SignalAndWait() |> ignore
                for iteration = 0 to 99 do
                    let case = cases.[(iteration + worker) % cases.Length]
                    let data = case.data
                    let triangles = earcut(data.vertices, data.holes, data.dimensions)
                    if triangles.ToArray() <> case.expected then
                        failwithf "Concurrent earcut differs for %s" case.id
                    refine(triangles, data.vertices, data.dimensions)
                    if triangles.ToArray() <> case.refined then
                        failwithf "Concurrent refine differs for %s" case.id
            with ex -> errors.Enqueue ex)))
    for thread in threads do thread.Start()
    for thread in threads do thread.Join()
    assertOk errors.IsEmpty (sprintf "concurrent calls match sequential results: %A" (errors.ToArray()))
)
#endif

// ============================================================
// Tests that are not in upstream: hole ordering and the F#-only API
// ============================================================

// Holes that compare as equal in compareXYSlope must be merged in input order, as the stable JS
// sort does. List.Sort on .NET is unstable from three elements on, which used to reorder them (and
// lose a triangle in the second case). The expected indices are the output of upstream earcut.js.
runTest "tied holes keep their input order" (fun () ->
    let outer = [| 0.0; 0.0; 10.0; 0.0; 10.0; 10.0; 0.0; 10.0 |]
    // two Steiner points on the same spot, then one further left
    let steiners = Array.append outer [| 5.0; 5.0;  5.0; 5.0;  2.0; 2.0 |]
    // two triangles sharing their leftmost point and first edge direction, then one further left
    let triangles = Array.append outer [| 5.0; 5.0; 6.0; 6.0; 6.0; 5.0;  5.0; 5.0; 7.0; 7.0; 7.0; 5.0;  2.0; 2.0; 3.0; 3.0; 3.0; 2.0 |]
    assertDeepEqual (ResizeArray([6; 0; 1; 5; 6; 1; 5; 1; 2; 5; 2; 3; 5; 3; 0]))
        (earcut(steiners, [| 4; 5; 6 |], 2)) "tied holes: duplicate Steiner points" &&
    assertDeepEqual (ResizeArray([4; 11; 12; 12; 10; 0; 12; 0; 1; 4; 12; 1; 1; 8; 9; 4; 1; 9; 8; 1; 2; 8; 2; 3; 8; 3; 0]))
        (earcut(triangles, [| 4; 7; 10 |], 2)) "tied holes: triangles sharing their leftmost point"
)

// With unchecked array access (Fable Release builds) a coordinate step of 0 would loop forever, so it is rejected up front.
runTest "earcut and deviation reject dimensions below 2" (fun () ->
    let square = [| 0.0; 0.0; 10.0; 0.0; 10.0; 10.0; 0.0; 10.0 |]
    let throwsArgument (name: string) (f: unit -> unit) =
        try
            f ()
            assertOk false (sprintf "%s, but it did not throw" name)
        with
        | :? ArgumentException -> assertOk true name
        | ex -> assertOk false (sprintf "%s, but with %s instead of ArgumentException" name (ex.GetType().Name))
    throwsArgument "earcut rejects dimensions 0" (fun () -> earcut(square, null, 0) |> ignore) &&
    throwsArgument "earcut rejects dimensions 1" (fun () -> earcut(square, null, 1) |> ignore) &&
    throwsArgument "deviation rejects dim 0" (fun () -> deviation(square, null, 0, ResizeArray<int>()) |> ignore) &&
    throwsArgument "deviation rejects dim 1" (fun () -> deviation(square, null, 1, ResizeArray<int>()) |> ignore)
)

// The early return for fewer than three points is not in upstream, so check that it resets the areas too.
runTest "lastDeviation is reset by an input with fewer than three points" (fun () ->
    earcut([| 0.0; 0.0; 10.0; 10.0; 10.0; 0.0; 0.0; 20.0 |], null, 2) |> ignore // self-intersecting
    let before = lastDeviation()
    earcut([||], null, 2) |> ignore
    assertOk (before > 0.1) "lastDeviation reset: nonzero before" &&
    assertEqual 0.0 (lastDeviation()) "lastDeviation reset: zero after"
)

runTest "earcutWithDeviation returns the triangles with their own deviation" (fun () ->
    let square = [| 0.0; 0.0; 10.0; 0.0; 10.0; 10.0; 0.0; 10.0 |]
    let selfIntersecting = [| 0.0; 0.0; 10.0; 10.0; 10.0; 0.0; 0.0; 20.0 |]
    let good = earcutWithDeviation(square, null, 2)
    let bad = earcutWithDeviation(selfIntersecting, null, 2)
    earcut(square, null, 2) |> ignore // must not affect the results above
    assertDeepEqual (earcut(square, null, 2)) good.triangles "earcutWithDeviation: triangles of a square" &&
    assertEqual 0.0 good.deviation "earcutWithDeviation: deviation of a square" &&
    assertDeepEqual (earcut(selfIntersecting, null, 2)) bad.triangles "earcutWithDeviation: triangles of a self-intersecting ring" &&
    assertOk (bad.deviation > 0.1) "earcutWithDeviation: deviation of a self-intersecting ring"
)

#if !FABLE_COMPILER
runTest "lastDeviation is kept per thread" (fun () ->
    let square = [| 0.0; 0.0; 10.0; 0.0; 10.0; 10.0; 0.0; 10.0 |]
    earcut([| 0.0; 0.0; 10.0; 10.0; 10.0; 0.0; 0.0; 20.0 |], null, 2) |> ignore // self-intersecting
    let mutable fresh = nan
    let mutable other = nan
    let thread = System.Threading.Thread(fun () ->
        fresh <- lastDeviation()
        earcut(square, null, 2) |> ignore
        other <- lastDeviation())
    thread.Start()
    thread.Join()
    assertEqual 0.0 fresh "lastDeviation per thread: zero before the first call on a thread" &&
    assertEqual 0.0 other "lastDeviation per thread: square on the other thread" &&
    assertOk (lastDeviation() > 0.1) "lastDeviation per thread: not overwritten by the other thread"
)
#endif

let validateAccepts (name: string) (vertices: float[], holes: int[], dimensions: int) =
    try
        validate(vertices, holes, dimensions)
        assertOk true (sprintf "validate accepts %s" name)
    with ex ->
        assertOk false (sprintf "validate accepts %s, but it threw: %s" name ex.Message)

// expects an ArgumentException whose message contains the given fragment
let validateRejects (name: string) (fragment: string) (vertices: float[], holes: int[], dimensions: int) =
    try
        validate(vertices, holes, dimensions)
        assertOk false (sprintf "validate rejects %s, but it did not throw" name)
    with
    | :? ArgumentException as ex ->
        assertOk (ex.Message.Contains fragment) (sprintf "validate rejects %s: %s" name ex.Message)
    | ex ->
        assertOk false (sprintf "validate rejects %s, but with %s instead of ArgumentException" name (ex.GetType().Name))

runTest "validate" (fun () ->
    let square = [| 0.0; 0.0; 10.0; 0.0; 10.0; 10.0; 0.0; 10.0 |]
    let withHole = Array.append square [| 2.0; 2.0; 4.0; 2.0; 3.0; 4.0 |] // 7 points
    let withTwoHoles = Array.append withHole [| 6.0; 6.0; 8.0; 6.0; 7.0; 8.0 |] // 10 points
    validateAccepts "a polygon without holes" (square, null, 2) &&
    validateAccepts "an empty hole array" (square, [||], 2) &&
    validateAccepts "a polygon with one hole" (withHole, [| 4 |], 2) &&
    validateAccepts "a single point hole as Steiner point" (Array.append square [| 5.0; 5.0 |], [| 4 |], 2) &&
    validateAccepts "3D coordinates" ([| 0.0; 0.0; 1.0; 10.0; 0.0; 1.0; 10.0; 10.0; 1.0 |], null, 3) &&
    validateRejects "dimensions below 2" "Dimensions must be at least 2" (square, null, 1) &&
    validateRejects "null vertices" "null or empty" (null, null, 2) &&
    validateRejects "empty vertices" "null or empty" ([||], null, 2) &&
    validateRejects "a length that is not a multiple of dimensions" "not a multiple of dimensions" (Array.append square [| 1.0 |], null, 2) &&
    validateRejects "NaN" "NaN value at index 2" ([| 0.0; 0.0; nan; 0.0; 10.0; 10.0 |], null, 2) &&
    validateRejects "Infinity" "Infinity value at index 2" ([| 0.0; 0.0; infinity; 0.0; 10.0; 10.0 |], null, 2) &&
    validateRejects "an outer ring with fewer than 3 points" "Outer loop must have at least 3 points" (withHole, [| 2 |], 2) &&
    validateRejects "a hole index past the end" "out of bounds" (withHole, [| 9 |], 2) &&
    validateRejects "hole indices that are not ascending" "ascending order" (withTwoHoles, [| 7; 4 |], 2) &&
    validateRejects "an empty last hole" "at or beyond the end" (withHole, [| 4; 7 |], 2) &&
    validateRejects "a hole with 2 points" "has only 2 points" (Array.append square [| 2.0; 2.0; 4.0; 2.0 |], [| 4 |], 2) &&
    validateRejects "holes larger than the outer ring" "not smaller than the area of the outer loop"
        (Array.append square [| -5.0; -5.0; 20.0; -5.0; 20.0; 20.0; -5.0; 20.0 |], [| 4 |], 2)
)

// summed area of the triangles in a flat [x0; y0; x1; y1; x2; y2; ...] coordinate array
let coordinateTrianglesArea (xys: float[]) : float =
    let mutable area = 0.0
    let mutable i = 0
    while i < xys.Length do
        area <- area + abs ((xys.[i + 2] - xys.[i]) * (xys.[i + 5] - xys.[i + 1]) - (xys.[i + 4] - xys.[i]) * (xys.[i + 3] - xys.[i + 1])) / 2.0
        i <- i + 6
    area

// point types for the statically resolved wrappers: lowercase x/y and uppercase X/Y members
type PointLower = { x: float; y: float }
type PointUpper = { X: float; Y: float }

runTest "convenience wrappers return triangle coordinates and skip empty holes" (fun () ->
    let boundary = ResizeArray [ 0.0; 0.0; 10.0; 0.0; 10.0; 10.0; 0.0; 10.0 ]
    let hole = ResizeArray [ 2.0; 2.0; 4.0; 2.0; 4.0; 4.0; 2.0; 4.0 ]
    let toLower (xys: ResizeArray<float>) = ResizeArray [ for i in 0 .. 2 .. xys.Count - 2 -> { PointLower.x = xys.[i]; y = xys.[i + 1] } ]
    let toUpper (xys: ResizeArray<float>) = ResizeArray [ for i in 0 .. 2 .. xys.Count - 2 -> { PointUpper.X = xys.[i]; Y = xys.[i + 1] } ]

    let plain = earcutTriangles null boundary
    let holed = earcutTriangles [| hole |] boundary
    assertEqual (2 * 6) plain.Length "earcutTriangles: a square gives two triangles" &&
    assertEqual 100.0 (coordinateTrianglesArea plain) "earcutTriangles: area of the square" &&
    assertEqual (8 * 6) holed.Length "earcutTriangles: a square with a square hole gives eight triangles" &&
    assertEqual 96.0 (coordinateTrianglesArea holed) "earcutTriangles: area without the hole" &&
    assertEqual plain (earcutTriangles [||] boundary) "earcutTriangles: no holes" &&
    // an empty hole used to end in a NullReferenceException inside earcut
    assertEqual plain (earcutTriangles [| ResizeArray<float>() |] boundary) "earcutTriangles: only an empty hole" &&
    assertEqual holed (earcutTriangles [| ResizeArray<float>(); hole; ResizeArray<float>() |] boundary) "earcutTriangles: empty holes are skipped" &&
    assertEqual plain (earcutTrianglesFromMembersxy null (toLower boundary)) "earcutTrianglesFromMembersxy: no holes" &&
    assertEqual holed (earcutTrianglesFromMembersxy [| toLower hole |] (toLower boundary)) "earcutTrianglesFromMembersxy: one hole" &&
    assertEqual holed (earcutTrianglesFromMembersxy [| ResizeArray<PointLower>(); toLower hole |] (toLower boundary)) "earcutTrianglesFromMembersxy: empty holes are skipped" &&
    assertEqual plain (earcutTrianglesFromMembersXY null (toUpper boundary)) "earcutTrianglesFromMembersXY: no holes" &&
    assertEqual holed (earcutTrianglesFromMembersXY [| toUpper hole |] (toUpper boundary)) "earcutTrianglesFromMembersXY: one hole" &&
    assertEqual holed (earcutTrianglesFromMembersXY [| toUpper hole; ResizeArray<PointUpper>() |] (toUpper boundary)) "earcutTrianglesFromMembersXY: empty holes are skipped"
)

runTest "convenience wrappers accept any IList for the outer ring and the holes" (fun () ->
    let boundary = [| 0.0; 0.0; 10.0; 0.0; 10.0; 10.0; 0.0; 10.0 |]
    let hole = [| 2.0; 2.0; 4.0; 2.0; 4.0; 4.0; 2.0; 4.0 |]
    let toLower (xys: float[]) = [| for i in 0 .. 2 .. xys.Length - 2 -> { PointLower.x = xys.[i]; y = xys.[i + 1] } |]
    let toUpper (xys: float[]) = [| for i in 0 .. 2 .. xys.Length - 2 -> { PointUpper.X = xys.[i]; Y = xys.[i + 1] } |]

    // reference result from the ResizeArray overloads
    let plain = earcutTriangles null (ResizeArray boundary)
    let holed = earcutTriangles [| ResizeArray hole |] (ResizeArray boundary)
    assertEqual plain (earcutTriangles null boundary) "earcutTriangles: array boundary" &&
    assertEqual holed (earcutTriangles [| hole |] boundary) "earcutTriangles: array of array holes" &&
    assertEqual holed (earcutTriangles (ResizeArray [ hole ]) boundary) "earcutTriangles: ResizeArray of array holes" &&
    assertEqual holed (earcutTriangles [| ResizeArray hole |] boundary) "earcutTriangles: array of ResizeArray holes with array boundary" &&
    assertEqual holed (earcutTriangles [| [||]; hole |] boundary) "earcutTriangles: empty array holes are skipped" &&
    assertEqual plain (earcutTrianglesFromMembersxy null (toLower boundary)) "earcutTrianglesFromMembersxy: array of points" &&
    assertEqual holed (earcutTrianglesFromMembersxy [| toLower hole |] (toLower boundary)) "earcutTrianglesFromMembersxy: array of array holes" &&
    assertEqual holed (earcutTrianglesFromMembersxy [| [||]; toLower hole |] (toLower boundary)) "earcutTrianglesFromMembersxy: empty array holes are skipped" &&
    assertEqual plain (earcutTrianglesFromMembersXY null (toUpper boundary)) "earcutTrianglesFromMembersXY: array of points" &&
    assertEqual holed (earcutTrianglesFromMembersXY [| toUpper hole |] (toUpper boundary)) "earcutTrianglesFromMembersXY: array of array holes" &&
    assertEqual holed (earcutTrianglesFromMembersXY [| [||]; toUpper hole |] (toUpper boundary)) "earcutTrianglesFromMembersXY: empty array holes are skipped"
)

// Print summary
printfn ""
printfn "=================="
printfn "Test Summary"
printfn "=================="
printfn "Passed: %d" passCount
printfn "Failed: %d" failCount
printfn "Total:  %d" (passCount + failCount)

if failCount = 0 then
    printfn $"🎉 All tests passed!"
    0
else
    failwith $"⚠️  Some tests failed: {failCount}"
