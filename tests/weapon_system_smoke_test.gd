extends SceneTree

const MAIN_SCENE := "res://default_3d.tscn"
const SEED := 1337
const AudioDrain := preload("res://tests/harness/audio_drain.gd")

var _failures: Array[String] = []
var _scene: Node
var _probe: Node
var _profile_directory := ""


func _initialize() -> void:
	call_deferred("_run")


func _run() -> void:
	_profile_directory = ProjectSettings.globalize_path(
		"res://artifacts/harness/weapon-system-smoke-%s" % Time.get_ticks_usec())
	DirAccess.make_dir_recursive_absolute(_profile_directory)

	var packed := load(MAIN_SCENE) as PackedScene
	_check(packed != null, "could load %s" % MAIN_SCENE)
	if packed == null:
		await _finish()
		return

	var probe_script: Script = load("res://tests/harness/HarnessProbe.cs")
	_scene = packed.instantiate()
	_probe = probe_script.new() as Node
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

	gm.set("SoloAiCount", 3)
	taxi_mode.set("CountdownSeconds", 0.0)
	shell.call("StartRun")
	for _i in 30:
		if int(taxi_mode.call("GetPhaseValue")) == 2:
			break
		await _wait_physics_frames(1)
	_check(int(taxi_mode.call("GetPhaseValue")) == 2, "TaxiMode entered Active phase")

	var player := gm.call("GetKart", 1) as Node3D
	var rival_a := gm.call("GetKart", 100) as Node3D
	var rival_b := gm.call("GetKart", 101) as Node3D
	var rival_c := gm.call("GetKart", 102) as Node3D
	_check(player != null and rival_a != null and rival_b != null and rival_c != null, "solo run exposes local player and three rivals")
	if player == null or rival_a == null or rival_b == null or rival_c == null:
		await _finish()
		return

	for rival in [rival_a, rival_b, rival_c]:
		rival.set("Freeze", true)
		player.set("linear_velocity", Vector3.ZERO)
	await _wait_physics_frames(2)
	_check(not bool(player.get("BakedDriverHidden")), "Driving keeps the baked cab driver visible")

	var alloc_probe := preload("res://tests/harness/CombatAllocationProbe.cs").new()
	for failure in alloc_probe.call("CheckRegisteredIdReuse", gm):
		_check(false, str(failure))

	# --- Gun-Out with Rattle Can -------------------------------------------------
	_check(bool(gm.call("EquipWeapon", 1, "rattle_mg", 1)), "EquipWeapon grants rattle_mg")
	var forward: Vector3 = player.global_transform.basis.z.normalized()
	director.call("SetLocalAimYaw", atan2(forward.x, forward.z))
	_park_far(rival_b)
	_park_far(rival_c)
	_place_in_front(rival_a, player.global_position, forward, 9.0)
	await _wait_physics_frames(3)
	var shots_before := int(director.call("GetShotCount"))
	var rival_a_hp_before := int(gm.call("GetPlayerHealth", 100))
	Input.action_press("aim_weapon")
	await _wait_physics_frames(3)
	_check(int(director.call("GetLocalStanceKind")) == 1, "holding Aim enters Gun-Out")
	_check(bool(player.get("BakedDriverHidden")), "Gun-Out hides the baked cab driver while the weapon rig is active")
	Input.action_press("fire_weapon")
	await _wait_physics_frames(22)
	Input.action_release("fire_weapon")
	Input.action_release("aim_weapon")
	await _wait_physics_frames(16)
	_check(int(director.call("GetLocalStanceKind")) == 0, "releasing Aim returns to Driving")
	_check(not bool(player.get("BakedDriverHidden")), "returning to Driving restores the baked cab driver")
	_check(int(director.call("GetShotCount")) >= shots_before + 2, "Rattle Can fired through the shared resolver")
	_check(int(gm.call("GetPlayerHealth", 100)) < rival_a_hp_before, "Rattle Can damaged the Rival through DamageService")
	var weapon_obs: Dictionary = shell.call("ObserveHarnessState")
	_check(str(weapon_obs.get("weapon_id", "")) == "rattle_mg" and int(weapon_obs.get("weapon_ammo", 36)) < 36, "Rattle Can magazine was decremented by the runtime")

	# Tapping Fire without Aim performs one quick Gun-Out cycle and ducks back.
	await _wait_physics_frames(10)
	var quick_before := int(director.call("GetShotCount"))
	Input.action_press("fire_weapon")
	await _wait_physics_frames(2)
	Input.action_release("fire_weapon")
	await _wait_physics_frames(22)
	_check(int(director.call("GetShotCount")) > quick_before, "tapping Fire while driving quick-fires through Gun-Out")
	_check(int(director.call("GetLocalStanceKind")) == 0, "quick-fire ducks back into Driving")

	# --- Brake, exit, and fire Curbside Special in Street Stance ------------------
	_check(bool(gm.call("EquipWeapon", 1, "side_flak", 1)), "EquipWeapon grants Curbside Special")
	await _wait_physics_frames(2)
	var director_yaw := atan2(forward.x, forward.z)
	director.call("SetLocalAimYaw", director_yaw)
	Input.action_press("leave_vehicle")
	var entered_street := false
	for _i in 150:
		await _wait_physics_frames(1)
		if int(director.call("GetLocalStanceKind")) == 3:
			entered_street = true
			break
	Input.action_release("leave_vehicle")
	_check(entered_street, "holding Exit brakes and enters Street Stance")
	if entered_street:
		_check(bool(director.call("HasActiveDriverActor")), "Street Stance activates the visible DriverActor")
		_check(bool(player.get("BakedDriverHidden")), "Street Stance hides the baked cab driver")
		var driver_pos: Vector3 = director.call("GetActiveDriverPosition")
		_check(driver_pos.distance_to(player.global_position) < 4.0 and driver_pos.distance_to(player.global_position) > 0.4, "DriverActor stands beside the cab within the tether")
		var rival_b_hp_before := int(gm.call("GetPlayerHealth", 101))
		_park_far(rival_a)
		_park_far(rival_c)
		_place_in_front(rival_b, driver_pos, forward, 6.0)
		await _wait_physics_frames(3)
		var street_shots_before := int(director.call("GetShotCount"))
		Input.action_press("fire_weapon")
		await _wait_physics_frames(6)
		Input.action_release("fire_weapon")
		await _wait_physics_frames(3)
		_check(int(director.call("GetShotCount")) > street_shots_before, "Street Stance fire request emits a Curbside Special shot")
		_check(int(gm.call("GetPlayerHealth", 101)) < rival_b_hp_before, "Curbside Special pellet spread damaged the Rival")

		# Return dash restores the seated driver and Driving stance.
		Input.action_press("leave_vehicle")
		await _wait_physics_frames(3)
		Input.action_release("leave_vehicle")
		var returned := false
		for _i in 100:
			await _wait_physics_frames(1)
			if int(director.call("GetLocalStanceKind")) == 0:
				returned = true
				break
		_check(returned, "Enter/Exit returns the driver and Driving stance")
		_check(not bool(director.call("HasActiveDriverActor")), "returned Street Stance hides the DriverActor")
		_check(not bool(player.get("BakedDriverHidden")), "return dash restores the baked cab driver")

	# --- Destructible street prop hit by the shared resolver ----------------------
	_check(int(director.call("GetBreakableCount")) >= 6, "CombatDirector seeds destructible street props")
	for rival in [rival_a, rival_b, rival_c]:
		_park_far(rival)
	var forward3: Vector3 = player.global_transform.basis.z.normalized()
	director.call("SetLocalAimYaw", atan2(forward3.x, forward3.z))
	var prop_pos: Vector3 = player.global_position + forward3 * 5.0
	prop_pos.y = 0.08
	var breakables_before := int(director.call("GetBreakableCount"))
	var broken_before := int(director.call("GetBrokenBreakableCount"))
	director.call("SpawnWorldBreakable", 0, prop_pos, 0.0)
	_check(int(director.call("GetBreakableCount")) == breakables_before + 1, "world registers a spawned breakable prop")
	_check(bool(gm.call("EquipWeapon", 1, "rattle_mg", 1)), "EquipWeapon grants Rattle Can for destruction check")
	await _wait_physics_frames(3)
	Input.action_press("aim_weapon")
	await _wait_physics_frames(3)
	Input.action_press("fire_weapon")
	await _wait_physics_frames(44)
	Input.action_release("fire_weapon")
	Input.action_release("aim_weapon")
	await _wait_physics_frames(14)
	_check(int(director.call("GetBrokenBreakableCount")) > broken_before, "Rattle Can destroys a registered street prop")
	_check(int(director.call("GetActiveDebrisCount")) > 0, "breaking a street prop emits pooled debris")

	# --- A weapon pickup crate is a real damageable target ------------------------
	for rival in [rival_a, rival_b, rival_c]:
		_park_far(rival)
	var pickup_script: Script = load("res://world/WeaponPickup.cs")
	var pickup := pickup_script.new() as Area3D
	pickup.set("WeaponId", "pinball_gl")
	_scene.add_child(pickup)
	forward3 = player.global_transform.basis.z.normalized()
	pickup.global_position = Vector3(player.global_position.x + forward3.x * 6.0, 0.1, player.global_position.z + forward3.z * 6.0)
	await _wait_physics_frames(3)
	Input.action_press("aim_weapon")
	await _wait_physics_frames(4)
	var eye: Vector3 = pickup.get_viewport().get_camera_3d().global_position
	var target_center: Vector3 = pickup.global_position + Vector3.UP * 0.9
	var to_pickup: Vector3 = target_center - eye
	director.call("SetLocalAimAngles", atan2(to_pickup.x, to_pickup.z), clamp(asin(to_pickup.y / to_pickup.length()), -0.55, 0.65))
	await _wait_physics_frames(2)
	Input.action_press("fire_weapon")
	await _wait_physics_frames(42)
	Input.action_release("fire_weapon")
	Input.action_release("aim_weapon")
	await _wait_physics_frames(8)
	_check(not bool(pickup.call("IsAvailableForPickup")), "weapon pickup closes after taking combat damage")
	_check(int(pickup.call("GetPickupHealth")) == 0, "weapon pickup hitbox reaches zero health")
	pickup.queue_free()
	await _wait_physics_frames(3)

	# --- Pinball uses a solved fixed-speed lob against a larger prop --------------
	for rival in [rival_a, rival_b, rival_c]:
		_park_far(rival)
	var forward4: Vector3 = player.global_transform.basis.z.normalized()
	director.call("SetLocalAimYaw", atan2(forward4.x, forward4.z))
	var table_pos: Vector3 = player.global_position + forward4 * 10.0
	table_pos.y = 0.08
	var broken_before_lob := int(director.call("GetBrokenBreakableCount"))
	director.call("SpawnWorldBreakable", 1, table_pos, 0.0)
	_check(bool(gm.call("EquipWeapon", 1, "pinball_gl", 1)), "EquipWeapon grants Pinball")
	await _wait_physics_frames(3)
	var lob_shots_before := int(director.call("GetShotCount"))
	Input.action_press("aim_weapon")
	await _wait_physics_frames(10)
	Input.action_press("fire_weapon")
	await _wait_physics_frames(3)
	Input.action_release("fire_weapon")
	await _wait_physics_frames(100)
	Input.action_release("aim_weapon")
	await _wait_physics_frames(16)
	_check(int(director.call("GetShotCount")) > lob_shots_before, "Pinball launched a lobbed shell")
	_check(int(director.call("GetBrokenBreakableCount")) > broken_before_lob, "Pinball blast destroyed the target prop")

	# --- Gun-Out RPG projectile through the pooled ProjectilePool -----------------
	_check(bool(gm.call("SpawnMetroInterceptor", player.global_position)), "spawns Interceptor target for RPG check")
	var interceptor := gm.call("GetKart", 199) as Node3D
	_check(interceptor != null, "Interceptor target is available")
	if interceptor == null:
		await _finish()
		return
	interceptor.set("Freeze", true)
	for rival in [rival_a, rival_b, rival_c]:
		_park_far(rival)
	_check(bool(gm.call("EquipWeapon", 1, "problem_rpg", 1)), "EquipWeapon grants Problem Solver")
	var forward2: Vector3 = player.global_transform.basis.z.normalized()
	director.call("SetLocalAimYaw", atan2(forward2.x, forward2.z))
	_place_in_front(interceptor, player.global_position, forward2, 10.0)
	await _wait_physics_frames(4)
	var rpg_shots_before := int(director.call("GetShotCount"))
	var interceptor_hp_before := int(gm.call("GetPlayerHealth", 199))
	Input.action_press("aim_weapon")
	await _wait_physics_frames(4)
	Input.action_press("fire_weapon")
	await _wait_physics_frames(45)
	Input.action_release("fire_weapon")
	Input.action_release("aim_weapon")
	await _wait_physics_frames(20)
	_check(int(director.call("GetShotCount")) > rpg_shots_before, "Problem Solver launched from the pooled projectile path")
	_check(int(gm.call("GetPlayerHealth", 199)) < interceptor_hp_before, "RPG direct damage reached the Interceptor")

	# --- Pooled combat VFX are built lazily and cleared on round reset ------------
	var vfx := director.find_child("CombatVfx", false, false) as Node
	_check(vfx != null, "CombatDirector created pooled CombatVfx node on first combat action")
	if vfx != null:
		_check(bool(vfx.PoolsBuilt), "CombatVfx pools were built lazily by firing")
		_check(bool(gm.call("EquipWeapon", 1, "rattle_mg", 1)), "EquipWeapon grants Rattle Can for VFX check")
		for rival in [rival_a, rival_b, rival_c]:
			_park_far(rival)
		var vfx_forward: Vector3 = player.global_transform.basis.z.normalized()
		director.call("SetLocalAimYaw", atan2(vfx_forward.x, vfx_forward.z))
		_place_in_front(rival_a, player.global_position, vfx_forward, 8.0)
		await _wait_physics_frames(2)
		Input.action_press("aim_weapon")
		await _wait_physics_frames(3)
		Input.action_press("fire_weapon")
		await _wait_physics_frames(4)
		Input.action_release("fire_weapon")
		await _wait_physics_frames(2)
		var saw_feedback := int(vfx.ActiveTracerCount) > 0 or int(vfx.ActiveSparkCount) > 0
		# If already aged out by timing, fire again and sample immediately.
		if not saw_feedback:
			Input.action_press("fire_weapon")
			await _wait_physics_frames(2)
			Input.action_release("fire_weapon")
			await _wait_physics_frames(1)
			saw_feedback = int(vfx.ActiveTracerCount) > 0 or int(vfx.ActiveSparkCount) > 0
		_check(saw_feedback, "firing created active tracers/sparks in the pooled VFX node")
		await _wait_physics_frames(60)
		_check(int(vfx.ActiveTracerCount) == 0 and int(vfx.ActiveSparkCount) == 0, "combat VFX tracers/sparks aged out")
		Input.action_press("fire_weapon")
		await _wait_physics_frames(2)
		Input.action_release("fire_weapon")
		await _wait_physics_frames(1)
		director.call("ResetCombatRound")
		_check(int(vfx.ActiveTracerCount) == 0 and int(vfx.ActiveSparkCount) == 0, "ResetCombatRound cleared pooled combat VFX")
		Input.action_release("aim_weapon")
		await _wait_physics_frames(2)

	# --- Gamepad/touch aim simulation (no physical devices) -----------------------
	_check(bool(gm.call("EquipWeapon", 1, "rattle_mg", 1)), "EquipWeapon grants Rattle Can for aim-mode check")
	await _wait_physics_frames(2)
	Input.action_press("aim_weapon")
	await _wait_physics_frames(4)
	var yaw_before_stick := float(director.call("GetLocalAimYaw"))
	var stick := InputEventJoypadMotion.new()
	stick.axis = JOY_AXIS_RIGHT_X
	stick.axis_value = 1.0
	Input.parse_input_event(stick)
	await _wait_physics_frames(8)
	var yaw_after_stick := float(director.call("GetLocalAimYaw"))
	_check(absf(yaw_after_stick - yaw_before_stick) > 0.01, "right-stick axis input changes aim yaw")
	_check(int(director.call("GetAimInputMode")) == 1, "right-stick aim sets Gamepad AimInputMode")
	stick = InputEventJoypadMotion.new()
	stick.axis = JOY_AXIS_RIGHT_X
	stick.axis_value = 0.0
	Input.parse_input_event(stick)
	await _wait_physics_frames(2)

	var yaw_before_touch := float(director.call("GetLocalAimYaw"))
	var vp_size: Vector2 = _scene.get_viewport().get_visible_rect().size
	var touch_pos := Vector2(vp_size.x * 0.8, vp_size.y * 0.5)
	var touch_down := InputEventScreenTouch.new()
	touch_down.index = 7
	touch_down.pressed = true
	touch_down.position = touch_pos
	director.call("_unhandled_input", touch_down)
	var touch_drag := InputEventScreenDrag.new()
	touch_drag.index = 7
	touch_drag.position = touch_pos + Vector2(64.0, -18.0)
	touch_drag.relative = Vector2(64.0, -18.0)
	director.call("_unhandled_input", touch_drag)
	await _wait_physics_frames(2)
	var yaw_after_touch := float(director.call("GetLocalAimYaw"))
	_check(absf(yaw_after_touch - yaw_before_touch) > 0.01, "touch drag in right aim zone changes aim yaw")
	_check(int(director.call("GetAimInputMode")) == 2, "touch drag sets Touch AimInputMode")
	var touch_up := InputEventScreenTouch.new()
	touch_up.index = 7
	touch_up.pressed = false
	touch_up.position = touch_pos + Vector2(64.0, -18.0)
	director.call("_unhandled_input", touch_up)
	Input.action_release("aim_weapon")
	await _wait_physics_frames(2)

	# --- Touch combat controls (simulated screen touches, no physical device) ----
	var fire_center: Vector2 = director.call("GetTouchControlCenter", 1)
	var cab_center: Vector2 = director.call("GetTouchControlCenter", 2)
	var reload_center: Vector2 = director.call("GetTouchControlCenter", 3)
	var gadget_center: Vector2 = director.call("GetTouchControlCenter", 4)

	_check(bool(gm.call("EquipWeapon", 1, "rattle_mg", 1)), "EquipWeapon grants Rattle Can for touch control check")
	await _wait_physics_frames(2)
	for rival in [rival_a, rival_b, rival_c]:
		_park_far(rival)
	var touch_fire_before := int(director.call("GetShotCount"))
	var touch_fire_down := InputEventScreenTouch.new()
	touch_fire_down.index = 11
	touch_fire_down.pressed = true
	touch_fire_down.position = fire_center
	director.call("_unhandled_input", touch_fire_down)
	await _wait_physics_frames(6)
	var touch_fire_up := InputEventScreenTouch.new()
	touch_fire_up.index = 11
	touch_fire_up.pressed = false
	touch_fire_up.position = fire_center
	director.call("_unhandled_input", touch_fire_up)
	await _wait_physics_frames(10)
	_check(int(director.call("GetShotCount")) > touch_fire_before, "touch FIRE button fires weapon through director input")
	_check(int(director.call("GetLocalStanceKind")) == 0, "touch FIRE quick-fire returns to Driving")

	# Multi-touch: hold FIRE while dragging aim zone (second finger).
	_place_in_front(rival_a, player.global_position, player.global_transform.basis.z.normalized(), 9.0)
	await _wait_physics_frames(2)
	var multi_before := int(director.call("GetShotCount"))
	var aim_touch_pos2 := Vector2(vp_size.x * 0.8, vp_size.y * 0.4)
	var aim_down2 := InputEventScreenTouch.new()
	aim_down2.index = 12
	aim_down2.pressed = true
	aim_down2.position = aim_touch_pos2
	director.call("_unhandled_input", aim_down2)
	await _wait_physics_frames(2)
	var touch_fire_down2 := InputEventScreenTouch.new()
	touch_fire_down2.index = 13
	touch_fire_down2.pressed = true
	touch_fire_down2.position = fire_center
	director.call("_unhandled_input", touch_fire_down2)
	await _wait_physics_frames(2)
	var aim_drag2 := InputEventScreenDrag.new()
	aim_drag2.index = 12
	aim_drag2.position = aim_touch_pos2 + Vector2(48.0, -10.0)
	aim_drag2.relative = Vector2(48.0, -10.0)
	director.call("_unhandled_input", aim_drag2)
	await _wait_physics_frames(10)
	_check(int(director.call("GetLocalStanceKind")) == 1 or int(director.call("GetShotCount")) > multi_before, "multi-touch FIRE + aim drag holds combat input")
	var touch_fire_up2 := InputEventScreenTouch.new()
	touch_fire_up2.index = 13
	touch_fire_up2.pressed = false
	touch_fire_up2.position = fire_center
	director.call("_unhandled_input", touch_fire_up2)
	var aim_up2 := InputEventScreenTouch.new()
	aim_up2.index = 12
	aim_up2.pressed = false
	aim_up2.position = aim_touch_pos2 + Vector2(48.0, -10.0)
	director.call("_unhandled_input", aim_up2)
	await _wait_physics_frames(16)

	# Touch RELOAD is a one-shot press (no stuck state).
	_check(bool(gm.call("EquipWeapon", 1, "rattle_mg", 1)), "EquipWeapon grants Rattle Can for touch reload check")
	await _wait_physics_frames(2)
	Input.action_press("fire_weapon")
	await _wait_physics_frames(4)
	Input.action_release("fire_weapon")
	await _wait_physics_frames(10)
	var reload_ammo_before := int(shell.call("ObserveHarnessState").get("weapon_ammo", -1))
	var reload_down := InputEventScreenTouch.new()
	reload_down.index = 14
	reload_down.pressed = true
	reload_down.position = reload_center
	director.call("_unhandled_input", reload_down)
	var reload_up := InputEventScreenTouch.new()
	reload_up.index = 14
	reload_up.pressed = false
	reload_up.position = reload_center
	director.call("_unhandled_input", reload_up)
	await _wait_physics_frames(110)
	var reload_ammo_after := int(shell.call("ObserveHarnessState").get("weapon_ammo", -1))
	_check(reload_ammo_before >= 0 and reload_ammo_after > reload_ammo_before,
		"touch RELOAD refills the magazine (before=%d after=%d)" % [reload_ammo_before, reload_ammo_after])

	# Hit confirmation state: applied hit sets timer; it clears deterministically.
	var hud := director.find_child("CombatHud", true, false)
	var hud_draw := hud.find_child("CombatHudDraw", true, false) if hud != null else null
	_check(hud_draw != null, "CombatHudDraw exists for touch/hit-confirm state checks")
	if hud_draw != null:
		for rival in [rival_a, rival_b, rival_c]:
			_park_far(rival)
		gm.call("EquipWeapon", 1, "rattle_mg", 1)
		await _wait_physics_frames(2)
		var confirm_forward: Vector3 = player.global_transform.basis.z.normalized()
		director.call("SetLocalAimYaw", atan2(confirm_forward.x, confirm_forward.z))
		var confirm_prop_pos: Vector3 = player.global_position + confirm_forward * 6.0
		confirm_prop_pos.y = 0.08
		director.call("SpawnWorldBreakable", 0, confirm_prop_pos, 0.0)
		await _wait_physics_frames(4)
		Input.action_press("aim_weapon")
		await _wait_physics_frames(3)
		Input.action_press("fire_weapon")
		var saw_hit_confirm := false
		for _i in 20:
			await _wait_physics_frames(1)
			if float(hud_draw.get("HitConfirmTimer")) > 0.0:
				saw_hit_confirm = true
				break
		Input.action_release("fire_weapon")
		Input.action_release("aim_weapon")
		_check(saw_hit_confirm, "applied hit sets HUD hit-confirm timer")
		await _wait_physics_frames(30)
		_check(float(hud_draw.get("HitConfirmTimer")) == 0.0, "hit-confirm timer clears deterministically")

	# Touch CAB/EXIT button triggers exit flow and release/cancel leaves no stuck state.
	player.set("linear_velocity", player.global_transform.basis.z.normalized() * 12.0)
	await _wait_physics_frames(2)
	var cab_down := InputEventScreenTouch.new()
	cab_down.index = 15
	cab_down.pressed = true
	cab_down.position = cab_center
	director.call("_unhandled_input", cab_down)
	await _wait_physics_frames(4)
	var stance_after_cab := int(director.call("GetLocalStanceKind"))
	_check(stance_after_cab == 2 or stance_after_cab == 3, "touch CAB button triggers exit/braking flow")
	var cab_up := InputEventScreenTouch.new()
	cab_up.index = 15
	cab_up.pressed = false
	cab_up.position = cab_center
	director.call("_unhandled_input", cab_up)
	var cab_release_state := -1
	var cab_release_frames := 0
	for _i in 90:
		await _wait_physics_frames(1)
		cab_release_frames += 1
		cab_release_state = int(director.call("GetLocalStanceKind"))
		if cab_release_state == 0 or cab_release_state == 3:
			break
	_check(cab_release_state == 0 or cab_release_state == 3,
		"touch CAB release leaves no stuck exit state (state=%d after %d frames)" % [cab_release_state, cab_release_frames])

	# Steady CombatTick allocation guard: aim+fire against a live target. The
	# director tick must not rebuild input action names or the pickup group array
	# every frame; Godot's physics ray dictionaries are the remaining engine cost.
	for _i in 120:
		if int(director.call("GetLocalStanceKind")) == 0:
			break
		await _wait_physics_frames(1)
	for rival in [rival_a, rival_b, rival_c]:
		_park_far(rival)
	_check(bool(gm.call("EquipWeapon", 1, "rattle_mg", 1)), "EquipWeapon grants Rattle Can for the allocation guard")
	forward = player.global_transform.basis.z.normalized()
	_place_in_front(rival_a, player.global_position, forward, 9.0)
	director.call("SetLocalAimYaw", atan2(forward.x, forward.z))
	await _wait_physics_frames(3)
	Input.action_press("aim_weapon")
	await _wait_physics_frames(6)
	Input.action_press("fire_weapon")
	await _wait_physics_frames(20)
	var guard_perf := preload("res://tests/harness/HarnessProbe.cs").new()
	guard_perf.call("SetPerfProbeEnabled", true)
	guard_perf.call("ResetPerfProbe")
	await _wait_physics_frames(240)
	var guard_calls := 0
	var guard_bytes := 0
	for row in guard_perf.call("CapturePerfHotspots"):
		if str(row.get("hotspot", "")) == "CombatTick":
			guard_calls = int(row.get("calls", 0))
			guard_bytes = int(row.get("allocated_bytes", 0))
	guard_perf.call("SetPerfProbeEnabled", false)
	guard_perf.call("ResetPerfProbe")
	guard_perf.free()
	Input.action_release("fire_weapon")
	Input.action_release("aim_weapon")
	await _wait_physics_frames(10)
	var guard_per_tick := float(guard_bytes) / maxf(1.0, float(guard_calls))
	print("COMBAT_TICK_ALLOC bytes=%d calls=%d per_tick=%.1f" % [guard_bytes, guard_calls, guard_per_tick])
	_check(guard_calls >= 240, "CombatTick ran on every guarded physics frame")
	_check(guard_per_tick < 1000.0, "CombatTick steady allocation stays under 1000 bytes/tick (actual %.1f)" % guard_per_tick)

	await _finish()


func _place_in_front(target: Node3D, origin_pos: Vector3, forward: Vector3, distance: float) -> void:
	target.set("linear_velocity", Vector3.ZERO)
	var position: Vector3 = origin_pos + forward * distance
	position.y = origin_pos.y
	target.global_position = position


func _park_far(target: Node3D) -> void:
	target.set("linear_velocity", Vector3.ZERO)
	target.global_position = Vector3(420.0, 0.5, 420.0)


func _check(condition: bool, message: String) -> void:
	if condition:
		return
	_failures.append(message)
	push_error("WEAPON_SYSTEM_SMOKE_FAIL: %s" % message)


func _wait_frames(count: int) -> void:
	for _i in count:
		await process_frame


func _wait_physics_frames(count: int) -> void:
	for _i in count:
		await physics_frame


func _finish() -> void:
	Input.action_release("aim_weapon")
	Input.action_release("fire_weapon")
	Input.action_release("leave_vehicle")
	Input.action_release("use_gadget")
	Input.action_release("reload_weapon")
	if is_instance_valid(_scene):
		var shell := _scene.find_child("RetroNeonCabShell", true, false) as Node
		if shell != null:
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
	audio_manager = null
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
		print("WEAPON_SYSTEM_SMOKE_SUCCESS")
		quit(0)
	else:
		push_error("WEAPON_SYSTEM_SMOKE_FAILED: %d assertion(s)" % _failures.size())
		quit(1)
