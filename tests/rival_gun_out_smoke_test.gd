extends SceneTree

const MAIN_SCENE := "res://default_3d.tscn"
const SEED := 1337

var _failures: Array[String] = []
var _scene: Node
var _probe: Node
var _profile_directory := ""


func _initialize() -> void:
	call_deferred("_run")


func _run() -> void:
	_profile_directory = ProjectSettings.globalize_path(
		"res://artifacts/harness/rival-gun-out-smoke-%s" % Time.get_ticks_usec())
	DirAccess.make_dir_recursive_absolute(_profile_directory)

	var probe_script: Script = load("res://tests/harness/RivalCombatProbe.cs")
	var rival_probe: RefCounted = probe_script.new() as RefCounted
	var pure_failures: Array = rival_probe.call("CheckRivalCombat")
	for failure in pure_failures:
		_failures.append(str(failure))

	var packed := load(MAIN_SCENE) as PackedScene
	_check(packed != null, "could load %s" % MAIN_SCENE)
	if packed == null:
		await _finish()
		return

	var harness_probe_script: Script = load("res://tests/harness/HarnessProbe.cs")
	_scene = packed.instantiate()
	_probe = harness_probe_script.new() as Node
	_probe.call("ConfigureScene", _scene, SEED, _profile_directory)
	_probe.call("SetSetupMode", "fixture")
	root.add_child(_probe)
	root.add_child(_scene)
	await _wait_frames(3)

	var shell := _scene.find_child("RetroNeonCabShell", true, false) as Node
	var taxi_mode := _scene.find_child("TaxiMode", true, false) as Node
	var gm := _scene.find_child("GameManager", true, false) as Node
	var director := _scene.find_child("CombatDirector", true, false) as Node
	_check(shell != null and taxi_mode != null and gm != null and director != null, "scene exposes shell, TaxiMode, GameManager, CombatDirector")
	if shell == null or taxi_mode == null or gm == null or director == null:
		await _finish()
		return

	gm.set("SoloAiCount", 3)
	taxi_mode.set("CountdownSeconds", 0.0)
	shell.call("StartRun")
	for _i in 30:
		if int(taxi_mode.call("GetPhaseValue")) == 2:
			break
		await _wait_physics_frames(1)
	_check(int(taxi_mode.call("GetPhaseValue")) == 2, "TaxiMode entered Active phase")

	var player := gm.call("GetKart", 1) as Node3D
	var rival := gm.call("GetKart", 100) as Node3D
	_check(player != null and rival != null, "solo run exposes player and rival")
	if player == null or rival == null:
		await _finish()
		return

	player.set("Freeze", true)
	rival.set("Freeze", true)
	player.set("linear_velocity", Vector3.ZERO)
	rival.set("linear_velocity", Vector3.ZERO)
	await _wait_physics_frames(2)

	# Place player in front-left of rival (gunner side) within window arc and range.
	rival.global_position = Vector3(0.0, 0.5, 0.0)
	rival.rotation = Vector3(0.0, 0.0, 0.0) # faces +Z
	player.global_position = Vector3(-6.0, 0.5, 10.0)
	player.rotation = Vector3(0.0, PI, 0.0)
	player.set("linear_velocity", Vector3.ZERO)
	rival.set("linear_velocity", Vector3.ZERO)
	await _wait_physics_frames(2)

	_check(bool(gm.call("EquipWeapon", 100, "rattle_mg", 1)), "EquipWeapon grants rival rattle_mg")
	var ai_controller := _find_ai_controller(rival)
	_check(ai_controller != null, "rival has KartAIController")
	if ai_controller == null:
		await _finish()
		return

	var nodes_before := _scene.get_tree().get_node_count()
	var ai_shots_before := int(director.call("GetAiShotCount"))
	var player_hp_before := int(gm.call("GetPlayerHealth", 1))
	var rival_home := Vector3(0.0, 0.5, 0.0)
	var player_home := Vector3(-6.0, 0.5, 10.0)

	# Advance through reaction delay and into firing.
	var saw_aiming := false
	var saw_shot := false
	for _i in 120:
		rival.global_position = rival_home
		rival.rotation = Vector3.ZERO
		rival.set("linear_velocity", Vector3.ZERO)
		await _wait_physics_frames(1)
		var state := int(ai_controller.call("GetGunOutState"))
		if state == 1 or state == 2:
			saw_aiming = true
		if int(director.call("GetAiShotCount")) > ai_shots_before:
			saw_shot = true
			break
	_check(saw_aiming, "rival entered Gun-Out acquire/aim state")
	_check(saw_shot, "rival fired through shared AI path")
	_check(bool(director.call("GetLastAiShotHandledBySharedPath")), "director marked last AI shot as shared-path handled")
	_check(int(director.call("GetAiShotCount")) > ai_shots_before, "AI shot count increased")
	_check(int(gm.call("GetPlayerHealth", 1)) < player_hp_before, "shared AI shot damaged player")
	var rival_weapon: Dictionary = _probe.call("ObservePeerWeapon", _scene, 100)
	_check(int(rival_weapon.get("weapon_ammo", 999)) < 36, "real runtime ammo was consumed by rival shot")
	_check(int(ai_controller.call("GetGunOutTargetPeerId")) == 1, "rival aimed at local player")

	# Steady AI ticks must reuse resolved weapon stats instead of rebuilding them.
	player.global_position = Vector3(-6.0, 0.5, 120.0)
	_probe.call("SetPerfProbeEnabled", true)
	_probe.call("ResetPerfProbe")
	for _i in 60:
		rival.global_position = rival_home
		rival.rotation = Vector3.ZERO
		rival.set("linear_velocity", Vector3.ZERO)
		await _wait_physics_frames(1)
	var ai_row := _find_hotspot(_probe.call("CapturePerfHotspots"), "AiControllerPhysics")
	_probe.call("SetPerfProbeEnabled", false)
	player.global_position = player_home
	var ai_calls := int(ai_row.get("calls", 0))
	var ai_bytes := int(ai_row.get("allocated_bytes", 0))
	_check(ai_calls > 0 and ai_bytes <= ai_calls * 64,
		"steady AI ticks reuse weapon stats (calls=%d bytes=%d)" % [ai_calls, ai_bytes])

	var nodes_after_first := _scene.get_tree().get_node_count()
	# Allow the one-time lazy combat-service creation, then verify a second real shot
	# adds no nodes. Rivals keep their normal steering input, so pin the test cab.
	var saw_second_shot := false
	for _i in 90:
		rival.global_position = rival_home
		rival.rotation = Vector3.ZERO
		rival.set("linear_velocity", Vector3.ZERO)
		await _wait_physics_frames(1)
		if int(director.call("GetAiShotCount")) > ai_shots_before + 1:
			saw_second_shot = true
			break
	var nodes_after_second := _scene.get_tree().get_node_count()
	_check(saw_second_shot, "rival fired a second shot through shared AI cadence")
	_check(nodes_after_second - nodes_after_first <= 4, "no unbounded per-shot node growth after lazy setup (%d -> %d, initial lazy %d -> %d)" % [nodes_after_first, nodes_after_second, nodes_before, nodes_after_first])

	# Semi-auto weapons need a fresh trigger edge for every AI shot; otherwise the
	# first shell succeeds and every later retry is declined as consume_failed.
	gm.call("TryPurchaseRepair", 1, 0)
	_check(bool(gm.call("EquipWeapon", 100, "side_flak", 1)), "EquipWeapon grants rival semi-auto side_flak")
	await _wait_physics_frames(2)
	var semi_before := int(director.call("GetAiShotCount"))
	var semi_first := false
	for _i in 150:
		rival.global_position = rival_home
		rival.rotation = Vector3.ZERO
		rival.set("linear_velocity", Vector3.ZERO)
		await _wait_physics_frames(1)
		if int(director.call("GetAiShotCount")) > semi_before:
			semi_first = true
			break
	_check(semi_first, "semi-auto rival fired its first Curbside Special shot")
	var semi_second := false
	for _i in 210:
		rival.global_position = rival_home
		rival.rotation = Vector3.ZERO
		rival.set("linear_velocity", Vector3.ZERO)
		await _wait_physics_frames(1)
		if int(director.call("GetAiShotCount")) > semi_before + 1:
			semi_second = true
			break
	_check(semi_second, "semi-auto rival fired a second Curbside Special shot")
	var semi_weapon: Dictionary = _probe.call("ObservePeerWeapon", _scene, 100)
	_check(int(semi_weapon.get("weapon_ammo", 999)) <= 4, "semi-auto rival consumed two shells from the real runtime")
	gm.call("TryPurchaseRepair", 1, 0)
	await _wait_physics_frames(2)

	# Out of range causes duck/return.
	player.global_position = Vector3(-6.0, 0.5, 120.0)
	for _i in 60:
		rival.global_position = rival_home
		rival.rotation = Vector3.ZERO
		rival.set("linear_velocity", Vector3.ZERO)
		await _wait_physics_frames(1)
	var state_out_of_range := int(ai_controller.call("GetGunOutState"))
	_check(state_out_of_range == 0, "out of range finishes duck and returns to driving (state=%d)" % state_out_of_range)

	# Stunned rival ducks.
	player.global_position = player_home
	rival.global_position = rival_home
	rival.rotation = Vector3(0.0, 0.0, 0.0)
	player.set("linear_velocity", Vector3.ZERO)
	rival.set("linear_velocity", Vector3.ZERO)
	# Re-arm to ensure it can aim again.
	gm.call("EquipWeapon", 100, "rattle_mg", 1)
	for _i in 30:
		rival.global_position = rival_home
		rival.rotation = Vector3.ZERO
		rival.set("linear_velocity", Vector3.ZERO)
		await _wait_physics_frames(1)
	rival.call("ApplyStun", 1.0)
	for _i in 10:
		rival.global_position = rival_home
		rival.rotation = Vector3.ZERO
		rival.set("linear_velocity", Vector3.ZERO)
		await _wait_physics_frames(1)
	_check(int(ai_controller.call("GetGunOutState")) == 0, "stunned rival clears Gun-Out immediately and does not fire")

	# Depleted weapon causes duck/return without legacy fallback.
	rival.call("ApplyStun", 0.0)
	player.global_position = player_home
	rival.global_position = rival_home
	player.set("linear_velocity", Vector3.ZERO)
	rival.set("linear_velocity", Vector3.ZERO)
	# Swap to a cab gadget so the Rival no longer has a gun-out handheld weapon.
	gm.call("EquipWeapon", 100, "rattle_mg", 1)
	for _i in 20:
		rival.global_position = rival_home
		rival.rotation = Vector3.ZERO
		rival.set("linear_velocity", Vector3.ZERO)
		await _wait_physics_frames(1)
	gm.call("EquipWeapon", 100, "emp_shunt", 1)
	for _i in 30:
		rival.global_position = rival_home
		rival.rotation = Vector3.ZERO
		rival.set("linear_velocity", Vector3.ZERO)
		await _wait_physics_frames(1)
	var ai_shots_after_deplete := int(director.call("GetAiShotCount"))
	await _wait_physics_frames(30)
	_check(int(director.call("GetAiShotCount")) == ai_shots_after_deplete, "depleted rival does not keep firing")
	_check(int(ai_controller.call("GetGunOutState")) == 0, "depleted rival clears Gun-Out immediately")

	await _finish()


func _find_ai_controller(rival: Node) -> Node:
	for child in rival.get_children():
		if child.has_method("GetGunOutState"):
			return child
	return null


func _find_hotspot(rows: Array, hotspot: String) -> Dictionary:
	for row in rows:
		if str(row.get("hotspot", "")) == hotspot:
			return row
	return {}


func _wait_frames(count: int) -> void:
	for _i in count:
		await process_frame


func _wait_physics_frames(count: int) -> void:
	for _i in count:
		await physics_frame


func _check(condition: bool, label: String) -> void:
	if condition:
		print("PASS: %s" % label)
	else:
		print("FAIL: %s" % label)
		_failures.append(label)


func _finish() -> void:
	if is_instance_valid(_scene):
		var shell := _scene.find_child("RetroNeonCabShell", true, false) as Node
		if shell != null and shell.has_method("ExitToMainMenu"):
			shell.call("ExitToMainMenu")
		_scene.queue_free()
	current_scene = null
	if is_instance_valid(_probe):
		_probe.call("ReleaseAudioManagerResources")
	var audio_manager := root.get_node_or_null("AudioManager") as Node
	if audio_manager != null:
		audio_manager.queue_free()
	await preload("res://tests/harness/audio_drain.gd").wait_for_release(self)
	if is_instance_valid(_probe):
		_probe.call("CollectManagedResources")
		_probe.free()
	for failure in _failures:
		print("FAIL: %s" % failure)
	if _failures.is_empty():
		print("PASS: rival gun-out smoke")
		quit(0)
		return
	quit(1)
