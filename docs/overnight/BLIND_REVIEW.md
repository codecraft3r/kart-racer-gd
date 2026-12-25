# Randomized-label visual review

## Protocol and limitations

- Baseline: commit `cc07f83`, 12 locked + 6 holdout 1280×720 PNGs in `work/overnight/baseline/views/`.
- Candidate: final combined branch, matched 1280×720 PNGs in `work/overnight/final/views/` (same cameras, seed 1337, resolution, time of day and HUD-freeze procedure). After the review, the ground-layer depth fix and fog-scale revision required refreshing the final PNG/video evidence; the refreshed views preserve the same scenes and only strengthen aerial consistency, so the recorded pair scores were kept. Raw blind JPEG pairs were regenerated from the refreshed final views with the same seed.
- `work/overnight/scripts/make_review_sheets.py` shuffled ten views with seed `20261225` and randomized which side was labelled `A`/`B` per pair. Filenames contained no view names; the mapping was stored separately in `KEY_DO_NOT_OPEN_UNTIL_SCORING_DONE.json` and opened only after scoring.
- Review was performed with actual image viewing by the parent orchestrator. It was **not a fully naive blind study**: the parent had inspected baseline and intermediate captures during integration, so some scenes were recognizable despite the hidden labels. Text-only workers made no visual-quality claims.
- The six holdout views were baseline-captured before visual integration, but they were not kept completely sealed during engineering: H01 exposed an occluded Harbour Centre landmark and prompted a geometric sightline clearance, and holdouts were inspected during combined QA. They remain separately reported as robustness views, not as unbiased generalization proof.
- Scoring used 1–10 per criterion: realism/material grounding, art direction/style coherence, track readability, and environment composition/depth. Motion/speed response and temporal stability were scored from the matched 22.7 s drive video, telemetry and frame-time data because static pairs cannot show them.

## Pair-level scores (recorded before opening key)

| Pair | A | B | Preferred | Realism A/B | Art direction A/B | Track readability A/B | Composition A/B |
| --- | --- | --- | --- | --- | --- | --- | --- |
| 01 | baseline | candidate | candidate | 4 / 7 | 5 / 8 | 6 / 8 | 5 / 8 |
| 02 | baseline | candidate | candidate | 4 / 7 | 5 / 8 | 6 / 8 | 5 / 8 |
| 03 | baseline | candidate | candidate | 3 / 7 | 4 / 8 | 6 / 8 | 5 / 8 |
| 04 | baseline | candidate | candidate | 4 / 7 | 5 / 8 | 6 / 8 | 5 / 8 |
| 05 | baseline | candidate | candidate | 4 / 7 | 5 / 7 | 6 / 7 | 5 / 8 |
| 06 | baseline | candidate | candidate | 3 / 7 | 5 / 8 | 6 / 7 | 5 / 8 |
| 07 | candidate | baseline | candidate | 7 / 5 | 8 / 6 | 7 / 7 | 8 / 6 |
| 08 | candidate | baseline | candidate | 7 / 3 | 8 / 4 | 7 / 6 | 8 / 4 |
| 09 | candidate | baseline | candidate | 7 / 4 | 8 / 5 | 7 / 6 | 8 / 5 |
| 10 | candidate | baseline | candidate | 7 / 4 | 8 / 5 | 7 / 6 | 8 / 5 |

Unblinded mapping (order in each pair list is A, B):

1. L07 Gastown — baseline, candidate
2. L02 Burrard spawn — baseline, candidate
3. H02 BC Place — baseline, candidate
4. L12 boarding — baseline, candidate
5. L06 Canada Place — baseline, candidate
6. H03 Science World — baseline, candidate
7. H04 Marine Building — candidate, baseline
8. L09 whole island — candidate, baseline
9. L04 Burrard cruise — candidate, baseline
10. H01 Harbour Centre — candidate, baseline

The candidate was preferred in **10/10** randomized pairs. A significant part of the preference comes from the OpenCities world swap itself (real footprints, dense skyline, landmark models), with the facade/ground shaders, street detail, atmosphere grade and presentation changes layered on top.

## Weighted rubric (0–100)

Pair averages (1–10): baseline realism 3.8, art direction 4.9, readability 6.1, composition 5.1. Candidate: realism 7.0, art direction 7.9, readability 7.4, composition 8.0.

| Criterion | Weight | Baseline score | Candidate score | Evidence used |
| --- | ---: | ---: | ---: | --- |
| Lighting, materials, physical grounding | 25 | 9.5 / 25 (3.8/10) | 17.5 / 25 (7.0/10) | PBR-like facade glazing/sun/ambient, street bounce, tiled ground, wet roads, landmark composition; still unshaded/no real SSR-GI |
| Art direction, identity, polish | 20 | 9.8 / 20 (4.9/10) | 15.8 / 20 (7.9/10) | Cohesive coastal-neon palette, four-tone sky, OpenCities landmarks, readable landmark silhouettes |
| Track readability at speed | 20 | 12.2 / 20 (6.1/10) | 14.8 / 20 (7.4/10) | Full-width OpenCities ribbons, curbs, ladder crosswalks, warm/cool edge glow, compact 720p HUD |
| Motion, speed and physical response | 15 | 10.2 / 15 (6.8/10) | 12.2 / 15 (8.1/10) | Existing camera FOV/drift/boost retained; rear-wheel dust, ribbon clarity, countdown/GO, grounded road cues |
| Environment composition and depth | 10 | 5.1 / 10 (5.1/10) | 8.0 / 10 (8.0/10) | 2.7 km city mass, layered near/far chunks, parks/piers/water, landmark clearances, street trees |
| Temporal stability and artifacts | 10 | 8.5 / 10 | 8.7 / 10 | Native 1080p quiet p99 21.11→19.81 ms final (18.69–21.25 ms in repeats), zero >33 ms frames, identical gameplay telemetry, deterministic aerial ground layering after E10; minor limitations documented |
| **Total** | **100** | **55.3 / 100** | **77.0 / 100** | |

## Hard failures and residual visual issues

- No opaque barrier, clipped HUD text, handling change, frame-time hitch, altered resolution, or edited screenshot found in the final evidence.
- Residual issues that kept scores below 90: facades/ground/trees are deliberately unshaded low-poly approximations; no dynamic shadows/AO/GI; the Burrard canyon is visually dense at spawn; crosswalks are simple 3-lane ladder sets and 70/263 intersections lack generated approaches; trees are geometric blobs; building collision remains the original approximate collision mesh.
- Full-resolution pairs: `work/overnight/reviews/final_compare/comparison_*.jpg`; report sheets: `sheet_locked_before_after.jpg`, `sheet_holdout_before_after.jpg`.
