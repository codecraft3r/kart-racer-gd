extends SceneTree

const MAIN_SCENE := "res://default_3d.tscn"
const SEED := 1337
const AudioDrain := preload("res://tests/harness/audio_drain.gd")

var _failures: Array[String] = []
var _scene: Node
var _probe: Node

func _initialize() -> void:
	call_deferred("_run")

func _run() -> void:
	var profile_dir := ProjectSettings.globalize_path(
		"res://artifacts/harness/chop-shop-smoke-%s" % Time.get_ticks_usec())
	var make_error := DirAccess.make_dir_recursive_absolute(profile_dir)
	_check(make_error == OK, "could create isolated profile dir: %s" % make_error)

	var records_file_path := profile_dir.path_join("pain_taxi_records.json")
	var seed_data := {
		"SchemaVersion": 4,
		"DispatchRank": 7,
		"DispatchXp": 3000,
		"Scrap": 1000,
		"NeonCells": 500,
		"ContrabandTech": 500,
		"UnlockedPermits": ["permit_downtown", "permit_harbor", "permit_docks", "permit_ringway"],
	}
	var fw := FileAccess.open(records_file_path, FileAccess.WRITE)
	_check(fw != null, "could write seeded records JSON")
	if fw != null:
		fw.store_string(JSON.stringify(seed_data))
		fw.close()

	var packed := load(MAIN_SCENE) as PackedScene
	_check(packed != null, "could load %s" % MAIN_SCENE)
	var probe_script = load("res://tests/harness/HarnessProbe.cs")
	_check(probe_script != null, "could load HarnessProbe.cs")
	if packed == null or probe_script == null:
		await _finish()
		return

	_scene = packed.instantiate()
	_probe = probe_script.new() as Node
	_probe.call("ConfigureScene", _scene, SEED, profile_dir)
	_probe.call("SetSetupMode", "fixture")
	root.add_child(_probe)
	root.add_child(_scene)
	await _wait_frames(4)

	var shell := _scene.find_child("RetroNeonCabShell", true, false) as Node
	_check(shell != null, "RetroNeonCabShell present")
	if shell == null:
		await _finish()
		return

	_check(shell.find_child("ChopShopButton", true, false) != null, "ChopShopButton present")
	var economy_failures: PackedStringArray = _probe.call("CheckWorkshopEconomy")
	for failure in economy_failures:
		_check(false, failure)
	var initial := FileAccess.get_file_as_string(records_file_path)
	_check(not bool(shell.call("TryEquipStartingWeapon", "side_flak")), "cannot equip unowned flak")
	_check(not bool(shell.call("TryCraftWeapon", "unknown_weapon")), "cannot craft an unknown weapon")
	_check(FileAccess.get_file_as_string(records_file_path) == initial, "invalid transactions leave profile unchanged")
	# A directory at the atomic temp path reliably simulates a denied write.
	var blocked := records_file_path + "." + str(OS.get_process_id()) + ".tmp"
	var before := FileAccess.get_file_as_string(records_file_path)
	_check(DirAccess.make_dir_absolute(blocked) == OK, "block temp write")
	_check(not bool(shell.call("TryCraftWeapon", "oil_slick")), "denied write rejects crafting")
	_check(FileAccess.get_file_as_string(records_file_path) == before, "failed craft leaves balance untouched")
	var feedback := shell.find_child("ChopShopFeedbackLabel", true, false) as Label
	_check(feedback != null and feedback.visible, "failed craft shows feedback")
	_check(DirAccess.remove_absolute(blocked) == OK, "unblock temp write")
	_check(bool(shell.call("TryCraftWeapon", "oil_slick")), "Craft oil_slick Mk.I")
	_check(bool(shell.call("TryCraftWeapon", "emp_horn")), "Craft emp_horn Mk.I")
	_check(bool(shell.call("TryCraftWeapon", "side_flak")), "Craft side_flak Mk.I")
	_check(bool(shell.call("TryCraftWeapon", "magnet_harpoon")), "Craft magnet_harpoon Mk.I")
	_check(bool(shell.call("TryCraftWeapon", "oil_slick")), "Upgrade oil_slick Mk.II")
	var maxed := FileAccess.get_file_as_string(records_file_path)
	_check(not bool(shell.call("TryCraftWeapon", " oil_slick ")), "whitespace cannot bypass the Mk.II cap")
	_check(FileAccess.get_file_as_string(records_file_path) == maxed, "maxed craft cannot debit or award resources again")
	_check(bool(shell.call("TryEquipStartingWeapon", "side_flak")), "Equip side_flak as starting weapon")

	var obs: Dictionary = shell.call("ObserveHarnessState")
	_check(str(obs.get("equipped_starting_weapon", "")) == "side_flak", "ObserveHarnessState shows starting weapon")

	shell.call("StartRun")
	await _wait_frames(4)
	var gm := _scene.find_child("GameManager", true, false) as Node
	_check(gm != null, "GameManager present")
	if gm != null:
		_check(bool(gm.call("HasPlayerWeapon", 1)), "Starting crafted weapon equipped at shift start")
		_check(bool(gm.call("EquipCraftedWeapon", 1, "side_flak", 2)), "equip Mk.II flak for replication")
		gm.call("AwardPayout", 1, 100)
		var mk2: Dictionary = shell.call("ObserveHarnessState")
		_check(int(mk2.get("weapon_tier", 0)) == 2, "state sync keeps the Mk.II upgrade")
		_check(int(mk2.get("weapon_capacity", 0)) == 9 and int(mk2.get("weapon_ammo", 0)) == 9, "state sync keeps Mk.II magazine")
		_check(bool(gm.call("AddNudgeCharge", 1)) == true, "AddNudgeCharge arms EMP Shunt over the crafted weapon")
		var obs_emp: Dictionary = shell.call("ObserveHarnessState")
		_check(str(obs_emp.get("weapon_id", "")) == "emp_shunt", "EMP Shunt weapon_id exposed in harness state")
		_check(str(obs_emp.get("weapon_name", "")) == "EMP SHUNT", "EMP Shunt uses authoritative display name")
		_check(int(obs_emp.get("weapon_ammo", 0)) == 1, "EMP Shunt ammo is 1")
		_check(int(obs_emp.get("weapon_class", -1)) == 2, "EMP Shunt weapon_class is Special")
		_check(bool(gm.call("AddNudgeCharge", 1)) == false, "AddNudgeCharge rejects duplicate EMP Shunt")

	shell.call("ExitToMainMenu")
	await _wait_frames(3)
	var parsed = JSON.parse_string(FileAccess.get_file_as_string(records_file_path))
	_check(parsed is Dictionary and int(parsed.get("SchemaVersion", 0)) == 7, "Persisted SchemaVersion == 7")
	await _finish()

func _check(condition: bool, message: String) -> void:
	if condition:
		return
	_failures.append(message)
	push_error("CHOP_SHOP_SMOKE_FAIL: %s" % message)

func _wait_frames(count: int) -> void:
	for _i in count:
		await process_frame

func _finish() -> void:
	if is_instance_valid(_scene):
		var shell := _scene.find_child("RetroNeonCabShell", true, false) as Node
		if shell != null and shell.has_method("ExitToMainMenu"):
			shell.call("ExitToMainMenu")
		var director := root.find_child("EndlessRoadDirector", true, false) as Node
		if director != null and director.has_method("Deactivate"):
			director.call("Deactivate")
		var endless_mode := root.get_node_or_null("EndlessRoadMode") as Node
		if endless_mode != null and endless_mode.has_method("ResetRun"):
			endless_mode.call("ResetRun")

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
	var collector_script: Script = load("res://tests/harness/HarnessProbe.cs")
	var collector := collector_script.new() as Node if collector_script != null else null
	if collector != null:
		root.add_child(collector)
		collector.call("CollectManagedResources")
		collector.free()

	if _failures.is_empty():
		print("CHOP_SHOP_SMOKE_PASS")
		quit(0)
	else:
		print("CHOP_SHOP_SMOKE_FAIL count=%d" % _failures.size())
		quit(1)
