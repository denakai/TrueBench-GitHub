extends Node

# Benchmark mode is opt-in; ordinary demo runs remain unchanged.
const VERSION = "bistro-0.5.4"
const WIDTH = 1920
const HEIGHT = 1080
const WARMUP = 5.0
const DURATION = 45.0
var output_path: String = ""
var camera: Camera3D
var route_start: Vector3
var route_end: Vector3
var route_forward: Vector3
var route_distance: float = 0.0
var phase: int = 0
var started_us: int = 0
var previous_us: int = 0
var samples: Array[float] = []
var ui: Node
var viewport: Window
var max_draw_calls: int = 0
var max_primitives: int = 0

func _ready() -> void:
	for arg in OS.get_cmdline_user_args():
		if arg.begins_with("--truebench-result="):
			output_path = arg.trim_prefix("--truebench-result=")
	if output_path.is_empty():
		set_process(false)
		return
	set_process(false)
	AudioServer.set_bus_mute(AudioServer.get_bus_index("Master"), true)
	call_deferred("_setup")

func _setup() -> void:
	await get_tree().process_frame
	var scene = get_tree().current_scene
	if scene == null or not scene.has_node("UI") or not scene.has_node("Human-For-Scale"):
		_fail("Bistro scene structure not found")
		return
	viewport = get_tree().root
	if RenderingServer.get_current_rendering_method() != "forward_plus" or RenderingServer.get_current_rendering_driver_name() != "vulkan":
		_fail("Forward+ Vulkan is required; fallback rejected")
		return
	Engine.max_fps = 0
	OS.low_processor_usage_mode = false
	DisplayServer.window_set_vsync_mode(DisplayServer.VSYNC_DISABLED)
	viewport.mode = Window.MODE_WINDOWED
	viewport.content_scale_mode = Window.CONTENT_SCALE_MODE_DISABLED
	viewport.borderless = true
	viewport.size = Vector2i(WIDTH, HEIGHT)
	viewport.unresizable = true
	ui = scene.get_node("UI")
	ui.hide()
	ui.set_process_input(false)
	ui.set_process_unhandled_input(false)
	ui.set_process_shortcut_input(false)
	ui.enable_music = false
	ui._on_res_selected(0)
	ui._on_quality_selected(2)
	# Original UI starts an asynchronous afternoon transition. Let it settle before warmup.
	var player = scene.get_node("Human-For-Scale")
	player.process_mode = Node.PROCESS_MODE_DISABLED
	player.hide()
	Input.mouse_mode = Input.MOUSE_MODE_VISIBLE
	camera = Camera3D.new()
	camera.fov = 70.0
	camera.near = 0.1
	camera.far = 200.0
	scene.add_child(camera)
	camera.make_current()
	# Start from the demo's known player spawn, not an invented street axis.
	route_start = Vector3(-3.03466, 1.7, 5.09017)
	route_forward = Vector3(-0.337193, 0.0, -0.941434).normalized()
	route_end = route_start
	_pose(0.0)
	await get_tree().create_timer(5.0).timeout
	await get_tree().physics_frame
	# Sweep a camera clearance sphere once before timing, excluding the hidden player.
	# Choose the longest unobstructed straight dolly from fixed candidates.
	var space = camera.get_world_3d().direct_space_state
	var sphere = SphereShape3D.new()
	sphere.radius = 0.45
	var query = PhysicsShapeQueryParameters3D.new()
	query.shape = sphere
	query.transform = Transform3D(Basis.IDENTITY, route_start)
	query.exclude = [player.get_rid()]
	query.collision_mask = 0xffffffff
	if not space.intersect_shape(query, 1).is_empty():
		_fail("Camera spawn overlaps scene collision geometry")
		return
	for distance in [12.0, 8.0, 5.0, 3.0, 1.5]:
		query.motion = route_forward * distance
		var clearance = space.cast_motion(query)
		if clearance.size() == 2 and clearance[0] >= 0.9999:
			route_distance = distance
			break
	route_end = route_start + route_forward * route_distance
	_pose(0.0)
	if viewport.size != Vector2i(WIDTH, HEIGHT):
		_fail("Window drawable size is not 1920x1080: " + str(viewport.size))
		return
	viewport.scaling_3d_mode = Viewport.SCALING_3D_MODE_BILINEAR
	viewport.scaling_3d_scale = 1.0
	RenderingServer.frame_post_draw.connect(_after_draw)
	phase = 1
	started_us = Time.get_ticks_usec()
	set_process(true)

func _pose(progress: float) -> void:
	var t = clampf(progress, 0.0, 1.0)
	# Smooth out-and-back dolly; no spline overshoot, abrupt turns or endpoint flips.
	var travel = 0.5 - 0.5 * cos(TAU * t)
	camera.global_position = route_start.lerp(route_end, travel)
	var yaw = deg_to_rad(25.0) * sin(TAU * t)
	var direction = route_forward.rotated(Vector3.UP, yaw)
	camera.look_at(camera.global_position + direction * 8.0 + Vector3(0.0, 0.2, 0.0), Vector3.UP)

func _process(_delta: float) -> void:
	if phase == 0:
		return
	if viewport.size != Vector2i(WIDTH, HEIGHT) or absf(viewport.scaling_3d_scale - 1.0) > 0.001:
		_fail("Rendering dimensions changed during benchmark")
		return
	var elapsed = float(Time.get_ticks_usec() - started_us) / 1000000.0
	_pose(0.0 if phase == 1 else elapsed / DURATION)

func _after_draw() -> void:
	if phase == 0:
		return
	var now = Time.get_ticks_usec()
	if phase == 1:
		if float(now - started_us) / 1000000.0 >= WARMUP:
			phase = 2
			started_us = now
			previous_us = now
			_pose(0.0)
		return
	var ms = float(now - previous_us) / 1000.0
	previous_us = now
	if ms > 0.0:
		samples.append(ms)
	max_draw_calls = maxi(max_draw_calls, int(Performance.get_monitor(Performance.RENDER_TOTAL_DRAW_CALLS_IN_FRAME)))
	max_primitives = maxi(max_primitives, int(Performance.get_monitor(Performance.RENDER_TOTAL_PRIMITIVES_IN_FRAME)))
	if float(now - started_us) / 1000000.0 >= DURATION:
		phase = 0
		call_deferred("_finish", float(now - started_us) / 1000000.0)

func _low(sorted: Array[float], fraction: float) -> float:
	var count = maxi(1, int(ceil(sorted.size() * fraction)))
	var total: float = 0.0
	for i in range(count):
		total += sorted[sorted.size() - 1 - i]
	return 1000.0 / (total / count)

func _finish(duration: float) -> void:
	if samples.is_empty() or max_draw_calls <= 0 or max_primitives <= 0:
		_fail("No valid rendered workload recorded")
		return
	var sorted = samples.duplicate()
	sorted.sort()
	_write({"benchmark":"TrueBench-Vulkan", "version":VERSION, "engine":"Godot", "engine_version":Engine.get_version_info().get("string", "unknown"), "graphics_api":"vulkan", "renderer":"forward_plus", "gpu":RenderingServer.get_video_adapter_name(), "width":WIDTH, "height":HEIGHT, "render_scale":1.0, "quality":"Bistro high / afternoon", "audio_muted":true, "route":"spawn_dolly_v2", "route_distance_m":route_distance, "duration_seconds":duration, "frames_rendered":samples.size(), "average_fps":samples.size()/duration, "one_percent_low":_low(sorted,0.01), "point_one_percent_low":_low(sorted,0.001), "average_frame_time_ms":duration*1000.0/samples.size(), "frame_times_ms":samples, "max_draw_calls":max_draw_calls, "max_primitives":max_primitives, "timing":"wall-clock intervals between frame_post_draw signals; not GPU timestamps or display presentation timing", "raytracing_enabled":false, "status":"completed"}, 0)

func _fail(message: String) -> void:
	phase = 0
	set_process(false)
	_write({"benchmark":"TrueBench-Vulkan", "version":VERSION, "status":"failed", "error":message}, 1)

func _write(data: Dictionary, exit_code: int) -> void:
	var file = FileAccess.open(output_path, FileAccess.WRITE)
	if file == null:
		push_error("Cannot write TrueBench results: " + output_path)
		get_tree().quit(1)
		return
	file.store_string(JSON.stringify(data))
	file.close()
	get_tree().quit(exit_code)
