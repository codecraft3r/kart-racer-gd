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
# Optional late join (-LateJoin in tools/test_network_combat_local.ps1): the host
# and first client finish their sequence, then a third "late" peer connects and
# asserts the ready-handshake snapshot (stance/ammo/driver), the sparse prop
# snapshot, and (Vancouver) the external city-building and landmark snapshots.
# Pass --network-combat-late-join=yes to host/client and --network-combat-role=late
# to the third peer.
#
# Armed Vancouver (-ArmedVancouver in tools/test_network_combat_local.ps1) runs
# the same armed player-vs-player sequence on res://downtown_vancouver.tscn. The
# client waits for TaxiMode's authoritative Active phase to enable kart controls
# before driving aim/fire intents.
#
# Street walk (-StreetWalk in tools/test_network_combat_local.ps1, or
# --network-combat-street-walk=yes) drives the client from Driving through the
# exit/braking handbrake into StreetStance, walks the on-foot driver with real
# move input, checks the host's authoritative stance/driver movement and the
# client's presentation of the server-authored pose, then exits back to Driving.
#
# The host resolves a client aim/stance/fire intent through the bridge, a Rattle
# Can damages the host kart, a host-authored prop break reaches the client, and
# the host fires a real Problem Solver projectile that the client renders as a
# pooled ghost (the host keeps using the real ProjectilePool).

const MAIN_SCENE := "res://default_3d.tscn"
const CONNECT_TIMEOUT := 20.0
const LATE_JOIN_CONNECT_TIMEOUT := 40.0
const SETTLE_DELAY := 2.0
const MATCH_READY_DELAY := 3.6
const SNAPSHOT_TIMEOUT := 12.0
const GHOST_POLL_TIMEOUT := 2.0
const STREET_ENTER_TIMEOUT_MS := 15000
const STREET_ACTOR_TIMEOUT_MS := 5000
const STREET_WALK_SECONDS := 1.6
const STREET_WALK_SETTLE_SECONDS := 0.6
const STREET_MIN_WALK := 0.6
const STREET_MAX_WALK := 8.0
const STREET_PRESENT_POSITION_TOLERANCE := 1.0
const STREET_PRESENT_YAW_TOLERANCE := 0.6
const STREET_RETURN_TIMEOUT_MS := 15000
# Turn the client's cab before the walk so the on-foot driver's world yaw differs
# from the cab's yaw; the street still runs along Z, so the walk stays clear.
const STREET_KART_YAW := PI

var _failures: Array[String] = []
var _role := ""
var _late_join := false
var _street_walk := false
var _street_late_join := false
var _port := 17100
var _scene: Node
var _peer: ENetMultiplayerPeer
# The shipped Vancouver scene loads far more geometry than the legacy test
# map, so its polls and intent windows get a bounded, longer budget.
var _heavy_scene := false


func _initialize() -> void:
	_role = _argument_value("--network-combat-role=")
	_late_join = _argument_value("--network-combat-late-join=") == "yes"
	_street_walk = _argument_value("--network-combat-street-walk=") == "yes"
	_street_late_join = _argument_value("--network-combat-street-late-join=") == "yes"
	if _street_late_join:
		_street_walk = true
		_late_join = true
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
	if _role != "host" and _role != "client" and _role != "late":
		_fail("invalid role: %s" % _role)
		return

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
	_heavy_scene = scene_path.ends_with("downtown_vancouver.tscn")
	print("NETWORK_COMBAT_SCENE %s heavy=%s" % [scene_path, "yes" if _heavy_scene else "no"])
	# Bounded run: a failed await must never leave a headless instance alive.
	var watchdog_seconds := 220.0 if _street_late_join else (160.0 if _late_join else (140.0 if _heavy_scene else (120.0 if _street_walk else 80.0)))
	create_timer(watchdog_seconds).timeout.connect(_on_network_watchdog)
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
	var expected_players := 3 if _role == "late" else 2
	var connect_timeout := LATE_JOIN_CONNECT_TIMEOUT if _role == "late" else CONNECT_TIMEOUT
	if not await _wait_for_player_count(gm, expected_players, connect_timeout):
		_fail("timed out waiting for %d karts (role=%s)" % [expected_players, _role])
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

	if _street_late_join:
		if _role == "late":
			await _run_street_late_client(gm, director, local_id)
		elif _role == "host":
			await _run_street_late_join_host(gm, director, local_id, remote_id)
		else:
			await _run_street_late_join_client(gm, director, local_id)
		await _shutdown()
		return

	if _role == "late":
		await _run_late_client(gm, director, local_id)
		await _shutdown()
		return

	if _street_walk:
		if _role == "host":
			await _run_street_walk_host(gm, director, local_id, remote_id)
		else:
			await _run_street_walk_client(gm, director, local_id)
		await _shutdown()
		return

	if _argument_value("--network-combat-city-only=") == "yes":
		await _run_city_only(gm, director, local_id, remote_id)
		if _late_join:
			await _run_late_join_tail(gm)
		await _shutdown()
		return

	if _role == "host":
		await _run_host(gm, director, bridge, local_id, remote_id)
	else:
		await _run_client(gm, director, bridge, local_id, remote_id)
	if _late_join:
		await _run_late_join_tail(gm)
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
	var landmark_field := _find_landmark_field()
	if landmark_field == null:
		_fail("city-only mode needs a scene with LandmarkDestruction")
		return
	if _role == "host":
		await create_timer(1.5).timeout
		var dealt := int(city_field.call("DamageForTest", 0, 300, 0, 779))
		var host_stage := int(city_field.call("GetStageForIndex", 0))
		_check(dealt > 0 and host_stage >= 1, "server city stage changed through shared damage path (%d -> stage %d)" % [dealt, host_stage])
		# Landmark 0 goes through the same shared receiver pipeline, but on the
		# separate namespace-2 stream. 300 ballistic is 150 applied (concrete and
		# steel both cap at 0.5), so the expected stage follows from the HP table.
		var landmark_max := int(landmark_field.call("GetMaxHealthForIndex", 0))
		var landmark_dealt := int(landmark_field.call("DamageForTest", 0, 300, 0, 880))
		var host_landmark_stage := int(landmark_field.call("GetStageForIndex", 0))
		var expected_landmark_stage := _expected_structure_stage(landmark_max, landmark_dealt)
		_check(landmark_dealt == 150 and host_landmark_stage == expected_landmark_stage and host_landmark_stage >= 1,
			"server landmark stage changed through shared damage path (%d hp, dealt %d -> stage %d, expected %d)" % [
				landmark_max, landmark_dealt, host_landmark_stage, expected_landmark_stage])
		if _late_join:
			# Give the late peer a weapon/ammo state for both existing peers and a
			# broken-prop snapshot entry.
			if not bool(gm.call("EquipWeapon", local_id, "rattle_mg", 1)):
				_fail("host could not equip itself for the late-join prop break")
			if not bool(gm.call("EquipWeapon", remote_id, "rattle_mg", 1)):
				_fail("host could not equip the first client for the late-join snapshot")
			await create_timer(0.5).timeout
			await _break_registered_prop(gm, director, local_id)
		# Keep the host alive while the heavier Vancouver client finishes loading and
		# applies the delta (the legacy scene loads much faster). A late-join run
		# keeps it alive for the third peer instead.
		if not _late_join:
			await create_timer(25.0).timeout
		if _failures.is_empty():
			print("NETWORK_COMBAT_CITY_HOST_PASS city_stage=%d landmark_stage=%d" % [host_stage, host_landmark_stage])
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
		var client_landmark_max := int(landmark_field.call("GetMaxHealthForIndex", 0))
		var client_expected_landmark_stage := _expected_structure_stage(client_landmark_max, 150)
		var client_landmark_stage := -1
		var landmark_deadline := Time.get_ticks_msec() + 12000
		while Time.get_ticks_msec() < landmark_deadline:
			if not is_instance_valid(_scene) or not is_instance_valid(landmark_field):
				break
			client_landmark_stage = int(landmark_field.call("GetStageForIndex", 0))
			if client_landmark_stage > 0:
				break
			await process_frame
		_check(client_landmark_stage == client_expected_landmark_stage,
			"client applied landmark 0 stage %d from sparse delta (expected %d)" % [
				client_landmark_stage, client_expected_landmark_stage])
		if _failures.is_empty():
			print("NETWORK_COMBAT_CITY_CLIENT_PASS city_stage=%d landmark_stage=%d" % [client_stage, client_landmark_stage])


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
	var intent_timeout_ms := 18000 if _heavy_scene else 9000
	var deadline := Time.get_ticks_msec() + intent_timeout_ms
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
	await _break_registered_prop(gm, director, local_id)
	# After the Rattle Can check, fire a real Problem Solver projectile on the
	# server. The client must render a pooled ghost from the shot event; the host
	# keeps simulating the real ProjectilePool and never builds ghost state.
	var host_vfx := _find_combat_vfx(director)
	if not bool(gm.call("EquipWeapon", local_id, "problem_rpg", 1)):
		_fail("host could not equip the Problem Solver")
	else:
		await create_timer(0.6).timeout
		var shot_forward: Vector3 = local_kart.global_transform.basis.z.normalized()
		director.call("SetLocalAimAngles", atan2(shot_forward.x, shot_forward.z), 0.6)
		var shots_before := int(director.call("GetShotCount"))
		var fired := bool(director.call("TryFireDirect", local_kart))
		_check(fired, "server fired a Problem Solver projectile through the authoritative pipeline")
		await create_timer(0.8).timeout
		_check(int(director.call("GetShotCount")) > shots_before,
			"server shot counter advanced for the projectile")
		host_vfx = _find_combat_vfx(director)
		if host_vfx != null:
			_check(not bool(host_vfx.ProjectilePoolBuilt),
				"host server did not build a ghost projectile pool")
			_check(int(host_vfx.ActiveProjectileCount) == 0,
				"host server has no ghost projectiles (real ProjectilePool only)")
		else:
			_fail("host has no CombatVfx to check for ghost projectiles")
	# Deploy a host Oil Slick and verify the fixed gadget event creates one client
	# visual replica (server keeps the only damaging hazard).
	if not bool(gm.call("EquipWeapon", local_id, "oil_slick", 1)):
		_fail("host could not equip Oil Slick")
	else:
		await create_timer(0.35).timeout
		Input.action_press("use_gadget")
		await create_timer(0.18).timeout
		Input.action_release("use_gadget")
		await create_timer(0.25).timeout
		_check(int(director.call("GetActiveOilHazardCount")) > 0,
			"host deployed the authoritative Oil Slick hazard")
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
	# A network client only submits aim/fire intents while its local kart has
	# controls enabled. TaxiMode unlocks those when the authoritative match phase
	# becomes Active, so wait for that handshake instead of assuming a fixed delay.
	if not await _wait_for_local_controls(gm, local_id, 15000 if _heavy_scene else 8000):
		_fail("client local kart never enabled controls (taxi phase=%d stance=%d)" % [
			_taxi_phase(), int(director.call("GetPeerStanceKind", local_id))])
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

	# The host fires a Problem Solver projectile right after the prop break. The
	# authoritative shot event must reach this client and build the pooled ghost.
	var ghost_pool_built := false
	var ghost_seen := false
	var ghost_timeout := 8.0 if _heavy_scene else GHOST_POLL_TIMEOUT
	var ghost_deadline := Time.get_ticks_msec() + int(ghost_timeout * 1000.0)
	while Time.get_ticks_msec() < ghost_deadline:
		if not is_instance_valid(_scene) or not is_instance_valid(director):
			break
		var vfx := _find_combat_vfx(director)
		if vfx != null:
			ghost_pool_built = ghost_pool_built or bool(vfx.ProjectilePoolBuilt)
			if int(vfx.ActiveProjectileCount) > 0:
				ghost_seen = true
				break
		await process_frame
	_check(ghost_pool_built, "client built the pooled ghost projectile batch")
	_check(ghost_seen, "client rendered a pooled ghost projectile from the server shot event")

	# The host's replicated Oil Slick deployable must produce exactly one visual replica.
	var oil_replica_seen := false
	var oil_deadline := Time.get_ticks_msec() + 8000
	while Time.get_ticks_msec() < oil_deadline:
		if not is_instance_valid(_scene) or not is_instance_valid(director):
			break
		if int(director.call("GetActiveOilReplicaCount")) > 0:
			oil_replica_seen = true
			break
		await process_frame
	_check(oil_replica_seen, "client rendered a visual-only Oil Slick replica from the gadget event")
	_check(int(director.call("GetActiveOilHazardCount")) == 0,
		"client owns no authoritative Oil Slick hazard")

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


# --- street walk mode ------------------------------------------------------

func _park_karts(karts: Array) -> void:
	for entry in karts:
		var kart := entry as Node3D
		if kart == null:
			continue
		kart.set("freeze", true)
		kart.set("linear_velocity", Vector3.ZERO)
		kart.set("angular_velocity", Vector3.ZERO)


func _run_street_walk_host(gm: Node, director: Node, local_id: int, remote_id: int) -> void:
	var local_kart := gm.call("GetKart", local_id) as Node3D
	var remote_kart := gm.call("GetKart", remote_id) as Node3D
	if local_kart == null or remote_kart == null:
		_fail("street walk host is missing a kart")
		return
	_park_karts([local_kart, remote_kart])
	# The client's cab is server-owned: rotate it here and let the snapshot carry
	# the yaw to the client before it exits.
	remote_kart.global_rotation = Vector3(0.0, STREET_KART_YAW, 0.0)

	# The client presses exit; the host's peer stance owns the transition and
	# the on-foot actor simulation for that peer.
	var braking_seen := false
	var stance := -1
	var deadline := Time.get_ticks_msec() + STREET_ENTER_TIMEOUT_MS
	while Time.get_ticks_msec() < deadline:
		if not is_instance_valid(_scene) or not is_instance_valid(director):
			break
		stance = int(director.call("GetPeerStanceKind", remote_id))
		if stance == 2:
			braking_seen = true
		if stance == 3:
			break
		await process_frame
	_check(stance == 3, "host saw the client peer enter Street Stance (%d, braking=%s)" % [stance, "yes" if braking_seen else "no"])
	if stance != 3:
		return

	var actor_deadline := Time.get_ticks_msec() + STREET_ACTOR_TIMEOUT_MS
	while Time.get_ticks_msec() < actor_deadline:
		if bool(director.call("HasPeerDriverActor", remote_id)):
			break
		await process_frame
	if not bool(director.call("HasPeerDriverActor", remote_id)):
		_fail("host never activated the client peer's on-foot driver")
		return

	var bridge := director.get("NetworkBridge") as Node
	var sequence_before := int(bridge.call("GetPeerDriverSequence", remote_id)) if bridge != null else -1
	var start: Vector3 = director.call("GetPeerDriverPosition", remote_id)
	var walked := 0.0
	var last: Vector3 = start
	var farthest: Vector3 = start
	var farthest_yaw := float(director.call("GetPeerDriverYaw", remote_id))
	var previous: Vector3 = start
	var last_change_ms := Time.get_ticks_msec()
	var walk_deadline := Time.get_ticks_msec() + 12000
	while Time.get_ticks_msec() < walk_deadline:
		if not is_instance_valid(_scene) or not is_instance_valid(director):
			break
		last = director.call("GetPeerDriverPosition", remote_id)
		if _planar_distance(previous, last) > 0.02:
			previous = last
			last_change_ms = Time.get_ticks_msec()
		var travelled := _planar_distance(start, last)
		if travelled > walked:
			walked = travelled
			farthest = last
			farthest_yaw = float(director.call("GetPeerDriverYaw", remote_id))
		# Let the actor settle after the client releases move input so the final
		# yaw is the walked heading instead of a mid-turn sample.
		if walked >= STREET_MIN_WALK and Time.get_ticks_msec() - last_change_ms > 500:
			break
		await process_frame
	_check(walked >= STREET_MIN_WALK and walked <= STREET_MAX_WALK,
		"host's authoritative on-foot driver moved %0.2f m with move input" % walked)

	var sequence_after := int(bridge.call("GetPeerDriverSequence", remote_id)) if bridge != null else -1
	_check(bridge != null and sequence_after - sequence_before >= 5,
		"host sent DriverMove events to the client (%d -> %d)" % [sequence_before, sequence_after])

	var travel := farthest - start
	travel.y = 0.0
	var yaw := farthest_yaw
	if travel.length() > 0.2:
		var travel_yaw := atan2(travel.x, travel.z)
		_check(_angle_difference(travel_yaw, yaw) <= STREET_PRESENT_YAW_TOLERANCE + 0.4,
			"host driver yaw %0.2f matches travel %0.2f" % [yaw, travel_yaw])

	# The client presses exit again; the host's stance returns the driver to the cab.
	var returned := false
	deadline = Time.get_ticks_msec() + STREET_RETURN_TIMEOUT_MS
	while Time.get_ticks_msec() < deadline:
		if not is_instance_valid(_scene) or not is_instance_valid(director):
			break
		if int(director.call("GetPeerStanceKind", remote_id)) == 0 \
				and not bool(director.call("HasPeerDriverActor", remote_id)):
			returned = true
			break
		await process_frame
	_check(returned, "host saw the client peer return to Driving and stow the driver")
	# Keep the session up briefly so the final reliable stance event reaches the
	# client before the host closes its peer.
	await create_timer(2.0).timeout
	if _failures.is_empty():
		print("NETWORK_COMBAT_STREET_HOST_PASS stance=%d walked=%0.2f moves=%d yaw=%0.2f" % [
			stance, walked, sequence_after - sequence_before, farthest_yaw])


func _run_street_walk_client(gm: Node, director: Node, local_id: int) -> void:
	var local_kart := gm.call("GetKart", local_id) as Node3D
	if local_kart == null:
		_fail("street walk client is missing its kart")
		return
	_park_karts([local_kart])
	# The host turns this cab before the walk; wait for the snapshot yaw so the
	# on-foot driver's world yaw is meaningfully different from the cab's.
	var yaw_deadline := Time.get_ticks_msec() + 8000
	var cab_yaw := local_kart.global_rotation.y
	while Time.get_ticks_msec() < yaw_deadline:
		cab_yaw = local_kart.global_rotation.y
		if _angle_difference(cab_yaw, STREET_KART_YAW) < 0.2:
			break
		await process_frame
	if _angle_difference(cab_yaw, STREET_KART_YAW) >= 0.2:
		_fail("client cab never received the host yaw (%0.2f)" % cab_yaw)
		return

	if not await _wait_for_local_controls(gm, local_id, 15000):
		_fail("street walk client never enabled controls (taxi phase=%d)" % _taxi_phase())
		return

	# Exit is held through the braking handbrake. The host's peer stance runs the
	# real BrakingToExit -> StreetStance transition and replicates it back.
	Input.action_press("leave_vehicle")
	var braking_seen := false
	var stance := -1
	var deadline := Time.get_ticks_msec() + STREET_ENTER_TIMEOUT_MS
	while Time.get_ticks_msec() < deadline:
		if not is_instance_valid(_scene) or not is_instance_valid(director):
			break
		stance = int(director.call("GetPeerStanceKind", local_id))
		if stance == 2:
			braking_seen = true
		if stance == 3:
			break
		await process_frame
	Input.action_release("leave_vehicle")
	_check(stance == 3, "client presented Street Stance from the server (%d, braking=%s)" % [stance, "yes" if braking_seen else "no"])
	if stance != 3:
		return

	var actor_deadline := Time.get_ticks_msec() + STREET_ACTOR_TIMEOUT_MS
	while Time.get_ticks_msec() < actor_deadline:
		if bool(director.call("HasActiveDriverActor")):
			break
		await process_frame
	if not bool(director.call("HasActiveDriverActor")):
		_fail("client never presented the on-foot driver")
		return

	var start: Vector3 = director.call("GetActiveDriverPosition")
	Input.action_press("move_forward")
	await create_timer(STREET_WALK_SECONDS).timeout
	Input.action_release("move_forward")
	await create_timer(STREET_WALK_SETTLE_SECONDS).timeout
	var finish: Vector3 = director.call("GetActiveDriverPosition")
	var moved := _planar_distance(start, finish)
	_check(moved >= STREET_MIN_WALK and moved <= STREET_MAX_WALK,
		"client presented on-foot driver moved %0.2f m from server DriverMove" % moved)

	# The presented pose must track the latest server-authored target (10 Hz
	# unreliable DriverMove, smoothed by the client).
	var has_target := bool(director.call("HasPeerDriverTarget", local_id))
	var target: Vector3 = director.call("GetPeerDriverTarget", local_id)
	var target_yaw: float = director.call("GetPeerDriverTargetYaw", local_id)
	var present_yaw := float(director.call("GetActiveDriverYaw"))
	var position_error := _planar_distance(finish, target)
	_check(has_target, "client received a server-authored driver target")
	if has_target:
		_check(position_error <= STREET_PRESENT_POSITION_TOLERANCE,
			"client driver position %0.2f m from target (tolerance %0.2f)" % [position_error, STREET_PRESENT_POSITION_TOLERANCE])
		_check(_angle_difference(present_yaw, target_yaw) <= STREET_PRESENT_YAW_TOLERANCE,
			"client driver yaw %0.2f tracks target %0.2f" % [present_yaw, target_yaw])
	var move_sequence := int(director.call("GetPeerDriverMoveSequence", local_id))
	_check(move_sequence >= 0, "client applied DriverMove events (sequence=%d)" % move_sequence)

	# Exit again: ReturnDash hops the driver back and the stance returns to Driving.
	Input.action_press("leave_vehicle")
	await create_timer(0.3).timeout
	Input.action_release("leave_vehicle")
	var returned := false
	var seen_stances: Array[int] = []
	var return_stance := -1
	var return_actor := true
	deadline = Time.get_ticks_msec() + STREET_RETURN_TIMEOUT_MS
	while Time.get_ticks_msec() < deadline:
		if not is_instance_valid(_scene) or not is_instance_valid(director):
			break
		return_stance = int(director.call("GetPeerStanceKind", local_id))
		return_actor = bool(director.call("HasActiveDriverActor"))
		if seen_stances.is_empty() or seen_stances[-1] != return_stance:
			seen_stances.append(return_stance)
		if return_stance == 0 and not return_actor:
			returned = true
			break
		await process_frame
	_check(returned, "client returned to Driving and released the on-foot driver (stance=%d actor=%s seen=%s)" % [
		return_stance, "active" if return_actor else "stowed", str(seen_stances)])
	# Hold the session open so the host can finish its own return/DriverMove checks
	# before this peer tears the connection down.
	if returned:
		var hold_deadline := Time.get_ticks_msec() + 10000
		while Time.get_ticks_msec() < hold_deadline:
			var peer := root.multiplayer.multiplayer_peer
			if peer == null or peer is OfflineMultiplayerPeer or peer.get_connection_status() != MultiplayerPeer.CONNECTION_CONNECTED:
				break
			await process_frame
	if _failures.is_empty():
		print("NETWORK_COMBAT_STREET_CLIENT_PASS moved=%0.2f position_error=%0.2f moves=%d stance=%d" % [
			moved, position_error, move_sequence, stance])


func _planar_distance(from: Vector3, to: Vector3) -> float:
	return Vector2(to.x - from.x, to.z - from.z).length()


func _angle_difference(a: float, b: float) -> float:
	return absf(wrapf(a - b, -PI, PI))


# --- late-join mode --------------------------------------------------------

func _break_registered_prop(gm: Node, director: Node, local_id: int) -> void:
	if not is_instance_valid(gm) or not is_instance_valid(director):
		return
	var local_kart := gm.call("GetKart", local_id) as Node3D
	if local_kart == null:
		_fail("host has no local kart to break a prop with")
		return
	if not bool(gm.call("HasPlayerWeapon", local_id)):
		if not bool(gm.call("EquipWeapon", local_id, "rattle_mg", 1)):
			_fail("host could not equip a weapon to break a prop")
			return
		await create_timer(0.5).timeout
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
	var deadline := Time.get_ticks_msec() + 6000
	while Time.get_ticks_msec() < deadline:
		if not is_instance_valid(_scene) or not is_instance_valid(director):
			break
		await process_frame
		if int(director.call("GetBrokenBreakableCount")) > before_break:
			prop_broke = true
			break
	_check(prop_broke, "server broke a registered prop through the shared pipeline")


func _run_street_late_join_host(gm: Node, director: Node, local_id: int, remote_id: int) -> void:
	var local_kart := gm.call("GetKart", local_id) as Node3D
	var remote_kart := gm.call("GetKart", remote_id) as Node3D
	if local_kart == null or remote_kart == null:
		_fail("street late-join host is missing a kart")
		return
	_park_karts([local_kart, remote_kart])
	remote_kart.global_rotation = Vector3(0.0, STREET_KART_YAW, 0.0)

	var braking_seen := false
	var stance := -1
	var deadline := Time.get_ticks_msec() + STREET_ENTER_TIMEOUT_MS
	while Time.get_ticks_msec() < deadline:
		if not is_instance_valid(_scene) or not is_instance_valid(director):
			break
		stance = int(director.call("GetPeerStanceKind", remote_id))
		if stance == 2:
			braking_seen = true
		if stance == 3:
			break
		await process_frame
	_check(stance == 3, "host saw the first client enter Street Stance for late-join (%d, braking=%s)" % [stance, "yes" if braking_seen else "no"])
	if stance != 3:
		return

	var actor_deadline := Time.get_ticks_msec() + STREET_ACTOR_TIMEOUT_MS
	while Time.get_ticks_msec() < actor_deadline:
		if bool(director.call("HasPeerDriverActor", remote_id)):
			break
		await process_frame
	if not bool(director.call("HasPeerDriverActor", remote_id)):
		_fail("host never activated the first client's on-foot driver for late-join")
		return

	var bridge := director.get("NetworkBridge") as Node
	var sequence_before := int(bridge.call("GetPeerDriverSequence", remote_id)) if bridge != null else -1
	var start: Vector3 = director.call("GetPeerDriverPosition", remote_id)
	var walked := 0.0
	var last_change_ms := Time.get_ticks_msec()
	var previous: Vector3 = start
	var walk_deadline := Time.get_ticks_msec() + 12000
	while Time.get_ticks_msec() < walk_deadline:
		if not is_instance_valid(_scene) or not is_instance_valid(director):
			break
		var last: Vector3 = director.call("GetPeerDriverPosition", remote_id)
		if _planar_distance(previous, last) > 0.02:
			previous = last
			last_change_ms = Time.get_ticks_msec()
		walked = maxf(walked, _planar_distance(start, last))
		if walked >= STREET_MIN_WALK and Time.get_ticks_msec() - last_change_ms > 500:
			break
		await process_frame
	_check(walked >= STREET_MIN_WALK and walked <= STREET_MAX_WALK,
		"host's authoritative on-foot driver moved before late join %0.2f m" % walked)
	var sequence_after := int(bridge.call("GetPeerDriverSequence", remote_id)) if bridge != null else -1
	_check(bridge != null and sequence_after - sequence_before >= 5,
		"host sent DriverMove events before late join (%d -> %d)" % [sequence_before, sequence_after])
	_check(int(director.call("GetPeerStanceKind", remote_id)) == 3,
		"first client remains in StreetStance while late peer joins")

	var joined := await _wait_for_player_count(gm, 3, 90.0)
	_check(joined, "host saw the late street peer join")
	if joined:
		var left := await _wait_for_player_count_below(gm, 3, 90.0)
		_check(left, "late street peer finished and left")
		await create_timer(1.0).timeout
	_check(int(director.call("GetPeerStanceKind", remote_id)) == 3,
		"first client stayed in StreetStance until late join completed")
	if _failures.is_empty():
		print("NETWORK_COMBAT_LATE_JOIN_HOST_PASS peers=%d" % int(gm.call("GetRegisteredPlayerCount")))
		print("NETWORK_COMBAT_STREET_LATE_HOST_PASS walked=%0.2f moves=%d stance=%d" % [
			walked, sequence_after - sequence_before, int(director.call("GetPeerStanceKind", remote_id))])


func _run_street_late_join_client(gm: Node, director: Node, local_id: int) -> void:
	var local_kart := gm.call("GetKart", local_id) as Node3D
	if local_kart == null:
		_fail("street late-join client is missing its kart")
		return
	_park_karts([local_kart])
	var yaw_deadline := Time.get_ticks_msec() + 8000
	var cab_yaw := local_kart.global_rotation.y
	while Time.get_ticks_msec() < yaw_deadline:
		cab_yaw = local_kart.global_rotation.y
		if _angle_difference(cab_yaw, STREET_KART_YAW) < 0.2:
			break
		await process_frame
	if _angle_difference(cab_yaw, STREET_KART_YAW) >= 0.2:
		_fail("street late-join client cab never received host yaw (%0.2f)" % cab_yaw)
		return
	if not await _wait_for_local_controls(gm, local_id, 15000):
		_fail("street late-join client never enabled controls (taxi phase=%d)" % _taxi_phase())
		return

	Input.action_press("leave_vehicle")
	var braking_seen := false
	var stance := -1
	var deadline := Time.get_ticks_msec() + STREET_ENTER_TIMEOUT_MS
	while Time.get_ticks_msec() < deadline:
		if not is_instance_valid(_scene) or not is_instance_valid(director):
			break
		stance = int(director.call("GetPeerStanceKind", local_id))
		if stance == 2:
			braking_seen = true
		if stance == 3:
			break
		await process_frame
	Input.action_release("leave_vehicle")
	_check(stance == 3, "first client entered Street Stance for late-join (%d, braking=%s)" % [stance, "yes" if braking_seen else "no"])
	if stance != 3:
		return

	var actor_deadline := Time.get_ticks_msec() + STREET_ACTOR_TIMEOUT_MS
	while Time.get_ticks_msec() < actor_deadline:
		if bool(director.call("HasActiveDriverActor")):
			break
		await process_frame
	if not bool(director.call("HasActiveDriverActor")):
		_fail("street late-join client never presented the on-foot driver")
		return

	var start: Vector3 = director.call("GetActiveDriverPosition")
	Input.action_press("move_forward")
	await create_timer(STREET_WALK_SECONDS).timeout
	Input.action_release("move_forward")
	await create_timer(STREET_WALK_SETTLE_SECONDS).timeout
	var finish: Vector3 = director.call("GetActiveDriverPosition")
	var moved := _planar_distance(start, finish)
	_check(moved >= STREET_MIN_WALK and moved <= STREET_MAX_WALK,
		"first client walked on foot before late join %0.2f m" % moved)
	var move_sequence := int(director.call("GetPeerDriverMoveSequence", local_id))
	_check(move_sequence >= 0, "first client received DriverMove updates before late join (sequence=%d)" % move_sequence)
	_check(int(director.call("GetPeerStanceKind", local_id)) == 3,
		"first client is still in StreetStance when signaling late join")

	print("NETWORK_COMBAT_LATE_JOIN_READY")
	var marker_path := _argument_value("--network-combat-late-join-marker=")
	if marker_path != "":
		var marker := FileAccess.open(marker_path, FileAccess.WRITE)
		if marker != null:
			marker.store_string("ready")
			marker.close()
	var hold_deadline := Time.get_ticks_msec() + 120000
	while Time.get_ticks_msec() < hold_deadline:
		if not is_instance_valid(_scene):
			break
		var peer := root.multiplayer.multiplayer_peer
		if peer == null or peer is OfflineMultiplayerPeer or peer.get_connection_status() != MultiplayerPeer.CONNECTION_CONNECTED:
			break
		await process_frame
	var final_stance := int(director.call("GetPeerStanceKind", local_id)) if is_instance_valid(director) else -1
	if final_stance != 3:
		print("NETWORK_COMBAT_STREET_LATE_CLIENT_NOTE stance_after_hold=%d (disconnect/teardown)" % final_stance)
	if _failures.is_empty():
		print("NETWORK_COMBAT_STREET_LATE_CLIENT_PASS moved=%0.2f moves=%d stance=%d" % [moved, move_sequence, 3])


func _run_street_late_client(gm: Node, director: Node, local_id: int) -> void:
	var host_id := 1
	var first_client_id := 0
	for peer_id in root.multiplayer.get_peers():
		if int(peer_id) != host_id and int(peer_id) != local_id:
			first_client_id = int(peer_id)
	_check(int(gm.call("GetRegisteredPlayerCount")) >= 3, "late street peer spawned with existing players")
	_check(first_client_id > 0, "late street peer identified the first client")
	if first_client_id <= 0:
		return

	var stance := -1
	var has_actor := false
	var has_target := false
	var target := Vector3.ZERO
	var target_yaw := 0.0
	var driver_health := -1
	var deadline := Time.get_ticks_msec() + int(SNAPSHOT_TIMEOUT * 1000.0)
	while Time.get_ticks_msec() < deadline:
		if not is_instance_valid(_scene) or not is_instance_valid(director):
			break
		stance = int(director.call("GetPeerStanceKind", first_client_id))
		has_actor = bool(director.call("HasPeerDriverActor", first_client_id))
		has_target = bool(director.call("HasPeerDriverTarget", first_client_id))
		if has_target:
			target = director.call("GetPeerDriverTarget", first_client_id)
			target_yaw = float(director.call("GetPeerDriverTargetYaw", first_client_id))
		driver_health = int(director.call("GetPeerDriverHealth", first_client_id))
		if stance == 3 and has_actor and has_target and driver_health > 0:
			break
		await process_frame
	_check(stance == 3, "late peer received StreetStance for the on-foot client from snapshot (%d)" % stance)
	_check(has_actor, "late peer activated the on-foot client's driver actor from snapshot")
	_check(has_target, "late peer received the on-foot client's driver target from snapshot")
	_check(driver_health > 0, "late peer received on-foot driver health from snapshot (%d)" % driver_health)

	var actor_pos: Vector3 = director.call("GetPeerDriverPosition", first_client_id)
	var actor_yaw := float(director.call("GetPeerDriverYaw", first_client_id))
	var position_error := _planar_distance(actor_pos, target)
	_check(position_error <= STREET_PRESENT_POSITION_TOLERANCE,
		"late peer on-foot actor position %0.2f m from snapshot target (tolerance %0.2f)" % [position_error, STREET_PRESENT_POSITION_TOLERANCE])
	_check(_angle_difference(actor_yaw, target_yaw) <= STREET_PRESENT_YAW_TOLERANCE,
		"late peer on-foot actor yaw %0.2f tracks snapshot target %0.2f" % [actor_yaw, target_yaw])

	var move_sequence_before := int(director.call("GetPeerDriverMoveSequence", first_client_id))
	var saw_move_update := move_sequence_before >= 0
	var move_deadline := Time.get_ticks_msec() + 5000
	while Time.get_ticks_msec() < move_deadline:
		if not is_instance_valid(_scene) or not is_instance_valid(director):
			break
		var seq := int(director.call("GetPeerDriverMoveSequence", first_client_id))
		if seq > move_sequence_before:
			saw_move_update = true
			move_sequence_before = seq
			break
		await process_frame
	_check(saw_move_update or has_target,
		"late peer received DriverMove update or current target for on-foot client (sequence=%d has_target=%s)" % [move_sequence_before, "yes" if has_target else "no"])
	# Prefer evidence of actual streaming DriverMove when possible.
	_check(move_sequence_before >= 0 or saw_move_update,
		"late peer observed DriverMove stream for on-foot client (sequence=%d)" % move_sequence_before)

	await create_timer(0.6).timeout
	if is_instance_valid(director):
		var settled_pos: Vector3 = director.call("GetPeerDriverPosition", first_client_id)
		var settled_target: Vector3 = director.call("GetPeerDriverTarget", first_client_id)
		var settled_error := _planar_distance(settled_pos, settled_target)
		_check(settled_error <= STREET_PRESENT_POSITION_TOLERANCE,
			"late peer on-foot actor settled within %0.2f m of target" % settled_error)

	if _failures.is_empty():
		print("NETWORK_COMBAT_STREET_LATE_JOIN_LATE_PASS stance=%d health=%d moves=%d pos_err=%0.2f" % [
			stance, driver_health, move_sequence_before, position_error])


func _run_late_join_tail(gm: Node) -> void:
	if _role == "host":
		await _host_wait_for_late_join(gm)
	elif _role == "client":
		await _client_hold_for_late_join()


func _host_wait_for_late_join(gm: Node) -> void:
	var joined := await _wait_for_player_count(gm, 3, 90.0)
	_check(joined, "host saw the late peer join")
	if not joined:
		return
	var left := await _wait_for_player_count_below(gm, 3, 90.0)
	_check(left, "late peer finished and left")
	await create_timer(1.0).timeout
	if _failures.is_empty():
		print("NETWORK_COMBAT_LATE_JOIN_HOST_PASS peers=%d" % int(gm.call("GetRegisteredPlayerCount")))


func _client_hold_for_late_join() -> void:
	print("NETWORK_COMBAT_LATE_JOIN_READY")
	# The runner watches this file instead of the live log to start the third peer.
	var marker_path := _argument_value("--network-combat-late-join-marker=")
	if marker_path != "":
		var marker := FileAccess.open(marker_path, FileAccess.WRITE)
		if marker != null:
			marker.store_string("ready")
			marker.close()
	# Stay connected so the first client's replicated combat state is part of the
	# late snapshot, then leave when the host tears the session down.
	var deadline := Time.get_ticks_msec() + 120000
	while Time.get_ticks_msec() < deadline:
		if not is_instance_valid(_scene):
			break
		var peer := root.multiplayer.multiplayer_peer
		if peer == null or peer is OfflineMultiplayerPeer or peer.get_connection_status() != MultiplayerPeer.CONNECTION_CONNECTED:
			break
		await process_frame


func _run_late_client(gm: Node, director: Node, local_id: int) -> void:
	var host_id := 1
	var first_client_id := 0
	for peer_id in root.multiplayer.get_peers():
		if int(peer_id) != host_id and int(peer_id) != local_id:
			first_client_id = int(peer_id)
	_check(int(gm.call("GetRegisteredPlayerCount")) >= 3, "late peer spawned with the existing players")
	_check(gm.call("GetKart", host_id) != null, "late peer has the host kart")
	if first_client_id > 0:
		_check(gm.call("GetKart", first_client_id) != null, "late peer has the first client kart")

	# Ready-handshake snapshot: stance/ammo/driver events for every existing peer.
	var stance_host := -1
	var stance_client := -1
	var ammo_host := -1
	var ammo_client := -1
	var deadline := Time.get_ticks_msec() + int(SNAPSHOT_TIMEOUT * 1000.0)
	while Time.get_ticks_msec() < deadline:
		if not is_instance_valid(_scene) or not is_instance_valid(director):
			break
		stance_host = int(director.call("GetPeerStanceKind", host_id))
		ammo_host = int(director.call("GetPeerMagazine", host_id))
		if first_client_id > 0:
			stance_client = int(director.call("GetPeerStanceKind", first_client_id))
			ammo_client = int(director.call("GetPeerMagazine", first_client_id))
		if stance_host >= 0 and ammo_host >= 0 and (first_client_id <= 0 or (stance_client >= 0 and ammo_client >= 0)):
			break
		await process_frame
	_check(stance_host >= 0, "late peer applied the host stance from the snapshot (%d)" % stance_host)
	_check(ammo_host >= 0, "late peer applied the host ammo from the snapshot (%d)" % ammo_host)
	_check(bool(director.call("HasPeerCombat", host_id)), "late peer has host driver combat state")
	var host_driver_health := int(director.call("GetPeerDriverHealth", host_id))
	if stance_host >= 2:
		_check(host_driver_health > 0, "late peer applied the active host driver state (hp=%d)" % host_driver_health)
	if first_client_id > 0:
		_check(stance_client >= 0, "late peer applied the first client stance from the snapshot (%d)" % stance_client)
		_check(ammo_client >= 0, "late peer applied the first client ammo from the snapshot (%d)" % ammo_client)
		_check(bool(director.call("HasPeerCombat", first_client_id)), "late peer has first client driver combat state")

	# Sparse prop snapshot. Wait for the deterministic street props, then reserve
	# the extra index the host used for its spawned prop.
	var broken_before := int(director.call("GetBrokenBreakableCount"))
	var last_count := -1
	var stable_deadline := Time.get_ticks_msec() + 8000
	while Time.get_ticks_msec() < stable_deadline:
		if not is_instance_valid(_scene):
			break
		var count := int(director.call("GetBreakableCount"))
		if count > 0 and count == last_count:
			break
		last_count = count
		await create_timer(0.5).timeout
	var replica_seen := false
	for attempt in range(4):
		if not is_instance_valid(_scene):
			break
		director.call("SpawnWorldBreakable", 0, Vector3(500.0 + attempt * 6.0, 0.1, 500.0), 0.0)
		var poll_deadline := Time.get_ticks_msec() + 1500
		while Time.get_ticks_msec() < poll_deadline:
			if not is_instance_valid(_scene):
				break
			if int(director.call("GetBrokenBreakableCount")) > broken_before:
				replica_seen = true
				break
			await process_frame
		if replica_seen:
			break
	_check(replica_seen, "late peer applied the host's broken prop from BreakSnapshotRpc (%d -> %d)" % [
		broken_before, int(director.call("GetBrokenBreakableCount"))])

	var city_field := _find_city_field()
	var city_stage := -1
	if city_field != null:
		var city_deadline := Time.get_ticks_msec() + 12000
		while Time.get_ticks_msec() < city_deadline:
			if not is_instance_valid(_scene) or not is_instance_valid(city_field):
				break
			city_stage = int(city_field.call("GetStageForIndex", 0))
			if city_stage > 0:
				break
			await process_frame
		_check(city_stage == 1, "late peer applied city building 0 stage 1 from the external snapshot (%d)" % city_stage)

	# Landmark snapshot uses the same external stream under namespace 2.
	var landmark_field := _find_landmark_field()
	var landmark_stage := -1
	if landmark_field != null:
		var landmark_max := int(landmark_field.call("GetMaxHealthForIndex", 0))
		var expected_landmark_stage := _expected_structure_stage(landmark_max, 150)
		var landmark_deadline := Time.get_ticks_msec() + 12000
		while Time.get_ticks_msec() < landmark_deadline:
			if not is_instance_valid(_scene) or not is_instance_valid(landmark_field):
				break
			landmark_stage = int(landmark_field.call("GetStageForIndex", 0))
			if landmark_stage > 0:
				break
			await process_frame
		_check(landmark_stage == expected_landmark_stage,
			"late peer applied landmark 0 stage %d from the external snapshot (expected %d)" % [
				landmark_stage, expected_landmark_stage])
	elif _argument_value("--network-combat-city-only=") == "yes":
		_fail("late-join city mode needs a scene with LandmarkDestruction")
	if _failures.is_empty():
		print("NETWORK_COMBAT_LATE_CLIENT_PASS stance_host=%d ammo_host=%d stance_client=%d ammo_client=%d broken=%d city_stage=%d landmark_stage=%d" % [
			stance_host, ammo_host, stance_client, ammo_client,
			int(director.call("GetBrokenBreakableCount")), city_stage, landmark_stage])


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


func _wait_for_player_count_below(gm: Node, expected: int, timeout: float) -> bool:
	var deadline := Time.get_ticks_msec() + int(timeout * 1000.0)
	while Time.get_ticks_msec() < deadline:
		if not is_instance_valid(gm):
			return false
		if int(gm.call("GetRegisteredPlayerCount")) < expected:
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


func _find_landmark_field() -> Node:
	if not is_instance_valid(_scene):
		return null
	var track := _scene.find_child("TrackBuilder", true, false) as Node
	if track == null:
		return null
	return track.find_child("LandmarkDestruction", false, false) as Node


# Mirrors LandmarkDestruction/CityBlockDestruction stage thresholds at 75/50/25%.
func _expected_structure_stage(max_health: int, applied_damage: int) -> int:
	if max_health <= 0:
		return -1
	var health := maxi(0, max_health - applied_damage)
	if health <= 0:
		return 3
	var fraction := float(health) / float(max_health)
	if fraction > 0.75:
		return 0
	if fraction > 0.50:
		return 1
	if fraction > 0.25:
		return 2
	return 3


func _taxi_phase() -> int:
	if not is_instance_valid(_scene):
		return -1
	var mode := _scene.find_child("TaxiMode", true, false) as Node
	return int(mode.call("GetPhaseValue")) if mode != null else -1


func _wait_for_local_controls(gm: Node, local_id: int, timeout_ms: int) -> bool:
	var deadline := Time.get_ticks_msec() + timeout_ms
	while Time.get_ticks_msec() < deadline:
		if not is_instance_valid(_scene) or not is_instance_valid(gm):
			return false
		# MatchPhase.Active == 2. The client mirrors it from the authoritative
		# full-state RPC, which is also what releases kart controls.
		var phase := _taxi_phase()
		var kart := gm.call("GetKart", local_id) as Node3D
		if phase == 2 and kart != null and bool(kart.call("GetControlsEnabled")):
			return true
		await process_frame
	return false


func _find_combat_vfx(director: Node) -> Node:
	if director == null or not is_instance_valid(director):
		return null
	return director.find_child("CombatVfx", false, false) as Node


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
	Input.action_release("move_forward")
	Input.action_release("move_backward")
	Input.action_release("move_left")
	Input.action_release("move_right")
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
