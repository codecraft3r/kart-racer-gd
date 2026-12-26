extends Node

const CONNECT_TIMEOUT := 15.0
const MATCH_READY_DELAY := 3.6
const MOVE_DURATION := 1.5
const SETTLE_DURATION := 3.0
const WEAPON_ID := "side_flak"
const WEAPON_TIER := 2
const EXPECTED_MAX_AMMO := 9

var _role := ""

func _ready() -> void:
	_role = _argument_value("--multiplayer-smoke-role=")
	if _role != "host" and _role != "client":
		push_error("MULTIPLAYER_SMOKE_FAIL invalid role: %s" % _role)
		get_tree().quit(1)
		return
	call_deferred("_run")

func _run() -> void:
	var game_manager := get_parent() as Node
	if not await _wait_for_two_players(game_manager):
		_fail("timed out waiting for two spawned karts")
		return

	var local_id := multiplayer.get_unique_id()
	var local_kart: Node = game_manager.GetKart(local_id)
	if local_kart == null or not local_kart.get("IsLocalPlayer") or not local_kart.get("UseLocalInput"):
		_fail("local dynamic kart ownership/input was not configured")
		return

	var probe := preload("res://tests/harness/HarnessProbe.cs").new()
	var stock: bool = probe.call("CheckStockNetworkCab", local_kart)
	probe.free()
	if not stock:
		_fail("solo engine, tire or armor upgrades changed network handling")
		return
	print("PASS: %s keeps stock handling with a maxed solo cab" % _role)

	if _role == "host":
		var remote_id := _remote_peer_id(local_id)
		if remote_id <= 0:
			_fail("could not resolve remote peer id")
			return
		if not _arrange_mk2_payout(game_manager, remote_id):
			_fail("could not arrange mk2 payout for client")
			return

	# Both peers must wait for the server-owned fare countdown to release
	# controls before validating their independent input streams.
	await get_tree().create_timer(MATCH_READY_DELAY).timeout
	if _role == "client" and _argument_value("--expect-passenger=") == "yes":
		var seated := preload("res://tests/harness/HarnessProbe.cs").new()
		var visible_on_join: bool = seated.call("HasReconnectPassenger", game_manager.GetKart(1))
		seated.free()
		if not visible_on_join:
			_fail("reconnecting client lost the seated VIP or fare modifiers")
			return
		if game_manager.GetPlayerMoney(1) != 425 or game_manager.GetPlayerHealth(1) != 87:
			_fail("reconnecting client lost the host wallet or health (cash=%d hp=%d)" % [
				game_manager.GetPlayerMoney(1), game_manager.GetPlayerHealth(1)])
			return
		if int(game_manager.GetKart(1).call("GetLooseDoors")) != (1 << 5):
			_fail("reconnecting client lost the host's loose door")
			return
		print("MULTIPLAYER_SEATED_SYNC_PASS")
	var initial_position: Vector3 = local_kart.get("global_position")
	Input.action_press("move_forward")
	await get_tree().create_timer(MOVE_DURATION).timeout
	Input.action_release("move_forward")
	await get_tree().create_timer(SETTLE_DURATION).timeout

	var current_position: Vector3 = local_kart.get("global_position")
	if current_position.distance_to(initial_position) < 2.0:
		_fail("local kart did not move two meters")
		return

	if _role == "client":
		var snapshot_target: Vector3 = local_kart.get("NetworkTargetPosition")
		if current_position.distance_to(snapshot_target) > 0.75:
			_fail("local replica did not converge within 0.75m (distance=%0.2f current=%s target=%s)" % [current_position.distance_to(snapshot_target), current_position, snapshot_target])
			return
		var weapon_state := await _wait_for_mk2_weapon_state(game_manager, local_id, 5.0)
		if not bool(weapon_state.get("found", false)):
			_fail("client did not receive synced weapon state: %s" % weapon_state)
			return
		if int(weapon_state.get("weapon_tier", 0)) != WEAPON_TIER:
			_fail("client weapon tier mismatch: %s" % weapon_state)
			return
		if int(weapon_state.get("weapon_max_ammo", 0)) != EXPECTED_MAX_AMMO:
			_fail("client weapon max ammo mismatch: %s" % weapon_state)
			return
		if str(weapon_state.get("weapon_id", "")) != WEAPON_ID:
			_fail("client weapon id mismatch: %s" % weapon_state)
			return
		if (int(local_kart.call("GetMissingPanels")) & (1 << 6)) == 0:
			_fail("client did not receive host-side door damage")
			return
		if int(local_kart.call("GetLooseDoors")) != (1 << 5):
			_fail("client did not receive the loose door opposite the missing one")
			return
		print("MULTIPLAYER_PANEL_SYNC_PASS")
		rpc_id(1, "_request_test_repair")
		if not await _wait_for_repair_sync(local_kart, 5.0):
			_fail("client did not receive synced repair state")
			return
		print("MULTIPLAYER_REPAIR_SYNC_PASS")
		print("MULTIPLAYER_SMOKE_CLIENT_PASS moved=%0.2f convergence=%0.2f weapon_tier=%d max_ammo=%d" % [current_position.distance_to(initial_position), current_position.distance_to(snapshot_target), int(weapon_state.get("weapon_tier", 0)), int(weapon_state.get("weapon_max_ammo", 0))])
		call_deferred("_shutdown", 0)
		return

	# The host stays up while the runner stops client one and starts client two.
	if not await _wait_for_player_count(game_manager, 1, 12.0):
		_fail("host did not remove disconnected client")
		return
	print("MULTIPLAYER_SMOKE_DISCONNECT_PASS")
	# Park the host so rolling into another wall cannot change the fixture
	# between the two clients on a different street seed.
	local_kart.set("linear_velocity", Vector3.ZERO)
	local_kart.set("angular_velocity", Vector3.ZERO)
	local_kart.set("freeze", true)
	local_kart.call("RestoreCab")
	local_kart.call("ApplyCabImpact", local_kart.to_global(Vector3(-.71, .21, 0)), 14.0)
	var boarding := preload("res://tests/harness/HarnessProbe.cs").new()
	boarding.call("BoardBeforeReconnect", local_kart)
	boarding.free()
	game_manager.SyncPlayerState(1, 425, 425, 87)
	if not await _wait_for_player_count(game_manager, 2, 12.0):
		_fail("host did not accept reconnect")
		return
	print("MULTIPLAYER_SMOKE_RECONNECT_PASS cash=%d hp=%d" % [
		game_manager.GetPlayerMoney(1), game_manager.GetPlayerHealth(1)])
	var reconnected_remote_id := _remote_peer_id(local_id)
	if reconnected_remote_id <= 0:
		_fail("could not resolve reconnected remote peer id")
		return
	if not _arrange_mk2_payout(game_manager, reconnected_remote_id):
		_fail("could not arrange mk2 payout for reconnected client")
		return
	# Keep the host alive until the reconnecting client finishes its repair.
	if not await _wait_for_player_count(game_manager, 1, 16.0):
		_fail("reconnected client did not finish and disconnect")
		return
	call_deferred("_shutdown", 0)

func _wait_for_two_players(game_manager: Node) -> bool:
	return await _wait_for_player_count(game_manager, 2, CONNECT_TIMEOUT)

func _wait_for_player_count(game_manager: Node, expected: int, timeout: float) -> bool:
	var deadline := Time.get_ticks_msec() + int(timeout * 1000.0)
	while Time.get_ticks_msec() < deadline:
		if game_manager.GetRegisteredPlayerCount() == expected:
			return true
		await get_tree().process_frame
	return false

func _remote_peer_id(local_id: int) -> int:
	for peer_id in multiplayer.get_peers():
		if peer_id != local_id:
			return int(peer_id)
	return 0

func _arrange_mk2_payout(game_manager: Node, peer_id: int) -> bool:
	var probe := preload("res://tests/harness/HarnessProbe.cs").new()
	var equipped: bool = bool(probe.call("EquipCraftedWeaponForPeer", game_manager, peer_id, WEAPON_ID, WEAPON_TIER))
	var paid: bool = bool(probe.call("AwardPayoutForPeer", game_manager, peer_id, 100))
	probe.free()
	var remote: Node3D = game_manager.GetKart(peer_id)
	if remote == null:
		return false
	remote.call("ApplyCabImpact", remote.to_global(Vector3(.71, .21, 0)), 23.0)
	remote.call("ApplyCabImpact", remote.to_global(Vector3(-.71, .21, 0)), 14.0)
	return equipped and paid

func _wait_for_mk2_weapon_state(game_manager: Node, peer_id: int, timeout: float) -> Dictionary:
	var probe := preload("res://tests/harness/HarnessProbe.cs").new()
	var deadline := Time.get_ticks_msec() + int(timeout * 1000.0)
	var last := {}
	while Time.get_ticks_msec() < deadline:
		last = probe.call("ObservePeerWeapon", game_manager, peer_id)
		var found := bool(last.get("found", false))
		var tier_ok := int(last.get("weapon_tier", 0)) == WEAPON_TIER
		var ammo_ok := int(last.get("weapon_max_ammo", 0)) == EXPECTED_MAX_AMMO
		var id_ok := str(last.get("weapon_id", "")) == WEAPON_ID
		if found and tier_ok and ammo_ok and id_ok:
			probe.free()
			return last
		await get_tree().process_frame
	probe.free()
	return last

func _wait_for_repair_sync(kart: Node, timeout: float) -> bool:
	var deadline := Time.get_ticks_msec() + int(timeout * 1000.0)
	while Time.get_ticks_msec() < deadline:
		if int(kart.call("GetMissingPanels")) == 0 and kart.call("GetCabDents") == Vector4.ZERO and int(kart.call("GetLooseDoors")) == 0:
			return true
		await get_tree().process_frame
	return false

@rpc("any_peer", "call_remote", "reliable")
func _request_test_repair() -> void:
	var sender := multiplayer.get_remote_sender_id()
	if _role != "host" or not multiplayer.is_server() or sender <= 1:
		return
	if not bool(get_parent().call("TryPurchaseRepair", sender, 25)):
		_fail("host refused repair for damaged client")

func _argument_value(prefix: String) -> String:
	for argument in OS.get_cmdline_args():
		if argument.begins_with(prefix):
			return argument.trim_prefix(prefix)
	for argument in OS.get_cmdline_user_args():
		if argument.begins_with(prefix):
			return argument.trim_prefix(prefix)
	return ""

func _fail(message: String) -> void:
	push_error("MULTIPLAYER_SMOKE_FAIL %s" % message)
	call_deferred("_shutdown", 1)

func _shutdown(exit_code: int) -> void:
	var tree := get_tree()
	Input.action_release("move_forward")
	Input.action_release("move_backward")
	Input.action_release("move_left")
	Input.action_release("move_right")
	if multiplayer.has_multiplayer_peer():
		multiplayer.multiplayer_peer.close()
		multiplayer.multiplayer_peer = OfflineMultiplayerPeer.new()
	await tree.process_frame
	await tree.process_frame
	var scene := tree.current_scene
	# This runner normally lives below GameManager. Keep it alive while the
	# peer scene and the audio callbacks that reference its players drain.
	reparent(tree.root)
	var probe := preload("res://tests/harness/HarnessProbe.cs").new()
	probe.call("ReleaseAudioManagerResources")
	tree.root.get_node("AudioManager").queue_free()
	if scene != null:
		tree.current_scene = null
		scene.queue_free()
	await preload("res://tests/harness/audio_drain.gd").wait_for_release(tree)
	probe.call("CollectManagedResources")
	probe.free()
	tree.quit(exit_code)
