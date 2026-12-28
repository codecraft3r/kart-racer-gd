extends SceneTree

var _failures: Array[String] = []


func _initialize() -> void:
	call_deferred("_run")


func _run() -> void:
	var probe := preload("res://tests/harness/HazardReplicationProbe.cs").new()
	for failure in probe.call("CheckHazardReplication"):
		_failures.append(str(failure))
		push_error("HAZARD_REPLICATION_FAIL: %s" % failure)

	var host := Node3D.new()
	host.name = "HazardReplicationHost"
	root.add_child(host)
	current_scene = host
	await physics_frame
	await physics_frame

	await _check_visual_replica_behavior(host)
	await _check_server_hazard_behavior(host)
	_check_direct_replica_path(host)

	await physics_frame
	current_scene = null
	host.queue_free()
	await process_frame
	var harness := preload("res://tests/harness/HarnessProbe.cs").new()
	harness.call("ReleaseAudioManagerResources")
	var audio_manager := root.get_node_or_null("AudioManager") as Node
	if audio_manager != null:
		audio_manager.queue_free()
	await preload("res://tests/harness/audio_drain.gd").wait_for_release(self)
	harness.call("CollectManagedResources")
	harness.free()

	if _failures.is_empty():
		print("HAZARD_REPLICATION_SMOKE_PASS")
		quit(0)
	else:
		print("HAZARD_REPLICATION_SMOKE_FAIL count=%d" % _failures.size())
		quit(1)


func _check_visual_replica_behavior(host: Node) -> void:
	var hazard := preload("res://world/OilSlickHazard.cs").new()
	hazard.set("VisualOnly", true)
	hazard.set("OwnerPeerId", 7)
	hazard.set("Radius", 3.2)
	hazard.set("Damage", 20)
	host.add_child(hazard)
	hazard.global_position = Vector3(10.0, 0.05, -5.0)
	await physics_frame
	await physics_frame

	_check(hazard.get("VisualOnly") == true, "visual replica marked visual-only")
	_check(hazard.monitoring == false, "visual replica has no monitoring")
	_check(hazard.monitorable == false, "visual replica not monitorable")
	_check(int(hazard.collision_layer) == 0, "visual replica collision layer off")
	_check(int(hazard.collision_mask) == 0, "visual replica collision mask off")
	_check(hazard.get_node_or_null("VisualDisc") != null, "visual replica has visual disc")
	_check(hazard.get_node_or_null("CollisionShape") == null, "visual replica has no collision shape")

	# Expires (no lingering node/cost after lifetime).
	hazard.call("SetRemainingLifetimeForTest", 0.01)
	await physics_frame
	await physics_frame
	_check(not is_instance_valid(hazard) or hazard.is_queued_for_deletion(), "visual replica expires")


func _check_server_hazard_behavior(host: Node) -> void:
	var hazard := preload("res://world/OilSlickHazard.cs").new()
	hazard.set("VisualOnly", false)
	hazard.set("OwnerPeerId", 2)
	hazard.set("Radius", 3.2)
	hazard.set("Damage", 20)
	hazard.set("StunSeconds", 2.2)
	host.add_child(hazard)
	hazard.global_position = Vector3(-20.0, 0.05, 20.0)
	await physics_frame
	await physics_frame

	_check(hazard.get("VisualOnly") == false, "server hazard is not visual-only")
	_check(hazard.monitoring == true, "server hazard monitors collisions")
	_check(int(hazard.collision_mask) == 1, "server hazard collision mask targets karts")
	_check(hazard.get_node_or_null("CollisionShape") != null, "server hazard has collision shape")
	_check(hazard.get_node_or_null("VisualDisc") != null, "server hazard has visual disc")

	# Deterministic server-authority hit check (no physics overlap dependency).
	var probe := preload("res://tests/harness/HazardReplicationProbe.cs").new()
	for failure in probe.call("CheckServerHazardHitsAi", host):
		_failures.append(str(failure))
		push_error("HAZARD_REPLICATION_FAIL: %s" % failure)

	hazard.queue_free()
	await physics_frame


func _check_direct_replica_path(host: Node) -> void:
	# Director helper path: creates exactly one replica and never double-spawns on server guard.
	var director := preload("res://combat/CombatDirector.cs").new()
	director.name = "HazardDirectorProbe"
	host.add_child(director)
	await physics_frame

	var packet := {
		# built via C# helper below
	}
	# Use C# helper to build/apply packet.
	var helper := preload("res://tests/harness/HazardReplicationProbe.cs").new()
	var before: int = int(director.get("ActiveOilReplicaCount"))
	var origin := Vector3(44.0, 0.05, -12.0)
	# Direct ApplyReplicatedGadget-style path (forced replica for no-peer test context).
	var result: int = int(helper.call("ApplyReplicaThroughDirector", director, 7, "oil_slick", origin, 3.2))
	_check(result == 1, "director helper applied one replica (%d)" % result)
	var after: int = int(director.get("ActiveOilReplicaCount"))
	_check(after == before + 1, "direct gadget path creates exactly one replica (%d -> %d)" % [before, after])

	# No host duplicate: server-default path must not spawn replica.
	var before_server: int = int(director.get("ActiveOilReplicaCount"))
	var server_result: int = int(helper.call("ApplyReplicaThroughDirectorAsServerDefault", director, 7, "oil_slick", origin, 3.2))
	_check(server_result == 0, "server-default path spawns no replica (%d)" % server_result)
	_check(int(director.get("ActiveOilReplicaCount")) == before_server, "no host duplicate replica")

	director.queue_free()
	await physics_frame


func _check(condition: bool, message: String) -> void:
	if condition:
		print("PASS: %s" % message)
	else:
		_failures.append(message)
		push_error("HAZARD_REPLICATION_FAIL: %s" % message)


func _fail(message: String) -> void:
	_failures.append(message)
	push_error("HAZARD_REPLICATION_FAIL: %s" % message)
