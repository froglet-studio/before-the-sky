//#include common
// One invocation per cluster: list the lights whose range touches the cluster's view-space box.
// CPU twin: Koto.Render.Lighting.ClusterGrid.Build.
@group(0) @binding(0) var<uniform> F: Frame;
@group(0) @binding(1) var<storage, read> lights: array<Light>;
@group(0) @binding(2) var<storage, read_write> clusters: array<u32>;

@compute @workgroup_size(64)
fn main(@builtin(global_invocation_id) id: vec3u) {
    let c = id.x;
    if (c >= CLUSTER_X * CLUSTER_Y * CLUSTER_Z) {
        return;
    }
    let x = c % CLUSTER_X;
    let y = (c / CLUSTER_X) % CLUSTER_Y;
    let z = c / (CLUSTER_X * CLUSTER_Y);
    let near = F.clusterA.x;
    let far = F.clusterA.y;
    let nx0 = -1.0 + 2.0 * f32(x) / f32(CLUSTER_X);
    let nx1 = -1.0 + 2.0 * f32(x + 1u) / f32(CLUSTER_X);
    let ny0 = 1.0 - 2.0 * f32(y + 1u) / f32(CLUSTER_Y);
    let ny1 = 1.0 - 2.0 * f32(y) / f32(CLUSTER_Y);
    let d0 = near * pow(far / near, f32(z) / f32(CLUSTER_Z));
    let d1 = near * pow(far / near, f32(z + 1u) / f32(CLUSTER_Z));
    var bmin = vec3f(1e30);
    var bmax = vec3f(-1e30);
    for (var k = 0u; k < 8u; k++) {
        let d = select(d0, d1, (k & 4u) != 0u);
        let nx = select(nx0, nx1, (k & 1u) != 0u);
        let ny = select(ny0, ny1, (k & 2u) != 0u);
        let p = vec3f(nx * d / F.clusterB.x, ny * d / F.clusterB.y, -d);
        bmin = min(bmin, p);
        bmax = max(bmax, p);
    }
    let base = c * CLUSTER_STRIDE;
    var count = 0u;
    let n = u32(F.clusterA.w);
    for (var i = 0u; i < n; i++) {
        let centre = (F.view * vec4f(lights[i].posRange.xyz, 1.0)).xyz;
        let r = lights[i].posRange.w;
        let q = centre - clamp(centre, bmin, bmax);
        if (dot(q, q) <= r * r && count < CLUSTER_STRIDE - 1u) {
            clusters[base + 1u + count] = i;
            count++;
        }
    }
    clusters[base] = count;
}
