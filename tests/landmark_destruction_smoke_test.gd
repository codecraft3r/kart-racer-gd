extends SceneTree

const MAIN_SCENE := "res://downtown_vancouver.tscn"
const AudioDrain := preload("res://tests/harness/audio_drain.gd")

var _failures: Array[String] = []
var _scene: Node
var _probe: Node


func _initialize() -> void:
	call_deferred("_run")


func _run() -> void:
	var packed := load(MAIN_SCENE) as PackedScene
	_check(packed != null, "could load %s" % MAIN_SCENE)
	if packed == null:
		await _finish()
		return

	var probe_script: Script = load("res://tests/harness/HarnessProbe.cs")
	_scene = packed.instantiate()
	_probe = probe_script.new() as Node
	_probe.call("ConfigureScene", _scene, 1337, ProjectSettings.globalize_path("res://artifacts/harness/landmark-destruction-smoke"))
	_probe.call("SetSetupMode", "fixture")
	root.add_child(_probe)
	root.add_child(_scene)
	current_scene = _scene
	await _wait_frames(4)

	var track := _scene.find_child("TrackBuilder", true, false) as Node
	_check(track != null, "scene exposes TrackBuilder")
	if track == null:
		await _finish()
		return

	var field := track.get("LandmarkDestruction") as Node
	if field == null:
		field = track.find_child("LandmarkDestruction", false, false) as Node
	_check(field != null, "TrackBuilder owns LandmarkDestruction")
	if field == null:
		await _finish()
		return

	var landmark_count := int(field.get("LandmarkCount"))
	_check(landmark_count == 9, "all 9 Vancouver landmarks are registered (%d)" % landmark_count)
	for _i in 60:
		if bool(field.call("IsStageMeshCacheWarmed")):
			break
		await _wait_physics_frames(1)
	_check(bool(field.call("IsStageMeshCacheWarmed")), "TrackBuilder prewarms landmark damage-stage meshes during setup")
	_check(int(field.call("WarmedDamageStageMeshCount")) == int(field.call("DamageStageMeshTargetCount")),
		"landmark prewarm reaches the full damage-stage mesh target (%d/%d)" % [int(field.call("WarmedDamageStageMeshCount")), int(field.call("DamageStageMeshTargetCount"))])

	var world_3d: World3D = null
	var track_3d := track as Node3D
	if track_3d != null:
		world_3d = track_3d.get_world_3d()
	if world_3d == null and _scene is Node3D:
		world_3d = (_scene as Node3D).get_world_3d()
	_check(world_3d != null, "world 3D available for physics ray")

	if world_3d != null and landmark_count > 0:
		await _wait_physics_frames(2)
		var space := world_3d.direct_space_state
		var target_index := 0
		var target_pos: Vector3 = field.call("GetLandmarkPosition", target_index)
		var from := target_pos + Vector3(0.0, 3.0, -80.0)
		var to := target_pos + Vector3(0.0, 3.0, 0.0)
		var q := PhysicsRayQueryParameters3D.create(from, to)
		q.collide_with_bodies = true
		q.collide_with_areas = false
		q.collision_mask = 1
		var hit: Dictionary = space.intersect_ray(q)
		_check(not hit.is_empty(), "physics ray hits landmark collision")
		if not hit.is_empty():
			var collider: Object = hit.get("collider")
			_check(field.call("IsRegisteredCollisionBody", collider), "ray collider is landmark collision body")
			var hit_pos: Vector3 = hit.get("position")
			var idx := int(field.call("ResolveLandmarkIndexAtPoint", hit_pos))
			_check(idx >= 0, "ray hit point resolves to a landmark index (%d)" % idx)
			var damage_index := idx if idx >= 0 else target_index
			var stage_before := int(field.call("GetStageForIndex", damage_index))
			var dealt := int(field.call("DamageForTest", damage_index, 500, 0, 9777)) # Ballistic
			var stage_after := int(field.call("GetStageForIndex", damage_index))
			_check(dealt > 0 and stage_after >= 1 and stage_after != stage_before,
				"real hit path damages landmark (index=%d dealt=%d stage=%d)" % [damage_index, dealt, stage_after])
			field.call("ResetAll")
			var stage_reset := int(field.call("GetStageForIndex", damage_index))
			_check(stage_reset == 0, "ResetAll restores damaged landmark (index=%d stage=%d)" % [damage_index, stage_reset])

	await _finish()


func _check(condition: bool, message: String) -> void:
	if condition:
		print("PASS: %s" % message)
		return
	_failures.append(message)
	push_error("LANDMARK_DESTRUCTION_SMOKE_FAIL: %s" % message)


func _wait_frames(count: int) -> void:
	for _i in count:
		await process_frame


func _wait_physics_frames(count: int) -> void:
	for _i in count:
		await physics_frame


func _finish() -> void:
	if is_instance_valid(_scene):
		var shell := _scene.find_child("RetroNeonCabShell", true, false) as Node
		if shell != null and shell.has_method("ExitToMainMenu"):
			shell.call("ExitToMainMenu")
	var audio_manager := root.get_node_or_null("AudioManager") as Node
	if is_instance_valid(_probe):
		_probe.call("ReleaseAudioManagerResources")
	if audio_manager != null:
		audio_manager.queue_free()
	var scene_to_free := _scene
	var probe_to_free := _probe
	_scene = null
	_probe = null
	if current_scene == scene_to_free:
		current_scene = null
	if is_instance_valid(scene_to_free):
		scene_to_free.queue_free()
	if is_instance_valid(probe_to_free):
		probe_to_free.queue_free()
	await AudioDrain.wait_for_release(self)
	if _failures.is_empty():
		print("LANDMARK_DESTRUCTION_SMOKE_PASS")
		quit(0)
	else:
		push_error("LANDMARK_DESTRUCTION_SMOKE_FAILED: %d assertion(s)" % _failures.size())
		quit(1)
