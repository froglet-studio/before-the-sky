// Koto renderer: what every pass shares. Layouts match Koto.Render's FrameData (one std430-like block, all vec4).

struct Frame {
    view: mat4x4f,
    proj: mat4x4f,
    viewProj: mat4x4f,
    invViewProj: mat4x4f,
    camPos: vec4f,        // xyz, w: unused
    screen: vec4f,        // width, height, 1/width, 1/height
    clusterA: vec4f,      // near, far, log(far/near), light count
    clusterB: vec4f,      // projection x scale, y scale
    sunDir: vec4f,        // toward the sun; w: 1 when shadows are on
    sunColor: vec4f,
    zenith: vec4f,        // w: sun glow
    horizon: vec4f,
    ground: vec4f,
    fog: vec4f,           // rgb, density
    fogB: vec4f,          // height falloff, ambient, exposure, bloom
    splits: vec4f,        // where each cascade ends, metres
    shadowB: vec4f,       // resolution, normal offset in texels
    cascades: array<mat4x4f, 4>,
    sh: array<vec4f, 9>,
}

struct Obj {
    model: mat4x4f,
    normalM: mat4x4f,
    base: vec4f,
    params: vec4f,        // roughness, metallic, emissive strength
    emissive: vec4f,
}

struct Light {
    posRange: vec4f,
    color: vec4f,         // rgb times intensity; w: 0 point, 1 spot
    dirCone: vec4f,       // spot direction, cos(outer)
    extra: vec4f,         // cos(inner)
}

const CLUSTER_X: u32 = 16u;
const CLUSTER_Y: u32 = 9u;
const CLUSTER_Z: u32 = 24u;
const CLUSTER_STRIDE: u32 = 128u;
const PI: f32 = 3.14159265;

fn skyRadiance(F: Frame, d: vec3f) -> vec3f {
    let t = clamp(d.y, 0.0, 1.0);
    var c = mix(F.horizon.rgb, F.zenith.rgb, pow(max(t, 1e-6), 0.45));
    let g = clamp(-d.y * 4.0, 0.0, 1.0);
    c = mix(c, F.ground.rgb, g);
    let mu = max(dot(d, F.sunDir.xyz), 1e-4);
    return c + F.sunColor.rgb * (F.zenith.w * (pow(mu, 8.0) + 0.5 * pow(mu, 64.0)));
}

fn shIrradiance(F: Frame, n: vec3f) -> vec3f {
    var e = F.sh[0].rgb * 0.282095;
    e += F.sh[1].rgb * (0.488603 * n.y);
    e += F.sh[2].rgb * (0.488603 * n.z);
    e += F.sh[3].rgb * (0.488603 * n.x);
    e += F.sh[4].rgb * (1.092548 * n.x * n.y);
    e += F.sh[5].rgb * (1.092548 * n.y * n.z);
    e += F.sh[6].rgb * (0.315392 * (3.0 * n.z * n.z - 1.0));
    e += F.sh[7].rgb * (1.092548 * n.x * n.z);
    e += F.sh[8].rgb * (0.546274 * (n.x * n.x - n.y * n.y));
    return max(e, vec3f(0.0));
}

// exponential height fog, integrated along the ray from the camera
fn applyFog(F: Frame, color: vec3f, worldPos: vec3f) -> vec3f {
    let toP = worldPos - F.camPos.xyz;
    let dist = length(toP);
    let k = F.fogB.x;
    var amount = F.fog.w * exp(-k * F.camPos.y) * dist;
    let kh = k * toP.y;
    if (abs(kh) > 1e-4) {
        amount = amount * (1.0 - exp(-kh)) / kh;
    }
    let f = 1.0 - exp(-max(amount, 0.0));
    let dir = toP / max(dist, 1e-4);
    let glow = pow(max(dot(dir, F.sunDir.xyz), 1e-4), 8.0);
    return mix(color, F.fog.rgb + F.sunColor.rgb * (0.05 * glow), f);
}

fn fullscreen(i: u32) -> vec4f {
    let uv = vec2f(f32((i << 1u) & 2u), f32(i & 2u));
    return vec4f(uv * 2.0 - 1.0, 1.0, 1.0);
}
