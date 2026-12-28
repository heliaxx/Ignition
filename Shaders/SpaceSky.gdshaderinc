// The space sky: a skybox texture with a sun, a planet with an atmosphere, and rings. Shared by
// SpaceShader and SpaceShaderBlackHole, which differ only in whether BLACK_HOLE is defined.

group_uniforms Sky;
uniform sampler2D sky_tex: source_color, filter_linear, hint_default_black;
// Grading for the texture, so one texture can set several moods.
uniform float sky_energy: hint_range(0.0, 4.0, 0.01) = 1.0;
uniform vec3 sky_tint: source_color = vec3(1.0);
uniform float sky_saturation: hint_range(0.0, 2.0, 0.01) = 1.0;
uniform float sky_hue_shift: hint_range(-180.0, 180.0, 0.1) = 0.0;

group_uniforms Star;
uniform bool star_enabled = true;
uniform vec3 star_pos = vec3(0.0);
uniform vec3 star_color: source_color = vec3(1.0, 0.62, 0.28);
uniform vec3 star_core_color: source_color = vec3(1.0, 0.95, 0.86);
uniform float star_disc_size: hint_range(0.0005, 0.08, 0.0001) = 0.008;
uniform float star_disc_softness: hint_range(0.05, 2.0, 0.01) = 0.45;
uniform float star_halo_strength: hint_range(0.0, 8.0, 0.01) = 1.4;
uniform float star_halo_falloff: hint_range(2.0, 256.0, 0.1) = 18.0;
uniform float star_glare_strength: hint_range(0.0, 4.0, 0.01) = 0.22;

group_uniforms Planet;
uniform bool planet_enabled = true;
uniform sampler2D planet_albedo_tex: source_color, filter_linear, hint_default_black;
uniform sampler2D planet_night_tex: source_color, filter_linear, hint_default_black;
uniform vec3 planet_direction = vec3(-0.55, 0.12, -0.82);
uniform float planet_distance = 24.0;
uniform float planet_radius = 6.2;
uniform float planet_rotation = 0.0;
uniform vec3 planet_tint: source_color = vec3(1.0);
uniform float planet_night_strength: hint_range(0.0, 4.0, 0.01) = 0.75;
// White cloud cover laid over the albedo, which also hides the night lights beneath it.
uniform sampler2D planet_clouds_tex: filter_linear, hint_default_black;
uniform float planet_clouds_strength: hint_range(0.0, 1.0, 0.01) = 0.0;

group_uniforms Planet.Atmosphere;
uniform vec3 atmosphere_color: source_color = vec3(0.24, 0.48, 1.0);
uniform float atmosphere_strength: hint_range(0.0, 4.0, 0.01) = 0.9;
uniform float atmosphere_falloff: hint_range(0.5, 16.0, 0.01) = 5.2;
// What the glow turns to along the terminator, where sunlight crosses the most air; black leaves it out.
uniform vec3 atmosphere_sunset_color: source_color = vec3(0.0);

group_uniforms Rings;
uniform bool ring_enabled = false;
uniform sampler2D ring_texture: filter_linear, hint_default_white;
uniform vec3 ring_normal = vec3(0.0, 1.0, 0.0);
uniform float ring_inner_radius: hint_range(0.1, 20.0, 0.1) = 7.0;
uniform float ring_outer_radius: hint_range(0.1, 30.0, 0.1) = 12.0;
uniform vec3 ring_color: source_color = vec3(0.7, 0.65, 0.55);
uniform float ring_opacity: hint_range(0.0, 1.0, 0.01) = 0.6;

#ifdef BLACK_HOLE
#include "res://Shaders/BlackHole.gdshaderinc"
#endif

struct RayHit {
	bool is_hit;
	vec3 normal;
	vec3 hit_point;
};

RayHit hit_sphere(vec3 ray_origin, vec3 ray_dir, vec3 sphere_center, float sphere_radius) {
	RayHit ray_hit;
	ray_hit.is_hit = false;
	vec3 oc = ray_origin - sphere_center;
	float a =  dot(ray_dir, ray_dir);
	float b = 2.0 * dot(oc, ray_dir);
	float c = dot (oc, oc) - sphere_radius * sphere_radius;
	float delta = b * b - 4.0 * a * c;
	if (delta < 0.0) {
		return ray_hit;
	}
	float root = sqrt(delta);
	float t1 = (-b - root) / (2.0 * a);
	float t2 = (-b + root) / (2.0 * a);
	float t_near = min(t1, t2);
	float t_far = max(t1, t2);
	if (t_near < 0.0) {
		if (t_far >= 0.0) {
			t_near = 0.0;
		} else {
			return ray_hit;
		}
	}
	ray_hit.hit_point = fma(ray_dir, vec3(t_near), ray_origin);
	ray_hit.normal = normalize(ray_hit.hit_point - sphere_center);
	ray_hit.is_hit = true;
	return ray_hit;
}

// Ring intersection: returns hit info for a flat disc/ring around a center point
struct RingHit {
	bool is_hit;
	vec3 hit_point;
	float ring_u; // 0-1 from inner to outer radius
};

RingHit hit_ring(vec3 ray_origin, vec3 ray_dir, vec3 ring_center, vec3 ring_normal_dir, float inner_r, float outer_r) {
	RingHit ring_hit;
	ring_hit.is_hit = false;

	// Ray-plane intersection
	float denom = dot(ring_normal_dir, ray_dir);
	if (abs(denom) < 0.0001) {
		return ring_hit; // Ray parallel to ring plane
	}

	float t = dot(ring_center - ray_origin, ring_normal_dir) / denom;
	if (t < 0.0) {
		return ring_hit; // Ring behind camera
	}

	vec3 hit_point = ray_origin + ray_dir * t;
	float dist = length(hit_point - ring_center);

	if (dist >= inner_r && dist <= outer_r) {
		ring_hit.is_hit = true;
		ring_hit.hit_point = hit_point;
		ring_hit.ring_u = (dist - inner_r) / (outer_r - inner_r);
	}
	return ring_hit;
}

vec2 get_spherical_uv(vec3 point_on_sphere, float rotation) {
vec3 n = normalize(point_on_sphere);
float theta = atan(n.z, n.x);
float phi = acos(n.y);
theta += rotation;
float u = (theta + PI) / TAU;
float v = phi / PI;
return vec2(u, v);
}

// Faint on the night side and brightest where sunlight grazes the limb. With the sun behind the
// planet the whole rim lights up, as an atmosphere scatters light mostly forwards.
vec3 atmosphere_glow(vec3 n, float ndotl, vec3 view_dir, vec3 to_sun) {
	float rim = pow(1.0 - max(dot(n, -view_dir), 0.0), atmosphere_falloff);
	float sunlit = smoothstep(-0.3, 0.4, ndotl);
	float backlit = pow(max(dot(view_dir, to_sun), 0.0), 6.0);
	float sunset = 0.0;
	if (any(greaterThan(atmosphere_sunset_color, vec3(0.0)))) {
		sunset = sunlit * (1.0 - sunlit) * 4.0;
	}
	vec3 tint = mix(atmosphere_color, atmosphere_sunset_color, sunset);
	return tint * (0.1 + 0.9 * sunlit + 2.0 * backlit) * rim * atmosphere_strength;
}

// The share of sunlight that reaches a point on the planet through the rings.
float light_through_rings(vec3 point, vec3 to_sun, vec3 planet_center) {
	if (!ring_enabled) {
		return 1.0;
	}
	RingHit hit = hit_ring(point, to_sun, planet_center, normalize(ring_normal), ring_inner_radius, ring_outer_radius);
	if (!hit.is_hit) {
		return 1.0;
	}
	return 1.0 - ring_opacity * texture(ring_texture, vec2(hit.ring_u, 0.5)).a;
}

vec3 graded_sky(vec2 uv) {
	vec3 c = texture(sky_tex, uv).rgb;
	// Rotating the colour about the grey axis turns the hue and leaves greys as they are.
	float angle = radians(sky_hue_shift);
	vec3 grey_axis = vec3(0.57735);
	c = c * cos(angle) + cross(grey_axis, c) * sin(angle) + grey_axis * dot(grey_axis, c) * (1.0 - cos(angle));
	float luma = dot(c, vec3(0.2126, 0.7152, 0.0722));
	c = mix(vec3(luma), c, sky_saturation);
	return max(c, vec3(0.0)) * sky_tint * sky_energy;
}

vec3 compute_Lighting(vec3 normal, vec3 light_dir) {
	return vec3(max(dot(normal, -light_dir), 0.0));
}

void sky() {
	if(AT_CUBEMAP_PASS) {
		COLOR = graded_sky(SKY_COORDS);
	} else {
#ifdef BLACK_HOLE
		vec3 sky_dir;
		vec4 hole = black_hole(EYEDIR, sky_dir);
		// Lensing needs the exact lookup; without it SKY_COORDS keeps matching the cubemap pass.
		vec2 sky_uv = black_hole_enabled ? sky_coords(sky_dir) : SKY_COORDS;
		COLOR = hole.rgb + hole.a * graded_sky(sky_uv);
#else
		COLOR = graded_sky(SKY_COORDS);
#endif
		vec3 light_dir = normalize(star_pos);
		// The sun is drawn towards -star_pos, so that is where its light comes from.
		vec3 to_sun = -light_dir;
		vec3 view_dir = normalize(EYEDIR);
		bool hit_planet = false;
		float planet_t = 1e10; // Distance to planet hit
		vec3 planet_color_result = vec3(0.0);
		vec3 planet_center = normalize(planet_direction) * planet_distance;

		if (planet_enabled) {
			RayHit planet_hit = hit_sphere(vec3(0.0), view_dir, planet_center, planet_radius);
			if (planet_hit.is_hit) {
				hit_planet = true;
				planet_t = length(planet_hit.hit_point);
				vec3 n = planet_hit.normal;
				vec2 planet_uv = get_spherical_uv(n, planet_rotation);
				float ndotl = dot(n, to_sun);
				float cloud = texture(planet_clouds_tex, planet_uv).r * planet_clouds_strength;
				vec3 albedo = mix(texture(planet_albedo_tex, planet_uv).rgb * planet_tint, vec3(1.0), cloud);
				// Wrapping the light a little past the terminator softens it, as an atmosphere does.
				float diffuse = clamp((ndotl + 0.1) / 1.1, 0.0, 1.0);
				float sunlight = diffuse * light_through_rings(planet_hit.hit_point, to_sun, planet_center);
				vec3 day_color = albedo * (0.02 + sunlight * 1.25);
				float night = 1.0 - smoothstep(-0.15, 0.05, ndotl);
				vec3 night_mask = texture(planet_night_tex, planet_uv).rgb;
				vec3 night_color = night_mask * night * (1.0 - cloud) * planet_night_strength;
				planet_color_result = day_color + night_color + atmosphere_glow(n, ndotl, view_dir, to_sun);
			}
		}

		// Ring rendering
		bool hit_ring_result = false;
		float ring_t = 1e10;
		vec3 ring_color_result = vec3(0.0);
		float ring_alpha = 0.0;

		if (ring_enabled && planet_enabled) {
			vec3 norm_ring_normal = normalize(ring_normal);

			RingHit r_hit = hit_ring(vec3(0.0), view_dir, planet_center, norm_ring_normal, ring_inner_radius, ring_outer_radius);
			if (r_hit.is_hit) {
				hit_ring_result = true;
				ring_t = length(r_hit.hit_point);

				// Sample ring texture (u = radial position 0-1)
				vec4 ring_tex = texture(ring_texture, vec2(r_hit.ring_u, 0.5));
				ring_alpha = ring_opacity * ring_tex.a;

				float sun_side = dot(norm_ring_normal, to_sun);
				float eye_side = dot(norm_ring_normal, -r_hit.hit_point);
				float ring_light;
				if (sun_side * eye_side > 0.0) {
					ring_light = abs(sun_side) * 0.6 + 0.4;
				} else {
					// The unlit face shows only light that gets through, which is brightest towards the sun.
					ring_light = 0.15 + 1.2 * pow(max(dot(view_dir, to_sun), 0.0), 4.0);
				}
				if (hit_sphere(r_hit.hit_point, to_sun, planet_center, planet_radius).is_hit) {
					ring_light *= 0.15; // In the planet's shadow
				}
				ring_color_result = ring_color * ring_tex.rgb * ring_light;
			}
		}

		// Composite: planet and ring with depth ordering
		if (hit_planet && hit_ring_result) {
			if (ring_t < planet_t) {
				// Ring in front of planet
				COLOR = mix(planet_color_result, ring_color_result, ring_alpha);
			} else {
				// Ring behind planet - planet fully occludes
				COLOR = planet_color_result;
			}
		} else if (hit_planet) {
			COLOR = planet_color_result;
		} else if (hit_ring_result) {
			// Ring visible, blend with sky
			COLOR = mix(COLOR, ring_color_result, ring_alpha);
		}

		if (star_enabled && !hit_planet) {
			float sun_alignment = max(dot(view_dir, to_sun), 0.0);
			float disc_edge = 1.0 - star_disc_size;
			float disc = smoothstep(disc_edge, min(1.0, disc_edge + star_disc_size * max(star_disc_softness, 0.001)), sun_alignment);
			float core = pow(disc, 2.2);
			float halo = pow(sun_alignment, star_halo_falloff) * star_halo_strength;
			float glare = pow(sun_alignment, max(2.0, star_halo_falloff * 0.35)) * star_glare_strength;
			vec3 star_render = halo * star_color + core * star_core_color + glare * star_color;
			COLOR += star_render;
		}
	}
}
