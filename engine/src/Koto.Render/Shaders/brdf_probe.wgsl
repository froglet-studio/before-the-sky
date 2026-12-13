//#include common
//#include pbr
// Bars only: evaluate the GPU's brdf and AgX for inputs the CPU twins also see.
struct Probe { n: vec4f, v: vec4f, l: vec4f, base: vec4f } // base.w: roughness; n.w: metallic
@group(0) @binding(0) var<storage, read> probes: array<Probe>;
@group(0) @binding(1) var<storage, read_write> results: array<vec4f>;

@compute @workgroup_size(64)
fn main(@builtin(global_invocation_id) id: vec3u) {
    let i = id.x;
    if (i >= arrayLength(&probes)) {
        return;
    }
    let p = probes[i];
    results[i] = vec4f(brdf(p.n.xyz, p.v.xyz, p.l.xyz, p.base.rgb, p.base.w, p.n.w), 0.0);
}
