extends SceneTree
## Bakes the villa navigation mesh headless and saves it next to the villa scene:
##   godot --headless --path game --script res://levels/villa/tools/bake_navmesh.gd
## Parses static colliders on layer 1 only, so the prologue stair gate (layer 2) is ignored.

const SCENE := "res://levels/villa/villa.tscn"
const OUT := "res://levels/villa/villa_navmesh.tres"


func _initialize() -> void:
	var villa: Node = load(SCENE).instantiate()
	root.add_child(villa)
	await process_frame
	await process_frame
	var region: NavigationRegion3D = villa.get_node("Navigation")
	var mesh := NavigationMesh.new()
	mesh.geometry_parsed_geometry_type = NavigationMesh.PARSED_GEOMETRY_STATIC_COLLIDERS
	mesh.geometry_collision_mask = 1
	mesh.cell_size = 0.1
	mesh.cell_height = 0.05
	mesh.agent_radius = 0.3
	mesh.agent_height = 1.75
	mesh.agent_max_climb = 0.3
	mesh.agent_max_slope = 45.0
	mesh.region_min_size = 4.0
	mesh.edge_max_error = 1.0
	# Layers keep the steep service stair in one piece; the default partition breaks it into islands.
	mesh.sample_partition_type = NavigationMesh.SAMPLE_PARTITION_LAYERS
	region.navigation_mesh = mesh
	region.bake_navigation_mesh(false)
	print("Baked %d polygons, %d vertices" % [mesh.get_polygon_count(), mesh.get_vertices().size()])
	var err := ResourceSaver.save(mesh, OUT)
	print("Saved %s: %s" % [OUT, error_string(err)])
	quit(0 if err == OK else 1)
