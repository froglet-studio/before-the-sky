//#include common
@group(0) @binding(0) var<uniform> F: Frame;
@group(0) @binding(1) var<storage, read> objs: array<Obj>;

struct VOut { @builtin(position) @invariant pos: vec4f }

@vertex
fn vs(@location(0) p: vec3f, @builtin(instance_index) inst: u32) -> VOut {
    var o: VOut;
    o.pos = F.viewProj * (objs[inst].model * vec4f(p, 1.0));
    return o;
}
