extends SceneTree
# 幻想乡航拍地图选择场景构建器（使用项目内 3D 资产，保持琪露诺模型的描边卡通风）
# 用法：godot --headless --path <项目> --script res://scripts/tools/buildMapSelect.gd

var scene_root: Node3D
var prop_count := 0

const PINE_BIG := "res://gameAsset/models/buildingMat/snowPine/snowPineBig.gltf"
const PINE := "res://gameAsset/models/buildingMat/snowPine/snowPineNormal.gltf"
const PINE_SMALL := "res://gameAsset/models/buildingMat/snowPine/snowPineSmall.gltf"
const CHERRY := "res://gameAsset/models/buildingMat/snowCherry/snowCherry.gltf"
const BAMBOO := "res://gameAsset/models/buildingMat/snowBamboo/snowBamboo.gltf"
const HOUSE := "res://gameAsset/models/map/gensokyoTerrain/villageHouse.gltf"
const ROCK := "res://gameAsset/models/buildingMat/snowRock/snowRock.gltf"
const TORII := "res://gameAsset/models/buildingMat/toriiGate/toriiGate.gltf"
const SHRINE := "res://gameAsset/models/buildingMat/hakureiShrine/hakureiShrine.gltf"
const SIDE_SHRINE := "res://gameAsset/models/buildingMat/sideShrine/sideShrine.gltf"
const LANTERN := "res://gameAsset/models/buildingMat/snowLantern/snowLantern.gltf"
const DEAD_TREE := "res://gameAsset/models/buildingMat/deadTree/deadTree.gltf"
const ICE_TREE := "res://gameAsset/models/buildingMat/iceCrystalTree/iceCrystalTreeNormal.gltf"
const ICE_TREE_BIG := "res://gameAsset/models/buildingMat/iceCrystalTree/iceCrystalTreeBig.gltf"
const ICE_CLUSTER := "res://gameAsset/models/buildingMat/iceCrystalCluster/iceCrystalCluster.gltf"
const STONE_PATH := "res://gameAsset/models/buildingMat/stonePath/stonePath.gltf"
const SAISEN := "res://gameAsset/models/buildingMat/saisenBox/saisenBox.gltf"
const TERRAIN := "res://gameAsset/models/map/gensokyoTerrain/gensokyoTerrainV19.gltf"

func _mat(c: Color, rough := 0.9, metal := 0.0, emis := 0.0) -> StandardMaterial3D:
	var m := StandardMaterial3D.new()
	m.albedo_color = c
	m.roughness = rough
	m.metallic = metal
	if emis > 0.0:
		m.emission_enabled = true
		m.emission = c
		m.emission_energy_multiplier = emis
	return m

func _prop(parent: Node3D, n: String, path: String, pos: Vector3, scl := 1.0, rot_y := 0.0) -> Node3D:
	var ps: PackedScene = load(path)
	if ps == null:
		return null
	var inst := ps.instantiate()
	if not inst is Node3D:
		return null
	var node := inst as Node3D
	node.name = n
	node.position = pos
	node.scale = Vector3.ONE * scl * 3.2
	node.rotation_degrees = Vector3(0, rot_y, 0)
	parent.add_child(node)
	prop_count += 1
	return node

func _box(parent: Node3D, n: String, pos: Vector3, size: Vector3, mat: Material, rot_deg := Vector3.ZERO) -> MeshInstance3D:
	var mi := MeshInstance3D.new()
	mi.name = n
	mi.position = pos
	mi.rotation_degrees = rot_deg
	var mesh := BoxMesh.new()
	mesh.size = size
	mi.mesh = mesh
	mi.material_override = mat
	parent.add_child(mi)
	return mi

func _cyl(parent: Node3D, n: String, pos: Vector3, top_r: float, bot_r: float, h: float, mat: Material, seg := 24) -> MeshInstance3D:
	var mi := MeshInstance3D.new()
	mi.name = n
	mi.position = pos
	var mesh := CylinderMesh.new()
	mesh.top_radius = top_r
	mesh.bottom_radius = bot_r
	mesh.height = h
	mesh.radial_segments = seg
	mi.mesh = mesh
	mi.material_override = mat
	parent.add_child(mi)
	return mi

func _sphere(parent: Node3D, n: String, pos: Vector3, radius: float, mat: Material, sc := Vector3.ONE) -> MeshInstance3D:
	var mi := MeshInstance3D.new()
	mi.name = n
	mi.position = pos
	mi.scale = sc
	var mesh := SphereMesh.new()
	mesh.radius = radius
	mesh.height = radius * 2.0
	mesh.radial_segments = 16
	mesh.rings = 8
	mi.mesh = mesh
	mi.material_override = mat
	parent.add_child(mi)
	return mi

func _initialize() -> void:
	scene_root = Node3D.new()
	scene_root.name = "MapSelect"
	scene_root.set_script(load("res://scripts/ui/MapSelectController.cs"))

	# ---------------- 环境 ----------------
	var we := WorldEnvironment.new()
	we.name = "WorldEnvironment"
	var env := Environment.new()
	env.background_mode = Environment.BG_COLOR
	env.background_color = Color(0.62, 0.79, 0.93)
	env.ambient_light_source = Environment.AMBIENT_SOURCE_COLOR
	env.ambient_light_color = Color(0.58, 0.68, 0.84)
	env.ambient_light_energy = 0.20
	env.tonemap_mode = Environment.TONE_MAPPER_FILMIC
	env.fog_enabled = true
	env.fog_light_color = Color(0.70, 0.80, 0.92)
	env.fog_density = 0.00018
	we.environment = env
	scene_root.add_child(we)

	var sun := DirectionalLight3D.new()
	sun.name = "Sun"
	sun.rotation_degrees = Vector3(-34, -58, 0)
	sun.light_energy = 1.0
	sun.shadow_enabled = true
	sun.shadow_bias = 0.04
	scene_root.add_child(sun)

	# ---------------- 相机 ----------------
	var rig := Node3D.new()
	rig.name = "CameraRig"
	rig.position = Vector3(0, 290, 500)
	rig.rotation_degrees = Vector3(-36.0, 0.0, 0.0)
	scene_root.add_child(rig)
	var cam := Camera3D.new()
	cam.name = "Camera3D"
	cam.fov = 52.0
	cam.near = 0.5
	cam.far = 3000.0
	rig.add_child(cam)

	# ---------------- 地形基底 ----------------
	var terrain := Node3D.new()
	terrain.name = "Terrain"
	scene_root.add_child(terrain)

	var snow := _mat(Color(0.87, 0.92, 1.0), 0.95)
	var snow_dark := _mat(Color(0.80, 0.87, 0.96), 0.95)
	var sea := _mat(Color(0.12, 0.26, 0.45), 0.3, 0.1)
	var ice := _mat(Color(0.62, 0.86, 0.97), 0.2, 0.05, 0.12)
	var rock := _mat(Color(0.42, 0.46, 0.54))
	var outline := _mat(Color(0.10, 0.16, 0.26), 1.0)
	var redwater := _mat(Color(0.55, 0.10, 0.12), 0.25, 0.05, 0.3)

	# 幻想乡区域统一放大（地形按 240 半径制作，旧坐标按 150 半径）
	var regions := Node3D.new()
	regions.name = "Regions"
	regions.scale = Vector3.ONE
	# 只把区域位置拉开到 3 倍，模型本身大小保持不变
	terrain.add_child(regions)

	# Blender 制作的幻想乡地形（含雪原、山脉、湖盆、海岸与描边）
	var terrain_scene: PackedScene = load(TERRAIN)
	if terrain_scene != null:
		var terrain_inst := terrain_scene.instantiate()
		terrain_inst.name = "GensokyoTerrain"
		terrain.add_child(terrain_inst)
		prop_count += 1

		# 雪面/岩石三渲二材质（仅应用到地形的两个实体表面，描边保持不变）
		var snow_shader: Shader = load("res://gameAsset/shaders/terrainToon.gdshader")
		var snow_tex: Texture2D = load("res://gameAsset/textures/terrain/snowGround.png")
		if snow_shader != null:
			var terrain_mi := terrain_inst.get_node_or_null("GensokyoTerrain") as MeshInstance3D
			if terrain_mi != null:
				var mat := ShaderMaterial.new()
				mat.shader = snow_shader
				mat.set_shader_parameter("snow_tex", snow_tex)
				mat.set_shader_parameter("tex_scale", 0.05)
				for s in range(min(2, terrain_mi.mesh.get_surface_count())):
					terrain_mi.set_surface_override_material(s, mat)


	# 九天瀑布（妖怪之山东侧断崖）
	var waterfall := Node3D.new()
	waterfall.name = "NineHeavensWaterfall"
	waterfall.position = Vector3(150, 0, -430)
	terrain.add_child(waterfall)
	var water_mat := _mat(Color(0.72, 0.90, 1.0), 0.15, 0.0, 0.55)
	_box(waterfall, "Fall", Vector3(0, 58, 0), Vector3(13, 66, 2.0), water_mat)
	_cyl(waterfall, "Foam", Vector3(0, 26, 0), 14, 14, 1.2, _mat(Color(0.92, 0.97, 1.0), 0.3, 0.0, 0.2), 32)
	for i in range(6):
		var ax := -18.0 + i * 7.0
		_prop(waterfall, "Rock%d" % i, ROCK, Vector3(ax, 24 + (i % 3) * 4, 4 + (i % 2) * 3), 1.6, float(i) * 54)
	_prop(waterfall, "FallPineA", PINE_SMALL, Vector3(-24, 24, -6), 1.8, 20)
	_prop(waterfall, "FallPineB", PINE_SMALL, Vector3(22, 26, -8), 1.5, 150)

	# 无缘塚（外乡人墓碑与彼岸花）
	var muenzuka := Node3D.new()
	muenzuka.name = "Muenzuka"
	muenzuka.position = Vector3(240, 0, -280)
	muenzuka.scale = Vector3.ONE * 1.0
	terrain.add_child(muenzuka)
	for i in range(16):
		var gx := -16.0 + (i % 8) * 4.5
		var gz := -8.0 + int(i / 8) * 12.0
		_box(muenzuka, "Grave%d" % i, Vector3(gx, 1.2, gz), Vector3(1.6, 2.4, 0.5), _mat(Color(0.55, 0.57, 0.62)), Vector3(0, float(i * 31 % 40), 0))
	for i in range(10):
		_prop(muenzuka, "DeadTree%d" % i, DEAD_TREE, Vector3(-20 + i * 4.4, 0, 8 + (i % 3) * 5), 1.4, float(i) * 47)
	for i in range(24):
		var ang := float(i) * 2.399
		var rr := 3.0 + float(i % 6) * 2.4
		var fp := Vector3(cos(ang) * rr, 1.0, sin(ang) * rr)
		_box(muenzuka, "Higanbana%d" % i, fp, Vector3(0.18, 1.0, 0.18), _mat(Color(0.85, 0.20, 0.25)))
		_sphere(muenzuka, "HiganHead%d" % i, fp + Vector3(0, 0.6, 0), 0.28, _mat(Color(0.95, 0.25, 0.30), 0.6, 0, 0.2))
	_prop(muenzuka, "GraveTorii", TORII, Vector3(0, 0.2, -14), 1.1, 0)

	# 永远亭（藏在迷途竹林内，不单独作为选择地点）
	var eientei := Node3D.new()
	eientei.name = "Eientei"
	eientei.position = Vector3(-258, 0, 176)
	eientei.scale = Vector3.ONE * 1.8
	regions.add_child(eientei)
	_prop(eientei, "Hall", SIDE_SHRINE, Vector3(0, 0, 0), 2.2, 180)
	_prop(eientei, "Torii", TORII, Vector3(0, 0, 14), 1.4, 0)
	_prop(eientei, "LanternA", LANTERN, Vector3(-7, 0, 8), 1.2, 0)
	_prop(eientei, "LanternB", LANTERN, Vector3(7, 0, 8), 1.2, 0)
	_prop(eientei, "Path", STONE_PATH, Vector3(0, 0.05, 10), 1.3, 0)

	# 守矢神社与风神之湖（山腰台地，海拔约 46）
	var divine := Node3D.new()
	divine.name = "MoriyaShrine"
	divine.position = Vector3(-234, 56, -324)
	terrain.add_child(divine)
	_cyl(divine, "DivineLake", Vector3(0, -1.0, 0), 36, 36, 1.0, _mat(Color(0.44, 0.78, 0.95), 0.12, 0.05, 0.10), 64)
	_cyl(divine, "DivineLakeShore", Vector3(0, -1.5, 0), 41, 41, 0.7, _mat(Color(0.82, 0.88, 0.96)), 64)
	_cyl(divine, "ShrinePlatform", Vector3(52, 0.1, -4), 16, 19, 1.0, _mat(Color(0.90, 0.93, 0.98)), 40)
	_prop(divine, "MoriyaHall", SIDE_SHRINE, Vector3(52, 0.8, -4), 2.0, 200)
	_prop(divine, "MoriyaTorii", TORII, Vector3(42, 0.6, -22), 1.7, 30)
	_prop(divine, "MoriyaLantern", LANTERN, Vector3(38, 0.6, 6), 1.2, 0)
	_prop(divine, "DivinePineA", PINE, Vector3(-70, 0, 30), 1.8, 40)
	_prop(divine, "DivinePineB", PINE, Vector3(-52, 0, -40), 1.6, 130)

	# 雪山上的松树点缀
	for i in range(12):
		var a2 := float(i) / 12.0 * TAU
		var rr := 400.0 + float(i % 4) * 26.0
		var px := cos(a2) * rr
		var pz := sin(a2) * rr * 0.9
		_prop(terrain, "SlopePine%d" % i, PINE_SMALL, Vector3(px, 14.0 + float(i % 3) * 6.0, pz), 1.6, float(i) * 47.0)

	# 红魔馆
	var mansion := Node3D.new()
	mansion.name = "ScarletMansion"
	mansion.scale = Vector3.ONE * 1.0
	mansion.position = Vector3(288, 0, -66)
	regions.add_child(mansion)
	var red := _mat(Color(0.52, 0.14, 0.18))
	var roof_red := _mat(Color(0.62, 0.19, 0.22))
	_box(mansion, "MainHall", Vector3(0, 5, 0), Vector3(15, 10, 11), red)
	_box(mansion, "Roof", Vector3(0, 11.2, 0), Vector3(16.5, 1.6, 12.5), roof_red)
	_box(mansion, "Wing", Vector3(-11, 3.5, 2), Vector3(9, 7, 8), red)
	_box(mansion, "WingRoof", Vector3(-11, 7.6, 2), Vector3(10, 1.2, 9), roof_red)
	for i in range(4):
		var tx := -7.0 if i % 2 == 0 else 7.0
		var tz := -5.5 if i < 2 else 5.5
		_cyl(mansion, "Tower%d" % i, Vector3(tx, 8, tz), 1.6, 2.0, 16, red, 8)
		_cyl(mansion, "TowerRoof%d" % i, Vector3(tx, 17.4, tz), 0.1, 2.6, 5, roof_red, 8)
	_cyl(mansion, "ClockTower", Vector3(0, 15, 0), 2.2, 2.7, 20, red, 8)
	_cyl(mansion, "ClockRoof", Vector3(0, 27, 0), 0.1, 3.6, 7, roof_red, 8)
	_prop(mansion, "GateTorii", TORII, Vector3(0, 0, 10), 1.4, 0)
	_prop(mansion, "GardenTreeA", CHERRY, Vector3(-9, 0, 9), 1.6, 40)
	_prop(mansion, "GardenTreeB", CHERRY, Vector3(9, 0, 9), 1.5, 150)

	# 人间之里（雪屋聚落）
	var village := Node3D.new()
	village.name = "HumanVillage"
	village.scale = Vector3.ONE * 1.0
	village.position = Vector3(-30, 0, 102)
	regions.add_child(village)
	for i in range(14):
		var a := float(i) * 2.399
		var r := 8.0 + float(i % 6) * 7.0
		var p := Vector3(cos(a) * r, 0.0, sin(a) * r * 0.85)
		var s := 0.85 + float(i % 3) * 0.10
		_prop(village, "House%d" % i, HOUSE, p, s, float(i * 47 % 360))
		if i % 3 == 0:
			_prop(village, "Lantern%d" % i, LANTERN, p + Vector3(2.6, 0, 1.4), 1.1, 0)
		if i % 4 == 0:
			_prop(village, "Rock%d" % i, ROCK, p + Vector3(-2.4, 0, -2.0), 1.0, float(i * 63 % 360))

	# 博丽神社
	var shrine := Node3D.new()
	shrine.name = "HakureiShrine"
	shrine.scale = Vector3.ONE * 1.0
	shrine.position = Vector3(198, 0, 102)
	regions.add_child(shrine)
	_prop(shrine, "MainShrine", SHRINE, Vector3(0, 0, 0), 2.0, 180)
	_prop(shrine, "Torii", TORII, Vector3(0, 0, 15), 1.9, 0)
	_prop(shrine, "Saisen", SAISEN, Vector3(0, 0, 6), 1.4, 180)
	_prop(shrine, "LanternA", LANTERN, Vector3(-5, 0, 9), 1.2, 0)
	_prop(shrine, "LanternB", LANTERN, Vector3(5, 0, 9), 1.2, 0)
	_prop(shrine, "SakuraA", CHERRY, Vector3(-10, 0, -2), 1.7, 30)
	_prop(shrine, "SakuraB", CHERRY, Vector3(10, 0, -4), 1.6, 200)
	# 从鸟居延伸到本殿的石板路（程序化石板，保证可见）
	var stone_mat := _mat(Color(0.60, 0.64, 0.70), 0.95)
	for i in range(7):
		_box(shrine, "PathSlab%d" % i, Vector3(0, 1.55, 8 + i * 4.4), Vector3(5.0, 0.42, 3.5), stone_mat, Vector3(0, float((i % 2) * 5), 0))
	for i in range(4):
		_prop(shrine, "Pine%d" % i, PINE, Vector3(-14 + i * 9, 0, -12), 1.5, float(i) * 40)

	# 命莲寺
	var temple := Node3D.new()
	temple.name = "MyourenTemple"
	temple.scale = Vector3.ONE * 1.0
	temple.position = Vector3(96, 0, 174)
	regions.add_child(temple)
	_prop(temple, "Hall", SIDE_SHRINE, Vector3(0, 0, 0), 2.0, 200)
	_prop(temple, "Torii", TORII, Vector3(0, 0, 12), 1.5, 0)
	for i in range(6):
		_prop(temple, "Pine%d" % i, PINE, Vector3(-10 + i * 4, 0, -8), 1.4, float(i) * 55)
	_prop(temple, "DeadA", DEAD_TREE, Vector3(12, 0, 4), 1.3, 60)
	_prop(temple, "Rock", ROCK, Vector3(-8, 0, 6), 1.2, 20)

	# 魔法之森
	var forest := Node3D.new()
	forest.name = "ForestOfMagic"
	forest.scale = Vector3.ONE * 1.0
	forest.position = Vector3(-192, 0, 48)
	regions.add_child(forest)
	for i in range(36):
		var a := float(i) * 2.399
		var r := 2.0 + float(i % 9) * 2.5
		var p := Vector3(cos(a) * r, 0.0, sin(a) * r)
		var s := 1.3 + float(i % 4) * 0.22
		var path := PINE_BIG if i % 5 == 0 else (PINE if i % 2 == 0 else PINE_SMALL)
		_prop(forest, "Tree%d" % i, path, p, s, float(i * 53 % 360))
	_prop(forest, "IceTree", ICE_TREE, Vector3(6, 0, 4), 1.8, 0)
	_prop(forest, "DeadTree", DEAD_TREE, Vector3(-7, 0, -6), 1.4, 120)

	# 迷途竹林
	var bamboo := Node3D.new()
	bamboo.name = "BambooForest"
	bamboo.scale = Vector3.ONE * 1.0
	bamboo.position = Vector3(-258, 0, 168)
	regions.add_child(bamboo)
	for i in range(28):
		var a := float(i) * 2.399
		var r := 2.0 + float(i % 8) * 2.3
		_prop(bamboo, "Bamboo%d" % i, BAMBOO, Vector3(cos(a) * r, 0.0, sin(a) * r), 1.5 + float(i % 3) * 0.2, float(i * 67 % 360))
	_prop(bamboo, "Shrine", SIDE_SHRINE, Vector3(0, 0, 0), 1.5, 90)
	_prop(bamboo, "Lantern", LANTERN, Vector3(5, 0, 4), 1.0, 0)

	# 太阳花田
	var flowers := Node3D.new()
	flowers.name = "FlowerField"
	flowers.scale = Vector3.ONE * 1.0
	flowers.position = Vector3(-108, 0, 216)
	regions.add_child(flowers)
	_cyl(flowers, "Field", Vector3(0, 0.15, 0), 18, 18, 0.5, _mat(Color(0.76, 0.66, 0.32)), 28)
	for i in range(46):
		var a := float(i) * 2.399
		var r := 2.0 + float(i % 8) * 2.1
		var p := Vector3(cos(a) * r, 0.0, sin(a) * r)
		_box(flowers, "Stem%d" % i, p + Vector3(0, 1.5, 0), Vector3(0.12, 3.0, 0.12), _mat(Color(0.36, 0.52, 0.22)))
		_sphere(flowers, "Head%d" % i, p + Vector3(0, 3.1, 0), 0.55, _mat(Color(1.0, 0.84, 0.28), 0.7, 0, 0.1))
	_prop(flowers, "LoneCherry", CHERRY, Vector3(12, 0, -8), 1.5, 80)

	# 血之池
	var blood := Node3D.new()
	blood.name = "BloodPond"
	blood.scale = Vector3.ONE * 1.0
	blood.position = Vector3(-180, 0, -168)
	regions.add_child(blood)
	_cyl(blood, "Pond", Vector3(0, 0.3, 0), 12, 12, 0.7, redwater, 32)
	for i in range(8):
		var a := float(i) / 8.0 * TAU
		_prop(blood, "Rock%d" % i, ROCK, Vector3(cos(a) * 14, 0, sin(a) * 14), 1.4, a * 57.0)
	_prop(blood, "DreamHall", SIDE_SHRINE, Vector3(18, 0, 8), 1.7, 180)
	for i in range(3):
		_prop(blood, "DeadTree%d" % i, DEAD_TREE, Vector3(-8 + i * 7, 0, -10), 1.4, float(i) * 70)

	# 白玉楼
	var hakugyo := Node3D.new()
	hakugyo.name = "Hakugyokurou"
	hakugyo.scale = Vector3.ONE * 1.0
	hakugyo.position = Vector3(-54, 0, -234)
	regions.add_child(hakugyo)
	_prop(hakugyo, "Tower", SIDE_SHRINE, Vector3(0, 0, 0), 2.2, 0)
	_prop(hakugyo, "Torii", TORII, Vector3(0, 0, 14), 1.6, 0)
	for i in range(10):
		var a := float(i) / 10.0 * TAU
		_prop(hakugyo, "Sakura%d" % i, CHERRY, Vector3(cos(a) * 15, 0, sin(a) * 13), 1.7, a * 57.0)
	_prop(hakugyo, "Lantern", LANTERN, Vector3(6, 0, 6), 1.2, 0)

	# 无名之丘
	var hill := Node3D.new()
	hill.name = "NamelessHill"
	hill.scale = Vector3.ONE * 1.0
	hill.position = Vector3(-144, 0, 132)
	regions.add_child(hill)
	_cyl(hill, "Mound", Vector3(0, 2.0, 0), 11, 17, 6, snow, 24)
	for i in range(18):
		var a := float(i) / 18.0 * TAU
		_sphere(hill, "Lily%d" % i, Vector3(cos(a) * 10, 5.4, sin(a) * 10), 0.42, _mat(Color(0.97, 0.98, 1.0)))
	_prop(hill, "DeadTree", DEAD_TREE, Vector3(-6, 4.4, 4), 1.2, 30)
	_prop(hill, "Rock", ROCK, Vector3(6, 4.2, -4), 1.0, 90)

	# 结界光墙
	var barrier := StandardMaterial3D.new()
	barrier.albedo_color = Color(0.62, 0.45, 1.0, 0.16)
	barrier.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	barrier.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	barrier.cull_mode = BaseMaterial3D.CULL_DISABLED
	barrier.emission_enabled = true
	barrier.emission = Color(0.55, 0.38, 1.0)
	barrier.emission_energy_multiplier = 1.1
	# 博丽大结界：整体半球防护罩（越高越透明）
	var barrier_mat := StandardMaterial3D.new()
	barrier_mat.albedo_color = Color(0.62, 0.45, 1.0, 0.2)
	barrier_mat.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	barrier_mat.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	barrier_mat.emission_enabled = true
	barrier_mat.emission = Color(0.55, 0.38, 1.0)
	barrier_mat.emission_energy_multiplier = 1.0

	var dome_mesh := SphereMesh.new()
	dome_mesh.radius = 620.0
	dome_mesh.height = 620.0
	dome_mesh.is_hemisphere = true
	dome_mesh.radial_segments = 128
	dome_mesh.rings = 48

	var dome_shader: Shader = load("res://gameAsset/shaders/barrierDome.gdshader")
	var dome := MeshInstance3D.new()
	dome.name = "BarrierDome"
	dome.mesh = dome_mesh
	dome.position = Vector3(0, -10, 0)
	dome.scale = Vector3(1.0, 0.55, 1.0)
	dome.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	if dome_shader != null:
		var dm := ShaderMaterial.new()
		dm.shader = dome_shader
		dm.set_shader_parameter("dome_height", 341.0)
		dm.set_shader_parameter("grid_scale", Vector2(72, 36))
		dm.set_shader_parameter("base_alpha", 0.34)
		dm.set_shader_parameter("grid_amount", 0.18)
		dome.material_override = dm
	else:
		dome.material_override = barrier_mat
	terrain.add_child(dome)

	var outline_shader: Shader = load("res://gameAsset/shaders/barrierOutline.gdshader")
	var outline_mesh := SphereMesh.new()
	outline_mesh.radius = 628.0
	outline_mesh.height = 628.0
	outline_mesh.is_hemisphere = true
	outline_mesh.radial_segments = 96
	outline_mesh.rings = 40

	var dome_outline := MeshInstance3D.new()
	dome_outline.name = "BarrierDomeOutline"
	dome_outline.mesh = outline_mesh
	dome_outline.position = Vector3(0, -12, 0)
	dome_outline.scale = Vector3(1.0, 0.55, 1.0)
	dome_outline.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	if outline_shader != null:
		var om := ShaderMaterial.new()
		om.shader = outline_shader
		om.set_shader_parameter("dome_height", 345.0)
		om.set_shader_parameter("strength", 0.85)
		dome_outline.material_override = om
	else:
		dome_outline.material_override = barrier_mat
	terrain.add_child(dome_outline)

	# 雪堆与散落岩石
	for i in range(24):
		var a := float(i) * 2.399
		var r := 40.0 + float(i % 7) * 11.0
		var p := Vector3(cos(a) * r, 0.2, sin(a) * r)
		if i % 3 == 0:
			_prop(terrain, "Rock%d" % i, ROCK, p, 0.9 + float(i % 3) * 0.2, float(i * 41 % 360))

	# 云层
	var cloud_mat := StandardMaterial3D.new()
	cloud_mat.albedo_color = Color(1, 1, 1, 0.5)
	cloud_mat.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	cloud_mat.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	cloud_mat.emission_enabled = true
	cloud_mat.emission = Color.WHITE
	cloud_mat.emission_energy_multiplier = 0.3
	for i in range(10):
		var a := float(i) / 10.0 * TAU
		var r := 46.0 + float(i % 5) * 20.0
		_sphere(terrain, "Cloud%d" % i, Vector3(cos(a) * r, 62 + float(i % 4) * 7, sin(a) * r), 1.0, cloud_mat, Vector3(7, 1.8, 5))

	# 标记容器
	var markers := Node3D.new()
	markers.name = "Markers"
	scene_root.add_child(markers)

	# 云雾遮罩
	var cloud_layer := CanvasLayer.new()
	cloud_layer.name = "CloudLayer"
	cloud_layer.layer = 50
	scene_root.add_child(cloud_layer)
	var cloud_rect := ColorRect.new()
	cloud_rect.name = "Cloud"
	cloud_rect.color = Color.WHITE
	cloud_rect.mouse_filter = Control.MOUSE_FILTER_IGNORE
	var sm := ShaderMaterial.new()
	sm.shader = load("res://gameAsset/shaders/cloudVeil.gdshader")
	cloud_rect.material = sm
	cloud_layer.add_child(cloud_rect)
	cloud_rect.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)

	# UI
	var ui := CanvasLayer.new()
	ui.name = "UI"
	ui.layer = 20
	scene_root.add_child(ui)

	var panel := Panel.new()
	panel.name = "Panel"
	ui.add_child(panel)
	panel.anchor_left = 1.0
	panel.anchor_right = 1.0
	panel.anchor_top = 0.0
	panel.anchor_bottom = 1.0
	panel.offset_left = -380.0
	panel.offset_right = -24.0
	panel.offset_top = 60.0
	panel.offset_bottom = -60.0
	var style := StyleBoxFlat.new()
	style.bg_color = Color(0.08, 0.13, 0.22, 0.86)
	style.border_color = Color(0.65, 0.85, 1.0, 0.6)
	style.set_border_width_all(2)
	style.set_corner_radius_all(14)
	style.content_margin_left = 22
	style.content_margin_right = 22
	style.content_margin_top = 18
	style.content_margin_bottom = 18
	panel.add_theme_stylebox_override("panel", style)

	_label(panel, "Title", 28, Color(0.10, 0.24, 0.38), Vector2(228, 30), Vector2(340, 42))
	_label(panel, "Subtitle", 13, Color(0.22, 0.38, 0.52), Vector2(228, 76), Vector2(340, 30))
	var desc := _label(panel, "Desc", 13, Color(0.16, 0.28, 0.40), Vector2(228, 120), Vector2(340, 240))
	desc.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	var effect := _label(panel, "Effect", 13, Color(0.55, 0.28, 0.10), Vector2(228, 380), Vector2(340, 100))
	effect.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART

	var back := Button.new()
	back.name = "Back"
	back.text = "返回"
	back.position = Vector2(228, 520)
	back.size = Vector2(120, 52)
	back.add_theme_font_size_override("font_size", 20)
	panel.add_child(back)

	var confirm := Button.new()
	confirm.name = "Confirm"
	confirm.text = "确定"
	confirm.position = Vector2(372, 520)
	confirm.size = Vector2(120, 52)
	confirm.add_theme_font_size_override("font_size", 20)
	panel.add_child(confirm)

	# 只保留博丽神社，其余区域选择器与其 3D 模型一并移除
	for child in regions.get_children():
		if child.name != "HakureiShrine":
			child.free()

	for orphan_name in ["MoriyaShrine", "NineHeavensWaterfall", "Muenzuka", "MistyLakeIce", "MistyLakeShore"]:
		var orphan := terrain.get_node_or_null(orphan_name)
		if orphan != null:
			orphan.free()

	_own(scene_root, scene_root)

	var packed := PackedScene.new()
	packed.pack(scene_root)
	var err := ResourceSaver.save(packed, "res://scenes/mapDroneView/mapSelect.tscn")
	print("MAPSELECT_BUILD err=", err, " nodes=", _count(scene_root), " props=", prop_count)
	quit()

func _own(n: Node, owner_node: Node) -> void:
	for c in n.get_children():
		c.owner = owner_node
		# 实例化子场景（glTF 预制体）只记录实例根，内部节点保留在子场景里，避免打包后重名
		if c.scene_file_path != "":
			continue
		_own(c, owner_node)

func _label(parent: Node, n: String, size: int, color: Color, pos: Vector2, sz: Vector2) -> Label:
	var l := Label.new()
	l.name = n
	l.position = pos
	l.size = sz
	l.add_theme_font_size_override("font_size", size)
	l.add_theme_color_override("font_color", color)
	parent.add_child(l)
	return l

func _count(n: Node) -> int:
	var c := 1
	for ch in n.get_children():
		c += _count(ch)
	return c
