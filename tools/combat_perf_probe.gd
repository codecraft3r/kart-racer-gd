extends SceneTree

# Bounded rendered combat stress measurement. Run without --fixed-fps and with
# VSync disabled for wall-clock frame pacing:
# godot --path . --rendering-driver opengl3 --audio-driver Dummy --disable-vsync \
#   --resolution 1280x720 --script res://tools/combat_perf_probe.gd -- \
#   --output=<absolute dir> --warmup=3 --duration=20 --ai=6
var out := ""
var warmup := 3.0
var duration := 20.0
var ai_count := 6
var _probe: Node
var _scene: Node


func _initialize() -> void:
	for arg in OS.get_cmdline_user_args():
		if arg.begins_with("--output="): out = arg.trim_prefix("--output=")
		if arg.begins_with("--warmup="): warmup = arg.trim_prefix("--warmup=").to_float()
		if arg.begins_with("--duration="): duration = arg.trim_prefix("--duration=").to_float()
		if arg.begins_with("--ai="): ai_count = clampi(arg.trim_prefix("--ai=").to_int(), 0, 6)
	call_deferred("_run")


func _run() -> void:
	if not out.is_absolute_path() or DisplayServer.get_name() == "headless" or DirAccess.make_dir_recursive_absolute(out) != OK:
		push_error("Use a rendered Godot session with --output=<absolute directory>")
		quit(1)
		return

	# Use the shipped Vancouver scene so the stress run includes the original
	# city-building structure field as well as rivals, breakables and VFX pools.
	_scene = preload("res://downtown_vancouver.tscn").instantiate()
	_probe = preload("res://tests/harness/HarnessProbe.cs").new()
	_probe.call("ConfigureScene", _scene, 1337, out.path_join("profile"))
	root.add_child(_probe)
	root.add_child(_scene)
	current_scene = _scene
	await process_frame
	await physics_frame

	var shell := _scene.find_child("RetroNeonCabShell", true, false) as Node
	var mode := _scene.find_child("TaxiMode", true, false) as Node
	var gm := _scene.find_child("GameManager", true, false) as Node
	var director := _scene.find_child("CombatDirector", true, false) as Node
	mode.set("CountdownSeconds", 0.0)
	gm.set("SoloAiCount", ai_count)
	shell.call("StartRun")
	for _i in 300:
		if int(mode.call("GetPhaseValue")) == 2:
			break
		await physics_frame
	for _i in 120:
		if gm.call("GetKart", 100 + ai_count - 1) != null:
			break
		await process_frame

	var player := gm.call("GetKart", 1) as Node3D
	var city_field := _scene.find_child("CityBlockDestruction", true, false)
	var landmark_field := _scene.find_child("LandmarkDestruction", true, false)
	if player != null:
		var forward: Vector3 = player.global_transform.basis.z.normalized()
		director.call("SetLocalAimYaw", atan2(forward.x, forward.z))
	var weapons := ["rattle_mg", "side_flak", "problem_rpg"]
	var weapon_index := 0
	var next_weapon_ms := Time.get_ticks_msec() + 1500
	var start_us := 0
	var warmup_us := int(warmup * 1_000_000.0)
	var total_us := int((warmup + duration) * 1_000_000.0)
	var last_us := 0
	var samples: Array[float] = []
	var physics_samples: Array[float] = []
	var process_samples: Array[float] = []
	var draw_samples: Array[float] = []
	var node_samples: Array[float] = []
	var csv_lines: Array[String] = ["t_ms,frame_ms,physics_ms,process_ms,draw_calls,nodes,shots,broken,debris"]
	var frame_no := 0
	var shots_warm := 0
	var broken_start := 0
	_probe.call("SetPerfProbeEnabled", true)
	# Arm aim and fire before timing starts. The warmup window absorbs cold
	# shader/C# first-use stalls; gating the trigger on elapsed time let a slow
	# startup frame skip firing altogether.
	gm.call("EquipWeapon", 1, "rattle_mg", 1)
	Input.action_press("aim_weapon")
	Input.action_press("fire_weapon")

	while true:
		await process_frame
		var now_us := Time.get_ticks_usec()
		if start_us == 0:
			# Do not let a cold first-frame stall (shader/asset load) consume the
			# entire warmup window before the aim/fire trigger is armed.
			start_us = now_us
			last_us = now_us
			continue
		if now_us - start_us >= total_us:
			break
		var frame_ms := float(now_us - last_us) / 1000.0
		last_us = now_us
		var elapsed_us := now_us - start_us
		if elapsed_us < warmup_us:
			continue
		if frame_no == 0:
			shots_warm = int(director.call("GetShotCount"))
			broken_start = int(director.call("GetBrokenBreakableCount"))
			_probe.call("ResetPerfProbe")
			# Spawn the pooled-debris target at the start of the measured window;
			# spawning before warmup let it die before any timed destruction sample.
			if player != null:
				var prop_forward: Vector3 = player.global_transform.basis.z.normalized()
				var prop_pos: Vector3 = player.global_position + prop_forward * 8.0
				prop_pos.y = 0.08
				director.call("SpawnWorldBreakable", 0, prop_pos, 0.0)
		if Time.get_ticks_msec() >= next_weapon_ms:
			weapon_index = (weapon_index + 1) % weapons.size()
			gm.call("EquipWeapon", 1, weapons[weapon_index], 1)
			next_weapon_ms = Time.get_ticks_msec() + 2000
			# Re-press Fire so semi-auto launchers receive a fresh edge.
			Input.action_release("fire_weapon")
			await process_frame
			Input.action_press("fire_weapon")

		var physics_ms := Performance.get_monitor(Performance.TIME_PHYSICS_PROCESS) * 1000.0
		var process_ms := Performance.get_monitor(Performance.TIME_PROCESS) * 1000.0
		var draws := Performance.get_monitor(Performance.RENDER_TOTAL_DRAW_CALLS_IN_FRAME)
		var nodes := Performance.get_monitor(Performance.OBJECT_NODE_COUNT)
		samples.append(frame_ms)
		physics_samples.append(physics_ms)
		process_samples.append(process_ms)
		draw_samples.append(draws)
		node_samples.append(nodes)
		var t_ms := float(elapsed_us - warmup_us) / 1000.0
		csv_lines.append("%.3f,%.3f,%.3f,%.3f,%.0f,%.0f,%d,%d,%d" % [t_ms, frame_ms, physics_ms, process_ms, draws, nodes, int(director.call("GetShotCount")), int(director.call("GetBrokenBreakableCount")), int(director.call("GetActiveDebrisCount"))])
		frame_no += 1

	Input.action_release("fire_weapon")
	Input.action_release("aim_weapon")
	var hotspots: Array = _probe.call("CapturePerfHotspots")
	var summary := {
		"scenario": "combat-six" if ai_count == 6 else "combat",
		"ai": ai_count,
		"warmup_seconds": warmup,
		"duration_seconds": duration,
		"sampled_frames": samples.size(),
		"frame_ms": _stats(samples),
		"physics_ms": _stats(physics_samples),
		"process_ms": _stats(process_samples),
		"draw_calls": _stats(draw_samples),
		"nodes": _stats(node_samples),
		"shots_fired": int(director.call("GetShotCount")) - shots_warm,
		"breakables_broken": int(director.call("GetBrokenBreakableCount")) - broken_start,
		"breakables_total": int(director.call("GetBreakableCount")),
		"active_debris_remaining": int(director.call("GetActiveDebrisCount")),
		"prewarm": {
			"city_warmed": city_field == null or bool(city_field.call("IsStageMeshCacheWarmed")),
			"city_meshes": int(city_field.call("WarmedDamageStageMeshCount")) if city_field != null else 0,
			"city_target": int(city_field.call("DamageStageMeshTargetCount")) if city_field != null else 0,
			"landmark_warmed": landmark_field == null or bool(landmark_field.call("IsStageMeshCacheWarmed")),
			"landmark_meshes": int(landmark_field.call("WarmedDamageStageMeshCount")) if landmark_field != null else 0,
			"landmark_target": int(landmark_field.call("DamageStageMeshTargetCount")) if landmark_field != null else 0
		},
		"hotspots": hotspots,
		"renderer": RenderingServer.get_current_rendering_driver_name(),
		"resolution": [root.size.x, root.size.y]
	}
	var summary_path := out.path_join("combat-summary.json")
	var csv_path := out.path_join("combat-frames.csv")
	var f := FileAccess.open(summary_path, FileAccess.WRITE)
	if f != null:
		f.store_string(JSON.stringify(summary, "  "))
		f.close()
	var cf := FileAccess.open(csv_path, FileAccess.WRITE)
	if cf != null:
		cf.store_string("\n".join(csv_lines))
		cf.close()
	print("COMBAT_PERF_SUMMARY ", JSON.stringify(summary))

	await _cleanup()
	quit(0)


func _stats(values: Array[float]) -> Dictionary:
	if values.is_empty():
		return {"mean": 0.0, "p50": 0.0, "p95": 0.0, "p99": 0.0, "max": 0.0}
	var sorted := values.duplicate()
	sorted.sort()
	var total := 0.0
	for value in values:
		total += value
	return {
		"mean": snappedf(total / values.size(), 0.001),
		"p50": snappedf(sorted[clampi(int(sorted.size() * 0.50), 0, sorted.size() - 1)], 0.001),
		"p95": snappedf(sorted[clampi(int(sorted.size() * 0.95), 0, sorted.size() - 1)], 0.001),
		"p99": snappedf(sorted[clampi(int(sorted.size() * 0.99), 0, sorted.size() - 1)], 0.001),
		"max": snappedf(sorted[sorted.size() - 1], 0.001)
	}


func _cleanup() -> void:
	for action in ["aim_weapon", "fire_weapon", "leave_vehicle", "use_gadget", "reload_weapon"]:
		Input.action_release(action)
	if is_instance_valid(_scene):
		var shell := _scene.find_child("RetroNeonCabShell", true, false) as Node
		if shell != null:
			shell.call("ExitToMainMenu")
		_scene.queue_free()
	current_scene = null
	if is_instance_valid(_probe):
		_probe.call("SetPerfProbeEnabled", false)
	_probe.call("ReleaseAudioManagerResources")
	root.get_node("AudioManager").queue_free()
	await preload("res://tests/harness/audio_drain.gd").wait_for_release(self)
	_probe.call("CollectManagedResources")
	_probe.free()
