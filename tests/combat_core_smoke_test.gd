extends SceneTree

var _failures: Array[String] = []


func _initialize() -> void:
	call_deferred("_run")


func _run() -> void:
	var rules_probe := preload("res://tests/harness/WeaponRulesProbe.cs").new()
	for failure in rules_probe.call("CheckWeaponRules"):
		_failures.append(str(failure))
		push_error("COMBAT_RULES_FAIL: %s" % failure)

	var host := Node3D.new()
	host.name = "CombatCoreProbeHost"
	root.add_child(host)
	current_scene = host
	await physics_frame
	await physics_frame

	var pipeline_probe := preload("res://tests/harness/DamagePipelineProbe.cs").new()
	for failure in pipeline_probe.call("CheckDamagePipeline"):
		_failures.append(str(failure))
		push_error("DAMAGE_PIPELINE_FAIL: %s" % failure)

	var destruction_probe := preload("res://tests/harness/DestructionProbe.cs").new()
	for failure in destruction_probe.call("CheckDestruction"):
		_failures.append(str(failure))
		push_error("DESTRUCTION_FAIL: %s" % failure)

	var storefront_probe := preload("res://tests/harness/StorefrontDestructionProbe.cs").new()
	for failure in storefront_probe.call("CheckStorefrontDestruction"):
		_failures.append(str(failure))
		push_error("STOREFRONT_DESTRUCTION_FAIL: %s" % failure)

	var vfx_probe := preload("res://tests/harness/CombatVfxProbe.cs").new()
	for failure in vfx_probe.call("CheckCombatVfx", host):
		_failures.append(str(failure))
		push_error("COMBAT_VFX_FAIL: %s" % failure)

	var input_probe := preload("res://tests/harness/CombatInputProbe.cs").new()
	for failure in input_probe.call("CheckCombatInput"):
		_failures.append(str(failure))
		push_error("COMBAT_INPUT_FAIL: %s" % failure)

	var hud_probe := preload("res://tests/harness/CombatHudProbe.cs").new()
	for failure in hud_probe.call("CheckHitConfirmation"):
		_failures.append(str(failure))
		push_error("COMBAT_HUD_FAIL: %s" % failure)

	var city_probe := preload("res://tests/harness/CityStructureProbe.cs").new()
	for failure in city_probe.call("CheckCityStructure"):
		_failures.append(str(failure))
		push_error("CITY_STRUCTURE_PROBE_FAIL: %s" % failure)

	var landmark_probe := preload("res://tests/harness/LandmarkDestructionProbe.cs").new()
	for failure in landmark_probe.call("CheckLandmarkDestruction"):
		_failures.append(str(failure))
		push_error("LANDMARK_DESTRUCTION_FAIL: %s" % failure)

	var city_bridge_probe := preload("res://tests/harness/CityCombatBindingProbe.cs").new()
	for failure in city_bridge_probe.call("CheckCityCombatBinding"):
		_failures.append(str(failure))
		push_error("CITY_COMBAT_BINDING_FAIL: %s" % failure)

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
		print("COMBAT_CORE_SMOKE_PASS")
		quit(0)
	else:
		print("COMBAT_CORE_SMOKE_FAIL count=%d" % _failures.size())
		quit(1)
