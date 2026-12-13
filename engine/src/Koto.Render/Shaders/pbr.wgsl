// The surface model: GGX + height-correlated Smith + Schlick, Lambert diffuse. CPU twin: Koto.Render.Lighting.Brdf.

fn schlick(f0: vec3f, c: f32) -> vec3f {
    return f0 + (vec3f(1.0) - f0) * pow(1.0 - c, 5.0);
}

fn brdf(n: vec3f, v: vec3f, l: vec3f, base: vec3f, roughness: f32, metallic: f32) -> vec3f {
    let nl = dot(n, l);
    let nv = dot(n, v);
    if (nl <= 0.0 || nv <= 0.0) {
        return vec3f(0.0);
    }
    let h = normalize(v + l);
    let nh = max(dot(n, h), 0.0);
    let vh = max(dot(v, h), 0.0);
    let a = max(roughness * roughness, 0.002);
    let a2 = a * a;
    let dd = nh * nh * (a2 - 1.0) + 1.0;
    let d = a2 / (PI * dd * dd);
    let vis = 0.5 / (nl * sqrt(nv * nv * (1.0 - a2) + a2) + nv * sqrt(nl * nl * (1.0 - a2) + a2));
    let f0 = mix(vec3f(0.04), base, metallic);
    let f = f0 + (vec3f(1.0) - f0) * pow(1.0 - vh, 5.0);
    let kd = (vec3f(1.0) - schlick(f0, nv)) * (vec3f(1.0) - schlick(f0, nl)) / max(vec3f(1.0) - f0, vec3f(1e-4));
    let diffuse = kd * (1.0 - metallic) * base / PI;
    return diffuse + f * (d * vis);
}

fn envScaleBias(nv: f32, roughness: f32) -> vec2f {
    let c0 = vec4f(-1.0, -0.0275, -0.572, 0.022);
    let c1 = vec4f(1.0, 0.0425, 1.04, -0.04);
    let r = roughness * c0 + c1;
    let a004 = min(r.x * r.x, exp2(-9.28 * nv)) * r.x + r.y;
    return vec2f(-1.04, 1.04) * a004 + r.zw;
}
