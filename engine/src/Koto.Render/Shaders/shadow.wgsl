//#include common
struct Cascade { viewProj: mat4x4f }
@group(0) @binding(0) var<uniform> C: Cascade;
@group(0) @binding(1) var<storage, read> objs: array<Obj>;

@vertex
fn vs(@location(0) p: vec3f, @builtin(instance_index) inst: u32) -> @builtin(position) vec4f {
    return C.viewProj * (objs[inst].model * vec4f(p, 1.0));
}
