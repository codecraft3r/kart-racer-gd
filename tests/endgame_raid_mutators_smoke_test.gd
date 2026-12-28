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
		"res://artifacts/harness/endgame-raid-smoke-%s" % Time.get_ticks_usec())
	var make_error := DirAccess.make_dir_recursive_absolute(profile_dir)
	_check(make_error == OK, "could create isolated profile dir: %s" % make_error)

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

	_check(_scene.find_child("RetroNeonCabShell", true, false) != null, "RetroNeonCabShell present")
	_check_boss_shifts()
	_check_raid_quotas()
	_check_daily_modifiers()
	await _check_solo_boss_entry()
	await _finish()

func _check_solo_boss_entry() -> void:
	var mode := _scene.get_node_or_null("Modes/TaxiMode")
	var shell := _scene.get_node_or_null("RetroNeonCabShell")
	if mode == null or shell == null:
		_check(false, "solo mode and shell available")
		return
	# Skip driving time, but use the real payout, pit and continue paths.
	mode.set("CountdownSeconds", 0.0)
	var gm := _scene.get_node("GameManager")
	shell.call("StartDailyCityRun")
	await physics_frame
	_check(gm.get("IsDailyCity") == true, "daily menu starts daily session")
	gm.call("StartDailyCitySession", SEED)
	await physics_frame
	_check(gm.call("GetPlayerHealth", 1) == 50, "glass cannons limits starting HP")
	shell.call("StartRun")
	_check(gm.get("IsDailyCity") == false and gm.call("GetPlayerHealth", 1) == 100, "regular city resets daily modifiers")
	await physics_frame
	for shift in range(1, 4):
		_check(mode.get("BossEventId") == "", "no early boss at shift %d" % shift)
		mode.call("AddCashScore", 1, mode.get("CurrentCashQuota"))
		await process_frame
		if mode.call("GetPhaseValue") != 4:
			_check(false, "pit reached after shift %d" % shift)
			return
		shell.call("AdvanceOrRestartRun")
		await physics_frame
	_check(mode.call("GetShiftNumber") == 4, "continued to shift four")
	var event_id: Variant = mode.get("BossEventId")
	_check(event_id == "syndicate_convoy", "seed 1337 starts a convoy at shift four")
	if event_id == "syndicate_convoy":
		var boss := int(mode.get("BossPeerId"))
		_check(boss >= 100 and gm.call("GetPlayerHealth", boss) == 350, "convoy assigned a 350 HP rival")
		var before := int(gm.call("GetPlayerMoney", 1))
		gm.call("ApplyVehicleDamageFrom", boss, 10000, 1)
		_check(mode.get("BossPeerId") == 0, "wreck consumes the boss identity")
		_check(gm.call("GetPlayerMoney", 1) == before + 1000, "convoy bounty credited once")
	for shift in range(5, 9):
		mode.call("AddCashScore", 1, mode.get("CurrentCashQuota"))
		await process_frame
		shell.call("AdvanceOrRestartRun")
		await physics_frame
		var expected := "turf_war" if shift == 6 else "blackout_surge" if shift == 8 else ""
		_check(mode.call("GetShiftNumber") == shift and mode.get("BossEventId") == expected, "event and reset on shift %d" % shift)

func _check_boss_shifts() -> void:
	for shift in range(1, 10):
		var event: Dictionary = _probe.call("BossShiftRules", SEED, shift)
		_check(event["active"] == (shift in [4, 6, 8]), "boss eligibility at shift %d" % shift)

	# A fixed seed locks the event order and tuning across retries.
	var convoy: Dictionary = _probe.call("BossShiftRules", SEED, 4)
	var turf: Dictionary = _probe.call("BossShiftRules", SEED, 6)
	var blackout: Dictionary = _probe.call("BossShiftRules", SEED, 8)
	_check(convoy["id"] == "syndicate_convoy" and convoy["hp"] == 350, "convoy boss HP")
	_check(turf["id"] == "turf_war" and is_equal_approx(turf["reward"], 1.75), "turf war rewards")
	_check(blackout["id"] == "blackout_surge" and is_equal_approx(blackout["quota"], 1.35), "blackout quota")
	_check(convoy == _probe.call("BossShiftRules", SEED, 4), "boss selection repeats after later shifts")

func _check_raid_quotas() -> void:
	for players in range(2, 5):
		var quotas: PackedInt32Array = _probe.call("RaidWaveQuotas", players)
		var expected := PackedInt32Array([1800 * players, 2600 * players, 3500 * players])
		_check(quotas == expected, "three wave quotas for %d players" % players)
	_check(_probe.call("RaidWaveQuotas", 5) == _probe.call("RaidWaveQuotas", 4), "raid size cap")

func _check_daily_modifiers() -> void:
	var seen := {}
	for seed_value in range(SEED, SEED + 32):
		var raw: String = _probe.call("DailyCityModifiers", seed_value)
		var pair: Variant = JSON.parse_string(raw)
		if not (pair is Array and pair.size() == 2):
			_check(false, "expected two daily modifiers for seed %d" % seed_value)
			continue
		var first: String = pair[0]["Id"]
		var second: String = pair[1]["Id"]
		_check(first != second, "distinct modifiers for seed %d" % seed_value)
		seen[first] = true
		seen[second] = true
		if seed_value == SEED:
			_check(first == "glass_cannons" and second == "speed_demon", "seeded daily modifier pair")
		_check(raw == _probe.call("DailyCityModifiers", seed_value), "repeat daily seed %d" % seed_value)
	_check(seen.size() == 8, "sampled daily seeds cover all eight modifiers")

func _check(condition: bool, message: String) -> void:
	if condition:
		return
	_failures.append(message)
	push_error("ENDGAME_RAID_SMOKE_FAIL: %s" % message)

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
		print("ENDGAME_RAID_SMOKE_PASS")
		quit(0)
	else:
		print("ENDGAME_RAID_SMOKE_FAIL count=%d" % _failures.size())
		quit(1)
