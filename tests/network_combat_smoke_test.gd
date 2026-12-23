extends SceneTree

# Network-combat smoke.
#
# Default (no role): deterministic contract probe, no peer, headless.
#   godot --headless --path . --script res://tests/network_combat_smoke_test.gd
#
# Two-instance end-to-end (run one host then one client):
#   godot --headless --path . --script res://tests/network_combat_smoke_test.gd -- --network-combat-role=host --network-combat-port=17100
#   godot --headless --path . --script res://tests/network_combat_smoke_test.gd -- --network-combat-role=client --network-combat-port=17100
#
# The host resolves a client aim/stance/fire intent through the bridge, a Rattle
# Can damages the host kart, and a host-authored prop break reaches the client.

const MAIN_SCENE := "res://default_3d.tscn"
const CONNECT_TIMEOUT := 20.0
const SETTLE_DELAY := 2.0
const MATCH_READY_DELAY := 3.6

var _failures: Array[String] = []
var _role := ""
var _port := 17100
var _scene: Node
var _peer: ENetMultiplayerPeer


func _initialize() -> void:
	_role = _argument_value("--network-combat-role=")
	var port_text := _argument_value("--network-combat-port=")
	if port_text != "":
		_port = int(port_text)
	if _role == "":
		call_deferred("_run_probe")
	else:
		call_deferred("_run_network")


# --- probe-only mode -------------------------------------------------------

func _run_probe() -> void:
	var probe := preload("res://tests/harness/NetworkCombatProbe.cs").new()
	for failure in probe.call("CheckNetworkCombat"):
		_failures.append(str(failure))
		push_error("NETWORK_COMBAT_FAIL: %s" % failure)
	await _finish_probe()


func _finish_probe() -> void:
	var harness := preload("res://tests/harness/HarnessProbe.cs").new()
	harness.call("ReleaseAudioManagerResources")
	var audio_manager := root.get_node_or_null("AudioManager") as Node
	if audio_manager != null:
		audio_manager.queue_free()
	await preload("res://tests/harness/audio_drain.gd").wait_for_release(self)
	harness.call("CollectManagedResources")
	harness.free()

	if _failures.is_empty():
		print("NETWORK_COMBAT_SMOKE_PASS")
		quit(0)
	else:
		print("NETWORK_COMBAT_SMOKE_FAIL count=%d" % _failures.size())
		quit(1)


# --- two-instance mode -----------------------------------------------------

func _run_network() -> void:
	if _role != "host" and _role != "client":
		_fail("invalid role: %s" % _role)
		return
	# Bounded run: a failed await must never leave a headless instance alive.
	create_timer(90.0).timeout.connect(_on_network_watchdog)

	_peer = ENetMultiplayerPeer.new()
	var error: Error
	if _role == "host":
		error = _peer.create_server(_port, 4)
	else:
		error = _peer.create_client("127.0.0.1", _port)
	if error != OK:
		_fail("could not start ENet peer: %d" % error)
		return
	root.multiplayer.multiplayer_peer = _peer

	var scene_path := _argument_value("--network-combat-scene=")
	if scene_path == "":
		scene_path = MAIN_SCENE
	# A connected client asks MultiplayerManager to load its match scene. Point
	# that handshake at the scene this runner instantiates, otherwise it replaces
	# a custom test scene with the legacy default and frees our GameManager.
	var match_manager := root.get_node_or_null("MultiplayerManager")
	if match_manager != null:
		match_manager.set("MatchScenePath", scene_path)
	var packed := load(scene_path) as PackedScene
	if packed == null:
		_fail("could not load %s" % scene_path)
		return
	_scene = packed.instantiate()
	root.add_child(_scene)
	current_scene = _scene

	var gm := _scene.find_child("GameManager", true, false) as Node
	if gm == null:
		_fail("scene has no GameManager")
		return
	if not await _wait_for_player_count(gm, 2, CONNECT_TIMEOUT):
		_fail("timed out waiting for two karts (role=%s)" % _role)
		return

	await create_timer(SETTLE_DELAY).timeout
	await create_timer(MATCH_READY_DELAY).timeout

	var local_id := root.multiplayer.get_unique_id()
	var remote_id := _remote_peer_id(local_id)
	if remote_id <= 0:
		_fail("could not resolve remote peer id")
		return
	var local_kart := gm.call("GetKart", local_id) as Node3D
	var remote_kart := gm.call("GetKart", remote_id) as Node3D
	if local_kart == null or remote_kart == null:
		_fail("missing local or remote kart")
		return

	var director := _scene.find_child("CombatDirector", true, false) as Node
	if director == null:
		_fail("scene has no CombatDirector")
		return
	var bridge := director.get("NetworkBridge") as Node
	if bridge == null:
		_fail("live session did not create NetworkCombatBridge")
		return

	if _argument_value("--network-combat-city-only=") == "yes":
		await _run_city_only(gm, director, local_id, remote_id)
		await _shutdown()
		return

	if _role == "host":
		await _run_host(gm, director, bridge, local_id, remote_id)
	else:
		await _run_client(gm, director, bridge, local_id, remote_id)
	await _shutdown()


func _run_city_only(gm: Node, director: Node, local_id: int, remote_id: int) -> void:
	var local_kart := gm.call("GetKart", local_id) as Node3D
	var remote_kart := gm.call("GetKart", remote_id) as Node3D
	if local_kart != null:
		local_kart.set("freeze", true)
	if remote_kart != null:
		remote_kart.set("freeze", true)
	var city_field := _find_city_field()
	if city_field == null:
		_fail("city-only mode needs a scene with CityBlockDestruction")
		return
	if _role == "host":
		await create_timer(1.5).timeout
		var dealt := int(city_field.call("DamageForTest", 0, 300, 0, 779))
		var host_stage := int(city_field.call("GetStageForIndex", 0))
		_check(dealt > 0 and host_stage >= 1, "server city stage changed through shared damage path (%d -> stage %d)" % [dealt, host_stage])
		# Keep the host alive while the heavier Vancouver client finishes loading and
		# applies the delta (the legacy scene loads much faster).
		await create_timer(25.0).timeout
		if _failures.is_empty():
			print("NETWORK_COMBAT_CITY_HOST_PASS city_stage=%d" % host_stage)
	else:
		var client_stage := 0
		var deadline := Time.get_ticks_msec() + 12000
		while Time.get_ticks_msec() < deadline:
			if not is_instance_valid(_scene):
				break
			client_stage = int(city_field.call("GetStageForIndex", 0))
			if client_stage > 0:
				break
			await process_frame
		_check(client_stage == 1, "client applied city building stage 1 from sparse delta (%d)" % client_stage)
		if _failures.is_empty():
			print("NETWORK_COMBAT_CITY_CLIENT_PASS city_stage=%d" % client_stage)


func _run_host(gm: Node, director: Node, bridge: Node, local_id: int, remote_id: int) -> void:
	var local_kart := gm.call("GetKart", local_id) as Node3D
	var remote_kart := gm.call("GetKart", remote_id) as Node3D
	local_kart.set("freeze", true)
	remote_kart.set("freeze", true)
	local_kart.set("linear_velocity", Vector3.ZERO)
	remote_kart.set("linear_velocity", Vector3.ZERO)
	local_kart.set("angular_velocity", Vector3.ZERO)
	remote_kart.set("angular_velocity", Vector3.ZERO)
	# Put the host cab directly in the client's forward arc so the client's
	# Gun-Out shot is inside the authored window clamp and cannot cross its own cab.
	var client_forward: Vector3 = remote_kart.global_transform.basis.z.normalized()
	local_kart.global_position = remote_kart.global_position + client_forward * 6.0

	if not bool(gm.call("EquipWeapon", remote_id, "rattle_mg", 1)):
		_fail("host could not equip the client")
		return
	if not bool(gm.call("EquipWeapon", local_id, "rattle_mg", 1)):
		_fail("host could not equip itself")
		return
	await create_timer(1.0).timeout
	var initial_ammo := int(director.call("GetPeerMagazine", remote_id))
	var initial_health := int(gm.call("GetPlayerHealth", local_id))

	# The client aims at this kart through the intent stream. Only the server
	# may consume ammo and apply the damage.
	var saw_gun_out := false
	var ammo_dropped := false
	var health_dropped := false
	var deadline := Time.get_ticks_msec() + 9000
	while Time.get_ticks_msec() < deadline:
		await process_frame
		if int(director.call("GetPeerStanceKind", remote_id)) == 1:
			saw_gun_out = true
		if initial_ammo >= 0 and int(director.call("GetPeerMagazine", remote_id)) < initial_ammo:
			ammo_dropped = true
		if int(gm.call("GetPlayerHealth", local_id)) < initial_health:
			health_dropped = true
		if saw_gun_out and ammo_dropped and health_dropped:
			break

	_check(saw_gun_out, "host saw the client enter Gun-Out from intent")
	_check(ammo_dropped, "host consumed the client's Rattle Can ammo")
	_check(health_dropped, "client fire damaged the host kart authoritatively")
	var client_stance := int(director.call("GetPeerStanceKind", remote_id))
	var client_ammo := int(director.call("GetPeerMagazine", remote_id))
	var host_health := int(gm.call("GetPlayerHealth", local_id))

	# Now break a prop through the host's own shared pipeline and let the sparse
	# delta replicate to the client.
	for other_id in gm.call("GetRegisteredPlayerIds"):
		if int(other_id) == local_id:
			continue
		var other := gm.call("GetKart", int(other_id)) as Node3D
		if other != null:
			other.set("linear_velocity", Vector3.ZERO)
			other.global_position = Vector3(420.0, 0.5, 420.0)
	var before_break := int(director.call("GetBrokenBreakableCount"))
	var forward: Vector3 = local_kart.global_transform.basis.z.normalized()
	var prop_pos: Vector3 = local_kart.global_position + forward * 5.0
	prop_pos.y = 0.08
	director.call("SpawnWorldBreakable", 0, prop_pos, 0.0)
	await create_timer(0.3).timeout
	Input.action_press("aim_weapon")
	await create_timer(0.25).timeout
	director.call("SetLocalAimYaw", atan2(forward.x, forward.z))
	await create_timer(0.2).timeout
	Input.action_press("fire_weapon")
	await create_timer(2.0).timeout
	Input.action_release("fire_weapon")
	Input.action_release("aim_weapon")

	var prop_broke := false
	var deadline2 := Time.get_ticks_msec() + 6000
	while Time.get_ticks_msec() < deadline2:
		await process_frame
		if int(director.call("GetBrokenBreakableCount")) > before_break:
			prop_broke = true
			break
	_check(prop_broke, "server broke a registered prop through the shared pipeline")
	# With a Vancouver scene, also exercise the external city-building delta namespace.
	var city_field := _find_city_field()
	if city_field != null:
		var city_damage := int(city_field.call("DamageForTest", 0, 300, 0, 778)) # ballistic -> 150
		_check(city_damage > 0 and int(city_field.call("GetStageForIndex", 0)) >= 1,
			"server damaged original city building 0 (%d -> stage %d)" % [city_damage, int(city_field.call("GetStageForIndex", 0))])
	# Give the client time to apply the sparse delta before the peer closes.
	await create_timer(3.0).timeout
	if _failures.is_empty():
		print("NETWORK_COMBAT_HOST_PASS stance=%d ammo=%d hp=%d broken=%d city_stage=%d" % [
			client_stance, client_ammo, host_health,
			int(director.call("GetBrokenBreakableCount")),
			int(city_field.call("GetStageForIndex", 0)) if city_field != null else -1])


func _run_client(gm: Node, director: Node, bridge: Node, local_id: int, remote_id: int) -> void:
	var local_kart := gm.call("GetKart", local_id) as Node3D
	local_kart.set("linear_velocity", Vector3.ZERO)
	local_kart.set("angular_velocity", Vector3.ZERO)
	local_kart.set("freeze", true)

	await create_timer(1.5).timeout
	# Wait for the host's equip to replicate.
	var deadline := Time.get_ticks_msec() + 5000
	var initial_ammo := -1
	while Time.get_ticks_msec() < deadline:
		initial_ammo = int(director.call("GetPeerMagazine", local_id))
		if initial_ammo > 0:
			break
		await process_frame
	if initial_ammo <= 0:
		_fail("client never received the equipped weapon")
		return
	var initial_broken := int(director.call("GetBrokenBreakableCount"))
	# Reserve the next world prop index so the host's later prop break has a
	# matching replica target on this peer.
	director.call("SpawnWorldBreakable", 0, Vector3(200.0, 0.1, 200.0), 0.0)

	var remote_kart := gm.call("GetKart", remote_id) as Node3D
	var aim: Vector3 = remote_kart.global_position + Vector3.UP * 0.35 - local_kart.global_position
	var yaw := atan2(aim.x, aim.z)
	var pitch: float = clamp(asin(aim.y / max(0.001, aim.length())), -0.55, 0.65)
	director.call("SetLocalAimYaw", yaw)
	director.call("SetLocalAimAngles", yaw, pitch)

	# Drive the real client input path: CombatDirector turns these actions into
	# intent edges and throttled aim packets; the server owns the outcome.
	Input.action_press("aim_weapon")
	await create_timer(1.0).timeout
	Input.action_press("fire_weapon")
	await create_timer(1.2).timeout
	Input.action_release("fire_weapon")
	await create_timer(0.4).timeout
	Input.action_release("aim_weapon")
	await create_timer(1.2).timeout

	var final_ammo := int(director.call("GetPeerMagazine", local_id))
	var stance := -1
	var stanceDeadline := Time.get_ticks_msec() + 2000
	while Time.get_ticks_msec() < stanceDeadline:
		stance = int(director.call("GetPeerStanceKind", local_id))
		if stance >= 0:
			break
		await process_frame
	_check(final_ammo < initial_ammo, "client received authoritative ammo consumption (%d -> %d)" % [initial_ammo, final_ammo])
	_check(stance >= 0, "client received a replicated stance (%d)" % stance)

	# The host breaks a prop after the burst; its sparse delta must reach us.
	var break_seen := false
	deadline = Time.get_ticks_msec() + 15000
	while Time.get_ticks_msec() < deadline:
		await process_frame
		if int(director.call("GetBrokenBreakableCount")) > initial_broken:
			break_seen = true
			break
	_check(break_seen, "client applied the server's sparse break state")
	var city_field := _find_city_field()
	var city_stage := -1
	if city_field != null:
		var city_deadline := Time.get_ticks_msec() + 8000
		while Time.get_ticks_msec() < city_deadline:
			city_stage = int(city_field.call("GetStageForIndex", 0))
			if city_stage > 0:
				break
			await process_frame
		_check(city_stage > 0, "client applied the server's city building stage delta (%d)" % city_stage)
	if _failures.is_empty():
		print("NETWORK_COMBAT_CLIENT_PASS ammo=%d stance=%d broken=%d city_stage=%d" % [
			final_ammo, stance, int(director.call("GetBrokenBreakableCount")), city_stage])


# --- shared helpers --------------------------------------------------------

func _wait_for_player_count(gm: Node, expected: int, timeout: float) -> bool:
	var deadline := Time.get_ticks_msec() + int(timeout * 1000.0)
	while Time.get_ticks_msec() < deadline:
		if not is_instance_valid(gm):
			return false
		if int(gm.call("GetRegisteredPlayerCount")) >= expected:
			return true
		await process_frame
	return false


func _remote_peer_id(local_id: int) -> int:
	for peer_id in root.multiplayer.get_peers():
		if peer_id != local_id:
			return int(peer_id)
	return 0


func _find_city_field() -> Node:
	if not is_instance_valid(_scene):
		return null
	var track := _scene.find_child("TrackBuilder", true, false) as Node
	if track == null:
		return null
	return track.find_child("CityBlockDestruction", false, false) as Node


func _argument_value(prefix: String) -> String:
	for argument in OS.get_cmdline_args():
		if argument.begins_with(prefix):
			return argument.trim_prefix(prefix)
	for argument in OS.get_cmdline_user_args():
		if argument.begins_with(prefix):
			return argument.trim_prefix(prefix)
	return ""


func _check(condition: bool, message: String) -> void:
	if condition:
		print("PASS: %s" % message)
		return
	_failures.append(message)
	push_error("NETWORK_COMBAT_SMOKE_FAIL: %s" % message)


func _fail(message: String) -> void:
	_failures.append(message)
	push_error("NETWORK_COMBAT_SMOKE_FAIL: %s" % message)


var _finished := false

func _on_network_watchdog() -> void:
	if _finished:
		return
	_fail("two-instance network combat timed out")
	await _shutdown()


func _shutdown() -> void:
	if _finished:
		return
	_finished = true
	Input.action_release("aim_weapon")
	Input.action_release("fire_weapon")
	Input.action_release("leave_vehicle")
	Input.action_release("use_gadget")
	Input.action_release("reload_weapon")
	if root.multiplayer.has_multiplayer_peer():
		root.multiplayer.multiplayer_peer.close()
		root.multiplayer.multiplayer_peer = OfflineMultiplayerPeer.new()
	await process_frame
	await process_frame
	if is_instance_valid(_scene):
		if current_scene == _scene:
			current_scene = null
		_scene.queue_free()
	await preload("res://tests/harness/audio_drain.gd").wait_for_release(self)
	var harness := preload("res://tests/harness/HarnessProbe.cs").new()
	harness.call("ReleaseAudioManagerResources")
	var audio_manager := root.get_node_or_null("AudioManager") as Node
	if audio_manager != null:
		audio_manager.queue_free()
	harness.call("CollectManagedResources")
	harness.free()
	if _failures.is_empty():
		print("NETWORK_COMBAT_INSTANCE_PASS role=%s" % _role)
		quit(0)
	else:
		print("NETWORK_COMBAT_INSTANCE_FAIL role=%s count=%d" % [_role, _failures.size()])
		quit(1)
