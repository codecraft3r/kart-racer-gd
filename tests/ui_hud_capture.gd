extends SceneTree

# Focused HUD/speedometer capture harness.
#
# Unlike cab_passenger_smoke_test.gd this only depends on nodes that exist in
# committed code, so it runs on plain HEAD and can be used to review HUD changes
# without the garage fixture. Captures go to artifacts/harness/ui-hud/.
#
#   godot --rendering-driver opengl3 --fixed-fps 60 --path . \
#         -s res://tests/ui_hud_capture.gd

const OUTPUT := "res://artifacts/harness/ui-hud/"

var failed := false
# --sizes also captures the HUD at several window shapes to check the anchored
# rows do not collide when the canvas is narrower or wider than the 1920x1080 base.
var sweepSizes := "--sizes" in OS.get_cmdline_user_args()

func _initialize() -> void:
	DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(OUTPUT))
	DisplayServer.window_set_position(Vector2i(-32000, -32000))
	call_deferred("_run")

func _check(ok: bool, message: String) -> void:
	if ok:
		print("PASS: ", message)
	else:
		failed = true
		push_error("FAIL: " + message)

func _shot(stage: String) -> void:
	await RenderingServer.frame_post_draw
	_check(root.get_texture().get_image().save_png(OUTPUT + stage + ".png") == OK, "captured " + stage)

# Layout guard: the HUD rows are anchored with fixed offsets, so a canvas that is
# narrower than the 1920x1080 base can push elements off-screen or into each other.
# Measure the real Control rects rather than guessing from pixels.
func _check_layout(shell: Node, label: String) -> void:
	var view := root.get_visible_rect()
	var names := ["ScorePill", "BoostPill", "TimerPill", "ObjectiveIndicator", "RankPill", "WeaponPill", "SpeedometerGauge", "ShiftTag", "DistrictHudLabel"]
	var rects := {}
	for n in names:
		var c := shell.find_child(n, true, false) as Control
		if c != null:
			rects[n] = c.get_global_rect()
	print("LAYOUT ", label, " viewport=", view.size, " rects=", rects)
	for n in rects:
		var r: Rect2 = rects[n]
		var inside := r.position.x >= -0.5 and r.position.y >= -0.5 \
			and r.end.x <= view.size.x + 0.5 and r.end.y <= view.size.y + 0.5
		_check(inside, "%s stays inside the viewport at %s" % [n, label])
	_check(rects.has("ShiftTag") and rects.has("DistrictHudLabel")
		and not (rects["ShiftTag"] as Rect2).intersects(rects["DistrictHudLabel"]),
		"district clears the quota at %s" % label)
	if rects.has("TimerPill") and rects.has("RankPill"):
		_check(not (rects["TimerPill"] as Rect2).intersects(rects["RankPill"] as Rect2),
			"left HUD pills clear the right HUD pills at %s" % label)
	if rects.has("ObjectiveIndicator") and rects.has("TimerPill"):
		_check(not (rects["ObjectiveIndicator"] as Rect2).intersects(rects["TimerPill"] as Rect2),
			"objective panel clears the left HUD row at %s" % label)
	if rects.has("ObjectiveIndicator") and rects.has("RankPill"):
		_check(not (rects["ObjectiveIndicator"] as Rect2).intersects(rects["RankPill"] as Rect2),
			"objective panel clears the right HUD row at %s" % label)

# The shell recomputes the gauge from the kart's velocity every frame, so drive
# the rigid body rather than poking the gauge directly. The kart's nose is +Z
# and the HUD reads km/h, so hold the requested gauge value while driving forward.
func _hold_speed(kart: RigidBody3D, kmh: float) -> void:
	var target := kmh / 3.6
	var forward := kart.global_basis.z
	for i in 4:
		kart.angular_velocity = Vector3.ZERO
		kart.linear_velocity = forward * target
		await physics_frame
	# Same values the HUD gauge consumes: km/h from the velocity length, and the
	# nose-relative speed the shell treats as reverse below -0.35 m/s.
	var gauge_kmh: float = kart.get("CurrentSpeedKmh")
	var nose_speed: float = kart.linear_velocity.dot(kart.global_basis.z)
	_check(absf(gauge_kmh - kmh) < 5.0, "gauge holds %.0f km/h (reads %.1f)" % [kmh, gauge_kmh])
	_check(nose_speed > 0.0, "gear holds D not R at %.0f km/h (nose speed %.1f)" % [kmh, nose_speed])

func _run() -> void:
	var scene: Node = preload("res://default_3d.tscn").instantiate()
	var probe := preload("res://tests/harness/HarnessProbe.cs").new()
	var profile := OUTPUT + "profile-%d-%d" % [OS.get_process_id(), Time.get_ticks_usec()]
	probe.call("ConfigureScene", scene, 1337, profile)
	var fleet := "--fleet" in OS.get_cmdline_user_args()
	var styling := "--customs" in OS.get_cmdline_user_args()
	if fleet or styling:
		var file := FileAccess.open(profile + "/pain_taxi_records.json", FileAccess.WRITE)
		var data := {"HighestTotalCash": 9000, "BestEndlessDistance": 4500}
		if styling:
			data["Scrap"] = 230
			data["UnlockedAchievements"] = ["white_glove", "full_fleet"]
			data["UnlockedCosmetics"] = ["holo_crown", "magenta_smoke", "prismatic", "badge_white_glove"]
		file.store_string(JSON.stringify(data))
		file.close()
	root.add_child(scene)
	current_scene = scene
	await process_frame
	await process_frame

	var shell := scene.get_node("RetroNeonCabShell")
	var mode := scene.get_node("Modes/TaxiMode")
	var manager := scene.get_node("GameManager")
	var kart := scene.get_node("Kart") as RigidBody3D

	# The title/menu and multiplayer lobby are never rendered by the gameplay tests.
	await create_timer(0.3).timeout
	await _shot("menu")
	if fleet:
		for index in range(6):
			_check(kart.get("VehicleOption") == index, "showroom selects car %d" % index)
			await _shot("fleet-%d" % index)
			var stage := shell.find_child("MenuCabViewport", true, false) as SubViewport
			var pixels := stage.get_texture().get_image()
			var bounds := Rect2i()
			# Sample opaque body pixels, excluding the translucent contact shadow.
			for y in range(0, pixels.get_height(), 3):
				for x in range(0, pixels.get_width(), 3):
					if pixels.get_pixel(x, y).a > 0.95:
						if not bounds.has_area():
							bounds = Rect2i(x, y, 1, 1)
						else:
							bounds = bounds.expand(Vector2i(x, y))
			print("FLEET ", index, " bounds=", bounds, " stage=", pixels.get_size())
			_check(bounds.size.x > 300 and bounds.size.y > 100 and bounds.position.x > 6
				and bounds.position.y > 6 and bounds.end.x < pixels.get_width() - 7
				and bounds.end.y < pixels.get_height() - 7, "vehicle %d fits the preview" % index)
			shell.find_child("NextCarButton", true, false).pressed.emit()
			await process_frame
			await process_frame
	if styling:
		await _style_cabs(shell, kart, profile)
	for item in ["Contracts", "Fleet", "Permits", "ChopShop"]:
		var entry := shell.find_child(item + "Button", true, false) as Button
		_check(entry != null, item + " button is available")
		if entry == null:
			continue
		entry.pressed.emit()
		await process_frame
		await process_frame
		var panel := shell.find_child(item + "Screen", true, false) as Control
		_check(panel != null and panel.is_visible_in_tree(), item + " screen opens")
		await _shot(item.to_lower())
		if item == "Contracts":
			await _medals(panel, styling)
		var cancel := InputEventAction.new()
		cancel.action = "ui_cancel"
		cancel.pressed = true
		Input.parse_input_event(cancel)
		await process_frame
		cancel = cancel.duplicate()
		cancel.pressed = false
		Input.parse_input_event(cancel)
		await process_frame
		_check(shell.find_child("MainMenuScreen", true, false).visible, item + " returns to the title with Cancel")
	var multiplayerButton := shell.find_child("MultiplayerButton", true, false) as Button
	if multiplayerButton != null:
		multiplayerButton.pressed.emit()
		await process_frame
		await process_frame
		await _shot("lobby")
		shell.call("ExitToMainMenu")
		await process_frame
		await process_frame

	manager.set("SoloAiCount", 0)
	mode.set("CountdownSeconds", 0.0)
	mode.set("WinningCashTarget", 100000)
	seed(1337)
	shell.call("StartRun")
	await physics_frame
	await physics_frame
	await create_timer(0.4).timeout

	# Idle HUD: money is $0 and the shift timer is 03:00, the two readouts that
	# Orbitron rendered with slashed zeros.
	await _shot("hud-idle")

	var gauge := shell.find_child("SpeedometerGauge", true, false)
	_check(gauge != null, "speedometer gauge is present")

	await _hold_speed(kart, 42.0)
	await _shot("speed-42")
	await _hold_speed(kart, 97.0)
	await _shot("speed-97")

	# The picture sliders must drive the post-process material, not just their readout.
	var haze := shell.find_child("HazeSlider", true, false) as HSlider
	_check(haze != null, "picture haze slider exists")
	if haze != null:
		haze.value = 0.0
		await process_frame
		await _shot("haze-off")
		haze.value = 1.0
		await process_frame
		await _shot("haze-on")
		haze.value = 0.55
		await process_frame

	if sweepSizes:
		var original := DisplayServer.window_get_size()
		for size in [Vector2i(800, 600), Vector2i(1120, 700), Vector2i(1280, 720), Vector2i(1920, 1080), Vector2i(2560, 1080)]:
			DisplayServer.window_set_size(size)
			await process_frame
			await process_frame
			await process_frame
			_check_layout(shell, "%dx%d" % [size.x, size.y])
			await _shot("size-%dx%d" % [size.x, size.y])

		DisplayServer.window_set_size(original)
		await process_frame
		await process_frame

	# Overlay screens that the gameplay smoke tests never render.
	shell.call("TogglePause")
	await process_frame
	await process_frame
	await _shot("pause")
	shell.call("ResumeRun")
	await process_frame

	shell.call("OpenSettings", "pause")
	await process_frame
	await process_frame
	await _shot("settings")
	var world_scale := shell.find_child("RenderScaleButton", true, false) as Button
	_check(world_scale != null, "3D resolution option is in Settings")
	if world_scale != null:
		var visible_size := root.get_visible_rect().size
		world_scale.pressed.emit()
		await process_frame
		_check(is_equal_approx(root.scaling_3d_scale, .82), "balanced renders 3D at 82 percent")
		_check(root.get_visible_rect().size == visible_size, "3D resolution option preserves UI layout")
		world_scale.pressed.emit()
		_check(is_equal_approx(root.scaling_3d_scale, 1.0), "native rendering returns to 100 percent")
	shell.call("CloseSettings")
	await process_frame

	shell.call("OpenCredits")
	await process_frame
	await process_frame
	await _shot("credits")
	shell.call("CloseCredits")
	await process_frame

	shell.call("ShowResults", 1)
	await process_frame
	await process_frame
	await _shot("results")

	# Last: persist a non-default grading value so the settings file can be inspected.
	if haze != null:
		haze.value = 0.9
		await process_frame
		shell.call("SaveAndApplySettings")
		await process_frame
		print("PICTURE_PROFILE ", ProjectSettings.globalize_path("user://"))

	shell.call("ExitToMainMenu")
	if "--road" in OS.get_cmdline_user_args():
		shell.call("StartEndlessRoadWithSeed", 1337)
		var split := shell.find_child("RoadSplit", true, false) as Label
		for tick in 1500:
			await physics_frame
			if split.is_visible_in_tree():
				break
		_check(split.is_visible_in_tree() and split.text.contains("250 m"), "road split appears in ordinary play")
		await _shot("road-split")
		shell.call("ExitToMainMenu")
	probe.call("ReleaseAudioManagerResources")
	root.get_node("AudioManager").queue_free()
	current_scene = null
	scene.queue_free()
	await preload("res://tests/harness/audio_drain.gd").wait_for_release(self)
	probe.call("CollectManagedResources")
	probe.free()
	quit(1 if failed else 0)

func _medals(panel: Control, earned: bool) -> void:
	var toggle := panel.find_child("ContractsViewToggleButton", true, false) as Button
	toggle.pressed.emit()
	await process_frame
	await process_frame
	var first := panel.find_child("AchievementTitle0", true, false) as Label
	var status := panel.find_child("AchievementStatus0", true, false) as Label
	_check(first.is_visible_in_tree() and status.text == ("EARNED" if earned else "OPEN"), "achievement state reflects profile")
	await _shot("achievements")
	var names := {}
	for page in range(6):
		for i in range(3):
			var title := panel.find_child("AchievementTitle%d" % i, true, false) as Label
			names[title.text] = true
			_check(title.is_visible_in_tree() and title.size.x > 0, "visible achievement " + title.text)
		panel.find_child("AchievementsNextButton", true, false).pressed.emit()
		await process_frame
	_check(names.size() == 18 and first.text == "WHITE-GLOVE SERVICE", "all 18 achievements reachable with paging and wrap")
	toggle.pressed.emit()
	await process_frame
	_check(not first.is_visible_in_tree() and toggle.has_focus(), "back to jobs preserves focus")

func _style_cabs(shell: Node, kart: RigidBody3D, profile: String) -> void:
	var panel := shell.find_child("FleetScreen", true, false) as Control
	for index in 6:
		var garage := shell.find_child("FleetButton", true, false) as Button
		_check(garage.text.ends_with("+") == (index == 0), "garage highlights affordable parts only")
		garage.pressed.emit()
		await process_frame
		await process_frame
		_check(panel.is_visible_in_tree() and int(kart.get("VehicleOption")) == index, "edit cab %d" % index)
		var style := panel.find_child("StyleTab", true, false) as Button
		var tab := panel.find_child("UpgradesTab", true, false) as Button
		_check(tab.has_focus() if index == 0 else style.has_focus(), "initial focus follows active garage tab")
		_check(panel.find_child("BuyUpgrade0", true, false).is_visible_in_tree() == (index == 0), "affordable parts open first")
		style.pressed.emit()
		await process_frame
		_check(panel.find_child("TopperChoice", true, false).text == "FACTORY", "roof is cab-specific")
		for key in ["Paint", "Topper", "Underglow", "DriftTrail"]:
			var button := panel.find_child(key + "Previous", true, false) as Button
			button.pressed.emit()
			await process_frame
		if index == 0:
			panel.find_child("BadgeNext", true, false).pressed.emit()
		await process_frame
		await process_frame
		_check(kart.has_node("VisualContainer/CabTopper"), "new topper is installed")
		_check(panel.find_child("BadgeChoice", true, false).text == "[GLOVE]", "badge follows driver")
		await _shot("custom-%d" % index)
		if index == 0:
			var base_accel: float = kart.get("Acceleration")
			panel.find_child("UpgradesTab", true, false).pressed.emit()
			await process_frame
			await _shot("mechanic")
			var preview := panel.find_child("DamagePreview", true, false) as Button
			preview.pressed.emit()
			await process_frame
			await process_frame
			_check(int(kart.call("GetMissingPanels")) == 0 and kart.call("GetCabDents") == Vector4.ZERO, "inspection cannot damage the live cab")
			await _shot("mechanic-crash")
			preview.pressed.emit()
			await process_frame
			var engine := panel.find_child("BuyUpgrade0", true, false) as Button
			for tier in 3:
				_check(not engine.disabled, "can afford engine rank %d" % (tier + 1))
				engine.pressed.emit()
				await process_frame
				_check(is_equal_approx(float(kart.get("Acceleration")), base_accel * (1.0 + (tier + 1) * 0.05)), "engine changes acceleration")
			_check(engine.disabled, "engine max rank disables further purchases")
			var tires := panel.find_child("BuyUpgrade1", true, false) as Button
			_check(tires.disabled, "out of Scrap disables other purchases")
			_check("30 SHORT" in tires.text, "missing Scrap is readable without a mouse")
			var saved: Dictionary = JSON.parse_string(FileAccess.get_file_as_string(profile.path_join("pain_taxi_records.json")))
			_check(saved.Scrap == 0 and saved.CabUpgrades[0] == 3, "garage persists exact cost and rank")
			panel.find_child("RotatePreview", true, false).pressed.emit()
			await process_frame
			await process_frame
			await _shot("mechanic-max")
			for arrow in ["WorkshopNext", "WorkshopPrevious"]:
				panel.find_child(arrow, true, false).pressed.emit()
				await process_frame
				if arrow == "WorkshopNext":
					_check(kart.get("VehicleOption") == 1 and is_equal_approx(float(kart.get("Acceleration")), 20.5), "next cab keeps stock acceleration")
			_check(kart.get("VehicleOption") == 0 and is_equal_approx(float(kart.get("Acceleration")), base_accel * 1.15), "returning restores installed parts")
			panel.find_child("StyleTab", true, false).pressed.emit()
			await process_frame
		panel.find_child("FleetBackButton", true, false).pressed.emit()
		await process_frame
		await process_frame
		await _shot("styled-%d" % index)
		shell.find_child("NextCarButton", true, false).pressed.emit()
		await process_frame
		await process_frame
	var data: Dictionary = JSON.parse_string(FileAccess.get_file_as_string(profile.path_join("pain_taxi_records.json")))
	_check(data.get("EquippedCosmeticsByCab", {}).size() == 6, "six separate saved cab looks")
	_check(data.get("EquippedBadgeId", "") == "badge_white_glove", "driver badge persisted")
	_check(kart.has_node("VisualContainer/CabTopper"), "returning to first cab reapplies topper")
