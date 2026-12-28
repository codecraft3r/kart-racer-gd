extends SceneTree

# Weapon damage must visibly strip a vehicle through the shared damage pipeline:
# real DamageService.ApplyHit hits on a live Kart, staged state, existing cab
# parts/dents, AI Rival coverage, a Crown Victoria GLB receiver, and repair reset.

const MAIN_SCENE := "res://default_3d.tscn"
const SEED := 1337
const AudioDrain := preload("res://tests/harness/audio_drain.gd")

const DAMAGE_BALLISTIC := 0
const DAMAGE_EXPLOSIVE := 2
const DAMAGE_SHOCK := 3
const PART_FRONT_BUMPER := 1 << 1
const PART_HOOD := 1 << 3
const PART_WINDSHIELD := 1 << 8
const ALL_PART_BITS := 0xFFE

var _failures: Array[String] = []
var _scene: Node
var _probe: Node
var _destruction_probe: RefCounted
var _profile_directory := ""


func _initialize() -> void:
	call_deferred("_run")


func _run() -> void:
	_profile_directory = ProjectSettings.globalize_path(
		"res://artifacts/harness/vehicle-weapon-damage-%s" % Time.get_ticks_usec())
	DirAccess.make_dir_recursive_absolute(_profile_directory)

	# Pure staged-state checks first: they need no scene and fail fast.
	var probe_script: Script = load("res://tests/harness/VehicleDestructionProbe.cs")
	_check(probe_script != null, "could load VehicleDestructionProbe.cs")
	if probe_script == null:
		await _finish()
		return
	_destruction_probe = probe_script.new()
	for failure in _destruction_probe.call("CheckVehicleDestruction"):
		_fail("VehicleDestructionProbe: %s" % failure)

	# Boot the real game scene through HarnessProbe.
	var packed := load(MAIN_SCENE) as PackedScene
	_check(packed != null, "could load %s" % MAIN_SCENE)
	if packed == null:
		await _finish()
		return

	var harness_script: Script = load("res://tests/harness/HarnessProbe.cs")
	_check(harness_script != null, "could load HarnessProbe.cs")
	if harness_script == null:
		await _finish()
		return

	_scene = packed.instantiate()
	_probe = harness_script.new() as Node
	_probe.call("ConfigureScene", _scene, SEED, _profile_directory)
	_probe.call("SetSetupMode", "fixture")
	root.add_child(_probe)
	root.add_child(_scene)
	await _wait_frames(3)

	var shell := _scene.find_child("RetroNeonCabShell", true, false) as Node
	var taxi_mode := _scene.find_child("TaxiMode", true, false) as Node
	var gm := _scene.find_child("GameManager", true, false) as Node
	var director := _scene.find_child("CombatDirector", true, false) as Node
	_check(shell != null and taxi_mode != null and gm != null, "scene exposes shell, TaxiMode and GameManager")
	_check(director != null, "GameManager creates CombatDirector")
	if shell == null or taxi_mode == null or gm == null or director == null:
		await _finish()
		return

	gm.set("SoloAiCount", 1)
	taxi_mode.set("CountdownSeconds", 0.0)
	shell.call("StartRun")
	for _i in 120:
		if int(taxi_mode.call("GetPhaseValue")) == 2:
			break
		await _wait_physics_frames(1)
	_check(int(taxi_mode.call("GetPhaseValue")) == 2, "TaxiMode entered Active phase")

	var player := gm.call("GetKart", 1) as Node3D
	var rival := gm.call("GetKart", 100) as Node3D
	_check(player != null and rival != null, "solo run exposes the player and one Rival")
	if player == null or rival == null:
		await _finish()
		return

	player.set("linear_velocity", Vector3.ZERO)
	rival.set("Freeze", true)
	rival.set("linear_velocity", Vector3.ZERO)
	await _wait_physics_frames(2)

	_check(int(player.call("GetVehicleDestructionStage")) == 0, "player starts at intact stage")
	_check(int(gm.call("GetPlayerHealth", 1)) == 100, "player starts at full hull")

	# --- Ballistic front hits strip bumper, hood and windshield -----------------
	var health_before := int(gm.call("GetPlayerHealth", 1))
	var last_hit: Dictionary
	for _i in 10:
		last_hit = _destruction_probe.call("ApplyWeaponHit", player, 8, DAMAGE_BALLISTIC, Vector3(0.0, 0.25, 1.4), 999)
	_check(bool(last_hit.get("applied", false)), "front ballistic hit applies through DamageService")
	_check(int(gm.call("GetPlayerHealth", 1)) < health_before, "weapon damage reduced the hull")
	var stage_after_hits := int(player.call("GetVehicleDestructionStage"))
	var cumulative_after_hits := int(player.call("GetCumulativeVisualDamage"))
	var missing_after_hits := int(player.call("GetMissingPanels"))
	var dents_after_hits: Vector4 = player.call("GetCabDents")
	_check(stage_after_hits >= 2, "staged destruction reached stripped, stage=%d" % stage_after_hits)
	_check(cumulative_after_hits >= 55, "cumulative visual damage advanced, %d" % cumulative_after_hits)
	_check((missing_after_hits & PART_FRONT_BUMPER) != 0, "front bumper was stripped")
	_check((missing_after_hits & PART_HOOD) != 0, "hood was stripped")
	_check((missing_after_hits & PART_WINDSHIELD) != 0, "windshield glass was broken")
	_check(dents_after_hits.x > 0.0, "front dent was recorded, dents=%s" % dents_after_hits)

	# --- The same ApplyDamage path covers an AI Rival ---------------------------
	var rival_health_before := int(gm.call("GetPlayerHealth", 100))
	var rival_hit: Dictionary = _destruction_probe.call("ApplyWeaponHit", rival, 20, DAMAGE_BALLISTIC, Vector3(0.0, 0.25, 1.4), 1)
	_check(bool(rival_hit.get("applied", false)), "AI Rival hit applies through DamageService")
	_check(int(gm.call("GetPlayerHealth", 100)) < rival_health_before, "AI Rival hull took damage")
	_check(int(rival.call("GetVehicleDestructionStage")) >= 1, "AI Rival uses the same staged destruction path")

	# --- RestoreCab and paid repair both return the cab to intact --------------
	player.call("RestoreCab")
	await _wait_frames(1)
	_check(int(player.call("GetVehicleDestructionStage")) == 0, "RestoreCab resets the stage to intact")
	_check(int(player.call("GetMissingPanels")) == 0, "RestoreCab restores every panel")
	_check(player.call("GetCabDents") == Vector4.ZERO, "RestoreCab clears cab dents")

	_check(bool(gm.call("TryPurchaseRepair", 1, 0)), "repair is accepted for the damaged cab")
	_check(int(gm.call("GetPlayerHealth", 1)) == 100, "repair restores the hull")
	_check(int(player.call("GetVehicleDestructionStage")) == 0, "repair keeps the stage intact")

	# --- Explosive hit wrecks the shell, then repair resets it ------------------
	var explosive_before := int(gm.call("GetPlayerHealth", 1))
	var explosive_hit: Dictionary = _destruction_probe.call("ApplyWeaponHit", player, 95, DAMAGE_EXPLOSIVE, Vector3(0.0, 0.3, 1.2), 999)
	_check(bool(explosive_hit.get("applied", false)), "explosive hit applies through DamageService")
	_check(int(gm.call("GetPlayerHealth", 1)) == explosive_before - 95, "explosive hit removed its hull damage")
	_check(int(player.call("GetVehicleDestructionStage")) == 3, "explosive hit reaches the wrecked shell")
	_check(int(player.call("GetMissingPanels")) == ALL_PART_BITS, "wrecked shell strips every panel bit")
	var wreck_dents: Vector4 = player.call("GetCabDents")
	_check(wreck_dents.x > 0.0, "explosive hit records a front dent")

	_check(bool(gm.call("TryPurchaseRepair", 1, 0)), "repair is accepted for the wrecked cab")
	_check(int(gm.call("GetPlayerHealth", 1)) == 100, "repair restores the wrecked hull")
	_check(int(player.call("GetVehicleDestructionStage")) == 0, "repair resets the wrecked stage")
	_check(int(player.call("GetMissingPanels")) == 0, "repair restores the wrecked panels")
	_check(player.call("GetCabDents") == Vector4.ZERO, "repair clears the wrecked dents")

	# --- Shock stuns but never strips panels ------------------------------------
	var shock_before := int(gm.call("GetPlayerHealth", 1))
	var shock_hit: Dictionary = _destruction_probe.call("ApplyWeaponHit", player, 30, DAMAGE_SHOCK, Vector3(0.0, 0.5, 0.0), 999)
	_check(bool(shock_hit.get("applied", false)), "shock hit applies through the existing hull path")
	_check(int(gm.call("GetPlayerHealth", 1)) < shock_before, "shock kept its existing hull behavior")
	_check(int(player.call("GetVehicleDestructionStage")) == 0, "shock does not advance the destruction stage")
	_check(int(player.call("GetMissingPanels")) == 0, "shock strips no panels")
	_check(player.call("GetCabDents") == Vector4.ZERO, "shock adds no dents")
	_check(float(player.get("StunTimer")) > 0.0, "shock stuns the kart")

	gm.call("TryPurchaseRepair", 1, 0)
	await _wait_frames(1)

	# --- ResetForRun covers both depot respawn and shift reset ----------------
	for _i in 3:
		_destruction_probe.call("ApplyWeaponHit", player, 8, DAMAGE_BALLISTIC, Vector3(0.0, 0.25, 1.4), 999)
	_check(int(player.call("GetVehicleDestructionStage")) >= 1, "damage before reset staged the cab")
	player.call("ResetForRun", player.global_transform)
	await _wait_frames(1)
	_check(int(player.call("GetVehicleDestructionStage")) == 0, "ResetForRun resets the stage to intact")
	_check(int(player.call("GetMissingPanels")) == 0, "ResetForRun restores every panel")
	_check(player.call("GetCabDents") == Vector4.ZERO, "ResetForRun clears cab dents")

	# --- Blast contacts localize to the side facing the explosion ----------------
	var rear_blast: Dictionary = _destruction_probe.call("ApplyBlastWeaponHit", player, 20, Vector3(0.0, 0.2, -7.0))
	var rear_dents: Vector4 = player.call("GetCabDents")
	_check(bool(rear_blast.get("applied", false)), "rear blast hit applies through DamageService")
	_check(int(rear_blast.get("zone", -1)) == 1, "rear blast localizes to rear zone (got %d)" % int(rear_blast.get("zone", -1)))
	_check(rear_dents.y > 0.0 and rear_dents.x == 0.0, "rear blast dents only the rear slot, dents=%s" % rear_dents)
	player.call("RestoreCab")
	gm.call("TryPurchaseRepair", 1, 0)
	await _wait_frames(1)

	# --- Ram damage before the first weapon hit keeps the authored hull ceiling ---
	gm.call("ApplyVehicleDamageFrom", 1, 60, 0)
	_check(int(gm.call("GetPlayerHealth", 1)) == 40, "ram damage reduced hull to 40 before weapon hit")
	var after_ram_hit: Dictionary = _destruction_probe.call("ApplyWeaponHit", player, 5, DAMAGE_BALLISTIC, Vector3(0.0, 0.25, 1.4), 999)
	_check(bool(after_ram_hit.get("applied", false)), "weapon hit after ram damage applies")
	_check(int(player.call("GetVehicleDestructionStage")) >= 2, "weapon hit after ram uses full-hull staging, stage=%d" % int(player.call("GetVehicleDestructionStage")))
	_check(absf(float(player.call("GetHullFraction")) - 0.35) < 0.01, "hull fraction stays relative to authored max hull, got %.2f" % float(player.call("GetHullFraction")))
	gm.call("TryPurchaseRepair", 1, 0)
	await _wait_frames(1)

	# --- Crown Victoria GLB receiver -------------------------------------------
	var crown: Dictionary = _destruction_probe.call("ApplyCrownWeaponHit", player, 95, DAMAGE_EXPLOSIVE, Vector3(0.0, 0.35, 1.2))
	_check(not crown.has("error"), "Crown Victoria GLB receiver ran: %s" % crown.get("error", "ok"))
	_check(bool(crown.get("accepted", false)), "Crown receiver accepted the weapon hit")
	_check(int(crown.get("stage", 0)) == 3, "Crown receiver reached the wrecked stage")
	_check(int(crown.get("cumulative", 0)) >= 100, "Crown receiver accumulated visual damage")
	_check(int(crown.get("dents", 0)) > 0, "Crown receiver applied dent morphs")
	_check(int(crown.get("gone", 0)) > 0, "Crown receiver detached or broke existing parts")
	_check(int(crown.get("reset_stage", -1)) == 0, "Crown ResetDamage restores the intact stage")
	_check(int(crown.get("reset_gone", -1)) == 0, "Crown ResetDamage restores every part")
	await _wait_frames(2)

	await _finish()


func _check(condition: bool, message: String) -> void:
	if condition:
		return
	_failures.append(message)
	push_error("VEHICLE_WEAPON_DAMAGE_FAIL: %s" % message)


func _fail(message: String) -> void:
	_failures.append(message)
	push_error("VEHICLE_WEAPON_DAMAGE_FAIL: %s" % message)


func _wait_frames(count: int) -> void:
	for _i in count:
		await process_frame


func _wait_physics_frames(count: int) -> void:
	for _i in count:
		await physics_frame


func _finish() -> void:
	if is_instance_valid(_scene):
		var shell := _scene.find_child("RetroNeonCabShell", true, false) as Node
		if shell != null:
			shell.call("ExitToMainMenu")
		var endless_director := root.find_child("EndlessRoadDirector", true, false) as Node
		if endless_director != null and endless_director.has_method("Deactivate"):
			endless_director.call("Deactivate")
		var endless_mode := root.get_node_or_null("EndlessRoadMode") as Node
		if endless_mode != null and endless_mode.has_method("ResetRun"):
			endless_mode.call("ResetRun")
	var audio_manager := root.get_node_or_null("AudioManager") as Node
	if is_instance_valid(_probe):
		_probe.call("ReleaseAudioManagerResources")
	if audio_manager != null:
		audio_manager.queue_free()
	audio_manager = null
	var scene_to_free := _scene
	var probe_to_free := _probe
	_scene = null
	_probe = null
	_destruction_probe = null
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
		print("VEHICLE_WEAPON_DAMAGE_SUCCESS")
		quit(0)
	else:
		push_error("VEHICLE_WEAPON_DAMAGE_FAILED: %d assertion(s)" % _failures.size())
		quit(1)
