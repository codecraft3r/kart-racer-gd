extends SceneTree

var _bad := 0

func _initialize() -> void:
	call_deferred("_run")

func _ok(cond: bool, msg: String) -> void:
	if cond:
		print("PASS: " + msg)
	else:
		_bad += 1
		push_error("FAIL: " + msg)

func _run() -> void:
	var scene := preload("res://default_3d.tscn").instantiate()
	var probe := preload("res://tests/harness/HarnessProbe.cs").new()
	var profile := "res://artifacts/harness/drift-camera-%d" % Time.get_ticks_usec()
	probe.call("ConfigureScene", scene, 1337, profile)
	root.add_child(scene)
	current_scene = scene
	await process_frame
	await physics_frame
	await physics_frame

	var kart := scene.get_node_or_null("Kart")
	var camera := scene.get_node_or_null("Camera3D")
	var shell = scene.get_node_or_null("RetroNeonCabShell")
	_ok(kart != null, "kart exists")
	_ok(camera != null, "track camera exists")
	_ok(shell != null, "cab shell exists")
	if kart == null or camera == null or shell == null:
		await _cleanup(scene, probe)
		_finish()
		return

	shell.call("StartRun")
	await physics_frame
	await physics_frame

	kart.set("IsAI", true)
	kart.call("SetControlsEnabled", true)
	var basis: Basis = kart.global_transform.basis
	var forward: Vector3 = basis.z.normalized()
	var right: Vector3 = basis.x.normalized()
	kart.set("linear_velocity", forward * 20.0 + right * 6.0)
	kart.call("SetAIInput", 1.0, 0.6, true)

	var holding := false
	var peak_charge := 0.0
	for i in range(120):
		await physics_frame
		var phase := str(kart.get("CurrentDriftPhase")).to_lower()
		var charge := float(kart.get("DriftCharge"))
		peak_charge = maxf(peak_charge, charge)
		if phase == "holding" or charge >= 0.45:
			holding = true
			break

	_ok(holding, "kart entered drift hold/charge (peak charge %.2f)" % peak_charge)

	# Release drift and measure camera kick.
	kart.call("SetAIInput", 0.0, 0.0, false)
	await physics_frame
	await physics_frame

	var kick := float(camera.get("BoostKickStrength"))
	_ok(kick > 0.45, "drift release triggered camera FOV kick (strength %.3f)" % kick)

	# Verify decay over ~0.4s.
	var peak := kick
	var elapsed := 0.0
	while elapsed < 0.4:
		await physics_frame
		elapsed += 1.0 / 60.0
		peak = maxf(peak, float(camera.get("BoostKickStrength")))
	var decayed := float(camera.get("BoostKickStrength"))
	_ok(decayed < peak, "camera kick decayed after release (peak %.3f -> %.3f)" % [peak, decayed])

	await _cleanup(scene, probe)
	_finish()

func _cleanup(scene: Node, probe: Object) -> void:
	probe.call("ReleaseAudioManagerResources")
	var am := root.get_node_or_null("AudioManager")
	if am != null:
		am.queue_free()
	current_scene = null
	scene.queue_free()
	await preload("res://tests/harness/audio_drain.gd").wait_for_release(self)
	probe.call("CollectManagedResources")
	probe.free()

func _finish() -> void:
	if _bad == 0:
		print("PASS: drift camera feedback smoke test")
	else:
		push_error("drift camera feedback smoke test failed: %d" % _bad)
	quit(1 if _bad > 0 else 0)
