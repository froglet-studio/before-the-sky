# Koto Engine: the Ultra tier (M8)

M8 adds the Ultra rendering tier on top of M3's renderer: ray-traced shadows and reflections, ReSTIR direct and bounce
light, virtual geometry and temporal upscaling. It is done when the Ultra golden frames pass and hold 60 fps at 1440p
with upscaling on an RTX 4070-class GPU, and the scalable tier still passes its own goldens with Ultra off.

M8 was started while M3 to M6 were still being built, so this first slice is the part that needs none of them: the
CPU twins of every Ultra algorithm, in their own project with their own bars. The GPU passes come once M3's render
graph is finished, and are checked against these twins the way M3's passes are checked against theirs.

## What is built (`engine/src/Koto.Ultra`)

| Piece | Code | What it does | Bars (`engine/tests/Koto.Ultra.Tests`) |
|---|---|---|---|
| BVH | `Bvh/Blas`, `Bvh/AccelScene` | Binned-SAH BVH per mesh (BLAS), refit for meshes that move their vertices, a top level over instances (TLAS), nearest-hit and shadow (any-hit) queries. Flat node layout the GPU can read as is. | same hits as brute force; a shadow ray does under 2% of the work of testing every triangle; refit stays correct; instances match their world triangles; a dig rebuilds one chunk and a moving prop rebuilds none |
| ReSTIR DI | `Restir/Reservoir`, `Restir/RestirDi` | Weighted reservoirs (GPU layout, four words), PCG random streams, RIS, visibility reuse, temporal reuse with an M cap, spatial reuse, the reuse gate (normal and depth), and the unbiased 1/Z option. | reservoirs pick in proportion to weight, merged or not; each reuse stage cuts the noise (full ReSTIR under a quarter of one uniform sample's error) at two shadow rays a pixel; the gate stops edges going dark |
| Virtual geometry | `VirtualGeometry/Meshlets`, `Simplifier`, `ClusterLod` | 128-triangle meshlets; groups of four clusters simplified to half by quadric edge collapse with their border locked; a cluster hierarchy with monotonic errors; the per-frame cut. | meshlets tile the mesh within their limits; a 20,480-triangle rock simplifies to a few clusters; every cut at every distance is watertight (no cracks); triangles drawn fall with distance; locked borders never move |
| Upscaler | `Upscale/Jitter`, `Upscale/TemporalUpscaler` | Halton (2, 3) jitter with FSR 2's phase count, the jittered projection, and a one-channel reference upscaler (narrow reconstruction filter, Catmull-Rom history, neighbourhood clamp, confidence blend). | the jitter visits every part of each output pixel; the projection moves points by exactly the jitter; 32 jittered frames at quarter resolution have a third of one frame's error; missing motion vectors ghost and the clamp catches most of it |

`Koto.Ultra` references only the base library (a bar checks it), like the sim: it never touches the GPU, the window
or files.

## What waits, and on what

- **GPU passes on the render graph (M3).** BVH traversal, ReSTIR, the cluster cut and the upscaler as WGSL passes, a
  visibility buffer, the radiance cache for ReSTIR GI, and the denoiser. They need M3's finished render graph,
  bindless materials, G-buffer outputs and motion vectors.
- **Hardware ray queries.** wgpu-native v29 (the version Koto pins) has a `RayQuery` feature flag, Vulkan only and
  marked experimental, but its C header has no calls to build acceleration structures. So hardware ray tracing is not
  reachable through wgpu-native yet. Koto's plan: trace its own BVH (the `BvhNode` layout above) in a WGSL compute
  pass, which runs on every adapter, and switch to hardware queries when wgpu-native exposes them or through the DX12
  backend the spec keeps as a fallback.
- **Motion vectors on skinned meshes and particles** come with characters (M3 later slices) and are needed before the
  ghosting check can run on real frames.
- **DLSS and FSR** through native interop come after Koto's own upscaler runs on the GPU.
- **Golden frames and the 60 fps bar** need all of the above and an RTX 4070-class machine.

## The three M8 checks, and where they stand

| Check | Today |
|---|---|
| Is Ultra still optional? | Ultra is its own project; nothing below it references it. The frame check waits for the GPU passes. |
| Where does the ghosting come from? | The upscaler bars measure it on a panning scene: with right vectors, missing vectors, and the clamp. |
| What does a dig cost? | `AccelScene` counts BLAS builds, refits and TLAS builds; the dig bar asserts only the dug chunk rebuilds. GI settle time waits for ReSTIR GI on the GPU. |
