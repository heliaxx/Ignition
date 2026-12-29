// A black hole for a sky shader: a ray-marched accretion disk that bends the sky behind it.
// Adapted from "Black Hole Extended" by HyperJragon (MIT) https://godotshaders.com/shader/black-hole-extended/
// The original draws on a sphere mesh and bends the screen texture. In the sky the hole is
// infinitely far away, so it bends sky directions instead, and nearby ships never get smeared
// into the lensing.

group_uniforms BlackHole;
uniform bool black_hole_enabled = true;
uniform vec3 black_hole_direction = vec3(-0.8, 0.35, 0.5);
// In the disk's own units, where its outer edge is 7. Further looks smaller.
uniform float black_hole_distance = 50.0;
// The disk lies across this axis.
uniform vec3 black_hole_axis = vec3(0.0, 1.0, 0.0);
// Seamless, as the disk wraps it around once.
uniform sampler2D black_hole_noise : filter_nearest, repeat_enable;

uniform float spin : hint_range(0.0, 1.0) = 0.4;
uniform float shadow_asymmetry : hint_range(0.0, 1.0) = 0.5;
uniform float shadow_oblateness : hint_range(0.0, 1.0) = 0.5;
uniform float frame_drag_strength : hint_range(0.0, 1.0) = 0.5;
uniform float doppler_beaming = 0.5;
uniform float warp_falloff : hint_range(0.5, 8.0) = 2.5;
uniform float warp_strength : hint_range(0.0, 2.0) = 1.0;
uniform float warp_inner_edge : hint_range(0.0, 0.9) = 0.3;

uniform vec3 color_core : source_color = vec3(0.88, 0.96, 1.00);
uniform float brightness_core : hint_range(0.0, 40.0) = 22.0;
uniform vec3 color_hot : source_color = vec3(0.20, 0.60, 1.00);
uniform float brightness_hot : hint_range(0.0, 20.0) = 10.0;
uniform vec3 color_mid : source_color = vec3(0.05, 0.35, 1.00);
uniform float brightness_mid : hint_range(0.0, 15.0) = 6.5;
uniform vec3 color_cool : source_color = vec3(0.10, 0.45, 0.95);
uniform float brightness_cool : hint_range(0.0, 10.0) = 4.0;
uniform vec3 color_outer : source_color = vec3(0.95, 0.55, 0.15);
uniform float brightness_outer : hint_range(0.0, 10.0) = 2.2;
uniform vec3 color_edge : source_color = vec3(0.7, 0.08, 0.02);
uniform float brightness_edge : hint_range(0.0, 5.0) = 1.1;

uniform float gradient_stop0 : hint_range(0.0, 1.0) = 0.08;
uniform float gradient_stop1 : hint_range(0.0, 1.0) = 0.25;
uniform float gradient_stop2 : hint_range(0.0, 1.0) = 0.55;
uniform float gradient_stop3 : hint_range(0.0, 1.0) = 0.80;
uniform float color_saturation : hint_range(0.0, 3.0) = 1.5;
// What shows where nothing comes through. Black is physical; a dark tint reads as more cinematic.
uniform vec3 shadow_color : source_color = vec3(0.0);

uniform float grav_redshift_strength : hint_range(0.0, 2.0) = 0.85;
uniform float turbulence_strength : hint_range(0.0, 1.0) = 0.28;
uniform float turbulence_scale : hint_range(0.5, 8.0) = 2.5;
uniform float turbulence_speed : hint_range(0.0, 2.0) = 0.35;
// Scales all of the disk's turning. 0 stops it.
uniform float disk_speed : hint_range(0.0, 4.0) = 1.0;
// 0 turns the disk like a plate. 1 turns its inner edge 8 times faster than its outer edge, as orbits do.
uniform float inner_spin : hint_range(0.0, 1.0) = 0.0;
uniform float density_heat_strength : hint_range(0.0, 1.0) = 0.55;
uniform float density_heat_power : hint_range(0.1, 1.0) = 0.3;

uniform float rs : hint_range(0.1, 3.0) = 0.7;

// A star being torn apart, its stream of gas curling into the disk. Sizes are in disk units,
// where the disk's outer edge is 7.
group_uniforms BlackHole.TidalStar;
// The star and its stream.
uniform bool tidal_star_enabled = true;
// The star itself. Off leaves only the stream, as if the star were already swallowed.
uniform bool tidal_star_visible = true;
// Where around the disk the star sits. The stream leaves it in the direction the disk turns.
uniform float tidal_star_angle : hint_range(0.0, 360.0) = 247.0;
// Distance from the hole. Keep it below black_hole_distance, or the star ends up around the camera.
uniform float tidal_star_orbit : hint_range(7.5, 14.0) = 9.0;
uniform float tidal_star_size : hint_range(0.1, 1.5) = 0.4;
// How far the star is drawn out toward its stream. 1 is round.
uniform float tidal_star_stretch : hint_range(1.0, 4.0) = 2.0;
uniform vec3 tidal_star_color : source_color = vec3(1.0, 0.86, 0.66);
uniform float tidal_star_brightness : hint_range(0.0, 20.0) = 2.0;
// How far around the hole the stream curls before it merges into the disk, in degrees.
uniform float tidal_stream_sweep : hint_range(30.0, 300.0) = 180.0;
// Scales the stream's width and thickness.
uniform float tidal_stream_width : hint_range(0.2, 3.0) = 1.0;
// Brightness of the stream away from the star, relative to the star's light.
uniform float tidal_stream_brightness : hint_range(0.0, 4.0) = 1.0;
// 0 is a smooth stream, 1 breaks it into clumps.
uniform float tidal_stream_clumpiness : hint_range(0.0, 1.0) = 1.0;
// How fast the stream flows, in texture widths per second, scaled by disk_speed.
uniform float tidal_stream_speed : hint_range(0.0, 5.0) = 1.5;
// How far along the stream its funnel narrows; longer is a more gradual funnel.
uniform float tidal_funnel_length : hint_range(0.2, 4.0) = 1.2;
group_uniforms;

const float DISK_FADE = 0.15;
const float DISK_OUTER = 7.0;
const float DISK_INNER = 1.75;
const float DISK_GRADIENT_INV = 0.18868;
// The march ends when a ray leaves this sphere, which the disk fits in.
const float BOUND_RADIUS = 8.0;
const vec3 SPIN_AXIS = vec3(0.0, 1.0, 0.0);

// The disk's density falls below 1/10000 of its peak beyond this height.
const float DISK_HALF_THICKNESS = 0.15;
// Gravity's bending fades to nothing here, so rays further out travel almost straight.
const float GRAVITY_RADIUS = 4.0;

// Where the stream's centre ends, inside the disk.
const float STREAM_END = 6.0;
const float STREAM_HEIGHT = 0.058;

// How much faster than its outer edge the disk turns at radius l, minus one.
float disk_spin_up(float l) {
	return pow(DISK_OUTER / max(l, DISK_INNER), 1.5 * inner_spin) - 1.0;
}

// How far the disk has turned, in turns, for two crossfading flow cycles, with their weights.
// spin_up is disk_spin_up() at the sampled radius. Spinning the inner disk faster winds any fixed
// pattern into ever finer spirals, so the extra inner turning restarts every cycle, and the two
// cycles half a period apart hide the restarts.
vec4 disk_turns(float spin_up, float rate) {
	float rigid = TIME * rate;
	if (inner_spin <= 0.0) {
		return vec4(rigid, rigid, 1.0, 0.0);
	}

	float extra_rate = rate * spin_up;
	float inner_extra_rate = rate * (pow(DISK_OUTER / DISK_INNER, 1.5 * inner_spin) - 1.0);
	// The inner edge gains about one turn per cycle, so the spirals never get tight.
	float period = 1.0 / max(inner_extra_rate, 0.05);
	float phase_a = fract(TIME / period);
	float phase_b = fract(TIME / period + 0.5);
	float weight_a = 1.0 - abs(2.0 * phase_a - 1.0);
	return vec4(rigid + extra_rate * phase_a * period, rigid + extra_rate * phase_b * period, weight_a, 1.0 - weight_a);
}

// The disk noise at uv as the disk turns; x_scale is how many texture widths make one turn.
float turning_noise(vec2 uv, vec4 turns, float x_scale) {
	float n = turns.z * texture(black_hole_noise, uv + vec2(turns.x * x_scale, 0.0)).r;
	if (turns.w > 0.0) {
		n += turns.w * texture(black_hole_noise, uv + vec2(turns.y * x_scale, 0.0)).r;
	}
	return n;
}

// Winitzki's approximation of the error function.
float erf_approx(float x) {
	float x2 = x * x;
	return sign(x) * sqrt(1.0 - exp(-x2 * (1.27324 + 0.147 * x2) / (1.0 + 0.147 * x2)));
}

// The mean of exp(-(k y)^2) as y runs from a to b. The disk and stream are thinner than a step,
// so sampling one height per step would show the steps as bands.
float gauss_mean(float a, float b, float k) {
	float span = (b - a) * k;
	if (abs(span) < 0.05) {
		float middle = (a + b) * 0.5 * k;
		return exp(-middle * middle);
	}
	// 0.886227 is sqrt(PI) / 2, from the integral of the Gaussian.
	return 0.886227 * (erf_approx(b * k) - erf_approx(a * k)) / span;
}

// The disk's density over a step that runs from height y_start to y_end.
float accretion_density(float l, float ang, float y_start, float y_end, float spin_up) {
	float n = turning_noise(vec2(0.5 * ang / PI, log(l) * 1.5), disk_turns(spin_up, 0.2 * disk_speed), 1.0);
	float d0 = pow(max(1.0 - l / DISK_OUTER, 0.0) * clamp((l - DISK_INNER) / DISK_FADE + 1.0, 0.0, 1.0), 1.5);
	return d0 * gauss_mean(y_start, y_end, 20.0) * 13.0 * (n + max(0.0, n - 0.65) * 1.5);
}

vec3 temperature_color(float l, float r, float d, float ang, float spin_up) {
	float turb_x = 0.5 * ang / PI;
	float turb_y = log(max(l, 0.01)) * turbulence_scale;
	vec4 turns = disk_turns(spin_up, turbulence_speed * disk_speed);
	float n1 = turning_noise(vec2(turb_x * 0.7 + 0.3, turb_y * 0.5), turns, 0.7);
	float n2 = turning_noise(vec2(turb_x * 1.3 + 0.6, turb_y * 1.1 + 0.4), turns, 1.3);
	float t = clamp((l - DISK_INNER) * DISK_GRADIENT_INV + (n1 * 0.6 + n2 * 0.4 - 0.5) * turbulence_strength, 0.0, 1.0);

	vec3 c0 = color_core  * brightness_core;
	vec3 c1 = color_hot   * brightness_hot;
	vec3 c2 = color_mid   * brightness_mid;
	vec3 c3 = color_cool  * brightness_cool;
	vec3 c4 = color_outer * brightness_outer;
	vec3 c5 = color_edge  * brightness_edge;

	float s0 = gradient_stop0;
	float s1 = gradient_stop1;
	float s2 = gradient_stop2;
	float s3 = gradient_stop3;

	vec3 col = t < s0 ? mix(c0, c1, t / max(s0, 0.001)) :
			t < s1 ? mix(c1, c2, (t - s0) / max(s1 - s0, 0.001)) :
			t < s2 ? mix(c2, c3, (t - s1) / max(s2 - s1, 0.001)) :
			t < s3 ? mix(c3, c4, (t - s2) / max(s3 - s2, 0.001)) :
			mix(c4, c5, (t - s3) / max(1.0 - s3, 0.001));

	col *= 1.0 + density_heat_strength * pow(clamp(d * 0.125, 0.0, 1.0), density_heat_power);

	float redshift_t = 1.0 - 1.0 / (1.0 + grav_redshift_strength * rs / (2.0 * max(r, rs * 0.6)));
	col *= vec3(1.0 + redshift_t * 0.9, 1.0 - redshift_t * 0.4, 1.0 - redshift_t * 0.8);

	float lum = dot(col, vec3(0.2126, 0.7152, 0.0722));
	return mix(vec3(lum), col, color_saturation);
}

// How far from the star's centre its body and the wide start of its funnel reach. Past this the
// funnel has narrowed into the stream's thin layer.
float tidal_star_reach() {
	float funnel_reach = tidal_funnel_length * log(max(28.0 * tidal_star_size / tidal_stream_width, 1.0)) + 0.3;
	return max(tidal_star_size * tidal_star_stretch, funnel_reach);
}

// The torn star at p: its light (rgb) and density (a). The density fades smoothly to nothing at
// the rim, so the march's steps don't show as contour lines.
vec4 tidal_star_body(vec3 p, vec3 torn_star_pos) {
	vec3 outward = torn_star_pos / tidal_star_orbit;
	// The stream's starting direction: around the disk the way it turns, and inward as fast as it falls.
	float fall = (tidal_star_orbit - STREAM_END) / (radians(tidal_stream_sweep) * tidal_star_orbit);
	vec3 lead = normalize(vec3(outward.z, 0.0, -outward.x) - outward * fall);
	vec3 to_star = p - torn_star_pos;
	float along = dot(to_star, lead);
	// Drawn out into a teardrop that runs into the stream.
	float stretch = along > 0.0 ? tidal_star_stretch : min(tidal_star_stretch, 1.2);
	vec3 squeezed = to_star - lead * along * (1.0 - 1.0 / stretch);
	float q = dot(squeezed, squeezed) / (tidal_star_size * tidal_star_size);
	if (q >= 1.0) {
		return vec4(0.0);
	}
	// Darker toward the rim, so it reads as a ball rather than a flat disc.
	float limb = 0.5 + 0.8 * (1.0 - q);
	return vec4(tidal_star_color * tidal_star_brightness * limb, 14.0 * (1.0 - q) * (1.0 - q));
}

// The stream at radius l and angle ang around the disk, over a step that runs from height y_start
// to y_end: its light (rgb) and density (a).
vec4 tidal_stream(float l, float ang, float y_start, float y_end) {
	// How far p is around the disk from the star, in the direction the disk turns.
	float ahead = mod(radians(tidal_star_angle) - ang, TAU);
	float t = ahead / radians(tidal_stream_sweep);
	if (t > 1.0) {
		return vec4(0.0);
	}
	float centre = mix(tidal_star_orbit, STREAM_END, t);
	// Starts from the star's middle as a smooth funnel as wide as the star, narrowing into the stream.
	float from_star = ahead * centre;
	float funnel = exp(-from_star / tidal_funnel_length);
	float width = mix(0.1, 0.7, t) * tidal_stream_width + tidal_star_size * 0.9 * funnel;
	float height = STREAM_HEIGHT * tidal_stream_width + tidal_star_size * 0.7 * funnel;
	float across = (l - centre) / width;
	float n = texture(black_hole_noise, vec2(ahead * 0.6 - TIME * tidal_stream_speed * disk_speed, across * 0.1 + 0.37)).r;
	float clumpy = mix(1.0, 0.15 + 1.7 * smoothstep(0.3, 0.7, n), tidal_stream_clumpiness);
	float clumps = mix(clumpy, 1.0, funnel);
	float fade = smoothstep(0.0, tidal_star_size, from_star) * smoothstep(1.0, 0.6, t);
	float density = 6.0 * exp(-across * across) * gauss_mean(y_start, y_end, 1.0 / height) * clumps * fade;
	// As bright as the star where it leaves it. Where it joins the disk it must be no darker
	// than the disk there, or its clumps show as dark blotches.
	float stream_brightness = mix(0.4 * tidal_stream_brightness, 1.0, funnel);
	vec3 starlight = tidal_star_color * tidal_star_brightness * stream_brightness;
	vec3 light = mix(starlight, color_cool * brightness_cool, t);
	return vec4(light, density);
}

// How far p, at star_dist from the star's centre, can travel without reaching the star's body or
// its stream, using the same shape as tidal_stream().
float tidal_shape_gap(vec3 p, float star_dist) {
	float body_gap = star_dist - tidal_star_size * tidal_star_stretch;
	float ahead = mod(radians(tidal_star_angle) - atan(p.z, p.x), TAU);
	float t = ahead / radians(tidal_stream_sweep);
	if (t > 1.0) {
		return body_gap;
	}
	float centre = mix(tidal_star_orbit, STREAM_END, t);
	float funnel = exp(-ahead * centre / tidal_funnel_length);
	float width = mix(0.1, 0.7, t) * tidal_stream_width + tidal_star_size * 0.9 * funnel;
	float height = STREAM_HEIGHT * tidal_stream_width + tidal_star_size * 0.7 * funnel;
	// Its density is negligible past 3.5 widths and heights from the stream's centre.
	float across_gap = abs(length(p.xz) - centre) - 3.5 * width;
	float up_gap = abs(p.y) - 3.5 * height;
	// The stream curves and widens toward the star, so its edge can be nearer than these
	// straight-line gaps; only part of them is safe to jump.
	return min(body_gap, max(across_gap, up_gap) * 0.4);
}

bool ray_hits_sphere(vec3 origin, vec3 dir, vec3 centre, float radius) {
	vec3 offset = origin - centre;
	float b = dot(offset, dir);
	float h = b * b - (dot(offset, offset) - radius * radius);
	return h > 0.0 && -b + sqrt(h) > 0.0;
}

// Whether the ray passes through the flat ring around the disk plane that the stream lies in.
bool ray_crosses_stream_band(vec3 origin, vec3 dir, float half_thickness, float outer_radius) {
	// The stretch of the ray inside the slab around the disk plane.
	float t_in = 0.0;
	float t_out = 1000000.0;
	if (abs(dir.y) > 0.00001) {
		float t_a = (-half_thickness - origin.y) / dir.y;
		float t_b = (half_thickness - origin.y) / dir.y;
		t_in = max(min(t_a, t_b), 0.0);
		t_out = max(t_a, t_b);
	} else if (abs(origin.y) > half_thickness) {
		return false;
	}
	if (t_out <= t_in) {
		return false;
	}

	// The point of that stretch closest to the disk's axis.
	float t_closest = t_in;
	float flat_length_sq = dot(dir.xz, dir.xz);
	if (flat_length_sq > 0.000001) {
		t_closest = clamp(-dot(origin.xz, dir.xz) / flat_length_sq, t_in, t_out);
	}
	vec2 closest = origin.xz + dir.xz * t_closest;
	return dot(closest, closest) < outer_radius * outer_radius;
}

// Equirectangular lookup for any direction. Godot's SKY_COORDS is a few texels off this, so
// the whole sky should use it, or the lensed area shows a seam where it meets the rest.
vec2 sky_coords(vec3 dir) {
	vec2 uv = vec2(atan(dir.x, -dir.z), acos(clamp(dir.y, -1.0, 1.0)));
	if (uv.x < 0.0) {
		uv.x += TAU;
	}
	return uv / vec2(TAU, PI);
}

// Returns the light the disk adds (rgb) and how much of the sky behind still shows (a).
// sky_dir is the direction that sky comes from, bent by the hole.
vec4 black_hole(vec3 eye_dir, out vec3 sky_dir) {
	sky_dir = eye_dir;
	if (!black_hole_enabled) {
		return vec4(0.0, 0.0, 0.0, 1.0);
	}

	// The hole's own frame: centred on it, with the disk across its Y axis.
	vec3 axis_y = normalize(black_hole_axis);
	vec3 axis_x = normalize(cross(axis_y, abs(axis_y.z) < 0.99 ? vec3(0.0, 0.0, 1.0) : vec3(1.0, 0.0, 0.0)));
	vec3 axis_z = cross(axis_x, axis_y);
	mat3 to_world = mat3(axis_x, axis_y, axis_z);
	mat3 to_local = transpose(to_world);
	vec3 campos = to_local * (-normalize(black_hole_direction) * black_hole_distance);
	vec3 ld = to_local * normalize(eye_dir);

	// Rays that miss the sphere around everything see the plain sky.
	float star_reach = tidal_star_reach();
	float march_radius = BOUND_RADIUS;
	if (tidal_star_enabled) {
		march_radius = max(BOUND_RADIUS, tidal_star_orbit + star_reach);
	}
	float b = dot(campos, ld);
	float c = dot(campos, campos);
	float h = b * b - (c - march_radius * march_radius);
	// A camera closer than the star's orbit starts marching from where it is.
	bool camera_inside = c < march_radius * march_radius;
	if (h < 0.0 || (b > 0.0 && !camera_inside)) {
		return vec4(0.0, 0.0, 0.0, 1.0);
	}

	vec3 torn_star_pos = vec3(cos(radians(tidal_star_angle)), 0.0, sin(radians(tidal_star_angle))) * tidal_star_orbit;
	// Away from the star, the stream's density is negligible outside this band and beyond this height.
	float stream_inner = STREAM_END - 2.1 * tidal_stream_width;
	float stream_outer = tidal_star_orbit + 0.5 * tidal_stream_width;
	float stream_half_thickness = 3.5 * STREAM_HEIGHT * tidal_stream_width;

	// The sphere around the star's orbit is mostly empty, so rays that miss the closer-fitting
	// shapes around the disk, the star and the stream see the plain sky too.
	bool reaches_gas = ray_hits_sphere(campos, ld, vec3(0.0), BOUND_RADIUS);
	if (tidal_star_enabled && !reaches_gas) {
		reaches_gas = ray_hits_sphere(campos, ld, torn_star_pos, star_reach)
				|| ray_crosses_stream_band(campos, ld, stream_half_thickness, stream_outer);
	}
	if (!reaches_gas) {
		return vec4(0.0, 0.0, 0.0, 1.0);
	}

	float entry = max(-b - sqrt(h), 0.0);
	vec3 lp = campos + ld * entry;
	vec3 ld_orig = ld;
	vec3 cam_dir = normalize(campos);

	// The bending fades out toward the rim of the sphere around the disk, so it meets the unbent
	// sky without a seam. Counting the steps from that sphere too keeps the disk sampled as finely
	// with the star on as off.
	float warp_weight = 0.0;
	float travelled = 0.0;
	float h_disk = b * b - (c - BOUND_RADIUS * BOUND_RADIUS);
	if (h_disk > 0.0) {
		vec3 disk_entry = campos + ld * (-b - sqrt(h_disk));
		float face_amount = clamp(dot(normalize(disk_entry), normalize(campos - disk_entry)), 0.0, 1.0);
		warp_weight = pow(face_amount, warp_falloff) * smoothstep(0.0, warp_inner_edge, face_amount);
		travelled = entry + b + sqrt(h_disk);
	}

	vec3 prograde = normalize(cross(SPIN_AXIS, cam_dir));
	float spin_rs = spin * rs;
	float rs_oblate_base = rs * (1.0 - spin * shadow_oblateness * 0.12);

	float T = 1.0;
	vec3 L = vec3(0.0);

	// Enough for a ray through a large star's funnel as well as the disk; most rays stop far sooner.
	for (int i = 0; i < 350; i++) {
		// How far the ray can travel before it meets any gas. Each distance is a lower bound.
		float gas_gap = max(length(lp.xz) - DISK_OUTER, abs(lp.y) - DISK_HALF_THICKNESS);
		if (tidal_star_enabled) {
			float l_now = length(lp.xz);
			float stream_gap = max(max(l_now - stream_outer, stream_inner - l_now), abs(lp.y) - stream_half_thickness);
			float star_dist = length(lp - torn_star_pos);
			float tidal_gap = min(stream_gap, star_dist - star_reach);
			// Inside those loose bounds, the gas's own shape is usually still some way off.
			if (tidal_gap <= 0.0) {
				tidal_gap = tidal_shape_gap(lp, star_dist);
			}
			gas_gap = min(gas_gap, tidal_gap);
		}

		// Away from both the gas and the hole's pull nothing shows and the ray only drifts with
		// frame dragging, so it jumps ahead.
		float empty = min(gas_gap, length(lp) - GRAVITY_RADIUS);
		if (empty > 0.0) {
			vec3 mid = lp + ld * (0.5 * empty);
			float mid_r = length(mid);
			ld = normalize(ld + frame_drag_strength * spin_rs * cross(SPIN_AXIS, mid) / (mid_r * mid_r * mid_r) * empty);
			lp = mid + ld * (0.5 * empty);
			travelled += empty;
		}

		// Grows 0.5% per step through the sphere; set by distance so the jumps don't change it.
		float step_size = 0.05 + 0.005 * max(travelled, 0.0);
		// Rays bend sharply only close to the hole, so further out the steps can be twice as long.
		step_size *= mix(1.0, 2.0, smoothstep(2.0, 4.0, length(lp)));
		// Inside the pull but clear of the gas, a step only has to follow the bending, which weakens
		// with distance. gas_gap was measured before the jump.
		step_size = max(step_size, min(gas_gap - max(empty, 0.0), 0.08 * length(lp)));
		travelled += step_size;
		vec3 step_start = lp;
		lp += ld * step_size;

		float r = length(lp);
		float r2 = r * r;
		vec3 lp_n = lp / r;
		float ld_dot = dot(lp_n, ld);
		float r_clamp = clamp(2.0 - 0.5 * r, 0.0, 1.0);
		vec3 la = (-1.5 * rs * pow(1.0 + ld_dot, 3.0) * r_clamp * r_clamp) / (r2 * r2) * lp;
		ld = normalize(ld + (la + frame_drag_strength * spin_rs * cross(SPIN_AXIS, lp) / (max(r, rs) * max(r2, rs * rs))) * step_size);

		// The disk's and stream's heights are averaged over the whole step, so everything else is
		// sampled at its middle.
		vec3 sp = 0.5 * (step_start + lp);
		float l = length(sp.xz);
		// Closest to the disk plane anywhere along the step, as a long step can cross the whole disk.
		float y_near = min(abs(step_start.y), abs(lp.y));
		if (step_start.y * lp.y < 0.0) {
			y_near = 0.0;
		}

		bool in_disk = y_near < DISK_HALF_THICKNESS && l < DISK_OUTER && l > DISK_INNER - DISK_FADE;
		bool near_star = tidal_star_enabled && length(sp - torn_star_pos) < star_reach;
		bool in_stream = near_star
				|| (tidal_star_enabled && y_near < stream_half_thickness && l > stream_inner && l < stream_outer);
		float ang = 0.0;
		if (in_disk || in_stream) {
			ang = atan(sp.z, sp.x);
		}

		float d = 0.0;
		float spin_up = 0.0;
		if (in_disk) {
			spin_up = disk_spin_up(l);
			d = accretion_density(l, ang, step_start.y, lp.y, spin_up);
		}
		// The torn star's gas: its density, and the light it gives off per unit length.
		float gas = 0.0;
		vec3 gas_light = vec3(0.0);
		if (near_star && tidal_star_visible) {
			vec4 body = tidal_star_body(sp, torn_star_pos);
			gas += body.a;
			gas_light += body.a * body.rgb;
		}
		if (in_stream) {
			vec4 stream = tidal_stream(l, ang, step_start.y, lp.y);
			gas += stream.a;
			gas_light += stream.a * stream.rgb;
		}

		vec3 emitted = gas_light;
		if (in_disk) {
			float beta = clamp(sqrt(rs / max(l, rs)) * 0.7, 0.0, 0.85) * doppler_beaming;
			float beaming = pow(max(1.0 + beta * dot(vec3(-sp.z, 0.0, sp.x) / l, -cam_dir), 0.01), 4.0);
			emitted += d * temperature_color(l, r, d, ang, spin_up) * beaming;
		}

		float polar_proj = dot(lp_n, SPIN_AXIS);
		float effective_rs = rs_oblate_base * (1.0 + spin * shadow_asymmetry * 0.18 * dot(lp_n, prograde))
				+ spin * shadow_oblateness * 0.12 * rs * polar_proj * polar_proj;
		float absorption = d + gas + 10.0 * clamp((effective_rs - r) * 2.0 + 1.0, 0.0, 1.0);
		float step_transmittance = exp(-absorption * step_size);
		// Light given off along the step is dimmed by the rest of the step, so a long step through
		// thick gas adds no more light than the gas can show.
		float glow_length = step_size;
		if (absorption > 0.0001) {
			glow_length = (1.0 - step_transmittance) / absorption;
		}
		L += T * emitted * glow_length;
		T *= step_transmittance;

		bool leaving = r > march_radius && dot(lp, ld) > 0.0;
		if (T <= 0.005 || leaving) break;
	}

	sky_dir = to_world * normalize(mix(ld_orig, ld, warp_weight * warp_strength));
	return vec4(L + (1.0 - T) * shadow_color, T);
}
