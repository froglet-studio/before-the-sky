//#include common
// Bloom: a chain of half-size images (13-tap down, Karis average on the first), then a tent-filtered climb back up.
struct Params { texel: vec4f } // 1/source width, 1/source height, first level (1/0)
@group(0) @binding(0) var<uniform> P: Params;
@group(0) @binding(1) var samp: sampler;
@group(0) @binding(2) var src: texture_2d<f32>;

struct VOut { @builtin(position) pos: vec4f, @location(0) uv: vec2f }

@vertex
fn vs(@builtin(vertex_index) i: u32) -> VOut {
    var o: VOut;
    o.pos = fullscreen(i);
    o.uv = vec2f(o.pos.x * 0.5 + 0.5, 0.5 - o.pos.y * 0.5);
    return o;
}

fn tap(uv: vec2f, dx: f32, dy: f32) -> vec3f {
    return textureSample(src, samp, uv + vec2f(dx, dy) * P.texel.xy).rgb;
}

fn karis(c: vec3f) -> f32 {
    return 1.0 / (1.0 + dot(c, vec3f(0.2126, 0.7152, 0.0722)));
}

@fragment
fn down(in: VOut) -> @location(0) vec4f {
    let a = tap(in.uv, -2.0, -2.0); let b = tap(in.uv, 0.0, -2.0); let c = tap(in.uv, 2.0, -2.0);
    let d = tap(in.uv, -2.0, 0.0);  let e = tap(in.uv, 0.0, 0.0);  let f = tap(in.uv, 2.0, 0.0);
    let g = tap(in.uv, -2.0, 2.0);  let h = tap(in.uv, 0.0, 2.0);  let i = tap(in.uv, 2.0, 2.0);
    let j = tap(in.uv, -1.0, -1.0); let k = tap(in.uv, 1.0, -1.0);
    let l = tap(in.uv, -1.0, 1.0);  let m = tap(in.uv, 1.0, 1.0);
    if (P.texel.z > 0.5) {
        let g0 = (a + b + d + e) * 0.25; let g1 = (b + c + e + f) * 0.25;
        let g2 = (d + e + g + h) * 0.25; let g3 = (e + f + h + i) * 0.25; let g4 = (j + k + l + m) * 0.25;
        let w0 = karis(g0); let w1 = karis(g1); let w2 = karis(g2); let w3 = karis(g3); let w4 = karis(g4);
        let s = (g0 * w0 + g1 * w1 + g2 * w2 + g3 * w3) * 0.125 + g4 * w4 * 0.5;
        return vec4f(s / ((w0 + w1 + w2 + w3) * 0.125 + w4 * 0.5), 1.0);
    }
    let s = e * 0.125 + (a + c + g + i) * 0.03125 + (b + d + f + h) * 0.0625 + (j + k + l + m) * 0.125;
    return vec4f(s, 1.0);
}

@group(0) @binding(3) var cur: texture_2d<f32>;

@fragment
fn up(in: VOut) -> @location(0) vec4f {
    let s = tap(in.uv, 0.0, 0.0) * 4.0
        + (tap(in.uv, -1.0, 0.0) + tap(in.uv, 1.0, 0.0) + tap(in.uv, 0.0, -1.0) + tap(in.uv, 0.0, 1.0)) * 2.0
        + tap(in.uv, -1.0, -1.0) + tap(in.uv, 1.0, -1.0) + tap(in.uv, -1.0, 1.0) + tap(in.uv, 1.0, 1.0);
    return vec4f(textureSample(cur, samp, in.uv).rgb + s / 16.0, 1.0);
}
