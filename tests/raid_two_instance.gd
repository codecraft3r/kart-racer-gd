extends SceneTree

# The marker files only acknowledge observations. All raid data must cross ENet.
const QUOTAS := [3600, 5200, 7000]
var role := ""
var run_dir := ""
var mode: Node
var probe: Node
var is_host := false

func _initialize() -> void:
	call_deferred("_run")

func _run() -> void:
	var args := OS.get_cmdline_user_args()
	if args.size() != 3 or args[0] not in ["host", "client"] or args[1].is_empty():
		push_error("Use tools/test_raid_local.ps1")
		quit(1)
		return
	role = args[0]
	is_host = role == "host"
	run_dir = args[1]
	probe = preload("res://tests/harness/HarnessProbe.cs").new()
	var scene := preload("res://default_3d.tscn").instantiate()
	probe.call("ConfigureScene", scene, 1337, run_dir.path_join(role))
	root.add_child(probe)
	root.add_child(scene)
	current_scene = scene
	mode = scene.get_node("Modes/TaxiMode")
	var network := root.get_node("MultiplayerManager")
	network.set("NetworkPort", int(args[2]))
	if is_host:
		network.set("RaidRequested", true)
	var result: int = network.call("Host") if is_host else network.call("Join", "127.0.0.1")
	var ok := result == OK
	if ok and is_host:
		ok = await _wait("waiting for second driver", func(): return mode.get("IsRaid") and mode.get("RaidWaiting"))
		if ok:
			ok = _mark("listening")
	if ok:
		ok = await _play()
	if ok:
		print("RAID_PASS ", role)
	else:
		push_error("RAID_FAIL %s connection result=%s" % [role, result])
	await _shutdown(0 if ok else 1)

func _play() -> bool:
	for wave in range(1, 4):
		var quota: int = QUOTAS[wave - 1]
		var active := func() -> bool:
			return (mode.get("IsRaid") and not mode.get("RaidWaiting") and not mode.get("RaidPit")
				and mode.get("RaidWave") == wave and mode.get("RaidQuota") == quota
				and mode.call("GetPhaseValue") == 2 and mode.get("TimeRemaining") > 0.0)
		if not await _wait("wave %d active" % wave, active, 40):
			return false
		var game := current_scene.get_node("GameManager")
		var expected := 4 if wave == 1 else 5
		var roster_ready := func() -> bool:
			return (game.call("GetRegisteredPlayerIds").size() == 2 + expected
				and mode.call("GetActivePickupCount") > 0
				and (wave != 3 or game.call("GetPlayerHealth", -304) == 350))
		if not await _wait("replicated roster and pickups", roster_ready):
			return false
		if not await _acknowledge("roster-%d" % wave):
			return false
		if is_host:
			# Exercise authoritative damage, respawn, bounty and score replication.
			game.call("ApplyVehicleDamageFrom", -100 * wave, 10000, 1)
		if not await _wait("wave %d shared cash" % wave, func(): return mode.get("RaidCash") == 125):
			return false
		if not await _acknowledge("cash-%d" % wave):
			return false
		if is_host:
			var peers := root.multiplayer.get_peers()
			if peers.size() != 1:
				return false
			mode.call("AddCashScore", peers[0], quota - 125)
		if wave < 3:
			if not await _wait("pit after wave %d" % wave, func(): return mode.get("RaidPit") and not mode.get("RaidWon")):
				return false
			print("RAID_PIT ", wave)
		else:
			if not await _wait("team victory", func(): return mode.get("RaidWon") and not mode.get("RaidPit")):
				return false
			if not await _acknowledge("victory"):
				return false
	return true

func _mark(label: String) -> bool:
	var file := FileAccess.open(run_dir.path_join(label), FileAccess.WRITE)
	if file == null:
		return false
	file.close()
	return true

func _acknowledge(label: String) -> bool:
	if not is_host:
		return _mark(label)
	return await _wait("client " + label, func(): return FileAccess.file_exists(run_dir.path_join(label)))

func _wait(label: String, predicate: Callable, seconds := 15) -> bool:
	var deadline := Time.get_ticks_msec() + seconds * 1000
	while Time.get_ticks_msec() < deadline:
		if predicate.call():
			return true
		await process_frame
	push_error("RAID_FAIL %s timed out at %s wave=%s quota=%s cash=%s phase=%s" % [
		role, label, mode.get("RaidWave"), mode.get("RaidQuota"), mode.get("RaidCash"), mode.call("GetPhaseValue")])
	return false

func _shutdown(code: int) -> void:
	if root.multiplayer.has_multiplayer_peer():
		root.multiplayer.multiplayer_peer.close()
		root.multiplayer.multiplayer_peer = OfflineMultiplayerPeer.new()
	probe.call("ReleaseAudioManagerResources")
	root.get_node("AudioManager").queue_free()
	var scene := current_scene
	current_scene = null
	scene.queue_free()
	await preload("res://tests/harness/audio_drain.gd").wait_for_release(self)
	probe.call("CollectManagedResources")
	probe.free()
	quit(code)
