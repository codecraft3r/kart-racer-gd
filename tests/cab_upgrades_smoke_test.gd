extends SceneTree

# Exercise the economy and an actual garage-equipped cab in a disposable profile.

var _failures: Array[String] = []
var _probe: Node
var _profile_directory := ""

func _initialize() -> void:
	call_deferred("_run")

func _run() -> void:
	_profile_directory = ProjectSettings.globalize_path(
		"res://artifacts/harness/cab-upgrades-smoke-%s" % Time.get_ticks_usec())
	var make_error := DirAccess.make_dir_recursive_absolute(_profile_directory)
	_check(make_error == OK, "could create disposable profile directory: %s" % make_error)

	# Snapshot the player's real profile so a resolver regression fails loudly instead
	# of silently spending or overwriting progress.
	var records_path := ProjectSettings.globalize_path("user://pain_taxi_records.json")
	var settings_path := ProjectSettings.globalize_path("user://pain_taxi_settings.cfg")
	var records_before := _snapshot(records_path)
	var settings_before := _snapshot(settings_path)

	var probe_script = load("res://tests/harness/HarnessProbe.cs")
	_check(probe_script != null, "could load HarnessProbe.cs")
	if probe_script == null:
		await _finish()
		return

	_probe = probe_script.new() as Node
	root.add_child(_probe)
	# Configure the disposable profile before any economy call resolves records.
	_probe.call("ConfigureScene", null, -1, _profile_directory)
	var failures: PackedStringArray = _probe.call("CheckCabUpgradeEconomy", _profile_directory)
	failures.append_array(_probe.call("CheckWorkshopPerformance"))
	for failure in failures:
		_check(false, str(failure))

	_check(FileAccess.file_exists(_profile_directory.path_join("pain_taxi_records.json")),
		"save/load round trip stayed inside the disposable profile")
	_check(_same_snapshot(records_before, _snapshot(records_path)), "player records were unchanged")
	_check(_same_snapshot(settings_before, _snapshot(settings_path)), "player settings were unchanged")

	await _finish()

func _snapshot(path: String) -> Dictionary:
	if not FileAccess.file_exists(path):
		return {"exists": false, "hash": 0}
	var file := FileAccess.open(path, FileAccess.READ)
	if file == null:
		return {"exists": true, "hash": -1}
	var bytes := file.get_buffer(file.get_length())
	file.close()
	return {"exists": true, "hash": hash(bytes)}

func _same_snapshot(left: Dictionary, right: Dictionary) -> bool:
	return left.get("exists", false) == right.get("exists", false) and left.get("hash", 0) == right.get("hash", 0)

func _check(condition: bool, message: String) -> void:
	if condition:
		return
	_failures.append(message)
	push_error("CAB_UPGRADES_SMOKE_FAIL: %s" % message)

func _finish() -> void:
	var audio_manager := root.get_node_or_null("AudioManager")
	if is_instance_valid(_probe):
		_probe.call("ReleaseAudioManagerResources")
	if audio_manager != null:
		audio_manager.queue_free()
	audio_manager = null
	await preload("res://tests/harness/audio_drain.gd").wait_for_release(self)
	if is_instance_valid(_probe):
		_probe.call("CollectManagedResources")
		_probe.free()
	_probe = null

	if _failures.is_empty():
		print("CAB_UPGRADES_SMOKE_SUCCESS")
		quit(0)
	else:
		push_error("CAB_UPGRADES_SMOKE_FAILED: %d assertion(s)" % _failures.size())
		quit(1)
