extends SceneTree
# Godot MovieWriter with --fixed-fps 30 --resolution 1280x720 --audio-driver Dummy
func _initialize():
    call_deferred("capture")

func capture():
    var probe = load("res://tests/harness/RadioProbe.cs").new()
    root.add_child(probe)
    probe.Isolate()
    if OS.get_cmdline_user_args().has("--print-score"):
        probe.PrintScore()
        probe.free()
        var shutdown = load("res://tests/harness/HarnessProbe.cs").new()
        shutdown.call("ReleaseAudioManagerResources")
        root.get_node("AudioManager").queue_free()
        await preload("res://tests/harness/audio_drain.gd").wait_for_release(self)
        shutdown.call("CollectManagedResources")
        shutdown.free()
        quit()
        return
    var road := OS.get_cmdline_user_args().has("--highway")
    var second := OS.get_cmdline_user_args().has("--second")
    var take := "marina" if road else ("opera" if second else "fare")
    if OS.get_cmdline_user_args().has("--full-mix"): take = "traffic"
    var cleaner = load("res://tests/harness/HarnessProbe.cs").new()
    root.add_child(cleaner)
    var game = load("res://default_3d.tscn" if road else "res://downtown_vancouver.tscn").instantiate()
    root.add_child(game)
    current_scene = game
    await process_frame
    var shell = game.get_node("RetroNeonCabShell")
    var mode = game.get_node("Modes/TaxiMode")
    mode.set("CountdownSeconds", 0.0)
    game.get_node("GameManager").set("SoloAiCount", 0)
    probe.SeedCruise(141 if road else (135 if second else 19))
    if road:
        shell.call("StartEndlessRoadWithSeed",1337)
    else:
        shell.call("StartRun")
    shell.call("SetReducedMotion",false)
    var kart = game.get_node("Kart")
    AudioServer.set_bus_solo(AudioServer.get_bus_index("Music"), not OS.get_cmdline_user_args().has("--full-mix"))
    for i in (115 if road else 30):
        await process_frame
    var log_file = FileAccess.open("res://artifacts/radio/"+take+".csv",FileAccess.WRITE)
    log_file.store_line("frame,song,position,low,mid,high,attack,roll,speed,notes,skips")
    if not road:
        mode.call("ApplyShiftAtmosphere", 3 if second else 2)
        probe.Cue("carmen" if second else "winter", 14.0 if second else 63.0)
    else:
        probe.Tune(7)
    probe.Drive(false)
    Input.action_press("move_forward")
    for i in (540 if road else 435):
        if not road:
            if i == 103: cleaner.call("ArrangePassenger", game, false)
            if i == 175: probe.Drive(true)
            if i == 318:
                mode.call("ClearActiveFare", 1, true)
        await RenderingServer.frame_post_draw
        var b = probe.Bands()
        var song = probe.Song().get_file().get_basename()
        log_file.store_line("%d,%s,%.5f,%.4f,%.4f,%.4f,%.4f,%.3f,%.3f,%d,%d" % [Engine.get_frames_drawn(), song,probe.Heard(),b.x,b.y,b.z,b.w,probe.Roll(),kart.linear_velocity.length(),probe.Notes(),probe.Skips()])
        if i % 60 == 0:
            log_file.flush()
            print("CUE ",song," ", i," ",probe.Heard()," ",kart.global_position," skips ",probe.Skips())
        await process_frame
    Input.action_release("move_forward")
    log_file.close()
    cleaner.call("ReleaseAudioManagerResources")
    root.get_node("AudioManager").queue_free()
    game.queue_free()
    probe.queue_free()
    await preload("res://tests/harness/audio_drain.gd").wait_for_release(self)
    cleaner.call("CollectManagedResources")
    cleaner.free()
    quit()
