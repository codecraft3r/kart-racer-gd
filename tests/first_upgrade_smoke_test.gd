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
	_profile_directory = ProjectSettings.globalize_path("res://artifacts/harness/first-upgrade-smoke-%s" % Time.get_ticks_usec())
	_check(DirAccess.make_dir_recursive_absolute(_profile_directory) == OK, "created isolated profile dir")
	var packed := load(MAIN_SCENE) as PackedScene
	var probe_script = load("res://tests/harness/HarnessProbe.cs")
	_check(packed != null and probe_script != null, "loaded scene and HarnessProbe")
	if packed == null or probe_script == null:
		await _finish(); return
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
	_check(shell != null and taxi != null and kart != null and _scene.find_child("GameManager", true, false) != null, "scene exposes shell, TaxiMode, GameManager, Kart")
	if shell == null or taxi == null or kart == null:
		await _finish(); return

	# Clear Shift 1 deterministically (production calls), then leave for menu. No wallet editing.
	taxi.set("CountdownSeconds", 0.0)
	shell.call("StartRun")
	for _i in 20:
		if int(taxi.call("GetPhaseValue")) == 2: break
		await _wait_physics_frames(1)
	_check(int(taxi.call("GetPhaseValue")) == 2, "entered Active phase")
	taxi.call("AddCashScore", 1, int(taxi.call("GetCurrentCashQuota")))
	await _wait_frames(2)
	_check(int(taxi.call("GetPhaseValue")) == 4, "Shift 1 cleared into Intermission")
	shell.call("ExitToMainMenu")
	await _wait_frames(3)

	var rec_path := _profile_directory.path_join("pain_taxi_records.json")
	var scrap_after_shift: int = int(_load_records(rec_path).get("Scrap", 0))
	_check(scrap_after_shift >= 30, "at least 30 Scrap banked after Shift 1 (got %d)" % scrap_after_shift)

	var base_steering := float(kart.get("SteeringSpeed"))
	var fleet_btn := shell.find_child("FleetButton", true, false) as Button
	var upgrades_tab := shell.find_child("UpgradesTab", true, false) as Button
	_check(fleet_btn != null and upgrades_tab != null, "FleetButton and UpgradesTab exist")
	_check(fleet_btn.text.ends_with("+"), "garage shows upgrade availability")
	fleet_btn.pressed.emit()
	await _wait_frames(2)
	_check(upgrades_tab.has_focus(), "garage opens on upgrades with enough Scrap")
	var track_tires := shell.find_child("TrackUpgrade1", true, false) as Button
	_check(track_tires != null and track_tires.is_visible_in_tree(), "garage offers a goal for the next tire kit")
	if track_tires:
		track_tires.pressed.emit()
		_check(int(_load_records(rec_path).get("TrackedKit", -1)) == 1, "tracked tires persist")
	var buy_tires := shell.find_child("BuyUpgrade1", true, false) as Button
	_check(buy_tires != null and buy_tires.is_visible_in_tree() and not buy_tires.disabled, "tires are available")
	if buy_tires != null and not buy_tires.disabled: buy_tires.pressed.emit()
	await _wait_frames(2)

	var rec_after_buy := _load_records(rec_path)
	_check(int(rec_after_buy.get("TrackedKit", -2)) == -1, "fitting the tracked kit clears the goal")
	var scrap_after_buy: int = int(rec_after_buy.get("Scrap", 0))
	_check(scrap_after_shift - scrap_after_buy == 30, "30 Scrap spent once (%d -> %d)" % [scrap_after_shift, scrap_after_buy])
	var upgrades: Array = rec_after_buy.get("CabUpgrades", [])
	_check(upgrades.size() > 1 and int(upgrades[1]) == 1, "cab 0 tires level 1 saved")
	var boosted := float(kart.get("SteeringSpeed"))
	_check(is_equal_approx(boosted, base_steering * 1.04), "level one tires add 4 percent steering")
	shell.find_child("FleetBackButton", true, false).pressed.emit()
	await _wait_frames(2)
	shell.find_child("StartRunButton", true, false).pressed.emit()
	for _i in 20:
		if int(taxi.call("GetPhaseValue")) == 2: break
		await _wait_physics_frames(1)
	_check(int(taxi.call("GetPhaseValue")) == 2, "next run entered Active")
	_check(is_equal_approx(float(kart.get("SteeringSpeed")), boosted), "tires steering boost retained on next run")
	await _finish()

func _load_records(path: String) -> Dictionary:
	var parsed = JSON.parse_string(FileAccess.get_file_as_string(path))
	return parsed if parsed is Dictionary else {}

func _check(condition: bool, message: String) -> void:
	if condition:
		print("PASS: " + message)
		return
	_failures.append(message)
	push_error("FIRST_UPGRADE_SMOKE_FAIL: %s" % message)

func _wait_frames(count: int) -> void:
	for _i in count: await process_frame

func _wait_physics_frames(count: int) -> void:
	for _i in count: await physics_frame

func _finish() -> void:
	if is_instance_valid(_scene):
		var shell := _scene.find_child("RetroNeonCabShell", true, false) as Node
		if shell != null: shell.call("ExitToMainMenu")
		current_scene = null
		_scene.queue_free()
	if is_instance_valid(_probe): _probe.call("ReleaseAudioManagerResources")
	root.get_node("AudioManager").queue_free()
	await AudioDrain.wait_for_release(self)
	if is_instance_valid(_probe):
		_probe.call("CollectManagedResources")
		_probe.free()
	if _failures.is_empty():
		print("FIRST_UPGRADE_SMOKE_SUCCESS")
		quit(0)
	else:
		push_error("FIRST_UPGRADE_SMOKE_FAILED: %d assertion(s)" % _failures.size())
		quit(1)
