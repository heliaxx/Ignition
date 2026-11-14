shader_type spatial;
render_mode blend_add, unshaded, cull_disabled, depth_draw_never, fog_disabled;

// The shield bubble, dark until something hits it. Each hit lights a patch of the honeycomb the
// shield is made of: a bright, ragged front spreads out unevenly, the middle burns out to a hole,
// then the whole patch fades. Rebooting sweeps the honeycomb over the whole bubble, nose to
// tail; breaking lights all of it, then its cells flicker out one by one.

uniform vec3 edge_color : source_color = vec3(0.65, 0.92, 1.0);
uniform vec3 fill_color : source_color = vec3(0.1, 0.45, 1.0);
uniform float intensity = 2.5;
// xyz: direction of the hit in the bubble's own (unit sphere) space, w: its age in seconds,
// negative when the slot is unused.
uniform vec4 hits[4];
uniform float hit_duration = 1.0;
uniform float max_radius = 0.40; // how far a patch spreads across the bubble, in radians
uniform float sweep = -1.0;      // 0..1 progress of the reboot sweep, negative when none
uniform float collapse = -1.0;   // 0..1 progress of the break, negative when none
uniform float hex_scale = 75.0;  // roughly how many hexagons fit in a radian, seen from the centre
// How much narrower the bubble is at the front (-z) than at the back, so it follows a ship's
// pointed nose instead of wrapping it in a plain egg.
uniform float nose_taper : hint_range(0.0, 0.9) = 0.45;

varying vec3 sphere_dir;
// The bubble's real stretched shape, in metres. The honeycomb is laid on this, not on the round
// sphere the mesh starts as, so stretching the bubble to fit a ship doesn't squash its hexagons.
varying vec3 shape_pos;

void vertex() {
	sphere_dir = VERTEX;
	VERTEX.x *= 1.0 - nose_taper * (1.0 - VERTEX.z) * 0.5;
	vec3 scale = vec3(length(MODEL_MATRIX[0].xyz), length(MODEL_MATRIX[1].xyz), length(MODEL_MATRIX[2].xyz));
	shape_pos = VERTEX * scale;
}

float hash(vec3 p) {
	p = fract(p * 0.3183099 + 0.1);
	p *= 17.0;
	return fract(p.x * p.y * p.z * (p.x + p.y + p.z));
}

// Smooth 3D value noise, from 0 to 1.
float noise(vec3 x) {
	vec3 i = floor(x);
	vec3 f = fract(x);
	f = f * f * (3.0 - 2.0 * f);
	float bottom = mix(mix(hash(i + vec3(0.0, 0.0, 0.0)), hash(i + vec3(1.0, 0.0, 0.0)), f.x),
		mix(hash(i + vec3(0.0, 1.0, 0.0)), hash(i + vec3(1.0, 1.0, 0.0)), f.x), f.y);
	float top = mix(mix(hash(i + vec3(0.0, 0.0, 1.0)), hash(i + vec3(1.0, 0.0, 1.0)), f.x),
		mix(hash(i + vec3(0.0, 1.0, 1.0)), hash(i + vec3(1.0, 1.0, 1.0)), f.x), f.y);
	return mix(bottom, top, f.z);
}

// A few layers of noise at growing detail, for an uneven, natural pattern.
float fbm(vec3 p) {
	float total = 0.0;
	float strength = 0.5;
	for (int i = 0; i < 4; i++) {
		total += strength * noise(p);
		p *= 2.03;
		strength *= 0.5;
	}
	return total;
}

const vec2 HEX = vec2(1.0, 1.7320508);

// Where p sits inside its hexagon (xy) and which hexagon that is (zw). Hexagons are 1 wide.
vec4 hex_cell(vec2 p) {
	vec4 centers = floor(vec4(p, p - vec2(0.5, 1.0)) / HEX.xyxy) + 0.5;
	vec2 a = p - centers.xy * HEX;
	vec2 b = p - (centers.zw + 0.5) * HEX;
	if (dot(a, a) < dot(b, b)) {
		return vec4(a, centers.xy);
	}
	return vec4(b, centers.zw + 0.5);
}

// 0 at a hexagon's centre, 0.5 on its border.
float hex_edge(vec2 p) {
	p = abs(p);
	return max(dot(p, HEX * 0.5), p.x);
}

// The corners and faces of an icosahedron. The honeycomb is laid across its 20 faces, which
// wraps the whole bubble in one layout that lines up across every seam.
const vec3 ICO_CORNERS[12] = {
	vec3(-1.0, 1.618034, 0.0), vec3(1.0, 1.618034, 0.0), vec3(-1.0, -1.618034, 0.0), vec3(1.0, -1.618034, 0.0),
	vec3(0.0, -1.0, 1.618034), vec3(0.0, 1.0, 1.618034), vec3(0.0, -1.0, -1.618034), vec3(0.0, 1.0, -1.618034),
	vec3(1.618034, 0.0, -1.0), vec3(1.618034, 0.0, 1.0), vec3(-1.618034, 0.0, -1.0), vec3(-1.618034, 0.0, 1.0)
};
const ivec3 ICO_FACES[20] = {
	ivec3(0, 11, 5), ivec3(0, 5, 1), ivec3(0, 1, 7), ivec3(0, 7, 10), ivec3(0, 10, 11),
	ivec3(1, 5, 9), ivec3(5, 11, 4), ivec3(11, 10, 2), ivec3(10, 7, 6), ivec3(7, 1, 8),
	ivec3(3, 9, 4), ivec3(3, 4, 2), ivec3(3, 2, 6), ivec3(3, 6, 8), ivec3(3, 8, 9),
	ivec3(4, 9, 5), ivec3(2, 4, 11), ivec3(6, 2, 10), ivec3(8, 6, 7), ivec3(9, 8, 1)
};
const float ICO_EDGE_ANGLE = 1.1071487; // radians between two neighbouring corners

// The honeycomb cell under d: where d sits inside it (xy, hexagons 1 wide) and a random
// value of its own (z), the same from whichever face it is seen.
vec3 honeycomb_cell(vec3 d) {
	int face = 0;
	float best = -2.0;
	for (int i = 0; i < 20; i++) {
		ivec3 corners = ICO_FACES[i];
		float facing = dot(d, ICO_CORNERS[corners.x] + ICO_CORNERS[corners.y] + ICO_CORNERS[corners.z]);
		if (facing > best) {
			best = facing;
			face = i;
		}
	}
	vec3 a = normalize(ICO_CORNERS[ICO_FACES[face].x]);
	vec3 b = normalize(ICO_CORNERS[ICO_FACES[face].y]);
	vec3 c = normalize(ICO_CORNERS[ICO_FACES[face].z]);

	// Straight out from the centre onto the flat face, then measured in steps along its edges.
	// A whole number of hexagons per edge puts a cell centre on every corner, so the faces match.
	vec3 normal = normalize(a + b + c);
	vec3 on_face = d * dot(a, normal) / dot(d, normal);
	vec3 ab = b - a;
	vec3 ac = c - a;
	vec3 offset = on_face - a;
	float ab_ab = dot(ab, ab);
	float ab_ac = dot(ab, ac);
	float ac_ac = dot(ac, ac);
	float denominator = ab_ab * ac_ac - ab_ac * ab_ac;
	float along_ab = (ac_ac * dot(offset, ab) - ab_ac * dot(offset, ac)) / denominator;
	float along_ac = (ab_ab * dot(offset, ac) - ab_ac * dot(offset, ab)) / denominator;
	float cells_per_edge = max(1.0, round(hex_scale * ICO_EDGE_ANGLE));
	vec2 steps = vec2(along_ab, along_ac) * cells_per_edge;
	vec2 on_grid = vec2(steps.x + 0.5 * steps.y, 0.8660254 * steps.y);

	vec4 cell = hex_cell(on_grid);
	// The random value comes from where the cell's centre lies on the bubble, so a cell cut by
	// a seam gets the same value on both sides.
	vec2 center = on_grid - cell.xy;
	float center_ac = center.y / 0.8660254;
	float center_ab = center.x - 0.5 * center_ac;
	vec3 center_dir = normalize(a + (ab * center_ab + ac * center_ac) / cells_per_edge);
	float random = hash(floor(center_dir * cells_per_edge * 4.0 + 0.5));
	return vec3(cell.xy, random);
}

// honeycomb: the cells' light inside the patch; front: how brightly the cells light its edge.
vec3 hit_light(vec3 d, vec4 hit, vec3 honeycomb, float front) {
	float life = hit.w / hit_duration;
	float angle = acos(clamp(dot(d, hit.xyz), -1.0, 1.0));
	// Each hit gets its own outline, picked by where it landed.
	vec3 seed = hit.xyz * 23.0;

	// The front races out, then slows. Noise warps its outline, more as it spreads, so the
	// patch grows into a ragged blob instead of a circle.
	float radius = max_radius * (1.0 - pow(1.0 - life, 3.0));
	float warp = fbm(d * 3.5 + seed + vec3(life * 1.5)) - 0.5;
	float dist = angle + warp * radius * 1.1;

	float edge_width = 0.03 + 0.05 * life;
	float edge = 1.0 - smoothstep(0.0, edge_width, abs(dist - radius));
	float inside = 1.0 - smoothstep(radius - edge_width, radius, dist);

	// The middle burns out first, leaving a jagged ring that thins away.
	float hole_radius = radius * 0.85 * smoothstep(0.15, 1.0, life);
	float burned = 1.0 - smoothstep(hole_radius - 0.06, hole_radius + 0.06, dist);

	float glow = 0.3 + 0.7 * fbm(d * 8.0 + seed);
	float body = inside * (1.0 - burned) * glow;
	float fade = pow(1.0 - life, 1.5);

	return (edge_color * edge * 1.3 * front + honeycomb * body) * fade;
}

void fragment() {
	vec3 d = normalize(sphere_dir);

	// Glowing hexagon borders over dim cells. Each cell is a little brighter or dimmer than its
	// neighbours, some have dropped out and a few flare, so the honeycomb looks broken up.
	vec3 cell = honeycomb_cell(normalize(shape_pos));
	float border = smoothstep(0.36, 0.47, hex_edge(cell.xy));
	float dropped = step(cell.z, 0.2);
	float flare = smoothstep(0.90, 1.0, cell.z);
	float cell_light = (0.4 + 0.6 * cell.z) * (1.0 - dropped);
	float lines = border * (1.0 - 0.7 * dropped);
	vec3 honeycomb = fill_color * 0.2 * cell_light
		+ mix(fill_color, edge_color, 0.35) * lines * 1.4
		+ mix(fill_color, edge_color, 0.7) * flare * 1.2;
	// The front is built from the same cells: bright where their borders and flares cross it.
	float front = 0.3 + 0.9 * lines + 1.2 * flare;

	vec3 light = vec3(0.0);
	for (int i = 0; i < 4; i++) {
		if (hits[i].w < 0.0 || hits[i].w > hit_duration) {
			continue;
		}
		light += hit_light(d, hits[i], honeycomb, front);
	}
	// Cells light up as the sweep front passes them, each at a slightly different moment so the
	// front is ragged. A cell flares as it lights, then settles to a dim glow until the end fades out.
	if (sweep >= 0.0) {
		float front = mix(-1.3, 1.3, sweep);
		float behind = front - (sphere_dir.z + (cell.z - 0.5) * 0.3);
		float lit = step(0.0, behind);
		float wave = lit * (1.5 * exp(-behind * 6.0) + 0.25);
		float fade_out = 1.0 - smoothstep(0.625, 1.0, sweep);
		light += honeycomb * wave * fade_out;
	}

	// Every cell gives out at its own random moment, blinking on and off just before it goes.
	if (collapse >= 0.0) {
		float own_random = fract(cell.z * 137.31);
		float time_left = 0.2 + 0.8 * own_random - collapse;
		float alive = step(0.0, time_left);
		float blink = step(0.5, fract(collapse * 16.0 + own_random * 7.0));
		float dying = 1.0 - smoothstep(0.0, 0.25, time_left);
		float on = alive * mix(1.0, blink, dying);
		float pulse = 0.35 + 1.2 * exp(-collapse * 12.0);
		light += honeycomb * on * pulse;
	}

	ALBEDO = light * intensity;
}
