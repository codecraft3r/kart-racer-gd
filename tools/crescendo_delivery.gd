extends "res://tools/overnight_drive_delivery.gd"
# Record an actual solo shift. Only the station, weather and drive inputs are directed.
var radio: Node
var trace: FileAccess
var player: RigidBody3D
var taxi: Node
var seen_fare := false
var heard_fare := false
var returned := false
var worst_skips := 0

func _initialize() -> void:
	super._initialize()
	Engine.max_physics_steps_per_frame = 4

func _run() -> void:
	DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path("res://artifacts/radio"))
	radio = preload("res://tests/harness/RadioProbe.cs").new()
	root.add_child(radio)
	radio.call("SeedCruise", 141)
	await super._run()

func _drive_to_pickup(kart: RigidBody3D, zone: Area3D) -> bool:
	player = kart
	taxi = _scene_root.get_node("Modes/TaxiMode")
	taxi.call("ApplyShiftAtmosphere", 2)
	_scene_root.get_node("RetroNeonCabShell").call("SetReducedMotion", false)
	radio.call("Cue", "winter", 48.0)
	trace = FileAccess.open("res://artifacts/radio/Harbour.csv", FileAccess.WRITE)
	trace.store_line("frame,song,position,low,mid,high,attack,roll,speed,notes,skips,aboard,cash,drift,voice,duck,eq,x,z")
	RenderingServer.frame_post_draw.connect(_sample)
	# Let the cab idle for two bars while the band establishes the groove.
	for tick in 300:
		await physics_frame
	return await super._drive_to_pickup(kart, zone)

func _sample() -> void:
	var b: Vector4 = radio.call("Bands")
	var song: String = radio.call("Song").get_file().get_basename()
	var aboard := bool(player.call("HasPassenger"))
	var cash := int(taxi.call("GetScore", LOCAL_PLAYER_ID))
	seen_fare = seen_fare or aboard
	heard_fare = heard_fare or (aboard and song == "winter")
	returned = returned or (heard_fare and not aboard and cash > 0 and song == "marina")
	worst_skips = maxi(worst_skips, radio.call("Skips"))
	trace.store_csv_line(PackedStringArray([Engine.get_frames_drawn(), song, radio.call("Heard"),
		b.x, b.y, b.z, b.w, radio.call("Roll"), player.linear_velocity.length(), radio.call("Notes"),
		radio.call("Skips"), int(aboard), cash, player.get("DriftAmount"), int(radio.call("Speaking")),
		radio.call("Duck"), radio.call("SpeechCut"), player.global_position.x, player.global_position.z]))

func _drive_route(kart: RigidBody3D, _mode: Node, route: PackedVector3Array, destination: Vector3) -> bool:
	var wp := 0
	for tick in 4200:
		if not kart.call("HasPassenger"):
			_release_drive_inputs()
			return true
		var pos := kart.global_position
		var speed := kart.linear_velocity.length()
		var remaining := pos.distance_to(destination)
		while wp < route.size() - 1 and pos.distance_to(route[wp]) < maxf(5, speed * 0.52):
			wp += 1
		if tick % 180 == 0:
			print("drive ", tick, " wp ", wp, " remaining ", remaining, " speed ", speed, " momentum ", radio.call("Roll"))
		if remaining < DESTINATION_STOP_RADIUS:
			_release_drive_inputs()
			_set_action("move_backward", speed > STOP_SPEED)
		else:
			_steer_toward(kart, route[wp])
			var lateral := absf(kart.global_transform.basis.x.dot(kart.linear_velocity))
			var steer := Input.is_action_pressed("move_left") or Input.is_action_pressed("move_right")
			_set_action("drift", steer and speed > 11 and lateral > 1.9)
			var desired := minf(20.0, sqrt(13.0 * (remaining - 2.0)))
			_set_action("move_forward", speed < desired)
			_set_action("move_backward", speed > desired + 0.6)
		await physics_frame
	_release_drive_inputs()
	return false

func _release_drive_inputs() -> void:
	super._release_drive_inputs()
	_set_action("drift", false)

func _finish() -> void:
	if trace:
		if not _failed:
			for tick in 390:
				await physics_frame
		RenderingServer.frame_post_draw.disconnect(_sample)
		trace.close()
		if not Engine.get_write_movie_path().is_empty():
			_expect(seen_fare and heard_fare and returned, "recorded boarding, orchestra, payment and band return")
			_expect(worst_skips == 0, "no sampler buffer underruns")
	radio.queue_free()
	await super._finish()
