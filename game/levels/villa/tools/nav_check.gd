extends Node3D
## Route check for the villa navmesh, run headless:
##   godot --headless --path game res://levels/villa/tools/nav_check.tscn
## Paths from the prologue start to every standing NpcSpot_ and Entry_ marker (seated spots sit
## inside chair collision by design), and to where the investigator stands at each PuzzleSpot_ that
## says so (stand_x, stand_y, stand_z); prints any that fall short.

const START := Vector3(8.4, 0.0, -15.6)  # PlayerStart_prologue, in the service lobby


func _ready() -> void:
	get_tree().create_timer(30.0).timeout.connect(func() -> void: get_tree().quit(99))
	var map := get_world_3d().navigation_map
	while NavigationServer3D.map_get_iteration_id(map) == 0 or NavigationServer3D.map_get_closest_point(map, START) == Vector3.ZERO:
		await get_tree().physics_frame
	var markers := find_children("NpcSpot_*", "Marker3D", true, false) + find_children("Entry_*", "Marker3D", true, false)
	var failures := 0
	markers = markers.filter(func(n: Node) -> bool: return not n.get_meta("seated", false))
	markers += find_children("PuzzleSpot_*", "Marker3D", true, false).filter(func(n: Node) -> bool: return n.has_meta("stand_x"))
	for node: Node3D in markers:
		var goal := node.global_position
		if node.has_meta("stand_x"):
			goal = Vector3(node.get_meta("stand_x"), node.get_meta("stand_y"), node.get_meta("stand_z"))
		var path := NavigationServer3D.map_get_path(map, START, goal, true)
		var end := path[path.size() - 1] if path.size() > 0 else START
		var reached := end.distance_to(goal) < 0.8
		var length := 0.0
		for k in range(1, path.size()):
			length += path[k - 1].distance_to(path[k])
		if not reached:
			failures += 1
		print("%s %-34s %5.1f m%s" % ["ok  " if reached else "MISS", node.name, length, "" if reached else " (ends at %s, goal %s)" % [end, goal]])
	print("Route check: %d of %d unreachable" % [failures, markers.size()])
	get_tree().quit(failures)
