extends SceneTree

# Cross-session garage persistence regression.
# Earns Dispatch Rank 3 and Scrap through real shift clears, then drives the garage UI
# to prove per-cab upgrades and rank-gated styles survive fresh save reads.
# Isolated profile; no audio assertions. Does not repeat first_upgrade or cab_upgrades checks.

const MAIN_SCENE := "res://default_3d.tscn"
const SEED := 1337
const AudioDrain := preload("res://tests/harness/audio_drain.gd")
const ACTIVE := 2
const INTERMISSION := 4

var _failures: Array[String] = []
var _scene: Node
var _probe: Node
var _profile_directory := ""

func _initialize() -> void:
	call_deferred("_run")

func _run() -> void:
	_profile_directory = ProjectSettings.globalize_path(
		"res://artifacts/harness/service-persistence-%s" % Time.get_ticks_usec())
	_check(DirAccess.make_dir_recursive_absolute(_profile_directory) == OK, "created isolated profile directory")

	var packed := load(MAIN_SCENE) as PackedScene
	var probe_script = load("res://tests/harness/HarnessProbe.cs")
	_check(packed != null and probe_script != null, "loaded scene and HarnessProbe")
	if packed == null or probe_script == null:
		await _finish()
		return

	_scene = packed.instantiate()
	_probe = probe_script.new() as Node
	_probe.call("ConfigureScene", _scene, SEED, _profile_directory)
	root.add_child(_probe)
	root.add_child(_scene)
	current_scene = _scene
	await _wait_frames(3)

	var shell := _scene.find_child("RetroNeonCabShell", true, false) as Node
	var taxi := _scene.find_child("TaxiMode", true, false) as Node
	var kart := _scene.find_child("Kart", true, false) as Node
	var manager := _scene.find_child("GameManager", true, false) as Node
	_check(shell != null and taxi != null and kart != null and manager != null,
		"scene exposes shell, TaxiMode, GameManager, Kart")
	if shell == null or taxi == null or kart == null or manager == null:
		await _finish()
		return

	await _play_shifts(shell, taxi, manager)
	var banked := _records()
	var rank := int(banked.get("DispatchRank", 0))
	_check(rank >= 3, "dispatch rank 3+ reached through shift clears (rank %d)" % rank)
	_check(int(banked.get("Scrap", 0)) >= 180, "Scrap banked through shift clears (%d)" % int(banked.get("Scrap", 0)))
	var cosmetics: Array = banked.get("UnlockedCosmetics", [])
	_check(cosmetics.has("cyan_plasma"), "rank 3 unlocks the Cyan Plasma drift trail")

	shell.call("ExitToMainMenu")
	await _wait_frames(3)
	var state: Dictionary = _probe.call("Observe", _scene)
	_check(state.get("screen", "") == "main", "returned to the main menu")
	var after_exit := _records()
	_check(int(after_exit.get("Scrap", 0)) == int(banked.get("Scrap", 0))
		and int(after_exit.get("DispatchXp", 0)) == int(banked.get("DispatchXp", 0)),
		"leaving the run does not bank the same rewards twice")

	await _check_garage(shell, kart)
	await _finish()

func _play_shifts(shell: Node, taxi: Node, manager: Node) -> void:
	taxi.set("CountdownSeconds", 0.0)
	taxi.set("WinningCashTarget", 50000)
	shell.call("StartRun")
	var active := await _wait_for_phase(taxi, ACTIVE)
	_check(active, "first shift entered Active")
	for shift in 3:
		_check(int(taxi.call("GetShiftNumber")) == shift + 1, "playing shift %d" % (shift + 1))
		var quota := int(taxi.call("GetCurrentCashQuota"))
		var score := int(taxi.call("GetScore", 1))
		taxi.call("AddCashScore", 1, maxi(1, quota - score))
		var cleared := await _wait_for_phase(taxi, INTERMISSION)
		_check(cleared, "shift %d cleared into Intermission" % (shift + 1))
		if shift < 2:
			manager.call("ContinueSoloSession")
			var next_active := await _wait_for_phase(taxi, ACTIVE)
			_check(next_active, "shift %d entered Active" % (shift + 2))

func _check_garage(shell: Node, kart: Node) -> void:
	var fleet_button := shell.find_child("FleetButton", true, false) as Button
	_check(fleet_button != null, "CAB GARAGE entry exists")
	if fleet_button == null:
		return
	await _press(fleet_button)
	var panel := shell.find_child("FleetScreen", true, false) as Control
	_check(panel != null and panel.is_visible_in_tree(), "garage screen opened")
	if panel == null:
		return

	var upgrades_tab := panel.find_child("UpgradesTab", true, false) as Button
	var style_tab := panel.find_child("StyleTab", true, false) as Button
	_check(upgrades_tab != null and style_tab != null, "garage exposes style and upgrade tabs")

	# Two cabs each save their own part levels, then the first cab's level changes again.
	_check(int(kart.get("VehicleOption")) == 0, "garage starts on car 0")
	await _press(panel.find_child("BuyUpgrade0", true, false) as Button)
	_check(_upgrade(_records(), 0, 0) == 1, "car 0 engine rank 1 saved")

	await _press(panel.find_child("WorkshopNext", true, false) as Button)
	_check(int(kart.get("VehicleOption")) == 1, "garage selection moved to car 1")
	await _press(panel.find_child("BuyUpgrade0", true, false) as Button)
	_check(_upgrade(_records(), 1, 0) == 1, "car 1 engine rank 1 saved independently")

	await _press(panel.find_child("WorkshopNext", true, false) as Button)
	_check(int(kart.get("VehicleOption")) == 2, "rank 3 unlocks car 2 in the garage")
	_check(_upgrade(_records(), 2, 0) == 0, "car 2 starts without upgrades")
	_check(_kit_text(panel, "ENGINE").contains("0 / 3"), "car 2 engine stat reads 0 / 3")

	await _press(panel.find_child("WorkshopPrevious", true, false) as Button)
	await _press(panel.find_child("WorkshopPrevious", true, false) as Button)
	_check(int(kart.get("VehicleOption")) == 0, "returned to car 0")
	_check(_kit_text(panel, "ENGINE").contains("1 / 3"), "car 0 rank survived the selection round trip")

	await _press(panel.find_child("BuyUpgrade0", true, false) as Button)
	_check(_upgrade(_records(), 0, 0) == 2, "car 0 engine level changed to 2 and saved")
	await _press(panel.find_child("BuyUpgrade1", true, false) as Button)
	_check(_upgrade(_records(), 0, 1) == 1, "car 0 tires rank 1 saved")

	# Rank-gated style selections, stored per cab.
	await _press(style_tab)
	await _press(panel.find_child("PaintNext", true, false) as Button)
	await _press(panel.find_child("PaintNext", true, false) as Button)
	_check(_label_text(panel, "PaintChoice") == "MIDNIGHT BLUE", "car 0 paint label shows Midnight Blue")
	await _press(panel.find_child("DriftTrailNext", true, false) as Button)
	await _press(panel.find_child("DriftTrailNext", true, false) as Button)
	_check(_label_text(panel, "DriftTrailChoice") == "CYAN PLASMA", "rank 3 style Cyan Plasma is selectable")
	_check(_style(_records(), 0, "paint") == "midnight_blue", "car 0 paint saved")
	_check(_style(_records(), 0, "drifttrail") == "cyan_plasma", "car 0 drift trail saved")

	await _press(panel.find_child("WorkshopNext", true, false) as Button)
	await _press(panel.find_child("PaintNext", true, false) as Button)
	await _press(panel.find_child("DriftTrailNext", true, false) as Button)
	_check(_label_text(panel, "PaintChoice") == "TAXI YELLOW", "car 1 paint label is its own")
	_check(_label_text(panel, "DriftTrailChoice") == "AMBER SPARKS", "car 1 drift trail label is its own")
	_check(_style(_records(), 1, "paint") == "taxi_yellow", "car 1 paint saved independently")
	_check(_style(_records(), 0, "paint") == "midnight_blue", "car 1 style did not overwrite car 0")

	await _press(panel.find_child("WorkshopPrevious", true, false) as Button)
	_check(_label_text(panel, "PaintChoice") == "MIDNIGHT BLUE", "car 0 paint restored after returning")
	_check(_label_text(panel, "DriftTrailChoice") == "CYAN PLASMA", "car 0 drift trail restored after returning")

	# Restart the garage on the other car, then return to the first.
	await _press(panel.find_child("WorkshopNext", true, false) as Button)
	_check(_settings_vehicle_option() == 1, "car selection persisted to settings")
	await _press(panel.find_child("FleetBackButton", true, false) as Button)
	_check(not panel.is_visible_in_tree(), "garage closed")
	await _press(fleet_button)
	_check(panel.is_visible_in_tree(), "garage reopened from the saved profile")
	_check(int(kart.get("VehicleOption")) == 1, "garage restart restores the other car selection")
	_check(_label_text(panel, "PaintChoice") == "TAXI YELLOW", "car 1 paint persisted across restart")
	await _press(panel.find_child("WorkshopPrevious", true, false) as Button)
	_check(int(kart.get("VehicleOption")) == 0, "returning selects car 0")
	_check(_label_text(panel, "PaintChoice") == "MIDNIGHT BLUE", "car 0 paint persisted across restart")
	_check(_label_text(panel, "DriftTrailChoice") == "CYAN PLASMA", "car 0 drift trail persisted across restart")

	var badge := _label_containing(panel, "DISPATCH RANK")
	var saved_rank := int(_records().get("DispatchRank", 0))
	_check(badge != null and badge.text.contains(str(saved_rank)), "garage badge shows dispatch rank %d" % saved_rank)
	var wallet := _label_containing(panel, "CAB GARAGE")
	_check(wallet != null and wallet.text.contains("%d SCRAP" % _scrap()), "garage wallet matches saved Scrap")

	await _press(upgrades_tab)
	_check(_kit_text(panel, "ENGINE").contains("2 / 3"), "car 0 engine stat persisted")
	await _press(panel.find_child("WorkshopNext", true, false) as Button)
	_check(_kit_text(panel, "ENGINE").contains("1 / 3"), "car 1 engine stat persisted")
	await _press(panel.find_child("WorkshopPrevious", true, false) as Button)

	# Spend the rest through the real buy buttons, then prove a depleted wallet
	# cannot spend again even though every press reloads the save from disk.
	var guard := 0
	var buy: Button = await _find_affordable_buy(panel, kart)
	while buy != null and guard < 40:
		var before := _file_text()
		await _press(buy)
		_check(_file_text() != before, "enabled purchase %d saved once" % (guard + 1))
		guard += 1
		buy = await _find_affordable_buy(panel, kart)
	_check(guard > 0 and buy == null, "Scrap is depleted below every remaining part")

	var leftover := _scrap()
	var signature := _file_text()
	var refused := panel.find_child("BuyUpgrade0", true, false) as Button
	if refused != null:
		await _press(refused)
		_check(_file_text() == signature, "first refused press spends nothing")
		await _press(refused)
		_check(_file_text() == signature, "a second press cannot spend the same Scrap")
	_check(_scrap() == leftover, "Scrap is unchanged after refused purchases")
	_check(_scrap() >= 0, "Scrap never goes negative")
	await _press(panel.find_child("FleetBackButton", true, false) as Button)

func _find_affordable_buy(panel: Node, kart: Node) -> Button:
	var start := int(kart.get("VehicleOption"))
	for _attempt in 6:
		for track in 3:
			var buy := panel.find_child("BuyUpgrade%d" % track, true, false) as Button
			if buy != null and buy.is_visible_in_tree() and not buy.disabled:
				return buy
		await _press(panel.find_child("WorkshopNext", true, false) as Button)
		if int(kart.get("VehicleOption")) == start:
			break
	return null

func _press(button: Button) -> void:
	if button == null:
		_check(false, "a required garage button is missing")
		return
	button.pressed.emit()
	await process_frame
	await process_frame

func _wait_for_phase(taxi: Node, phase: int, limit := 90) -> bool:
	for _i in limit:
		if int(taxi.call("GetPhaseValue")) == phase:
			return true
		await process_frame
	return false

func _records() -> Dictionary:
	var parsed = JSON.parse_string(FileAccess.get_file_as_string(_records_path()))
	return parsed if parsed is Dictionary else {}

func _records_path() -> String:
	return _profile_directory.path_join("pain_taxi_records.json")

func _file_text() -> String:
	return FileAccess.get_file_as_string(_records_path())

func _scrap() -> int:
	return int(_records().get("Scrap", 0))

func _upgrade(records: Dictionary, cab: int, track: int) -> int:
	var ranks: Array = records.get("CabUpgrades", [])
	var index := cab * 3 + track
	return int(ranks[index]) if index < ranks.size() else 0

func _style(records: Dictionary, cab: int, slot: String) -> String:
	var by_cab: Dictionary = records.get("EquippedCosmeticsByCab", {})
	var slots: Dictionary = by_cab.get(str(cab), {})
	return str(slots.get(slot, ""))

func _settings_vehicle_option() -> int:
	var config := ConfigFile.new()
	if config.load(_profile_directory.path_join("pain_taxi_settings.cfg")) != OK:
		return -1
	return int(config.get_value("garage", "vehicle_option", -1))

func _label_text(panel: Node, name: String) -> String:
	var label := panel.find_child(name, true, false) as Label
	return label.text if label != null else ""

func _label_containing(panel: Node, needle: String) -> Label:
	for node in panel.find_children("*", "Label", true, false):
		var label := node as Label
		if label != null and label.text.contains(needle):
			return label
	return null

func _kit_text(panel: Node, kit: String) -> String:
	var label := _kit_label(panel, kit)
	return label.text if label != null else ""

func _kit_label(panel: Node, kit: String) -> Label:
	for node in panel.find_children("*", "Label", true, false):
		var label := node as Label
		if label != null and label.text.begins_with(kit):
			return label
	return null

func _check(condition: bool, message: String) -> void:
	if condition:
		print("PASS: " + message)
		return
	_failures.append(message)
	push_error("SERVICE_PERSISTENCE_FAIL: %s" % message)

func _wait_frames(count: int) -> void:
	for _i in count:
		await process_frame

func _finish() -> void:
	if is_instance_valid(_scene):
		var shell := _scene.find_child("RetroNeonCabShell", true, false) as Node
		if shell != null and is_instance_valid(_probe):
			var state: Dictionary = _probe.call("Observe", _scene)
			if state.get("screen", "") != "main":
				shell.call("ExitToMainMenu")
		current_scene = null
		_scene.queue_free()
	if is_instance_valid(_probe):
		_probe.call("ReleaseAudioManagerResources")
	var audio_manager := root.get_node_or_null("AudioManager")
	if audio_manager != null:
		audio_manager.queue_free()
	await AudioDrain.wait_for_release(self)
	if is_instance_valid(_probe):
		_probe.call("CollectManagedResources")
		_probe.free()
	if _failures.is_empty():
		print("SERVICE_PERSISTENCE_SUCCESS")
		quit(0)
	else:
		push_error("SERVICE_PERSISTENCE_FAILED: %d assertion(s)" % _failures.size())
		quit(1)
