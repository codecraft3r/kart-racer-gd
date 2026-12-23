extends SceneTree

# Rendered proof of the on-screen touch combat controls and hit confirmation.
# godot --path . --rendering-driver opengl3 --audio-driver Dummy --fixed-fps 60 \
#   --resolution 1280x720 --script res://tools/touch_combat_gallery.gd -- --output=<abs dir>
const AudioDrain := preload("res://tests/harness/audio_drain.gd")

var out := ""
var failed := false
var _probe: Node
var _scene: Node


func _initialize() -> void:
	for arg in OS.get_cmdline_user_args():
		if arg.begins_with("--output="):
			out = arg.trim_prefix("--output=")
	call_deferred("_run")


func _run() -> void:
	if not out.is_absolute_path() or DisplayServer.get_name() == "headless" or DirAccess.make_dir_recursive_absolute(out) != OK:
		push_error("Use a rendered Godot session with --output=<absolute directory>")
		quit(1)
		return

	_scene = preload("res://default_3d.tscn").instantiate()
	_probe = preload("res://tests/harness/HarnessProbe.cs").new()
	_probe.call("ConfigureScene", _scene, 1337, out.path_join("profile"))
	root.add_child(_probe)
	root.add_child(_scene)
	current_scene = _scene
	await process_frame
	await physics_frame

	var shell := _scene.find_child("RetroNeonCabShell", true, false) as Node
	var mode := _scene.find_child("TaxiMode", true, false) as Node
	var gm := _scene.find_child("GameManager", true, false) as Node
	var director := _scene.find_child("CombatDirector", true, false) as Node
	mode.set("CountdownSeconds", 0.0)
	gm.set("SoloAiCount", 1)
	shell.call("StartRun")
	for _i in 80:
		if int(mode.call("GetPhaseValue")) == 2:
			break
		await physics_frame
	await _wait_physics(12)
	var player := gm.call("GetKart", 1) as Node3D
	var rival := gm.call("GetKart", 100) as Node3D
	if player == null or rival == null:
		_fail("player or Rival kart did not spawn")
		await _cleanup()
		return
	player.set("Freeze", true)
	rival.set("Freeze", true)
	await _wait_physics(3)
	var forward: Vector3 = player.global_transform.basis.z.normalized()
	rival.global_position = player.global_position + forward * 9.5
	rival.set("linear_velocity", Vector3.ZERO)
	director.call("SetLocalAimYaw", atan2(forward.x, forward.z))
	gm.call("EquipWeapon", 1, "rattle_mg", 1)
	await _wait_physics(4)

	var vp_size: Vector2 = _scene.get_viewport().get_visible_rect().size
	var aim_pos := Vector2(vp_size.x * 0.78, vp_size.y * 0.40)
	var fire_pos: Vector2 = director.call("GetTouchControlCenter", 1)
	# First touch reveals controls; holding the right aim zone enters Gun-Out and
	# keeps the full combat HUD visible. The aim drag also moves the reticle.
	await _touch_event(true, 1, aim_pos)
	var drag := InputEventScreenDrag.new()
	drag.index = 1
	drag.position = aim_pos + Vector2(28.0, -8.0)
	drag.relative = Vector2(28.0, -8.0)
	director.call("_unhandled_input", drag)
	await _wait_physics(22)
	var hud := director.find_child("CombatHud", true, false)
	var hud_draw := hud.find_child("CombatHudDraw", true, false) if hud != null else null
	if hud_draw == null:
		_fail("CombatHudDraw not found after aim touch")
		await _cleanup()
		quit(1)
		return
	await _shot("01_touch_combat_ready")

	# Hold FIRE with a second finger; capture on the first applied local hit so
	# the pressed control, hit brackets, tracer/muzzle effects and readout coincide.
	await _touch_event(true, 2, fire_pos)
	var saw_confirm := false
	for _i in 45:
		await _wait_physics(1)
		if float(hud_draw.get("HitConfirmTimer")) > 0.0:
			saw_confirm = true
			break
	if not saw_confirm:
		_fail("touch FIRE did not produce a hit-confirm timer")
	else:
		print("TOUCH_GALLERY_HIT_CONFIRM timer=%.3f lethal=%s shots=%d" % [
			float(hud_draw.get("HitConfirmTimer")), str(hud_draw.get("HitConfirmLethal")), int(director.call("GetShotCount"))])
		await _shot("02_touch_fire_hit_confirm")

	await _touch_event(false, 2, fire_pos)
	await _touch_event(false, 1, aim_pos + Vector2(28.0, -8.0))
	await _wait_physics(8)
	print("TOUCH_GALLERY_DONE confirm=%s shots=%d stance=%d" % [str(saw_confirm), int(director.call("GetShotCount")), int(director.call("GetLocalStanceKind"))])
	await _cleanup()
	quit(1 if failed else 0)


func _touch_event(pressed: bool, index: int, pos: Vector2) -> void:
	var ev := InputEventScreenTouch.new()
	ev.index = index
	ev.pressed = pressed
	ev.position = pos
	var director := _scene.find_child("CombatDirector", true, false) as Node
	if director != null:
		director.call("_unhandled_input", ev)
	await _wait_physics(1)


func _wait_physics(count: int) -> void:
	for _i in count:
		await physics_frame


func _shot(tag: String) -> void:
	for _i in 2:
		await process_frame
	await RenderingServer.frame_post_draw
	var frame := root.get_texture().get_image()
	if frame == null or frame.save_png(out.path_join(tag + ".png")) != OK:
		failed = true
		push_error("Failed to capture " + tag)
	else:
		print("Captured ", tag, " at ", frame.get_size())


func _fail(message: String) -> void:
	failed = true
	push_error("TOUCH_GALLERY_FAIL: " + message)


func _cleanup() -> void:
	for action in ["aim_weapon", "fire_weapon", "leave_vehicle", "use_gadget", "reload_weapon"]:
		Input.action_release(action)
	if is_instance_valid(_scene):
		var shell := _scene.find_child("RetroNeonCabShell", true, false) as Node
		if shell != null and shell.has_method("ExitToMainMenu"):
			shell.call("ExitToMainMenu")
		_scene.queue_free()
	current_scene = null
	if is_instance_valid(_probe):
		_probe.call("ReleaseAudioManagerResources")
	root.get_node("AudioManager").queue_free()
	await AudioDrain.wait_for_release(self)
	if is_instance_valid(_probe):
		_probe.call("CollectManagedResources")
		_probe.free()
