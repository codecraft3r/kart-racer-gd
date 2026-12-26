extends SceneTree

var failures := 0

func _initialize() -> void:
	call_deferred("_run")

func check(ok: bool, title: String) -> void:
	if not ok:
		failures += 1
		push_error(title)
	else:
		print("PASS: ", title)

func _run() -> void:
	var level := preload("res://default_3d.tscn").instantiate()
	var probe := preload("res://tests/harness/HarnessProbe.cs").new()
	var folder := ProjectSettings.globalize_path("res://artifacts/harness/nextfare/road-%d" % Time.get_ticks_usec())
	DirAccess.make_dir_recursive_absolute(folder)
	probe.call("ConfigureScene", level, 1337, folder)
	root.add_child(level)
	current_scene = level
	await process_frame
	var road := root.get_node("EndlessRoadMode")
	var shell := level.get_node("RetroNeonCabShell")
	var kart := level.get_node("Kart") as RigidBody3D
	road.set("CountdownSeconds", 0.0)
	road.call("FinishDrive")
	check(road.get("State") == 0, "retirement unavailable before a run")
	check(not shell.call("TryStartSharedRoad", "PTX-nope"), "bad challenge ignored")
	check(shell.call("TryStartSharedRoad", "PAIN TAXI ROAD PTX-1337 seed 1337 cab NEON CAB stock 130m 333pts"), "shared road starts")
	for i in 40:
		await physics_frame
		if road.get("State") == 2:
			break
	check(road.get("RunSeed") == 1337, "full seed preserved")
	road.call("AddScore", 100)
	road.call("AddScore", 100)
	check(road.get("Multiplier") == 3, "active actions start chain")
	for i in 30:
		await physics_frame
	var remaining: float = road.get("ChainRemaining01")
	road.call("AddBonusScore", 75)
	check(is_equal_approx(remaining, road.get("ChainRemaining01")) and road.get("Multiplier") == 3, "pickup cannot extend chain")
	var start_time: float = road.get("ElapsedSeconds")
	var best: float = road.get("DistanceMeters")
	kart.global_position.y = -4
	for i in 75:
		await physics_frame
		if int(road.get("RecoveryCount")) > 0:
			break
	check(int(road.get("RecoveryCount")) == 1 and kart.global_position.y > 0, "off-deck recovery")
	check(road.get("Multiplier") == 1 and float(road.get("ElapsedSeconds")) > start_time, "chain reset and timer preserved")
	check(float(road.get("DistanceMeters")) < best + 8, "no free rejoin distance")
	kart.global_position = Vector3(0, 0.6, 322)
	await physics_frame
	await physics_frame
	shell.call("TogglePause")
	await process_frame
	var finish := shell.find_child("FinishDriveButton", true, false) as Button
	check(finish != null and finish.is_visible_in_tree(), "finish drive action in pause")
	finish.emit_signal("pressed")
	await process_frame
	check(int(road.get("State")) == 4, "retired from pause")
	var file := folder.path_join("pain_taxi_records.json")
	var paid := FileAccess.get_file_as_string(file)
	var data: Dictionary = JSON.parse_string(paid)
	check(data.get("BestRoadScoreBySeed", {}).get("z:1337", 0) == int(road.get("Score")), "per-seed points persisted")
	check(data.get("BestEndlessDistanceBySeed", {}).get("z:1337", 0) >= 300, "distance persisted")
	road.call("FinishDrive")
	check(paid == FileAccess.get_file_as_string(file), "retirement banks exactly once")
	if DisplayServer.get_name() != "headless":
		await RenderingServer.frame_post_draw
		root.get_texture().get_image().save_png("res://artifacts/harness/nextfare/retired.png")
	shell.call("ExitToMainMenu")
	probe.call("ReleaseAudioManagerResources")
	root.get_node("AudioManager").queue_free()
	current_scene = null
	level.queue_free()
	await preload("res://tests/harness/audio_drain.gd").wait_for_release(self)
	probe.call("CollectManagedResources")
	probe.free()
	print("Road retirement failures ", failures)
	quit(1 if failures else 0)
