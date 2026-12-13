//#include common
//#include pbr
@group(0) @binding(0) var<uniform> F: Frame;
@group(0) @binding(1) var<storage, read> objs: array<Obj>;
@group(0) @binding(2) var<storage, read> lights: array<Light>;
@group(0) @binding(3) var<storage, read> clusters: array<u32>;
@group(0) @binding(4) var shadowMap: texture_depth_2d_array;
@group(0) @binding(5) var shadowSampler: sampler_comparison;

struct VOut {
    @builtin(position) @invariant pos: vec4f,
    @location(0) wp: vec3f,
    @location(1) n: vec3f,
    @location(2) uv: vec2f,
    @location(3) @interpolate(flat) obj: u32,
}

@vertex
fn vs(@location(0) p: vec3f, @location(1) n: vec3f, @location(2) uv: vec2f, @builtin(instance_index) inst: u32) -> VOut {
    let o = objs[inst];
    let w = o.model * vec4f(p, 1.0);
    var out: VOut;
    out.pos = F.viewProj * w;
    out.wp = w.xyz;
    out.n = (o.normalM * vec4f(n, 0.0)).xyz;
    out.uv = uv;
    out.obj = inst;
    return out;
}

fn sunShadow(wp: vec3f, n: vec3f, viewDepth: f32) -> f32 {
    if (F.sunDir.w < 0.5) {
        return 1.0;
    }
    var ci = 4u;
    for (var i = 0u; i < 4u; i++) {
        if (viewDepth < F.splits[i]) {
            ci = i;
            break;
        }
    }
    if (ci >= 4u) {
        return 1.0;
    }
    let m = F.cascades[ci];
    // the cascade's x scale is the length of the matrix's x row (the light's rotation keeps lengths)
    let texelWorld = 2.0 / (length(vec3f(m[0][0], m[1][0], m[2][0])) * F.shadowB.x);
    // push the lookup off the surface along its normal, more where the sun grazes it (that is where acne starts)
    let nl = clamp(dot(n, F.sunDir.xyz), 0.05, 1.0);
    let slope = min(sqrt(1.0 - nl * nl) / nl, 8.0);
    let p = m * vec4f(wp + n * (texelWorld * F.shadowB.y * (1.0 + slope)), 1.0);
    let uv = vec2f(p.x * 0.5 + 0.5, 0.5 - p.y * 0.5);
    if (p.z >= 1.0 || any(uv < vec2f(0.0)) || any(uv > vec2f(1.0))) {
        return 1.0;
    }
    let ts = 1.0 / F.shadowB.x;
    var sum = 0.0;
    for (var y = -1; y <= 1; y++) {
        for (var x = -1; x <= 1; x++) {
            sum += textureSampleCompareLevel(shadowMap, shadowSampler, uv + vec2f(f32(x), f32(y)) * ts, i32(ci), p.z - 0.0004);
        }
    }
    return sum / 9.0;
}

@fragment
fn fs(in: VOut) -> @location(0) vec4f {
    let o = objs[in.obj];
    let base = o.base.rgb;
    let rough = clamp(o.params.x, 0.03, 1.0);
    let metal = o.params.y;
    var n = normalize(in.n);
    let v = normalize(F.camPos.xyz - in.wp);
    if (dot(n, v) < 0.0) {
        n = -n; // seen from behind (planes, open meshes)
    }
    let viewPos = (F.view * vec4f(in.wp, 1.0)).xyz;
    let depth = -viewPos.z;

    // sun
    let l = F.sunDir.xyz;
    var color = brdf(n, v, l, base, rough, metal) * F.sunColor.rgb * max(dot(n, l), 0.0) * sunShadow(in.wp, n, depth);

    // this pixel's cluster, and its lights
    let tx = min(u32(in.pos.x * F.screen.z * f32(CLUSTER_X)), CLUSTER_X - 1u);
    let ty = min(u32(in.pos.y * F.screen.w * f32(CLUSTER_Y)), CLUSTER_Y - 1u);
    let tz = u32(clamp(floor(log(depth / F.clusterA.x) / F.clusterA.z * f32(CLUSTER_Z)), 0.0, f32(CLUSTER_Z - 1u)));
    let c = (tx + CLUSTER_X * (ty + CLUSTER_Y * tz)) * CLUSTER_STRIDE;
    let count = clusters[c];
    for (var i = 0u; i < count; i++) {
        let li = lights[clusters[c + 1u + i]];
        let toL = li.posRange.xyz - in.wp;
        let d = length(toL);
        let ld = toL / max(d, 1e-4);
        let r = d / li.posRange.w;
        let win = clamp(1.0 - r * r * r * r, 0.0, 1.0);
        var att = win * win / max(d * d, 1e-4);
        if (li.color.w > 0.5) {
            att *= smoothstep(li.dirCone.w, li.extra.x, dot(-ld, li.dirCone.xyz));
        }
        color += brdf(n, v, ld, base, rough, metal) * li.color.rgb * (att * max(dot(n, ld), 0.0));
    }

    // sky light: SH irradiance for diffuse, the sky along the reflection for gloss (split sum)
    let nv = max(dot(n, v), 1e-4);
    let f0 = mix(vec3f(0.04), base, metal);
    let ab = envScaleBias(nv, rough);
    let irr = shIrradiance(F, n);
    let refl = reflect(-v, n);
    let spec = mix(skyRadiance(F, refl), shIrradiance(F, refl) / PI, rough * rough);
    color += (base * (1.0 - metal) * irr / PI + spec * (f0 * ab.x + ab.y)) * F.fogB.y;

    color += o.emissive.rgb * o.params.z;
    return vec4f(applyFog(F, color, in.wp), 1.0);
}
