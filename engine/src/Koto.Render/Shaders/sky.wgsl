//#include common
@group(0) @binding(0) var<uniform> F: Frame;

struct VOut { @builtin(position) pos: vec4f, @location(0) ndc: vec2f }

@vertex
fn vs(@builtin(vertex_index) i: u32) -> VOut {
    var o: VOut;
    o.pos = fullscreen(i);
    o.ndc = o.pos.xy;
    return o;
}

@fragment
fn fs(in: VOut) -> @location(0) vec4f {
    let far = F.invViewProj * vec4f(in.ndc, 1.0, 1.0);
    let d = normalize(far.xyz / far.w - F.camPos.xyz);
    var c = skyRadiance(F, d);
    // the sun's disk, about half a degree across
    let mu = dot(d, F.sunDir.xyz);
    c += F.sunColor.rgb * (20.0 * smoothstep(0.99996, 0.99999, mu));
    return vec4f(applyFog(F, c, F.camPos.xyz + d * F.clusterA.y), 1.0);
}
