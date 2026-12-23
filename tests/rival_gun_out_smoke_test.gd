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

	# Advance through reaction delay and into firing.
	var saw_aiming := false
	var saw_shot := false
	for _i in 120:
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
	var rival_weapon: Dictionary = _weapon_state(gm, 100)
	_check(int(rival_weapon.get("ammo", 999)) < 36, "real runtime ammo was consumed by rival shot")
	_check(int(ai_controller.call("GetGunOutTargetPeerId")) == 1, "rival aimed at local player")

	var nodes_after_shots := _scene.get_tree().get_node_count()
	_check(nodes_after_shots - nodes_before <= 4, "no per-shot node growth beyond lazy batch (%d -> %d)" % [nodes_before, nodes_after_shots])

	# Out of range causes duck/return.
	player.global_position = Vector3(-6.0, 0.5, 120.0)
	await _wait_physics_frames(60)
	var state_out_of_range := int(ai_controller.call("GetGunOutState"))
	_check(state_out_of_range == 0 or state_out_of_range == 3, "out of range causes duck/return to driving (state=%d)" % state_out_of_range)

	# Stunned rival ducks.
	player.global_position = Vector3(-6.0, 0.5, 10.0)
	rival.global_position = Vector3(0.0, 0.5, 0.0)
	rival.rotation = Vector3(0.0, 0.0, 0.0)
	player.set("linear_velocity", Vector3.ZERO)
	rival.set("linear_velocity", Vector3.ZERO)
	# Re-arm to ensure it can aim again.
	gm.call("EquipWeapon", 100, "rattle_mg", 1)
	await _wait_physics_frames(30)
	rival.call("ApplyStun", 1.0)
	await _wait_physics_frames(10)
	_check(int(ai_controller.call("GetGunOutState")) == 0 or int(ai_controller.call("GetGunOutState")) == 3, "stunned rival ducks/does not fire")

	# Depleted weapon causes duck/return without legacy fallback.
	rival.call("ApplyStun", 0.0)
	player.global_position = Vector3(-6.0, 0.5, 10.0)
	rival.global_position = Vector3(0.0, 0.5, 0.0)
	player.set("linear_velocity", Vector3.ZERO)
	rival.set("linear_velocity", Vector3.ZERO)
	# Equip weapon then remove it to simulate depletion/no usable weapon.
	gm.call("EquipWeapon", 100, "rattle_mg", 1)
	await _wait_physics_frames(20)
	gm.call("SetPlayerWeapon", 100, null)
	await _wait_physics_frames(30)
	var ai_shots_after_deplete := int(director.call("GetAiShotCount"))
	await _wait_physics_frames(30)
	_check(int(director.call("GetAiShotCount")) == ai_shots_after_deplete, "depleted rival does not keep firing")
	_check(int(ai_controller.call("GetGunOutState")) == 0 or int(ai_controller.call("GetGunOutState")) == 3, "depleted rival ducks/returns")

	await _finish()


func _find_ai_controller(rival: Node) -> Node:
	for child in rival.get_children():
		if child.has_method("GetGunOutState"):
			return child
	return null


func _weapon_state(gm: Node, peer_id: int) -> Dictionary:
	var w = gm.call("GetPlayerWeapon", peer_id)
	if w == null:
		return {}
	return {"ammo": int(w.get("Ammo")), "reserve": int(w.get("Reserve")), "id": str(w.get("WeaponId"))}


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
	if _scene != null:
		_scene.queue_free()
	if _probe != null:
		_probe.queue_free()
	await process_frame
	for failure in _failures:
		print("FAIL: %s" % failure)
	if _failures.is_empty():
		print("PASS: rival gun-out smoke")
		quit(0)
		return
	quit(1)
