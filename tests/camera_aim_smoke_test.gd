extends SceneTree

var _failures: Array[String] = []


func _initialize() -> void:
	call_deferred("_run")


func _run() -> void:
	var host := Node3D.new()
	host.name = "CameraAimSmokeHost"
	root.add_child(host)
	current_scene = host

	var probe := preload("res://tests/harness/CameraAimProbe.cs").new()
	for failure in probe.call("Setup", host):
		_record_failure("SETUP_FAIL: %s" % failure)

	# Let the camera snap to rest pose.
	await process_frame
	await process_frame
	await process_frame
	for failure in probe.call("CheckRestState"):
		_record_failure("REST_FAIL: %s" % failure)

	# Gun-Out: blend in and verify shoulder/FOV/height/look invariants.
	probe.call("SetGunOut", Vector3(0.0, 0.0, 1.0))
	for _i in 60:
		await process_frame
	for failure in probe.call("CheckGunOutBlended"):
		_record_failure("GUN_OUT_FAIL: %s" % failure)

	# Recoil: bounded kick then smooth decay.
	for failure in probe.call("CheckRecoil"):
		_record_failure("RECOIL_FAIL: %s" % failure)
	for _i in 60:
		await process_frame
	for failure in probe.call("CheckRecoilDecayed"):
		_record_failure("RECOIL_DECAY_FAIL: %s" % failure)

	# Street Stance: driver anchor framing.
	probe.call("SetStreetStance", Vector3(0.0, 0.0, 1.0))
	for _i in 40:
		await process_frame
	for failure in probe.call("CheckStreetStanceBlended"):
		_record_failure("STREET_STANCE_FAIL: %s" % failure)

	# Reset: blend/FOV return to chase.
	probe.call("ClearCombat")
	for _i in 80:
		await process_frame
	for failure in probe.call("CheckReset"):
		_record_failure("RESET_FAIL: %s" % failure)

	probe.call("Cleanup")
	probe = null
	current_scene = null
	var harness := preload("res://tests/harness/HarnessProbe.cs").new()
	harness.call("ReleaseAudioManagerResources")
	var audio_manager := root.get_node_or_null("AudioManager")
	if audio_manager != null:
		audio_manager.queue_free()
	await preload("res://tests/harness/audio_drain.gd").wait_for_release(self)
	harness.call("CollectManagedResources")
	harness.free()

	if _failures.is_empty():
		print("CAMERA_AIM_SMOKE_PASS")
		quit(0)
	else:
		print("CAMERA_AIM_SMOKE_FAIL count=%d" % _failures.size())
		quit(1)


func _record_failure(message: String) -> void:
	_failures.append(message)
	push_error(message)
