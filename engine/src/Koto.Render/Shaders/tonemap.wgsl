//#include common
// Exposure, bloom, then AgX to display values. CPU twin: Koto.Render.Post.AgX.
@group(0) @binding(0) var<uniform> F: Frame;
@group(0) @binding(1) var samp: sampler;
@group(0) @binding(2) var hdr: texture_2d<f32>;
@group(0) @binding(3) var bloom: texture_2d<f32>;

struct VOut { @builtin(position) pos: vec4f, @location(0) uv: vec2f }

@vertex
fn vs(@builtin(vertex_index) i: u32) -> VOut {
    var o: VOut;
    o.pos = fullscreen(i);
    o.uv = vec2f(o.pos.x * 0.5 + 0.5, 0.5 - o.pos.y * 0.5);
    return o;
}

fn agxCurve(x: vec3f) -> vec3f {
    let minEv = -12.47393;
    let maxEv = 4.026069;
    let l = clamp(log2(max(x, vec3f(1e-10))), vec3f(minEv), vec3f(maxEv));
    let t = (l - minEv) / (maxEv - minEv);
    let t2 = t * t;
    let t4 = t2 * t2;
    return 15.5 * t4 * t2 - 40.14 * t4 * t + 31.96 * t4 - 6.868 * t2 * t + 0.4298 * t2 + 0.1191 * t - 0.00232;
}

fn agx(c: vec3f) -> vec3f {
    let inset = mat3x3f(
        vec3f(0.842479062253094, 0.0423282422610123, 0.0423756549057051),
        vec3f(0.0784335999999992, 0.878468636469772, 0.0784336),
        vec3f(0.0792237451477643, 0.0791661274605434, 0.879142973793104));
    let outset = mat3x3f(
        vec3f(1.19687900512017, -0.0528968517574562, -0.0529716355144438),
        vec3f(-0.0980208811401368, 1.15190312990417, -0.0980434501171241),
        vec3f(-0.0990297440797205, -0.0989611768448433, 1.15107367264116));
    var v = pow(max(agxCurve(inset * c), vec3f(0.0)), vec3f(1.2));
    let luma = dot(v, vec3f(0.2126, 0.7152, 0.0722));
    v = vec3f(luma) + 1.15 * (v - vec3f(luma));
    return clamp(outset * v, vec3f(0.0), vec3f(1.0));
}

@fragment
fn fs(in: VOut) -> @location(0) vec4f {
    var c = textureSample(hdr, samp, in.uv).rgb;
    c = mix(c, textureSample(bloom, samp, in.uv).rgb, F.fogB.w);
    return vec4f(agx(c * F.fogB.z), 1.0);
}
