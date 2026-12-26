//! Bake the game-visible part of Matsynth materials into one linear RGBA lookup.
use image::{Rgba, RgbaImage};
use matsynth::{
    cloth,
    field::{Field, par_rows},
    material::Material,
    presets,
    solid::{self, At, Matter},
};
use std::{fs, path::Path};

const SEED: u32 = 1337;

// The solid and cloth generators evaluate an infinite surface. Cross-fade a
// short strip into the next period *before* deriving normals and horizon AO.
fn tile(n: usize, size_m: f32, sample: impl Fn(f32, f32, f32) -> [f32; 5] + Sync) -> Material {
    let px = size_m / n as f32;
    let axis = |i: usize| {
        let u = (i as f32 + 0.5) / n as f32;
        let t = ((u - 0.84) / 0.16).clamp(0., 1.);
        let w = t * t * (3. - 2. * t);
        [((u - 0.5) * size_m, 1. - w), ((u - 1.5) * size_m, w)]
    };
    let mut data = vec![[0.; 5]; n * n];
    par_rows(&mut data, n, |y, row| {
        for (x, out) in row.iter_mut().enumerate() {
            for (u, wx) in axis(x) {
                for (v, wy) in axis(y) {
                    if wx * wy > 0. {
                        for (dst, value) in out.iter_mut().zip(sample(u, v, px)) {
                            *dst += wx * wy * value;
                        }
                    }
                }
            }
        }
    });
    let field = |channel: usize| Field {
        n,
        d: data.iter().map(|p| p[channel]).collect(),
    };
    Material {
        n,
        size_m,
        albedo: data.iter().map(|p| [p[0], p[1], p[2]]).collect(),
        rough: field(3),
        height: field(4),
    }
}

// Mean-centre variation so the game's palette and dry/wet BRDF keep
// controlling colour and mean roughness. Never amplify a constant channel.
fn variation(field: &Field, floor: f32) -> impl Fn(usize) -> f32 + '_ {
    let mean = (field.d.iter().map(|&x| x as f64).sum::<f64>() / field.d.len() as f64) as f32;
    let variance = field.d.iter().map(|x| (x - mean).powi(2)).sum::<f32>() / field.d.len() as f32;
    let scale = variance.sqrt().max(floor);
    move |i| ((field.d[i] - mean) / scale).clamp(-3., 3.)
}

fn pack(m: Material) -> RgbaImage {
    let n = m.n;
    let normal = m.normals();
    let ao = m.ao();
    let luma = Field::from_fn(n, |x, y| {
        let [r, g, b] = m.albedo[y * n + x];
        0.2126 * r + 0.7152 * g + 0.0722 * b
    });
    let tone = variation(&luma, luma.mean() * 0.035);
    let rough = variation(&m.rough, 0.005);
    let rms = (normal
        .iter()
        .map(|p| p[0] * p[0] + p[1] * p[1])
        .sum::<f32>()
        / (n * n) as f32)
        .sqrt();
    let gain = (0.30 / rms.max(0.001)).min(90.);
    // Microfacets scatter more in the recesses of a brushed or woven finish,
    // even when the generator assigns one bulk roughness to the whole piece.
    let relief = variation(&m.height, 0.000001);
    let open = variation(&ao, 0.01);
    RgbaImage::from_fn(n as u32, n as u32, |x, y| {
        let i = y as usize * n + x as usize;
        // Image rows point along +V here, opposite Matsynth's OpenGL normal Y.
        let [nx, ny, _] = normal[i];
        let light = (0.75 + tone(i) * 0.08) * (0.4 + 0.6 * ao.d[i]);
        Rgba(
            [
                0.5 + 0.5 * nx * gain,
                0.5 - 0.5 * ny * gain,
                0.5 + rough(i) * 0.13 - relief(i) * 0.045 - open(i) * 0.025,
                light,
            ]
            .map(|v| {
                assert!(v.is_finite());
                (v.clamp(0., 1.) * 255.).round() as u8
            }),
        )
    })
}

// Several fitted asphalt presets use large rectangular stone courses.
// Keep the calibrated finish but build the binder from 12-22 mm aggregate.
fn street(name: &str, n: usize, stones: f32, wear: f32) -> Material {
    use matsynth::{
        masonry,
        noise::{fbm, smooth},
        preset::Engine,
    };
    let mut preset = presets::get(name).unwrap();
    let mut binder = masonry::asphalt(SEED as u64);
    binder.courses = stones;
    binder.wet = 0.; // the game adds a dynamic water film
    binder.size_m = *preset.size_m();
    binder.rough_amp += wear * 0.0007;
    preset.engine = Engine::Masonry(binder);
    let mut m = preset.grow(n);
    // Weathered seams disrupt the fine aggregate. Both noise fields wrap.
    for i in 0..n * n {
        let u = (i % n) as f32 / n as f32;
        let v = (i / n) as f32 / n as f32;
        let edge = fbm(u, v, 4, 6, 0.82, SEED + 7).abs();
        let mask = fbm(u, v, 3, 4, 0.7, SEED + 11);
        let crack = (1. - smooth(0., 0.034, edge)) * smooth(0.34 - wear * 0.24, 0.45, mask);
        m.height.d[i] -= crack * 0.003;
        m.albedo[i] = m.albedo[i].map(|c| c * (1. - 0.58 * crack));
        m.rough.d[i] += 0.13 * crack;
    }
    m
}

fn main() {
    let out = Path::new(env!("CARGO_MANIFEST_DIR")).join("../../assets/shader/matsynth");
    let check = std::env::args().nth(1).as_deref() == Some("--check");
    fs::create_dir_all(&out).unwrap();
    let bake = |name: &str, material: Material| {
        let path = out.join(format!("{name}.png"));
        println!("{name}  {}px  {}m", material.n, material.size_m);
        let pixels = pack(material);
        if check {
            let saved = image::open(&path).unwrap().into_rgba8();
            assert!(saved == pixels, "{name} needs rebaking");
        } else {
            pixels.save(path).unwrap();
        }
    };
    for (name, stones, wear) in [
        ("asphalt_01", 164., 0.38),
        ("worn_asphalt", 98., 0.92),
        ("asphalt_03", 122., 0.65),
    ] {
        bake(name, street(name, 512, stones, wear));
    }
    for (name, n) in [
        ("sand_01", 512),
        ("white_stucco", 512),
        ("worn_plaster_wall", 512),
        ("grass_ground", 512),
        ("tree_bark_03", 256),
    ] {
        let mut preset = presets::get(name).unwrap();
        *preset.seed() = SEED as u64;
        bake(name, preset.grow(n));
    }
    for (kind, n, size, wear) in [
        (Matter::Concrete, 512, 1.56, 0.12),
        (Matter::Floorboard, 512, 1.8, 0.42),
        (Matter::BrushedSteel, 256, 0.32, 0.18),
        // Fine gloss variation only. The vehicle shader supplies the paint tint and wear.
        (Matter::Tile, 256, 0.24, 0.0),
    ] {
        let mut m = tile(n, size, |x, y, px| {
            let point = At {
                p: [x, y, 0.01],
                half: [size, size, 0.01],
                seed: SEED,
                px,
                wear,
                ..At::default()
            };
            let s = solid::look(kind, &point);
            let [r, g, b] = s.albedo;
            [r, g, b, s.rough, s.height]
        });
        // Ten 18 cm boards across the tile, with bevels in the height
        // field so the edges follow the same light as the grain.
        if kind == Matter::Floorboard {
            for i in 0..n * n {
                let v = (i / n) as f32 * 10. / n as f32;
                let edge = (v - v.round()).abs() * 0.18;
                let joint = 1. - matsynth::noise::smooth(0.0018, 0.0065, edge);
                let tone = 1. + (v.floor() * 4.5).sin() * 0.07 - joint * 0.53;
                m.albedo[i] = m.albedo[i].map(|c| c * tone);
                m.height.d[i] -= 0.004 * joint;
            }
        }
        bake(
            if kind == Matter::Tile {
                "glaze"
            } else {
                kind.name()
            },
            m,
        );
    }
    let canvas = cloth::cloth("canvas").unwrap();
    bake(
        "canvas",
        tile(256, 0.0418, |x, y, px| {
            let s = cloth::look(
                &canvas,
                &cloth::Spot {
                    uv: [x, y],
                    px,
                    seed: SEED,
                    ..Default::default()
                },
            );
            let [r, g, b] = s.albedo;
            [r, g, b, s.rough, s.height]
        }),
    );
}
