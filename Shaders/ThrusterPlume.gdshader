// Drawn on ThrusterFlame's cone, with throttle and intensity set by ShipModel and Fighter.
shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;

// 0 is idle (short and dim), 1 is full boost.
uniform float throttle : hint_range(0.0, 1.0) = 1.0;
// Overall brightness. Above 1 gives glow something to bloom.
uniform float intensity : hint_range(0.0, 6.0) = 1.5;
// Gives each engine its own shimmer.
uniform float seed = 0.0;

uniform vec4 nozzle_color : source_color = vec4(1.0, 1.0, 1.0, 1.0);
uniform vec4 plume_color : source_color = vec4(0.55, 0.7, 1.0, 1.0);
uniform vec4 tail_color : source_color = vec4(0.45, 0.35, 1.0, 1.0);
// Extra brightness right at the nozzle, so it blooms white-hot.
uniform float nozzle_glow : hint_range(0.0, 8.0) = 1.2;
// How quickly the plume thins out towards its sides. Higher is a narrower beam.
uniform float softness : hint_range(0.5, 6.0) = 2.0;
// How strongly the plume flickers. 0 is steady.
uniform float shimmer : hint_range(0.0, 1.0) = 0.15;
// How much the plume breaks up into streaks and wisps. 0 is a smooth gradient.
uniform float streaks : hint_range(0.0, 1.0) = 0.6;
// How fast the streaks flow out of the nozzle.
uniform float flow_speed : hint_range(0.0, 20.0) = 6.0;
// Brightness of the thin hot filament down the middle.
uniform float core_strength : hint_range(0.0, 3.0) = 0.8;
// How far the plume reaches at full boost, as a multiple of the cone mesh's length.
uniform float max_length : hint_range(1.0, 4.0) = 2.0;

// ThrusterFlame's cone: 2 tall, with the nozzle (radius 0.5) at -Y and the tip (0.3) at +Y.
const float HALF_LENGTH = 1.0;
const float NOZZLE_RADIUS = 0.5;
const float TIP_RADIUS = 0.3;
const int STEPS = 8;

varying vec3 local_pos;
varying vec3 local_camera;

// The cone is drawn stretched away from its nozzle by max_length, so the plume can reach
// further than the mesh. Everything else works on the unstretched cone.
vec3 unstretch(vec3 p) {
	return vec3(p.x, -HALF_LENGTH + (p.y + HALF_LENGTH) / max_length, p.z);
}

void vertex() {
	VERTEX.y = -HALF_LENGTH + (VERTEX.y + HALF_LENGTH) * max_length;
	local_pos = unstretch(VERTEX);
	local_camera = unstretch((inverse(MODEL_MATRIX) * vec4(INV_VIEW_MATRIX[3].xyz, 1.0)).xyz);
}

float cone_radius(float y) {
	return mix(NOZZLE_RADIUS, TIP_RADIUS, (y + HALF_LENGTH) / (2.0 * HALF_LENGTH));
}

bool inside_cone(vec3 p) {
	return abs(p.y) < HALF_LENGTH && length(p.xz) < cone_radius(p.y);
}

// How far a ray from p runs before it leaves the cylinder around the cone.
float exit_distance(vec3 p, vec3 dir) {
	float side = 1e3;
	float a = dot(dir.xz, dir.xz);
	if (a > 1e-6) {
		float b = dot(p.xz, dir.xz);
		float c = dot(p.xz, p.xz) - NOZZLE_RADIUS * NOZZLE_RADIUS;
		side = (-b + sqrt(max(b * b - a * c, 0.0))) / a;
	}
	float end = dir.y > 0.0 ? (HALF_LENGTH - p.y) / dir.y : (-HALF_LENGTH - p.y) / min(dir.y, -1e-6);
	return max(min(side, end), 0.0);
}

float hash(vec3 p) {
	p = fract(p * 0.3183099 + 0.1);
	p *= 17.0;
	return fract(p.x * p.y * p.z * (p.x + p.y + p.z));
}

// Smooth random value between 0 and 1 that changes gradually through space.
float value_noise(vec3 p) {
	vec3 cell = floor(p);
	vec3 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	float bottom = mix(mix(hash(cell), hash(cell + vec3(1, 0, 0)), f.x),
			mix(hash(cell + vec3(0, 1, 0)), hash(cell + vec3(1, 1, 0)), f.x), f.y);
	float top = mix(mix(hash(cell + vec3(0, 0, 1)), hash(cell + vec3(1, 0, 1)), f.x),
			mix(hash(cell + vec3(0, 1, 1)), hash(cell + vec3(1, 1, 1)), f.x), f.y);
	return mix(bottom, top, f.z);
}

// The plume's coloured glow at one point inside the cone.
vec3 plume_glow(vec3 p, float plume_length) {
	// 0 at the nozzle, 1 at the far end of the mesh.
	float t = (p.y + HALF_LENGTH) / (2.0 * HALF_LENGTH);
	if (t < 0.0 || t > 1.0) {
		return vec3(0.0);
	}
	float from_axis = length(p.xz) / cone_radius(p.y);
	if (from_axis >= 1.0) {
		return vec3(0.0);
	}

	float along = t / plume_length;
	float fade = pow(clamp(1.0 - along, 0.0, 1.0), 2.0);
	float hot = 1.0 + nozzle_glow * exp(-along * 20.0);
	float density = pow(1.0 - from_axis * from_axis, softness) * fade * hot;

	vec3 color = mix(nozzle_color.rgb, plume_color.rgb, smoothstep(0.0, 0.25, along));
	color = mix(color, tail_color.rgb, smoothstep(0.3, 1.0, along));

	float core = exp(-from_axis * from_axis * 30.0) * pow(clamp(1.0 - along * 1.4, 0.0, 1.0), 2.0) * core_strength;
	return color * density + nozzle_color.rgb * core;
}

void fragment() {
	// Grows faster near full throttle, so boost stands out from normal thrust.
	float plume_length = mix(0.2, 1.0, throttle * throttle);

	// Walk through the plume from where the view enters it, adding up the glow on the way, so it
	// looks solid from any angle, including straight up the exhaust. The near side is the entry,
	// since the far side can be tucked inside the hull. With the camera inside the plume there is
	// no near side, so the walk starts at the camera and ends at the far side.
	vec3 view_dir = normalize(local_pos - local_camera);
	vec3 start = local_pos;
	float span = exit_distance(local_pos, view_dir);
	if (!FRONT_FACING) {
		if (!inside_cone(local_camera)) {
			discard;
		}
		start = local_camera;
		span = length(local_pos - local_camera);
	}
	vec3 step_vec = view_dir * span / float(STEPS);
	vec3 glow = vec3(0.0);
	for (int i = 0; i < STEPS; i++) {
		glow += plume_glow(start + step_vec * (float(i) + 0.5), plume_length);
	}
	glow *= span / float(STEPS);

	// Streaks: noise stretched along the plume and flowing outward. Taken once per pixel at the
	// middle of the walk, since noise added up through the volume averages out into a blur.
	// "Sideways" is across the plume as the camera sees it, so streaks run along its length.
	vec3 middle = start + view_dir * span * 0.5;
	vec2 sideways_dir = normalize(vec2(-view_dir.z, view_dir.x) + vec2(1e-5, 0.0));
	float sideways = dot(middle.xz, sideways_dir) / cone_radius(middle.y);
	float along = (middle.y + HALF_LENGTH) / (2.0 * HALF_LENGTH) / plume_length;
	vec3 q = vec3(sideways * 7.0, along * 2.5 - TIME * flow_speed * 0.4, seed);
	float n = value_noise(q) * 0.65 + value_noise(q * vec3(2.3, 1.7, 1.0) + 13.7) * 0.35;
	glow *= mix(1.0, 0.2 + 1.6 * n, streaks * mix(0.3, 1.0, clamp(along, 0.0, 1.0)));

	float flicker = 1.0 + shimmer * 0.5 * (sin(TIME * 41.0 + seed) + sin(TIME * 23.0 + seed * 1.7)) * 0.5;
	ALBEDO = glow * intensity * flicker;
}
